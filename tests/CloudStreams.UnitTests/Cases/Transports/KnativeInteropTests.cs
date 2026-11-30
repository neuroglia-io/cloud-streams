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
using CloudStreams.Core.Api.Services;
using CloudStreams.Core.Transports.Services;
using k8s;
using System.Text;
using System.Text.Json.Nodes;

namespace CloudStreams.UnitTests.Cases.Transports;

/// <summary>
/// Covers what makes Cloud Streams interoperate with Knative: delivering to addressable Kubernetes objects, resolved from their status, and sending the cloud
/// events subscribers reply with elsewhere
/// </summary>
public class KnativeInteropTests
{

    static readonly Uri SubscriberUri = new("http://billing.tenant-a.svc.cluster.local/");

    static readonly Uri ReplyUri = new("http://orders-gateway.tenant-a.svc.cluster.local/api/events/pub");

    static CloudEvent Event(string id = "1") => new()
    {
        Id = id,
        SpecVersion = CloudEventSpecVersion.V1.Version,
        Source = new("https://orders.example.com"),
        Type = "order.placed",
        Subject = "order-1",
        DataContentType = "application/json",
        Data = new Dictionary<string, object>() { ["total"] = 42 }
    };

    sealed record Received(Uri Uri, string? ContentType, string Body, IReadOnlyDictionary<string, string> Headers);

    /// <summary>
    /// A server that records the requests it receives, and answers those to the subscriber as scripted
    /// </summary>
    sealed class Server(Func<HttpResponseMessage> subscriberResponse, HttpStatusCode replyStatus = HttpStatusCode.Accepted)
        : HttpMessageHandler
    {
        public List<Received> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content == null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
            lock (this.Requests) this.Requests.Add(new(request.RequestUri!, request.Content?.Headers.ContentType?.MediaType, body, request.Headers.ToDictionary(h => h.Key, h => string.Join(',', h.Value))));
            return request.RequestUri == SubscriberUri ? subscriberResponse() : new HttpResponseMessage(replyStatus);
        }
    }

    static IAddressableResolver Resolver()
    {
        var resolver = Substitute.For<IAddressableResolver>();
        resolver.ResolveAsync(Arg.Is<AddressableReference>(r => r!.Name == "billing"), "tenant-a", Arg.Any<CancellationToken>()).Returns(SubscriberUri);
        resolver.ResolveAsync(Arg.Is<AddressableReference>(r => r!.Kind == "Gateway"), "tenant-a", Arg.Any<CancellationToken>()).Returns(ReplyUri);
        return resolver;
    }

    static Subscriber Subscriber(bool reply = true) => new()
    {
        Ref = new("serving.knative.dev/v1", "Service", "billing"),
        Reply = reply ? new() { Ref = new("cloud-streams.io/v1", "Gateway", "orders") } : null
    };

    static HttpResponseMessage Structured(CloudEvent e) => new(HttpStatusCode.OK) { Content = e.ToHttpContent() };

    [Fact]
    public async Task A_Subscriber_That_Refers_To_An_Addressable_Object_Should_Be_Delivered_To_At_Its_Address()
    {
        // arrange
        var server = new Server(() => new HttpResponseMessage(HttpStatusCode.NoContent));
        var client = new CloudEventDeliveryClient(new HttpClient(server), addressables: Resolver());

        // act
        var status = await client.SendAsync(DeliveryTarget.Of(Subscriber(false), "tenant-a"), Event(), [], "The subscriber", default);

        // assert
        Assert.Equal(HttpStatusCode.NoContent, status);
        var request = Assert.Single(server.Requests);
        Assert.Equal(SubscriberUri, request.Uri);
        Assert.Equal(CloudEventContentType.Json, request.ContentType);
    }

    [Fact]
    public async Task A_Reference_That_Cannot_Be_Resolved_Here_Should_Fail_The_Delivery_So_That_It_Is_Retried()
    {
        // arrange
        var server = new Server(() => new HttpResponseMessage(HttpStatusCode.NoContent));
        var client = new CloudEventDeliveryClient(new HttpClient(server));

        // act
        var ex = await Assert.ThrowsAsync<HttpRequestException>(() => client.SendAsync(DeliveryTarget.Of(Subscriber(false), "tenant-a"), Event(), [], "The subscriber", default));

        // assert
        Assert.Null(ex.StatusCode);
        Assert.Contains("Kubernetes mode", ex.Message);
        Assert.Empty(server.Requests);
    }

    [Fact]
    public async Task A_Structured_Reply_Should_Be_Sent_To_The_Reply_Destination()
    {
        // arrange
        var reply = Event("reply-1") with { Type = "order.billed" };
        var server = new Server(() => Structured(reply));
        var client = new CloudEventDeliveryClient(new HttpClient(server), addressables: Resolver());

        // act
        var status = await client.SendAsync(DeliveryTarget.Of(Subscriber(), "tenant-a"), Event(), [new("cloudstreams-subscription", "billing")], "The subscriber", default);

        // assert
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal(2, server.Requests.Count);
        var sent = server.Requests[1];
        Assert.Equal(ReplyUri, sent.Uri);
        Assert.Equal(CloudEventContentType.Json, sent.ContentType);
        var node = JsonNode.Parse(sent.Body)!;
        Assert.Equal("reply-1", node["id"]!.GetValue<string>());
        Assert.Equal("order.billed", node["type"]!.GetValue<string>());
        // the headers of the delivery are the subscriber's, not the reply destination's
        Assert.DoesNotContain("cloudstreams-subscription", sent.Headers.Keys);
    }

    [Fact]
    public async Task A_Binary_Reply_Should_Be_Sent_To_The_Reply_Destination()
    {
        // arrange
        var server = new Server(() =>
        {
            var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("""{"invoice":"inv-1"}""", Encoding.UTF8, "application/json") };
            response.Headers.Add("ce-specversion", "1.0");
            response.Headers.Add("ce-id", "reply-1");
            response.Headers.Add("ce-source", "https://billing.example.com");
            response.Headers.Add("ce-type", "order.billed");
            return response;
        });
        var client = new CloudEventDeliveryClient(new HttpClient(server), addressables: Resolver());

        // act
        await client.SendAsync(DeliveryTarget.Of(Subscriber(), "tenant-a"), Event(), [], "The subscriber", default);

        // assert
        var node = JsonNode.Parse(server.Requests[1].Body)!;
        Assert.Equal("reply-1", node["id"]!.GetValue<string>());
        Assert.Equal("https://billing.example.com", node["source"]!.GetValue<string>());
        Assert.Equal("inv-1", node["data"]!["invoice"]!.GetValue<string>());
    }

    [Fact]
    public async Task A_Batch_Of_Replies_Should_Be_Sent_As_A_Batch()
    {
        // arrange
        var server = new Server(() => new HttpResponseMessage(HttpStatusCode.OK) { Content = new[] { Event("reply-1"), Event("reply-2") }.ToBatchHttpContent() });
        var client = new CloudEventDeliveryClient(new HttpClient(server), addressables: Resolver());

        // act
        await client.SendAsync(DeliveryTarget.Of(Subscriber(), "tenant-a"), Event(), [], "The subscriber", default);

        // assert
        var sent = server.Requests[1];
        Assert.Equal(CloudStreams.Core.CloudEventExtensions.BatchContentType, sent.ContentType);
        Assert.Equal(["reply-1", "reply-2"], JsonNode.Parse(sent.Body)!.AsArray().Select(e => e!["id"]!.GetValue<string>()));
    }

    [Theory]
    [InlineData(null, "")]
    [InlineData("text/plain", "OK")]
    [InlineData("application/json", """{"status":"ok"}""")]
    public async Task A_Response_That_Carries_No_Cloud_Event_Should_Not_Be_Replied(string? contentType, string body)
    {
        // arrange
        var server = new Server(() => new HttpResponseMessage(HttpStatusCode.OK) { Content = contentType == null ? new ByteArrayContent([]) : new StringContent(body, Encoding.UTF8, contentType) });
        var client = new CloudEventDeliveryClient(new HttpClient(server), addressables: Resolver());

        // act
        var status = await client.SendAsync(DeliveryTarget.Of(Subscriber(), "tenant-a"), Event(), [], "The subscriber", default);

        // assert
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Single(server.Requests);
    }

    [Fact]
    public async Task Replies_Should_Be_Ignored_Without_A_Reply_Destination()
    {
        // arrange
        var server = new Server(() => Structured(Event("reply-1")));
        var client = new CloudEventDeliveryClient(new HttpClient(server), addressables: Resolver());

        // act
        await client.SendAsync(DeliveryTarget.Of(Subscriber(false), "tenant-a"), Event(), [], "The subscriber", default);

        // assert
        Assert.Single(server.Requests);
    }

    [Fact]
    public async Task A_Reply_That_Cannot_Be_Sent_Should_Fail_The_Delivery_Without_The_Status_Code_Of_The_Reply_Destination()
    {
        // arrange
        var server = new Server(() => Structured(Event("reply-1")), HttpStatusCode.Forbidden);
        var client = new CloudEventDeliveryClient(new HttpClient(server), addressables: Resolver());

        // act
        var ex = await Assert.ThrowsAsync<HttpRequestException>(() => client.SendAsync(DeliveryTarget.Of(Subscriber(), "tenant-a"), Event(), [], "The subscriber", default));

        // assert
        Assert.Null(ex.StatusCode);
        Assert.Contains("could not be sent to Gateway.cloud-streams.io/v1 'orders'", ex.Message);
    }

    [Fact]
    public async Task An_Invalid_Reply_Should_Fail_The_Delivery()
    {
        // arrange
        var server = new Server(() => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("""{"id":"reply-1"}""", Encoding.UTF8, CloudEventContentType.Json) });
        var client = new CloudEventDeliveryClient(new HttpClient(server), addressables: Resolver());

        // act
        var ex = await Assert.ThrowsAsync<HttpRequestException>(() => client.SendAsync(DeliveryTarget.Of(Subscriber(), "tenant-a"), Event(), [], "The subscriber", default));

        // assert
        Assert.Contains("replied with an invalid cloud event", ex.Message);
        Assert.Single(server.Requests);
    }

    [Fact]
    public async Task A_Reply_Larger_Than_The_Limit_Should_Fail_The_Delivery()
    {
        // arrange
        var server = new Server(() => new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(new byte[CloudEventDeliveryClient.MaxReplySize + 1]) });
        var client = new CloudEventDeliveryClient(new HttpClient(server), addressables: Resolver());

        // act & assert
        var ex = await Assert.ThrowsAsync<HttpRequestException>(() => client.SendAsync(DeliveryTarget.Of(Subscriber(), "tenant-a"), Event(), [], "The subscriber", default));
        Assert.Contains("a reply may have", ex.Message);
    }

    [Fact]
    public async Task Dead_Letters_Should_Be_Sent_To_The_Addressable_Object_Of_The_Policy()
    {
        // arrange
        var server = new Server(() => new HttpResponseMessage(HttpStatusCode.NoContent));
        var client = new CloudEventDeliveryClient(new HttpClient(server), addressables: Resolver());
        var policy = new DeadLetterPolicy() { Ref = new("serving.knative.dev/v1", "Service", "billing") };

        // act
        await client.SendAsync(DeliveryTarget.Of(policy, "tenant-a"), Event(), [], "The dead-letter service", default);

        // assert
        Assert.True(policy.IsForwarded);
        Assert.Equal(SubscriberUri, Assert.Single(server.Requests).Uri);
    }

    [Theory]
    [InlineData("Service", "services")]
    [InlineData("Broker", "brokers")]
    [InlineData("InMemoryChannel", "inmemorychannels")]
    [InlineData("Gateway", "gateways")]
    [InlineData("Parallel", "parallels")]
    [InlineData("Ingress", "ingresses")]
    [InlineData("Policy", "policies")]
    public void The_Resource_Of_A_Kind_Should_Be_Guessed_From_It(string kind, string resource)
    {
        Assert.Equal(resource, KubernetesAddressableResolver.GuessResource(kind));
    }

    /// <summary>
    /// Bridges the Kubernetes client to the stub of the API server
    /// </summary>
    sealed class StubBridge(KubernetesApiStub stub)
        : DelegatingHandler
    {
        readonly HttpMessageInvoker _invoker = new(stub, false);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var response = await this._invoker.SendAsync(request, cancellationToken);
            response.RequestMessage = request;
            return response;
        }
    }

    static KubernetesAddressableResolver KubernetesResolver(KubernetesApiStub stub, TimeProvider? time = null) => new(
        new k8s.Kubernetes(new KubernetesClientConfiguration() { Host = KubernetesApiStub.BaseUri.ToString() }, new StubBridge(stub)),
        new KubernetesResourceStoreOptions() { DefaultNamespace = "cloud-streams" },
        time ?? TimeProvider.System);

    [Fact]
    public async Task The_Address_Of_An_Addressable_Object_Should_Be_Read_From_Its_Status()
    {
        // arrange
        var stub = new KubernetesApiStub().On(HttpMethod.Get, "/apis/serving.knative.dev/v1/namespaces/tenant-a/services/billing", HttpStatusCode.OK,
            """{"apiVersion":"serving.knative.dev/v1","kind":"Service","metadata":{"name":"billing","namespace":"tenant-a"},"status":{"address":{"url":"http://billing.tenant-a.svc.cluster.local"}}}""");
        var resolver = KubernetesResolver(stub);

        // act
        var url = await resolver.ResolveAsync(new("serving.knative.dev/v1", "Service", "billing"), "tenant-a");
        await resolver.ResolveAsync(new("serving.knative.dev/v1", "Service", "billing"), "tenant-a");

        // assert
        Assert.Equal(new Uri("http://billing.tenant-a.svc.cluster.local"), url);
        // the address is cached
        Assert.Single(stub.Requests);
    }

    [Fact]
    public async Task A_Kubernetes_Service_Should_Be_Addressed_By_Its_Host_Name_In_The_Kubernetes_Namespace_Of_The_Namespace()
    {
        // arrange
        var stub = new KubernetesApiStub().On(HttpMethod.Get, "/api/v1/namespaces/cloud-streams/services/billing", HttpStatusCode.OK,
            """{"apiVersion":"v1","kind":"Service","metadata":{"name":"billing","namespace":"cloud-streams"},"spec":{"ports":[{"port":80}]}}""");

        // act
        var url = await KubernetesResolver(stub).ResolveAsync(new("v1", "Service", "billing"), Namespace.DefaultNamespaceName);

        // assert
        Assert.Equal(new Uri("http://billing.cloud-streams.svc.cluster.local/"), url);
    }

    [Theory]
    [InlineData(HttpStatusCode.OK, """{"status":{}}""", "not addressable, or not yet")]
    [InlineData(HttpStatusCode.OK, """{"status":{"address":{"url":"ftp://billing"}}}""", "not an absolute HTTP or HTTPS URL")]
    [InlineData(HttpStatusCode.NotFound, """{"kind":"Status","code":404,"reason":"NotFound"}""", "does not exist")]
    [InlineData(HttpStatusCode.Forbidden, """{"kind":"Status","code":403,"reason":"Forbidden"}""", "duck.knative.dev/addressable")]
    public async Task An_Object_Whose_Address_Cannot_Be_Read_Should_Not_Resolve(HttpStatusCode status, string body, string reason)
    {
        // arrange
        var stub = new KubernetesApiStub().On(HttpMethod.Get, "/apis/eventing.knative.dev/v1/namespaces/tenant-a/brokers/default", status, body);

        // act
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => KubernetesResolver(stub).ResolveAsync(new("eventing.knative.dev/v1", "Broker", "default"), "tenant-a"));

        // assert
        Assert.Contains(reason, ex.Message);
    }

    [Fact]
    public async Task Only_The_Services_Of_The_Core_Api_Should_Be_Addressable()
    {
        // act
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => KubernetesResolver(new KubernetesApiStub()).ResolveAsync(new("v1", "ConfigMap", "billing"), "tenant-a"));

        // assert
        Assert.Contains("only a 'Service'", ex.Message);
    }

}
