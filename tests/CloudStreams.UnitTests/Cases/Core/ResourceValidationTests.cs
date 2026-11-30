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

using CloudStreams.Core.Application.Validation;
using BrokerResource = CloudStreams.Core.Resources.Broker;
using Duration = CloudStreams.Core.Resources.Duration;
using GatewayResource = CloudStreams.Core.Resources.Gateway;

namespace CloudStreams.UnitTests.Cases.Core;

/// <summary>
/// Covers the validation of resource specs on admission (#170)
/// </summary>
public class ResourceValidationTests
{

    static Subscription Subscription(Action<SubscriptionSpec>? configure = null)
    {
        var subscription = new Subscription()
        {
            Metadata = new() { Name = "orders" },
            Spec = new()
            {
                Subscriber = new() { Endpoint = new Uri("https://subscriber.example.com/events"), RateLimit = 10 },
                Partition = new(CloudEventPartitionType.BySource, "https://orders.example.com"),
                Filter = new() { Type = CloudEventFilterType.Attributes, Attributes = new Dictionary<string, string>() { { "type", "^order\\." }, { "subject", "${ . != null }" } } },
                Stream = new() { Offset = 0 }
            }
        };
        configure?.Invoke(subscription.Spec);
        return subscription;
    }

    [Fact]
    public void A_Valid_Subscription_Should_Pass()
    {
        Assert.True(new SubscriptionValidator().Validate(Subscription()).IsValid);
    }

    public static TheoryData<string, Action<SubscriptionSpec>> InvalidSubscriptions => new()
    {
        { "spec.subscriber.endpoint", s => s.Subscriber.Endpoint = new Uri("ftp://subscriber.example.com") },
        { "spec.subscriber.rateLimit", s => s.Subscriber.RateLimit = 0 },
        { "spec.subscriber.retryPolicy", s => s.Subscriber.RetryPolicy = new() { BackoffDuration = new() { Type = RetryBackoffDurationType.Exponential, Period = Duration.FromSeconds(1) } } },
        { "spec.subscriber.retryPolicy", s => s.Subscriber.RetryPolicy = new() { BackoffDuration = RetryBackoffDuration.Constant(Duration.FromSeconds(1)), MaxAttempts = -2 } },
        { "spec.subscriber.retryPolicy", s => s.Subscriber.RetryPolicy = new() { BackoffDuration = RetryBackoffDuration.Constant(Duration.FromSeconds(1)), StatusCodes = [42] } },
        { "spec.filter.attributes", s => s.Filter!.Attributes = new Dictionary<string, string>() { { "type", "order.(created" } } },
        { "spec.filter.expression", s => s.Filter = new() { Type = CloudEventFilterType.Expression } },
        { "spec.mutation.webhook", s => s.Mutation = new() { Type = CloudEventMutationType.Webhook } },
        { "spec.partition.id", s => s.Partition = new() { Type = CloudEventPartitionType.ByType, Id = "" } },
        { "spec.stream.offset", s => s.Stream = new() { Offset = -2 } },
        { "spec.deadLetter.endpoint", s => s.DeadLetter = new() { Endpoint = new Uri("ftp://dead-letters.example.com") } },
        { "spec.subscriber.batch.maxSize", s => s.Subscriber.Batch = new() { MaxSize = 0 } },
        { "spec.subscriber.ordering.key", s => s.Subscriber.Ordering = new() { Key = "Subject" } },
        { "spec.subscriber.ordering.maxConcurrency", s => s.Subscriber.Ordering = new() { Key = "subject", MaxConcurrency = 0 } },
        { "spec.subscriber", s => { s.Subscriber.Batch = new() { MaxSize = 10 }; s.Subscriber.Ordering = new() { Key = "subject" }; } },
        { "spec.subscriber.ordering.maxInFlight", s => s.Subscriber.Ordering = new() { Key = "subject", MaxInFlight = 0 } },
        { "spec.filter.sql", s => s.Filter = new() { Type = CloudEventFilterType.Sql } },
        { "spec.filter.sql", s => s.Filter = new() { Type = CloudEventFilterType.Sql, Sql = "type LIKE" } },
        { "spec.filter.sql", s => s.Filter = new() { Type = CloudEventFilterType.Sql, Sql = "LENGTH(type)" } },
        { "spec.subscriber.endpoint.signing", s => s.Subscriber.Endpoint = new(new Uri("kafka://kafka:9092/orders")) { Signing = new() { Use = new("orders-webhook") } } },
        { "spec.subscriber.endpoint.signing.secret", s => s.Subscriber.Endpoint = new(new Uri("https://subscriber.example.com/events")) { Signing = new() } },
        { "spec.subscriber.endpoint.signing.secret", s => s.Subscriber.Endpoint = new(new Uri("https://subscriber.example.com/events")) { Signing = new() { Secret = "whsec_c2hvcnQ=" } } },
        { "spec.subscriber.endpoint.signing.use", s => s.Subscriber.Endpoint = new(new Uri("https://subscriber.example.com/events")) { Signing = new() { Use = new("../other") } } },
        { "spec.deadLetter.endpoint.signing.previous", s => s.DeadLetter = new() { Endpoint = new(new Uri("https://dead-letters.example.com")) { Signing = new() { Use = new("dead-letters"), Previous = "not base64!" } } } },
        { "spec.subscriber", s => s.Subscriber.Ref = new("serving.knative.dev/v1", "Service", "billing") },
        { "spec.subscriber", s => s.Subscriber.Endpoint = null },
        { "spec.subscriber.ref.apiVersion", s => { s.Subscriber.Endpoint = null; s.Subscriber.Ref = new("serving.knative.dev", "Service", "billing"); } },
        { "spec.subscriber.ref.kind", s => { s.Subscriber.Endpoint = null; s.Subscriber.Ref = new("serving.knative.dev/v1", "service-kind", "billing"); } },
        { "spec.subscriber.ref.name", s => { s.Subscriber.Endpoint = null; s.Subscriber.Ref = new("serving.knative.dev/v1", "Service", "Billing"); } },
        { "spec.subscriber.reply", s => s.Subscriber.Reply = new() },
        { "spec.subscriber.reply", s => s.Subscriber.Reply = new() { Sink = "replies", Ref = new("cloud-streams.io/v1", "Gateway", "orders") } },
        { "spec.subscriber.reply.endpoint", s => s.Subscriber.Reply = new() { Endpoint = new Uri("ftp://replies.example.com") } },
        { "spec.subscriber.reply.ref.name", s => s.Subscriber.Reply = new() { Ref = new("cloud-streams.io/v1", "Gateway", "") } },
        { "spec.subscriber.reply", s => { s.Subscriber.Endpoint = new Uri("kafka://kafka:9092/orders"); s.Subscriber.Reply = new() { Ref = new("cloud-streams.io/v1", "Gateway", "orders") }; } },
        { "spec.deadLetter", s => s.DeadLetter = new() { Sink = "dead-letters", Ref = new("eventing.knative.dev/v1", "Broker", "dead-letters") } },
        { "spec.deadLetter.ref.apiVersion", s => s.DeadLetter = new() { Ref = new("", "Broker", "dead-letters") } },
        { "spec.subscriber.ack.timeout", s => s.Subscriber.Ack = new() { Mode = AcknowledgementMode.Immediate, Timeout = Duration.FromMinutes(1) } },
        { "spec.subscriber.ack.mode", s => { s.Subscriber.Ack = new() { Mode = AcknowledgementMode.Deferred }; s.Subscriber.Batch = new() { MaxSize = 10 }; } },
        { "spec.subscriber.ack.mode", s => { s.Subscriber.Ack = new() { Mode = AcknowledgementMode.Deferred }; s.Stream = null; } },
        { "spec.subscriber.ack.mode", s => { s.Subscriber.Ack = new() { Mode = AcknowledgementMode.Deferred }; s.Subscriber.Endpoint = new Uri("kafka://kafka:9092/orders"); } },
    };

    [Fact]
    public void A_Subscription_Whose_Subscriber_Defers_Its_Acknowledgements_Should_Be_Valid()
    {
        Assert.True(new SubscriptionValidator().Validate(Subscription(s => s.Subscriber.Ack = new() { Mode = AcknowledgementMode.Deferred, Timeout = Duration.FromMinutes(1) })).IsValid);
        Assert.True(new SubscriptionValidator().Validate(Subscription(s => s.Subscriber.Ack = new() { Mode = AcknowledgementMode.Immediate })).IsValid);
    }

    [Fact]
    public void A_Subscription_That_Delivers_To_An_Addressable_Object_And_Sends_Replies_Should_Be_Valid()
    {
        // act
        var result = new SubscriptionValidator().Validate(Subscription(s =>
        {
            s.Subscriber.Endpoint = null;
            s.Subscriber.Ref = new("serving.knative.dev/v1", "Service", "billing");
            s.Subscriber.Reply = new() { Ref = new("cloud-streams.io/v1", "Gateway", "orders") };
            s.DeadLetter = new() { Ref = new("v1", "Service", "dead-letters") };
        }));

        // assert
        Assert.True(result.IsValid, string.Join(", ", result.Errors));
    }

    [Fact]
    public void A_Subscription_Whose_Endpoint_Signs_Its_Deliveries_Should_Be_Valid()
    {
        // act
        var result = new SubscriptionValidator().Validate(Subscription(s => s.Subscriber.Endpoint = new(new Uri("https://subscriber.example.com/events")) { Signing = new() { Use = new("orders-webhook") } }));

        // assert
        Assert.True(result.IsValid, string.Join(", ", result.Errors));
    }

    [Theory]
    [MemberData(nameof(InvalidSubscriptions))]
    public void An_Invalid_Subscription_Should_Fail(string property, Action<SubscriptionSpec> invalidate)
    {
        // act
        var result = new SubscriptionValidator().Validate(Subscription(invalidate));

        // assert
        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.PropertyName.StartsWith(property, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void A_Broker_With_An_Incomplete_Backoff_Should_Fail()
    {
        // arrange
        var broker = new BrokerResource(new ResourceMetadata("broker"), new BrokerSpec()
        {
            Dispatch = new() { RetryPolicy = new() { BackoffDuration = new() { Type = RetryBackoffDurationType.Exponential, Period = Duration.FromSeconds(1) } } }
        });

        // act & assert
        Assert.False(new BrokerValidator().Validate(broker).IsValid);
    }

    [Fact]
    public void A_Gateway_With_Invalid_Rules_And_Patterns_Should_Fail()
    {
        // arrange
        var gateway = new GatewayResource(new ResourceMetadata("gateway"), new GatewaySpec()
        {
            Authorization = new() { DecisionStrategy = RuleBasedDecisionStrategy.Unanimous, Rules = [new() { Type = CloudEventAuthorizationRuleType.Attribute, Effect = AuthorizationPolicyEffect.Authorize, AttributeName = "type", AttributeValue = "(" }] },
            Events = [new("*", "order.(")],
            SplitHorizon = new() { OriginAttribute = "Origin-Header" }
        });

        // act
        var result = new GatewayValidator().Validate(gateway);

        // assert
        Assert.False(result.IsValid);
        Assert.Equal(3, result.Errors.Count);
    }

    [Fact]
    public void An_Empty_Gateway_Should_Pass()
    {
        Assert.True(new GatewayValidator().Validate(new GatewayResource(new ResourceMetadata("gateway"), new GatewaySpec())).IsValid);
    }

    [Fact]
    public void A_Gateway_With_A_Valid_Ingestion_Policy_Should_Pass()
    {
        var gateway = new GatewayResource(new ResourceMetadata("gateway"), new GatewaySpec()
        {
            Ingestion = new()
            {
                MaxRequestBodySize = 1024,
                MaxBatchSize = 100,
                Deduplication = new() { Window = Duration.FromMinutes(10) },
                RateLimits = [new() { Partition = CloudEventRateLimitPartitioning.Source, Limit = 100, Period = Duration.FromSeconds(1) }]
            }
        });
        Assert.True(new GatewayValidator().Validate(gateway).IsValid);
    }

    [Fact]
    public void A_Publisher_Should_Be_Identified_By_Exactly_One_Of_An_Api_Key_A_Signature_Or_Its_Tokens()
    {
        // arrange
        static GatewayResource Gateway(IngestionPublisher publisher) => new(new ResourceMetadata("gateway"), new GatewaySpec() { Ingestion = new() { Publishers = [publisher] } });
        var signed = Gateway(new() { Name = "payments", Signature = new() { Use = new("payments-webhook") } });
        var both = Gateway(new() { Name = "payments", Signature = new() { Use = new("payments-webhook") }, ApiKey = new() { Use = new("payments-key") } });
        var invalid = Gateway(new() { Name = "payments", Signature = new() { Secret = "whsec_c2hvcnQ=" } });

        // act
        var signedResult = new GatewayValidator().Validate(signed);
        var bothResult = new GatewayValidator().Validate(both);
        var invalidResult = new GatewayValidator().Validate(invalid);

        // assert
        Assert.True(signedResult.IsValid, string.Join(", ", signedResult.Errors));
        Assert.Contains(bothResult.Errors, e => e.PropertyName == "spec.ingestion.publishers[0]");
        Assert.Contains(invalidResult.Errors, e => e.PropertyName == "spec.ingestion.publishers[0].signature.secret");
    }

    [Fact]
    public void A_Gateway_With_An_Invalid_Ingestion_Policy_Should_Fail()
    {
        // arrange
        var gateway = new GatewayResource(new ResourceMetadata("gateway"), new GatewaySpec()
        {
            Ingestion = new()
            {
                MaxRequestBodySize = 0,
                MaxBatchSize = -1,
                Deduplication = new() { Window = Duration.Zero },
                RateLimits = [new() { Partition = "tenant", Limit = 0, Period = Duration.Zero }]
            }
        });

        // act
        var result = new GatewayValidator().Validate(gateway);

        // assert
        Assert.False(result.IsValid);
        Assert.Equal(6, result.Errors.Count);
    }

    static AdmissionReviewRequest Request(IResource resource, Operation operation = Operation.Create, string? subResource = null) =>
        new(Guid.NewGuid().ToString(), operation, new ResourceReference(new ResourceDefinitionReference("cloud-streams.io", "v1", "subscriptions"), "orders", null), subResource!, new Patch(PatchType.JsonMergePatch, new { }), resource, resource, new Neuroglia.Security.UserInfo("tests", "tests", []), false);

    [Fact]
    public async Task Admission_Should_Reject_An_Invalid_Subscription_With_Its_Errors()
    {
        // act
        var response = await new CloudStreamsResourceValidator(Neuroglia.Serialization.Json.JsonSerializer.Default, []).ValidateAsync(Request(Subscription(s => s.Subscriber.RateLimit = 0)));

        // assert
        Assert.False(response.Allowed);
        Assert.Contains(response.Problem!.Errors!, e => e.Key == "spec.subscriber.rateLimit");
    }

    [Fact]
    public async Task Admission_Should_Accept_A_Valid_Subscription_And_Ignore_Status_Updates()
    {
        // arrange
        var validator = new CloudStreamsResourceValidator(Neuroglia.Serialization.Json.JsonSerializer.Default, []);

        // act & assert
        Assert.True((await validator.ValidateAsync(Request(Subscription()))).Allowed);
        Assert.True((await validator.ValidateAsync(Request(Subscription(s => s.Subscriber.RateLimit = 0), Operation.Patch, "status"))).Allowed);
        Assert.False(validator.AppliesTo(Operation.Delete, "cloud-streams.io", "v1", "subscriptions"));
        Assert.True(validator.AppliesTo(Operation.Patch, "cloud-streams.io", "v1", "gateways"));
    }

    [Theory]
    [InlineData("tenant-a", true)]
    [InlineData("a", true)]
    [InlineData("0rders", true)]
    [InlineData("Tenant-A", false)]
    [InlineData("tenant_a", false)]
    [InlineData("tenant.a", false)]
    [InlineData("-tenant", false)]
    [InlineData("tenant-", false)]
    [InlineData("a234567890123456789012345678901234567890123456789012345678901234", false)]
    public async Task Namespaces_Should_Be_Named_After_A_Dns_Label(string name, bool allowed)
    {
        // arrange - the name of a namespace is part of stream names, keys, secret paths, environment variables and roles (see #215)
        var validator = new CloudStreamsResourceValidator(Neuroglia.Serialization.Json.JsonSerializer.Default, []);
        var @namespace = new Namespace() { Metadata = new() { Name = name } };
        var definition = @namespace.Definition;
        var request = new AdmissionReviewRequest(Guid.NewGuid().ToString(), Operation.Create, new ResourceReference(new ResourceDefinitionReference(definition.Group, definition.Version, definition.Plural), name, null), null!, null, @namespace, null, new Neuroglia.Security.UserInfo("tests", "tests", []), false);

        // act
        var response = await validator.ValidateAsync(request);

        // assert
        Assert.True(validator.AppliesTo(Operation.Create, definition.Group, definition.Version, definition.Plural));
        Assert.Equal(allowed, response.Allowed);
        if (!allowed) Assert.Contains(response.Problem!.Errors!, e => e.Key == "metadata.name");
    }

}
