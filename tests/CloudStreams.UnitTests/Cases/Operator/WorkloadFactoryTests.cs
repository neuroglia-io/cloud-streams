// Copyright © 2024-Present The Cloud Streams Authors
//
// Licensed under the Apache License, Version 2.0 (the "License"),
// you may not use this file except in compliance with the License.
// You may obtain a copy of the License at
// http://www.apache.org/licenses/LICENSE-2.0
//
// Unless required by applicable law or agreed to in writing, software
// distributed under the License is distributed on an "AS IS" BASIS,
// WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
// See the License for the specific language governing permissions and
// limitations under the License.

using CloudStreams.Core.Api.Configuration;
using CloudStreams.Operator.Configuration;
using CloudStreams.Operator.Services;
using k8s;
using k8s.Models;
using System.Text.Json.Nodes;

namespace CloudStreams.UnitTests.Cases.Operator;

/// <summary>
/// Covers the objects the operator deploys a gateway or a broker with (see #279)
/// </summary>
public class WorkloadFactoryTests
{

    static readonly Dictionary<string, byte[]> Connections = new() { ["kurrentdb"] = "kurrentdb://kurrentdb:2113"u8.ToArray(), ["redis"] = "redis:6379"u8.ToArray() };

    static WorkloadFactory CreateFactory(OperatorOptions? options = null) => new(options ?? new OperatorOptions() { Instance = "cs" }, new KubernetesResourceStoreOptions() { DefaultNamespace = "cloud-streams" });

    static ManagedResource Gateway(GatewayWorkloadConfiguration? workload = null, string @namespace = "tenant-a") => new()
    {
        Kind = WorkloadKind.Gateway,
        Name = "orders",
        Namespace = @namespace,
        Uid = "4d0c5b1e-0000-0000-0000-000000000001",
        Generation = 3,
        Workload = workload
    };

    [Fact]
    public void Every_Object_Should_Be_Owned_By_The_Resource_In_Its_Namespace()
    {
        var workload = CreateFactory().Create(Gateway(), Connections);
        var objects = new IKubernetesObject<V1ObjectMeta>[] { workload.ServiceAccount, workload.RoleBinding, workload.Connections, workload.Deployment, workload.Service, workload.PodDisruptionBudget! };
        foreach (var item in objects)
        {
            Assert.Equal("tenant-a", item.Metadata.NamespaceProperty);
            var owner = Assert.Single(item.Metadata.OwnerReferences);
            Assert.Equal(("cloud-streams.io/v1", "Gateway", "orders", "4d0c5b1e-0000-0000-0000-000000000001", true), (owner.ApiVersion, owner.Kind, owner.Name, owner.Uid, owner.Controller == true));
            Assert.Equal("cs", item.Metadata.Labels[WorkloadFactory.OperatorLabel]);
            Assert.Equal("orders", item.Metadata.Labels["cloud-streams.io/gateway"]);
        }
        Assert.Equal("orders-gateway", workload.Deployment.Metadata.Name);
        Assert.Equal("orders-gateway-connections", workload.Connections.Metadata.Name);
        Assert.Null(workload.PublicIngress);
        Assert.Null(workload.PublicHttpRoute);
        // the management endpoint is disabled by default: only the public port is served
        Assert.Equal(WorkloadFactory.HttpPortName, Assert.Single(workload.Service.Spec.Ports).Name);
    }

    [Fact]
    public void The_Workload_Should_Serve_Its_Namespace_Only_With_The_Kubernetes_Store()
    {
        var env = CreateFactory().Create(Gateway(), Connections).Deployment.Spec.Template.Spec.Containers.Single().Env.ToDictionary(e => e.Name);
        Assert.Equal("orders", env["CLOUDSTREAMS_GATEWAY_NAME"].Value);
        Assert.Equal("tenant-a", env["CLOUDSTREAMS_GATEWAY_NAMESPACE"].Value);
        Assert.Equal("kubernetes", env["CloudStreams__Resources__Store"].Value);
        Assert.Equal("tenant-a", env["CloudStreams__Resources__Kubernetes__Namespaces__0"].Value);
        Assert.Equal("false", env["CloudStreams__Resources__Kubernetes__CreateNamespaces"].Value);
        Assert.Equal("false", env["ManagementApi__Enabled"].Value);
        Assert.Equal(("orders-gateway-connections", "kurrentdb"), (env["ConnectionStrings__kurrentdb"].ValueFrom.SecretKeyRef.Name, env["ConnectionStrings__kurrentdb"].ValueFrom.SecretKeyRef.Key));
    }

    [Fact]
    public void The_Default_Namespace_Should_Be_Mapped_To_The_Default_Namespace_Of_Cloud_Streams()
    {
        var env = CreateFactory().Create(Gateway(@namespace: "cloud-streams"), Connections).Deployment.Spec.Template.Spec.Containers.Single().Env.ToDictionary(e => e.Name);
        Assert.Equal("default", env["CLOUDSTREAMS_GATEWAY_NAMESPACE"].Value);
        Assert.Equal("default", env["CloudStreams__Resources__Kubernetes__Namespaces__0"].Value);
    }

    [Fact]
    public void The_Workload_Configuration_Should_Override_The_Defaults()
    {
        // arrange
        var workload = new GatewayWorkloadConfiguration()
        {
            Replicas = 5,
            Resources = new() { Requests = new Dictionary<string, string>() { ["cpu"] = "250m" } },
            NodeSelector = new Dictionary<string, string>() { ["pool"] = "events" },
            Tolerations = [JsonNode.Parse("""{ "key": "dedicated", "operator": "Equal", "value": "events", "effect": "NoSchedule" }""")!.AsObject()],
            Affinity = JsonNode.Parse("""{ "podAntiAffinity": { "preferredDuringSchedulingIgnoredDuringExecution": [] } }""")!.AsObject(),
            PodLabels = new Dictionary<string, string>() { ["team"] = "orders", ["cloud-streams.io/gateway"] = "hijacked" },
            Endpoints = new()
            {
                Public = new() { Ingress = new() { Hosts = ["orders.example.com"], TlsSecretName = "orders-tls" } },
                Management = new() { Enabled = true }
            }
        };

        // act
        var result = CreateFactory(new OperatorOptions() { Instance = "cs", Gateway = new() { Image = "gateway:1", IngressClassName = "nginx", IngressAnnotations = new() { ["a"] = "b" } } }).Create(Gateway(workload), Connections);

        // assert
        var pod = result.Deployment.Spec.Template;
        Assert.Equal(5, result.Deployment.Spec.Replicas);
        Assert.Equal("250m", pod.Spec.Containers.Single().Resources.Requests["cpu"].ToString());
        Assert.Equal("events", pod.Spec.NodeSelector["pool"]);
        Assert.Equal("dedicated", Assert.Single(pod.Spec.Tolerations).Key);
        Assert.NotNull(pod.Spec.Affinity.PodAntiAffinity);
        Assert.Equal("orders", pod.Metadata.Labels["team"]);
        // the labels the replicas are selected by can't be overridden
        Assert.Equal("orders", pod.Metadata.Labels["cloud-streams.io/gateway"]);
        Assert.Equal("true", pod.Spec.Containers.Single().Env.Single(e => e.Name == "ManagementApi__Enabled").Value);
        Assert.Equal("gateway:1", pod.Spec.Containers.Single().Image);
        var ingress = Assert.IsType<V1Ingress>(result.PublicIngress);
        Assert.Equal("nginx", ingress.Spec.IngressClassName);
        Assert.Equal("b", ingress.Metadata.Annotations["a"]);
        Assert.Equal("orders.example.com", Assert.Single(ingress.Spec.Rules).Host);
        Assert.Equal("orders-tls", Assert.Single(ingress.Spec.Tls).SecretName);
        Assert.Equal(WorkloadFactory.HttpPortName, Assert.Single(ingress.Spec.Rules[0].Http.Paths).Backend.Service.Port.Name);
    }

    [Fact]
    public void The_Replicas_Of_An_Autoscaled_Workload_Should_Be_Left_To_Its_Autoscaler()
    {
        // arrange
        var workload = new GatewayWorkloadConfiguration() { Replicas = 5, Autoscaled = true };

        // act
        var deployment = CreateFactory().Create(Gateway(workload), Connections).Deployment;

        // assert: the applied deployment doesn't set the replicas, so that the operator never takes them back from the autoscaler
        Assert.Null(deployment.Spec.Replicas);
        Assert.DoesNotContain("\"replicas\"", k8s.KubernetesJson.Serialize(deployment), StringComparison.Ordinal);
    }

    [Fact]
    public void The_Management_Endpoint_Should_Be_Served_On_A_Port_Of_Its_Own()
    {
        // arrange
        var workload = new GatewayWorkloadConfiguration() { Endpoints = new() { Management = new() { Enabled = true, Ingress = new() { Hosts = ["admin.example.com"] } } } };

        // act
        var result = CreateFactory().Create(Gateway(workload), Connections);

        // assert
        var container = result.Deployment.Spec.Template.Spec.Containers.Single();
        var env = container.Env.ToDictionary(e => e.Name);
        Assert.Equal(("true", "8081", "8080;8081"), (env["ManagementApi__Enabled"].Value, env["ManagementApi__Port"].Value, env["ASPNETCORE_HTTP_PORTS"].Value));
        Assert.Contains(container.Ports, p => p.Name == WorkloadFactory.ManagementPortName && p.ContainerPort == 8081);
        Assert.Contains(result.Service.Spec.Ports, p => p.Name == WorkloadFactory.ManagementPortName && p.Port == 8081);
        // the management ingress routes to the management port, and the public endpoint, which asks for none, isn't exposed
        var ingress = Assert.IsType<V1Ingress>(result.ManagementIngress);
        Assert.Equal("orders-gateway-management", ingress.Metadata.Name);
        Assert.Equal(WorkloadFactory.ManagementPortName, Assert.Single(ingress.Spec.Rules[0].Http.Paths).Backend.Service.Port.Name);
        Assert.Null(result.PublicIngress);
    }

    [Fact]
    public void The_Management_Endpoint_Should_Not_Share_The_Public_Port()
    {
        var workload = new GatewayWorkloadConfiguration() { Endpoints = new() { Management = new() { Enabled = true, Port = 8080 } } };
        Assert.Throws<InvalidOperationException>(() => CreateFactory().Create(Gateway(workload), Connections));
    }

    [Fact]
    public void A_Disabled_Management_Endpoint_Should_Not_Be_Exposed()
    {
        var workload = new GatewayWorkloadConfiguration() { Endpoints = new() { Management = new() { Enabled = false, Ingress = new() { Hosts = ["admin.example.com"] }, HttpRoute = new() { ParentRefs = [new() { Name = "internal" }] } } } };
        var result = CreateFactory().Create(Gateway(workload), Connections);
        Assert.Null(result.ManagementIngress);
        Assert.Null(result.ManagementHttpRoute);
        Assert.Equal("false", result.Deployment.Spec.Template.Spec.Containers.Single().Env.Single(e => e.Name == "ManagementApi__Enabled").Value);
    }

    [Fact]
    public void Each_Endpoint_Should_Be_Exposed_By_An_HttpRoute_To_Its_Own_Port()
    {
        // arrange
        var workload = new GatewayWorkloadConfiguration()
        {
            Endpoints = new()
            {
                Public = new() { HttpRoute = new() { ParentRefs = [new() { Name = "public", Namespace = "infra", SectionName = "https" }], Hostnames = ["events.example.com"] } },
                Management = new() { Enabled = true, Port = 9090, HttpRoute = new() { ParentRefs = [new() { Name = "internal" }] } }
            }
        };

        // act
        var result = CreateFactory().Create(Gateway(workload), Connections);

        // assert
        var route = Assert.IsType<JsonObject>(result.PublicHttpRoute);
        Assert.Equal(("gateway.networking.k8s.io/v1", "HTTPRoute", "orders-gateway", "tenant-a"), (route["apiVersion"]!.GetValue<string>(), route["kind"]!.GetValue<string>(), route["metadata"]!["name"]!.GetValue<string>(), route["metadata"]!["namespace"]!.GetValue<string>()));
        var parent = route["spec"]!["parentRefs"]![0]!;
        Assert.Equal(("gateway.networking.k8s.io", "Gateway", "public", "infra", "https"), (parent["group"]!.GetValue<string>(), parent["kind"]!.GetValue<string>(), parent["name"]!.GetValue<string>(), parent["namespace"]!.GetValue<string>(), parent["sectionName"]!.GetValue<string>()));
        Assert.Equal("events.example.com", route["spec"]!["hostnames"]![0]!.GetValue<string>());
        var backend = route["spec"]!["rules"]![0]!["backendRefs"]![0]!;
        Assert.Equal(("orders-gateway", WorkloadFactory.PublicServicePort), (backend["name"]!.GetValue<string>(), backend["port"]!.GetValue<int>()));
        // the route is owned by the gateway, as the other objects of its workload
        Assert.Equal("orders", route["metadata"]!["ownerReferences"]![0]!["name"]!.GetValue<string>());
        var management = Assert.IsType<JsonObject>(result.ManagementHttpRoute);
        Assert.Equal("orders-gateway-management", management["metadata"]!["name"]!.GetValue<string>());
        Assert.Equal(9090, management["spec"]!["rules"]![0]!["backendRefs"]![0]!["port"]!.GetValue<int>());
        Assert.Null(management["spec"]!["hostnames"]);
    }

    [Fact]
    public void Only_The_Operator_Should_Set_The_Environment()
    {
        var options = new OperatorOptions() { Instance = "cs", Broker = new() { Image = "broker:1", Env = [new("OTEL_EXPORTER_OTLP_ENDPOINT", "http://collector:4317"), new("CloudStreams__Resources__Store", "redis")] } };
        var broker = new ManagedResource() { Kind = WorkloadKind.Broker, Name = "orders", Namespace = "tenant-a", Uid = "uid" };
        var env = CreateFactory(options).Create(broker, Connections).Deployment.Spec.Template.Spec.Containers.Single().Env;
        Assert.Equal("http://collector:4317", env.Single(e => e.Name == "OTEL_EXPORTER_OTLP_ENDPOINT").Value);
        // the variables the operator sets can't be overridden by its configuration
        Assert.Equal("kubernetes", env.Single(e => e.Name == "CloudStreams__Resources__Store").Value);
        Assert.DoesNotContain(env, e => e.Name == "ManagementApi__Enabled");
    }

    [Fact]
    public void The_Replicas_Should_Restart_When_The_Connection_Strings_Change()
    {
        var factory = CreateFactory();
        var first = factory.Create(Gateway(), Connections).Deployment.Spec.Template.Metadata.Annotations["checksum/connections"];
        var second = factory.Create(Gateway(), new Dictionary<string, byte[]>(Connections) { ["redis"] = "redis-2:6379"u8.ToArray() }).Deployment.Spec.Template.Metadata.Annotations["checksum/connections"];
        Assert.NotEqual(first, second);
    }

    [Fact]
    public void Long_Names_Should_Be_Shortened_To_Valid_Names()
    {
        var name = WorkloadFactory.GetObjectName(WorkloadKind.Gateway, new string('a', 63));
        Assert.True(name.Length <= 63);
        Assert.NotEqual(name, WorkloadFactory.GetObjectName(WorkloadKind.Broker, new string('a', 63)));
    }

    [Fact]
    public void A_Gateway_Should_Be_Addressed_At_The_Ingestion_Endpoint_Of_Its_Service_In_The_Cluster_Domain()
    {
        var factory = new WorkloadFactory(new OperatorOptions() { Instance = "cs" }, new KubernetesResourceStoreOptions() { DefaultNamespace = "cloud-streams", ClusterDomain = "corp.internal" });
        Assert.Equal(new Uri("http://orders-gateway.tenant-a.svc.corp.internal/api/events/pub"), factory.GetAddress(Gateway()));
        Assert.Equal("corp.internal", factory.Create(Gateway(), Connections).Deployment.Spec.Template.Spec.Containers.Single().Env.Single(e => e.Name == "CloudStreams__Resources__Kubernetes__ClusterDomain").Value);
        Assert.Throws<ArgumentException>(() => factory.GetAddress(Gateway() with { Kind = WorkloadKind.Broker }));
    }

}
