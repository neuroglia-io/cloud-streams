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

using CloudStreams.Core.Api;
using CloudStreams.Core.Api.Aggregation;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json.Nodes;

namespace CloudStreams.UnitTests.Cases.Core;

public class AggregatedApiTests
{

    static readonly DateTimeOffset Now = new(2026, 11, 29, 12, 0, 0, TimeSpan.Zero);

    static X509Certificate2 CreateCa(string name)
    {
        using var key = RSA.Create(2048);
        var request = new CertificateRequest($"CN={name}", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign | X509KeyUsageFlags.CrlSign, true));
        return request.CreateSelfSigned(Now.AddDays(-1), Now.AddYears(1));
    }

    static X509Certificate2 CreateClient(X509Certificate2 ca, string name, string usage = FrontProxyAuthenticator.ClientAuthenticationOid)
    {
        using var key = RSA.Create(2048);
        var request = new CertificateRequest($"CN={name}", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, false));
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension([new Oid(usage)], false));
        return request.Create(ca, Now.AddDays(-1), Now.AddDays(30), [1, 2, 3, 4]);
    }

    static FrontProxyConfiguration Configuration(X509Certificate2 ca, params string[] allowedNames) => FrontProxyConfiguration.Parse(new Dictionary<string, string>()
    {
        ["requestheader-client-ca-file"] = ca.ExportCertificatePem(),
        ["requestheader-allowed-names"] = new JsonArray([.. allowedNames.Select(n => (JsonNode)n)]).ToJsonString(),
        ["requestheader-username-headers"] = """["X-Remote-User"]""",
        ["requestheader-group-headers"] = """["X-Remote-Group"]""",
        ["requestheader-extra-headers-prefix"] = """["X-Remote-Extra-"]"""
    });

    static HeaderDictionary Headers(string? user = "jane") => new()
    {
        ["X-Remote-User"] = user,
        ["X-Remote-Group"] = new(["developers", "system:authenticated"]),
        ["X-Remote-Extra-Scopes"] = "view",
        ["X-Remote-Extra-Acme.com%2Fproject"] = "orders"
    };

    [Fact]
    public void The_Configuration_Should_Default_To_The_Headers_Of_Kubernetes()
    {
        // act
        var configuration = FrontProxyConfiguration.Parse(new Dictionary<string, string>());

        // assert
        Assert.Empty(configuration.ClientCertificateAuthorities);
        Assert.Empty(configuration.AllowedNames);
        Assert.Equal(["X-Remote-User"], configuration.UsernameHeaders);
        Assert.Equal(["X-Remote-Group"], configuration.GroupHeaders);
        Assert.Equal(["X-Remote-Extra-"], configuration.ExtraHeaderPrefixes);
    }

    [Fact]
    public void A_Request_Proxied_By_The_Api_Server_Should_Be_Authenticated_As_The_User_It_Names()
    {
        // arrange
        using var ca = CreateCa("front-proxy-ca");
        using var client = CreateClient(ca, "front-proxy-client");

        // act
        var user = FrontProxyAuthenticator.Authenticate(Configuration(ca, "front-proxy-client"), client, Headers(), Now);

        // assert
        Assert.NotNull(user);
        Assert.Equal("jane", user.Name);
        Assert.Equal(["developers", "system:authenticated"], user.Groups);
        Assert.Equal(["view"], user.Extra["scopes"]);
        Assert.Equal(["orders"], user.Extra["acme.com/project"]);
    }

    [Fact]
    public void A_Client_Certificate_Of_Another_Ca_Should_Not_Be_Trusted()
    {
        // arrange
        using var ca = CreateCa("front-proxy-ca");
        using var other = CreateCa("someone-else");
        using var client = CreateClient(other, "front-proxy-client");

        // act & assert: the headers are only trusted from the API server
        Assert.Null(FrontProxyAuthenticator.Authenticate(Configuration(ca), client, Headers(), Now));
    }

    [Fact]
    public void A_Client_Certificate_Whose_Name_Is_Not_Allowed_Should_Not_Be_Trusted()
    {
        // arrange
        using var ca = CreateCa("front-proxy-ca");
        using var client = CreateClient(ca, "kubelet");

        // act & assert
        Assert.Null(FrontProxyAuthenticator.Authenticate(Configuration(ca, "front-proxy-client", "aggregator"), client, Headers(), Now));
        Assert.NotNull(FrontProxyAuthenticator.Authenticate(Configuration(ca), client, Headers(), Now));
    }

    [Fact]
    public void A_Certificate_That_Is_Not_One_Of_A_Client_Should_Not_Be_Trusted()
    {
        // arrange
        using var ca = CreateCa("front-proxy-ca");
        using var server = CreateClient(ca, "front-proxy-client", "1.3.6.1.5.5.7.3.1");

        // act & assert
        Assert.Null(FrontProxyAuthenticator.Authenticate(Configuration(ca), server, Headers(), Now));
    }

    [Fact]
    public void A_Request_That_Names_No_User_Should_Not_Be_Authenticated()
    {
        // arrange
        using var ca = CreateCa("front-proxy-ca");
        using var client = CreateClient(ca, "front-proxy-client");

        // act & assert
        Assert.Null(FrontProxyAuthenticator.Authenticate(Configuration(ca), client, Headers(user: null), Now));
        Assert.Null(FrontProxyAuthenticator.Authenticate(FrontProxyConfiguration.Parse(null), client, Headers(), Now));
    }

    [Theory]
    [InlineData("/apis/subresources.cloud-streams.io/v1/namespaces/orders/subscriptions/shipping/skip", "POST", 0, "subscriptions/skip", "orders", "shipping")]
    [InlineData("/apis/subresources.cloud-streams.io/v1/namespaces/orders/subscriptions/shipping/health", "GET", 0, "subscriptions/health", "orders", "shipping")]
    [InlineData("/apis/subresources.cloud-streams.io/v1/namespaces/orders/subscriptions/shipping/deadletters/", "GET", 0, "subscriptions/deadletters", "orders", "shipping")]
    [InlineData("/apis/subresources.cloud-streams.io/v1/namespaces/orders/cloudevents", "GET", 0, "cloudevents", "orders", null)]
    [InlineData("/apis/subresources.cloud-streams.io/v1/namespaces/orders/subscriptions/shipping/skip", "GET", 405, null, null, null)]
    [InlineData("/apis/subresources.cloud-streams.io/v1/namespaces/orders/cloudevents", "DELETE", 405, null, null, null)]
    [InlineData("/apis/subresources.cloud-streams.io/v1/namespaces/orders/subscriptions/shipping", "GET", 404, null, null, null)]
    [InlineData("/apis/subresources.cloud-streams.io/v1/namespaces/orders/subscriptions", "GET", 404, null, null, null)]
    [InlineData("/apis/subresources.cloud-streams.io/v1/namespaces/orders/subscriptions/shipping/delete", "POST", 404, null, null, null)]
    [InlineData("/apis/subresources.cloud-streams.io/v1/namespaces/orders/cloudevents/42/skip", "POST", 404, null, null, null)]
    [InlineData("/apis/subresources.cloud-streams.io/v1/subscriptions/shipping/skip", "POST", 404, null, null, null)]
    [InlineData("/apis/other.io/v1/namespaces/orders/subscriptions/shipping/skip", "POST", 404, null, null, null)]
    public void Requests_Should_Be_Parsed_Into_The_Resource_They_Name(string path, string method, int expectedStatus, string? resource, string? @namespace, string? name)
    {
        // act
        var status = AggregatedApiRequest.TryParse(path, method, out var request);

        // assert
        Assert.Equal(expectedStatus, status);
        Assert.Equal(resource, request?.Resource.Name);
        Assert.Equal(@namespace, request?.Namespace);
        Assert.Equal(name, request?.Name);
    }

    [Fact]
    public void Access_Should_Be_Reviewed_On_The_Subresource_With_The_Users_Identity()
    {
        // arrange
        var user = new KubernetesUser("jane", ["developers"], new Dictionary<string, IReadOnlyList<string>>() { ["scopes"] = ["view"] });
        var resource = AggregatedApiDefaults.Resources.Single(r => r.Name == "subscriptions/skip");

        // act
        var review = SubjectAccessReviewer.CreateReview(user, resource, "orders", "shipping");

        // assert
        Assert.Equal("jane", review.Spec.User);
        Assert.Equal(["developers"], review.Spec.Groups);
        Assert.Equal(["view"], review.Spec.Extra["scopes"]);
        var attributes = review.Spec.ResourceAttributes;
        Assert.Equal(AggregatedApiDefaults.Group, attributes.Group);
        Assert.Equal("v1", attributes.Version);
        Assert.Equal("subscriptions", attributes.Resource);
        Assert.Equal("skip", attributes.Subresource);
        Assert.Equal("create", attributes.Verb);
        Assert.Equal("orders", attributes.NamespaceProperty);
        Assert.Equal("shipping", attributes.Name);
    }

    [Fact]
    public void Reading_Should_Require_Get_And_Acting_Create()
    {
        // assert
        foreach (var resource in AggregatedApiDefaults.Resources) Assert.Equal(resource.Method == HttpMethods.Get ? "get" : "create", resource.Verb);
    }

    [Fact]
    public void Discovery_Should_List_The_Resources_Without_Letting_Namespaces_Delete_Them()
    {
        // act
        var groups = AggregatedApiDefaults.CreateGroupList();
        var resources = AggregatedApiDefaults.CreateResourceList();

        // assert
        Assert.Equal("subresources.cloud-streams.io/v1", groups["groups"]![0]!["preferredVersion"]!["groupVersion"]!.GetValue<string>());
        Assert.Equal("subresources.cloud-streams.io/v1", resources["groupVersion"]!.GetValue<string>());
        var listed = resources["resources"]!.AsArray().Select(r => r!["name"]!.GetValue<string>()).ToList();
        Assert.Equal(AggregatedApiDefaults.Resources.Select(r => r.Name), listed);
        // the namespace controller deletes what can be listed and deleted: nothing here can
        var verbs = resources["resources"]!.AsArray().SelectMany(r => r!["verbs"]!.AsArray().Select(v => v!.GetValue<string>())).ToHashSet();
        Assert.DoesNotContain("list", verbs);
        Assert.DoesNotContain("delete", verbs);
        Assert.DoesNotContain("deletecollection", verbs);
    }

    [Theory]
    [InlineData(404, "NotFound")]
    [InlineData(403, "Forbidden")]
    [InlineData(409, "Conflict")]
    [InlineData(502, "InternalError")]
    public void Failures_Should_Be_Described_By_Kubernetes_Statuses(int code, string reason)
    {
        // act
        var status = AggregatedApiDefaults.CreateFailure(code, "message");

        // assert
        Assert.Equal("Status", status["kind"]!.GetValue<string>());
        Assert.Equal("Failure", status["status"]!.GetValue<string>());
        Assert.Equal(reason, status["reason"]!.GetValue<string>());
        Assert.Equal(code, status["code"]!.GetValue<int>());
        Assert.Equal("message", status["message"]!.GetValue<string>());
    }

    [Theory]
    [InlineData("http://127.0.0.1:5123", null, "127.0.0.1:5123")]
    [InlineData("http://*:8080;http://+:8081", null, "*:8080,+:8081")]
    [InlineData("http://[::1]:8080/", null, "[::1]:8080")]
    [InlineData(null, "8080;8081", "*:8080,*:8081")]
    [InlineData(null, null, "localhost:5000")]
    public void The_Http_Addresses_Should_Still_Be_Listened_On(string? urls, string? ports, string expected)
    {
        // arrange
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>() { ["urls"] = urls, ["http_ports"] = ports }).Build();

        // act
        var addresses = AggregatedApiExtensions.GetHttpAddresses(configuration);

        // assert
        Assert.Equal(expected, string.Join(",", addresses.Select(a => $"{a.Host}:{a.Port}")));
    }

    [Fact]
    public void An_Https_Address_Should_Be_Refused()
    {
        // arrange
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>() { ["urls"] = "https://*:8443" }).Build();

        // act & assert
        Assert.Throws<InvalidOperationException>(() => AggregatedApiExtensions.GetHttpAddresses(configuration));
    }

}
