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

using CloudStreams.Core.Api.Aggregation;
using CloudStreams.Core.Application.Queries.Gateways;
using Neuroglia.Serialization;
using System.Text.Json.Nodes;
using GatewayResource = CloudStreams.Core.Resources.Gateway;
using JsonSerializer = Neuroglia.Serialization.Json.JsonSerializer;
using YamlSerializer = Neuroglia.Serialization.Yaml.YamlSerializer;

namespace CloudStreams.UnitTests.Cases.Core;

/// <summary>
/// Covers the AsyncAPI documents that describe the gateways and the subscriptions of a namespace
/// </summary>
public class AsyncApiDocumentTests
{

    const string Tenant = "tenant-a";

    static GatewayResource Gateway() => new(new("orders", Tenant), new()
    {
        Events =
        [
            new("^https://orders\\.example\\.com$", "^order\\.placed$") { Schema = new() { Name = "order-placed" } },
            new("^https://orders\\.example\\.com/.*$", "order.cancelled") { Schema = new() { Name = "order-cancelled", Version = 2 } },
            new(".*", "^audit\\..+$")
        ],
        Ingestion = new()
        {
            Publishers =
            [
                new() { Name = "orders", ApiKey = new() { Use = new("orders-key") } },
                new() { Name = "billing", Subject = "billing-service" },
                new() { Name = "payments", Signature = new() { Use = new("payments-webhook") } }
            ]
        },
        Workload = new() { Endpoints = new() { Public = new() { Ingress = new() { Hosts = ["orders.example.com"], TlsSecretName = "orders-tls" } } } }
    });

    static Schema OrderPlaced() => new(new("order-placed"), new()
    {
        Versions =
        [
            new() { Version = 1, Schema = JsonNode.Parse("""{ "type": "object", "properties": { "id": { "type": "string" } } }""")! },
            new() { Version = 2, Schema = JsonNode.Parse("""{ "type": "object", "properties": { "id": { "type": "string" }, "total": { "type": "number" } }, "required": [ "id" ] }""")! }
        ]
    });

    static Subscription Subscription(string name, Action<SubscriptionSpec>? configure = null)
    {
        var spec = new SubscriptionSpec() { Subscriber = new() { Endpoint = new Uri($"https://{name}.example.com/events") } };
        configure?.Invoke(spec);
        return new() { Metadata = new(name, Tenant), Spec = spec };
    }

    static JsonObject Build(IReadOnlyList<GatewayResource>? gateways = null, IReadOnlyList<Subscription>? subscriptions = null, IReadOnlyList<Schema>? schemas = null, bool ingestionAuthenticated = false) =>
        new AsyncApiDocumentBuilder(JsonSerializer.Default).Build(new(Tenant, gateways ?? [Gateway()], subscriptions ?? [], schemas ?? [OrderPlaced()], ingestionAuthenticated));

    static string? String(JsonNode? node, params string[] path)
    {
        foreach (var segment in path) node = node?[segment];
        return node?.GetValue<string>();
    }

    /// <summary>
    /// Asserts that the specified document has the fields AsyncAPI 3.0 requires, and that its references resolve
    /// </summary>
    static void AssertValid(JsonObject document)
    {
        Assert.Equal("3.0.0", String(document, "asyncapi"));
        Assert.False(string.IsNullOrWhiteSpace(String(document, "info", "title")));
        Assert.False(string.IsNullOrWhiteSpace(String(document, "info", "version")));
        foreach (var (_, server) in document["servers"]?.AsObject() ?? [])
        {
            Assert.False(string.IsNullOrWhiteSpace(String(server, "host")));
            Assert.False(string.IsNullOrWhiteSpace(String(server, "protocol")));
        }
        foreach (var (key, operation) in document["operations"]!.AsObject())
        {
            Assert.Contains(String(operation, "action"), new[] { "send", "receive" });
            Assert.NotNull(operation!["channel"]);
        }
        foreach (var reference in References(document)) Assert.True(Resolve(document, reference) != null, $"The reference '{reference}' does not resolve");
    }

    static IEnumerable<string> References(JsonNode? node)
    {
        switch (node)
        {
            case JsonObject obj:
                foreach (var (key, value) in obj)
                {
                    if (key == "$ref" && value is JsonValue reference) yield return reference.GetValue<string>();
                    else foreach (var nested in References(value)) yield return nested;
                }
                break;
            case JsonArray array:
                foreach (var item in array) foreach (var nested in References(item)) yield return nested;
                break;
        }
    }

    static JsonNode? Resolve(JsonNode document, string reference)
    {
        Assert.StartsWith("#/", reference);
        JsonNode? node = document;
        foreach (var segment in reference[2..].Split('/')) node = node?[segment.Replace("~1", "/").Replace("~0", "~")];
        return node;
    }

    [Fact]
    public void A_Namespace_Should_Be_Described_As_A_Valid_AsyncApi_Document()
    {
        // act
        var document = Build(subscriptions: [Subscription("billing")]);

        // assert
        AssertValid(document);
        Assert.Equal($"Cloud Streams — {Tenant}", String(document, "info", "title"));
        Assert.Equal("application/cloudevents+json", String(document, "defaultContentType"));
        Assert.Equal(3, document["operations"]!.AsObject().Count(o => String(o.Value, "action") == "send"));
        Assert.Single(document["operations"]!.AsObject(), o => String(o.Value, "action") == "receive");
    }

    [Fact]
    public void A_Gateway_Should_Be_Described_As_A_Server_With_The_Security_Schemes_Of_Its_Publishers()
    {
        // act
        var document = Build(ingestionAuthenticated: true);

        // assert
        var server = document["servers"]!["gateway-orders"]!;
        Assert.Equal("orders.example.com", String(server, "host"));
        Assert.Equal("https", String(server, "protocol"));
        var schemes = document["components"]!["securitySchemes"]!.AsObject();
        Assert.Equal("httpApiKey", String(schemes, "api-key-X-Api-Key", "type"));
        Assert.Equal("X-Api-Key", String(schemes, "api-key-X-Api-Key", "name"));
        Assert.Equal("bearer", String(schemes, "bearer", "scheme"));
        Assert.Equal("webhook-signature", String(schemes, "standard-webhooks", "name"));
        // the bearer scheme of token publishers and of the cluster's ingestion authentication is listed once
        Assert.Equal(3, server["security"]!.AsArray().Count);
        Assert.Equal(3, schemes.Count);
        Assert.Equal("/api/events/pub", String(document, "channels", "gateway-orders-publish", "address"));
    }

    [Fact]
    public void A_Gateway_Whose_Address_Is_Unknown_Should_Be_Described_With_A_Placeholder()
    {
        // act
        var document = Build([new(new("edge", Tenant), new())]);

        // assert
        var server = document["servers"]!["gateway-edge"]!;
        Assert.Equal(AsyncApiDocumentBuilder.UnknownHost, String(server, "host"));
        Assert.Contains("unknown", String(server, "description"));
        Assert.Null(server["security"]);
        Assert.Null(document["components"]!["securitySchemes"]);
        AssertValid(document);
    }

    [Fact]
    public void The_Data_Of_A_Message_Should_Be_Described_By_The_Schema_Its_Gateway_Binds()
    {
        // act
        var document = Build();

        // assert - the latest version applies, unless one is pinned
        var placed = document["components"]!["messages"]!["orders-order.placed"]!;
        Assert.Equal("order.placed", String(placed, "name"));
        Assert.Equal(AsyncApiDocumentBuilder.SchemaFormat, String(placed, "payload", "schemaFormat"));
        var envelope = placed["payload"]!["schema"]!;
        Assert.Equal("https://orders.example.com", String(envelope, "properties", "source", "const"));
        Assert.Equal("order.placed", String(envelope, "properties", "type", "const"));
        Assert.Equal("number", String(envelope, "properties", "data", "properties", "total", "type"));
        Assert.Contains("version 2", String(envelope, "properties", "data", "description"));
        Assert.Equal("^https://orders\\.example\\.com$", String(placed, "x-cloud-streams-source"));
        // a pattern that matches more than one value is described as such
        var audit = document["components"]!["messages"]!.AsObject().Single(m => String(m.Value, "x-cloud-streams-type") == "^audit\\..+$").Value!;
        Assert.Equal("^audit\\..+$", String(audit, "payload", "schema", "properties", "type", "pattern"));
        Assert.Null(audit["payload"]!["schema"]!["properties"]!["source"]!["pattern"]);
    }

    [Fact]
    public void A_Schema_That_Is_Not_Registered_Should_Be_Described_As_Missing()
    {
        // act
        var document = Build();

        // assert
        var cancelled = document["components"]!["messages"]!["orders-order.cancelled"]!;
        Assert.Contains("'order-cancelled', version 2, which is not registered", String(cancelled, "payload", "schema", "properties", "data", "description"));
        Assert.Null(cancelled["payload"]!["schema"]!["properties"]!["data"]!["properties"]);
    }

    [Fact]
    public void A_Subscription_Should_Be_Described_As_A_Receive_Operation_With_Its_Filter_As_It_Is()
    {
        // arrange
        var filter = new CloudEventFilter() { Type = CloudEventFilterType.Attributes, Attributes = new Dictionary<string, string>() { ["type"] = "^order\\." } };
        var subscription = Subscription("billing", spec =>
        {
            spec.Filter = filter;
            spec.Partition = new(CloudEventPartitionType.BySource, "https://orders.example.com");
            spec.Subscriber.Endpoint = new(new Uri("https://billing.example.com/events")) { Signing = new() { Use = new("billing-webhook") } };
            spec.Subscriber.Ordering = new() { Key = "subject", MaxConcurrency = 4 };
        });

        // act
        var document = Build(subscriptions: [subscription, Subscription("archive", spec => { spec.Subscriber.Endpoint = null; spec.Subscriber.Sink = "archive"; })]);

        // assert
        var operation = document["operations"]!["receive-subscription-billing"]!;
        Assert.Equal("receive", String(operation, "action"));
        Assert.Equal(JsonNode.Parse(JsonSerializer.Default.SerializeToText(filter))!.ToJsonString(), operation["x-cloud-streams-filter"]!.ToJsonString());
        Assert.Equal("https://orders.example.com", String(operation, "x-cloud-streams-partition", "id"));
        Assert.Equal("parallel", String(operation, "x-cloud-streams-delivery", "mode"));
        Assert.True(operation["x-cloud-streams-delivery"]!["signed"]!.GetValue<bool>());
        Assert.Equal(3, operation["messages"]!.AsArray().Count);
        Assert.Equal("https://billing.example.com/events", String(document, "channels", "subscription-billing", "address"));
        Assert.Equal("billing.example.com", String(document, "servers", "subscription-billing", "host"));
        Assert.Equal("/events", String(document, "servers", "subscription-billing", "pathname"));
        Assert.Equal("sink:archive", String(document, "channels", "subscription-archive", "address"));
        Assert.Equal("sequential", String(document, "operations", "receive-subscription-archive", "x-cloud-streams-delivery", "mode"));
        AssertValid(document);
    }

    [Fact]
    public void A_Document_Should_Convert_To_Yaml()
    {
        // act
        var yaml = YamlSerializer.Default.ConvertFromJson(Build(subscriptions: [Subscription("billing")]).ToJsonString());
        var stream = new YamlDotNet.RepresentationModel.YamlStream();
        stream.Load(new StringReader(yaml));
        var root = (YamlDotNet.RepresentationModel.YamlMappingNode)stream.Documents[0].RootNode;
        var channel = (YamlDotNet.RepresentationModel.YamlMappingNode)((YamlDotNet.RepresentationModel.YamlMappingNode)root["channels"])["gateway-orders-publish"];
        var server = (YamlDotNet.RepresentationModel.YamlMappingNode)((YamlDotNet.RepresentationModel.YamlSequenceNode)channel["servers"])[0];

        // assert - references, which start with '#', are read back as strings rather than as comments
        Assert.Equal("3.0.0", ((YamlDotNet.RepresentationModel.YamlScalarNode)root["asyncapi"]).Value);
        Assert.Equal("#/servers/gateway-orders", ((YamlDotNet.RepresentationModel.YamlScalarNode)server["$ref"]).Value);
    }

    [Fact]
    public async Task A_Gateway_Should_Be_Described_Alone_When_Asked_For()
    {
        // arrange
        var resources = Substitute.For<IResourceRepository>();
        resources.GetAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<CancellationToken>()).Returns(call => Task.FromResult<IResource?>((call.ArgAt<string>(2), call.ArgAt<string>(3)) switch
        {
            ("gateways", "orders") => Gateway(),
            ("schemas", "order-placed") => OrderPlaced(),
            _ => null
        }));
        resources.GetAllAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<IEnumerable<LabelSelector>?>(), Arg.Any<CancellationToken>())
            .Returns(call => call.ArgAt<string>(2) == "subscriptions" ? new IResource[] { Subscription("billing") }.ToAsyncEnumerable() : AsyncEnumerable.Empty<IResource>());
        var handler = new GetAsyncApiDocumentQueryHandler(resources, JsonSerializer.Default);

        // act
        var result = await handler.HandleAsync(new(Tenant, "orders"), default);
        var missing = await handler.HandleAsync(new(Tenant, "missing"), default);

        // assert
        Assert.Equal(200, result.Status);
        Assert.Single(result.Data!["servers"]!.AsObject(), s => s.Key.StartsWith("gateway-", StringComparison.Ordinal));
        Assert.Equal("number", String(result.Data!["components"]!["messages"]!["orders-order.placed"], "payload", "schema", "properties", "data", "properties", "total", "type"));
        Assert.Equal(404, missing.Status);
    }

    [Fact]
    public void The_AsyncApi_Document_Should_Be_Served_By_The_Aggregated_Api()
    {
        // act
        var status = AggregatedApiRequest.TryParse("/apis/subresources.cloud-streams.io/v1/namespaces/orders/asyncapi", "GET", out var request);

        // assert
        Assert.Equal(0, status);
        Assert.Equal("asyncapi", request!.Resource.Name);
        Assert.Equal("get", request.Resource.Verb);
        Assert.Null(request.Name);
    }

}
