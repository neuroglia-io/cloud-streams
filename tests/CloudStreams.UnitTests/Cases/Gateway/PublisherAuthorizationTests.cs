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
using CloudStreams.Core.Api.Configuration;
using CloudStreams.Core.Transports.Authentication;
using CloudStreams.Gateway.Api.Services;
using CloudStreams.Gateway.Application.Commands.CloudEvents;
using CloudStreams.Gateway.Application.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using Neuroglia.Mediation;
using System.Security.Claims;
using System.Text;
using GatewayResource = CloudStreams.Core.Resources.Gateway;

namespace CloudStreams.UnitTests.Cases.Gateway;

/// <summary>
/// Covers how a gateway decides whether a publisher may publish to it, and so to its namespace (see #215)
/// </summary>
public class PublisherAuthorizationTests
{

    const string Tenant = "tenant-a";

    static GatewayResource Gateway(params IngestionPublisher[] publishers) => new(new("gateway", Tenant), new() { Ingestion = publishers.Length == 0 ? null : new() { Publishers = [.. publishers] } });

    static PublisherAuthorizer Authorizer(CloudStreamsAuthenticationOptions options, string? key = null)
    {
        var credentials = Substitute.For<ICredentialResolver>();
        credentials.ResolveAsync(Arg.Any<AuthenticationPolicy>(), Arg.Any<string?>(), Arg.Any<CancellationToken>()).Returns(key == null ? null : TransportCredentials.ApiKeyCredentials(key, null));
        return new(NullLogger<PublisherAuthorizer>.Instance, options, credentials);
    }

    static CloudStreamsAuthenticationOptions Ingestion(string? namespaceClaimType = null) => new() { Ingestion = new() { Enabled = true, NamespaceClaimType = namespaceClaimType } };

    static HttpContext Context(ClaimsIdentity? identity = null, string? apiKey = null)
    {
        var context = new DefaultHttpContext() { User = new ClaimsPrincipal(identity ?? new ClaimsIdentity()) };
        if (apiKey != null) context.Request.Headers[ApiKeyAuthenticationPolicy.DefaultHeader] = apiKey;
        return context;
    }

    static ClaimsIdentity Token(params Claim[] claims) => new([new Claim(ClaimTypes.Name, "jane"), .. claims], "Bearer", ClaimTypes.Name, "roles");

    [Fact]
    public async Task Anonymous_Publishers_Should_Be_Refused_When_Ingestion_Is_Authenticated()
    {
        var result = await Authorizer(Ingestion()).AuthorizeAsync(Context(), Gateway());
        Assert.Equal(401, result.Status);
    }

    [Fact]
    public async Task Publishers_Should_Be_Restricted_To_The_Namespaces_Of_Their_Token()
    {
        // arrange
        var authorizer = Authorizer(Ingestion(namespaceClaimType: "cloud_streams_namespaces"));

        // act
        var allowed = await authorizer.AuthorizeAsync(Context(Token(new Claim("cloud_streams_namespaces", $"other {Tenant}"))), Gateway());
        var refused = await authorizer.AuthorizeAsync(Context(Token(new Claim("cloud_streams_namespaces", "other"))), Gateway());
        var missing = await authorizer.AuthorizeAsync(Context(Token()), Gateway());

        // assert - a token without the claim may publish to no namespace, rather than to any
        Assert.Equal(200, allowed.Status);
        Assert.Equal(403, refused.Status);
        Assert.Equal(403, missing.Status);
    }

    [Fact]
    public async Task A_Publisher_Of_The_Gateway_Should_Be_Identified_By_The_Api_Key_Its_Namespace_Holds()
    {
        // arrange
        var gateway = Gateway(new IngestionPublisher() { Name = "orders", ApiKey = new() { Key = "unused" }, Sources = ["https://orders.example.com/*"] });
        var authorizer = Authorizer(Ingestion(), key: "orders-key");

        // act
        var right = await authorizer.AuthorizeAsync(Context(apiKey: "orders-key"), gateway);
        var wrong = await authorizer.AuthorizeAsync(Context(apiKey: "orders-key-"), gateway);
        var anonymous = await authorizer.AuthorizeAsync(Context(), gateway);

        // assert
        Assert.Equal(200, right.Status);
        Assert.Equal("orders", right.Publisher);
        Assert.Equal(["https://orders.example.com/*"], right.AllowedSources!);
        Assert.Equal(403, wrong.Status);
        Assert.Equal(401, anonymous.Status);
    }

    [Fact]
    public async Task A_Publisher_Of_The_Gateway_Should_Be_Identified_By_The_Subject_And_Claims_Of_Its_Token()
    {
        // arrange
        var gateway = Gateway(new IngestionPublisher() { Name = "billing", Subject = "billing-service", Claims = new Dictionary<string, string>() { { "azp", "billing" } } });
        var authorizer = Authorizer(Ingestion(namespaceClaimType: "cloud_streams_namespaces"));

        // act
        var matching = await authorizer.AuthorizeAsync(Context(Token(new Claim("sub", "billing-service"), new Claim("azp", "billing"))), gateway);
        var otherClient = await authorizer.AuthorizeAsync(Context(Token(new Claim("sub", "billing-service"), new Claim("azp", "orders"))), gateway);

        // assert - the gateway's publishers need no namespace claim: the gateway itself admits them
        Assert.Equal(200, matching.Status);
        Assert.Equal("billing", matching.Publisher);
        Assert.Equal(403, otherClient.Status);
    }

    [Fact]
    public async Task Publishing_Through_The_Api_Should_Require_The_Operator_Role_In_The_Namespace_Of_The_Gateway()
    {
        // arrange
        var options = new CloudStreamsAuthenticationOptions() { Dashboard = new() { Enabled = true, Roles = new() { Namespaced = "cloud-streams:{namespace}:{level}" } } };
        var configuration = Substitute.For<IGatewayConfiguration>();
        configuration.Gateway.Returns(Gateway());
        var mediator = Substitute.For<IMediator>();
        mediator.ExecuteAsync(Arg.Any<ConsumeEventCommand>(), Arg.Any<CancellationToken>()).Returns(new OperationResult(201));
        var publisher = new MediatorCloudEventPublisher(mediator, options, configuration);
        var e = new CloudEvent() { Id = "1", SpecVersion = "1.0", Source = new("https://orders.example.com"), Type = "order.placed" };

        // act
        var operatorOfOther = await publisher.PublishAsync(e, new ClaimsPrincipal(Token(new Claim("roles", "cloud-streams:other:operator"))));
        var reader = await publisher.PublishAsync(e, new ClaimsPrincipal(Token(new Claim("roles", $"cloud-streams:{Tenant}:reader"))));
        var @operator = await publisher.PublishAsync(e, new ClaimsPrincipal(Token(new Claim("roles", $"cloud-streams:{Tenant}:operator"))));

        // assert
        Assert.Equal(403, operatorOfOther.Status);
        Assert.Equal(403, reader.Status);
        Assert.Equal(201, @operator.Status);
        await mediator.Received(1).ExecuteAsync(Arg.Is<ConsumeEventCommand>(c => c!.Gateway.GetNamespace() == Tenant), Arg.Any<CancellationToken>());
    }

    sealed class FixedTimeProvider(DateTimeOffset now)
        : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    static HttpContext SignedContext(byte[] key, string id, DateTimeOffset sentAt, byte[] body)
    {
        var context = Context();
        var timestamp = sentAt.ToUnixTimeSeconds();
        context.Request.Headers[WebhookSignature.IdHeader] = id;
        context.Request.Headers[WebhookSignature.TimestampHeader] = timestamp.ToString();
        context.Request.Headers[WebhookSignature.SignatureHeader] = WebhookSignature.Sign([key], id, timestamp, body);
        return context;
    }

    [Fact]
    public async Task A_Publisher_Of_The_Gateway_Should_Be_Identified_By_The_Signature_Of_Its_Requests()
    {
        // arrange - the secret is read from the gateway's namespace
        var secret = WebhookSignature.GenerateSecret();
        var key = WebhookSignature.DecodeSecret(secret);
        var now = DateTimeOffset.UtcNow;
        var secrets = Substitute.For<CloudStreams.Core.Transports.Secrets.ISecretStore>();
        secrets.GetAsync(Arg.Is<SecretReference>(r => r!.Name == "payments-webhook"), Tenant, Arg.Any<CancellationToken>()).Returns(new CloudStreams.Core.Transports.Secrets.Secret(new Dictionary<string, string>() { ["secret"] = secret }));
        var authorizer = new PublisherAuthorizer(NullLogger<PublisherAuthorizer>.Instance, Ingestion(), Substitute.For<ICredentialResolver>(), secrets, new FixedTimeProvider(now));
        var gateway = Gateway(new IngestionPublisher() { Name = "payments", Signature = new() { Use = new("payments-webhook") } });
        var body = "{\"id\":\"1\"}"u8.ToArray();
        var reads = 0;
        Func<CancellationToken, Task<byte[]?>> Read(byte[] content) => _ => { reads++; return Task.FromResult<byte[]?>(content); };

        // act
        var signed = await authorizer.AuthorizeAsync(SignedContext(key, "msg_1", now, body), gateway, Read(body));
        var tampered = await authorizer.AuthorizeAsync(SignedContext(key, "msg_2", now, body), gateway, Read("{\"id\":\"2\"}"u8.ToArray()));
        var stale = await authorizer.AuthorizeAsync(SignedContext(key, "msg_3", now.AddMinutes(-10), body), gateway, Read(body));
        var otherKey = await authorizer.AuthorizeAsync(SignedContext(WebhookSignature.DecodeSecret(WebhookSignature.GenerateSecret()), "msg_4", now, body), gateway, Read(body));
        reads = 0;
        var unsigned = await authorizer.AuthorizeAsync(Context(), gateway, Read(body));

        // assert - the body of a request that is not signed is not read
        Assert.Equal(200, signed.Status);
        Assert.Equal("payments", signed.Publisher);
        Assert.Equal(403, tampered.Status);
        Assert.Equal(403, stale.Status);
        Assert.Equal(403, otherKey.Status);
        Assert.Equal(401, unsigned.Status);
        Assert.Equal(0, reads);
    }


    [Fact]
    public async Task A_Signed_Request_Should_Be_Published_With_The_Body_The_Authorizer_Verified()
    {
        // arrange - the gateway reads the body once, to verify its signature, and ingests the cloud event it holds
        var secret = WebhookSignature.GenerateSecret();
        var secrets = Substitute.For<CloudStreams.Core.Transports.Secrets.ISecretStore>();
        secrets.GetAsync(Arg.Any<SecretReference>(), Arg.Any<string?>(), Arg.Any<CancellationToken>()).Returns(new CloudStreams.Core.Transports.Secrets.Secret(new Dictionary<string, string>() { ["secret"] = secret }));
        var authorizer = new PublisherAuthorizer(NullLogger<PublisherAuthorizer>.Instance, Ingestion(), Substitute.For<ICredentialResolver>(), secrets);
        var configuration = Substitute.For<IGatewayConfiguration>();
        configuration.Gateway.Returns(Gateway(new IngestionPublisher() { Name = "payments", Signature = new() { Use = new("payments-webhook") } }));
        var mediator = Substitute.For<IMediator>();
        mediator.ExecuteAsync(Arg.Any<ConsumeEventCommand>(), Arg.Any<CancellationToken>()).Returns(new OperationResult(201));
        var body = Encoding.UTF8.GetBytes("{\"specversion\":\"1.0\",\"id\":\"1\",\"source\":\"https://payments.example.com\",\"type\":\"payment.captured\"}");
        var context = SignedContext(WebhookSignature.DecodeSecret(secret), "msg_1", DateTimeOffset.UtcNow, body);
        context.Request.ContentType = "application/cloudevents+json";
        context.Request.Body = new MemoryStream(body);
        var controller = new CloudStreams.Gateway.Controllers.EventsController(mediator, configuration, authorizer, Neuroglia.Serialization.Json.JsonSerializer.Default) { ControllerContext = new() { HttpContext = context } };

        // act
        var result = await controller.PublishCloudEvent();

        // assert
        Assert.IsType<Microsoft.AspNetCore.Mvc.NoContentResult>(result);
        await mediator.Received(1).ExecuteAsync(Arg.Is<ConsumeEventCommand>(c => c!.Publisher == "payments" && c.CloudEvent.Id == "1"), Arg.Any<CancellationToken>());
    }

}
