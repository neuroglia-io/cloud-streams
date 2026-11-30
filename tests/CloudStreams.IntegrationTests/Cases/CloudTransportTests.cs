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

using Amazon.Runtime;
using Amazon.SimpleNotificationService;
using Amazon.SQS;
using CloudStreams.Core;
using CloudStreams.Core.Transports;
using CloudStreams.Core.Transports.Authentication;
using CloudStreams.Core.Transports.Services;
using Google.Api.Gax;
using Google.Cloud.PubSub.V1;
using Grpc.Core;
using Microsoft.Extensions.Logging.Abstractions;
using Neuroglia.Eventing.CloudEvents;
using System.Collections.Concurrent;
using Testcontainers.LocalStack;
using Testcontainers.PubSub;
using Testcontainers.ServiceBus;
using Xunit;
using JsonSerializer = Neuroglia.Serialization.Json.JsonSerializer;

namespace CloudStreams.IntegrationTests.Cases;

/// <summary>
/// The collection of the tests of the transports of the clouds, which run one emulator at a time, since they are heavy
/// </summary>
[CollectionDefinition(Name)]
public sealed class CloudEmulatorCollection
{

    /// <summary>
    /// Gets the name of the collection
    /// </summary>
    public const string Name = "Cloud emulators";

}

/// <summary>
/// Shared helpers of the tests of the transports of the clouds
/// </summary>
static class CloudTransportTestHelper
{

    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(60);

    public static CloudEvent Event(string id, string subject) => new()
    {
        Id = id,
        SpecVersion = CloudEventSpecVersion.V1.Version,
        Source = new("https://e2e.cloud-streams.io/clouds"),
        Type = "order.placed",
        Subject = subject,
        DataContentType = "application/json",
        Data = new Dictionary<string, object>() { ["id"] = id }
    };

    public static readonly IReadOnlyList<KeyValuePair<string, string>> Headers = [new("cloudstreams-subscription", "orders"), new("cloudstreams-offset", "42")];

    /// <summary>
    /// Consumes the specified address until the expected amount of cloud events has been handled, and returns them in the order they were handled
    /// </summary>
    /// <param name="consumer">The consumer to use</param>
    /// <param name="address">The address to consume</param>
    /// <param name="credentials">The credentials to use, if any</param>
    /// <param name="count">The amount of cloud events to wait for</param>
    /// <param name="refuseFirst">The id of a cloud event to refuse the first time, if any, so that it is consumed again</param>
    /// <returns>The cloud events handled, the headers of the first one, and the amount of times each was received</returns>
    public static async Task<(List<CloudEvent> Events, IReadOnlyList<KeyValuePair<string, string?>> Headers, ConcurrentDictionary<string, int> Receipts)> ConsumeAsync(ICloudEventFeedConsumer consumer, string address, TransportCredentials? credentials, int count, string? refuseFirst = null)
    {
        var handled = new List<CloudEvent>();
        IReadOnlyList<KeyValuePair<string, string?>>? headers = null;
        var receipts = new ConcurrentDictionary<string, int>();
        using var timeout = new CancellationTokenSource(Timeout);
        using var done = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token);
        var consumption = consumer.ConsumeAsync(TransportAddress.Parse(new Uri(address), true), credentials, "gateway", "e2e", (message, _) =>
        {
            var e = Assert.Single(CloudEventHttpBinding.ReadMessage(message.ContentType, message.Headers, message.Body, JsonSerializer.Default));
            var receipt = receipts.AddOrUpdate(e.Id, 1, (_, previous) => previous + 1);
            if (e.Id == refuseFirst && receipt == 1) return Task.FromResult(false);
            lock (handled)
            {
                headers ??= message.Headers;
                handled.Add(e);
                if (handled.Count >= count) done.Cancel();
            }
            return Task.FromResult(true);
        }, done.Token);
        try { await consumption; }
        catch (OperationCanceledException) { }
        Assert.False(timeout.IsCancellationRequested, $"Only {handled.Count} of the {count} cloud events were consumed within {Timeout}");
        return (handled, headers!, receipts);
    }

}

/// <summary>
/// Verifies the delivery of cloud events to Amazon SQS queues and SNS topics, and their consumption from SQS queues, against LocalStack
/// </summary>
[Collection(CloudEmulatorCollection.Name)]
public sealed class AwsTransportTests(AwsTransportTests.Emulator emulator)
    : IClassFixture<AwsTransportTests.Emulator>
{

    const string Account = "000000000000";
    const string Region = "us-east-1";

    /// <summary>
    /// LocalStack, with an SQS queue, a FIFO queue, and an SNS topic that delivers to a queue
    /// </summary>
    public sealed class Emulator
        : IAsyncLifetime
    {

        readonly LocalStackContainer _localStack = new LocalStackBuilder("localstack/localstack:4.4").Build();

        public string Endpoint { get; private set; } = null!;

        public AwsTransport Transport { get; } = new(NullLogger<AwsTransport>.Instance, JsonSerializer.Default);

        public TransportCredentials Credentials { get; } = TransportCredentials.Basic("test", "test");

        public async Task InitializeAsync()
        {
            await this._localStack.StartAsync();
            this.Endpoint = this._localStack.GetConnectionString().TrimEnd('/');
            var credentials = new BasicAWSCredentials("test", "test");
            using var sqs = new AmazonSQSClient(credentials, new AmazonSQSConfig() { ServiceURL = this.Endpoint, AuthenticationRegion = Region });
            using var sns = new AmazonSimpleNotificationServiceClient(credentials, new AmazonSimpleNotificationServiceConfig() { ServiceURL = this.Endpoint, AuthenticationRegion = Region });
            await sqs.CreateQueueAsync("orders");
            await sqs.CreateQueueAsync("retried");
            await sqs.CreateQueueAsync(new Amazon.SQS.Model.CreateQueueRequest("orders.fifo") { Attributes = new() { ["FifoQueue"] = "true" } });
            var notified = await sqs.CreateQueueAsync("notified");
            var topic = await sns.CreateTopicAsync("orders");
            var attributes = await sqs.GetQueueAttributesAsync(notified.QueueUrl, ["QueueArn"]);
            await sns.SubscribeAsync(topic.TopicArn, "sqs", attributes.QueueARN);
        }

        public async Task DisposeAsync()
        {
            this.Transport.Dispose();
            await this._localStack.DisposeAsync();
        }

    }

    string Address(string scheme, string name) => $"{scheme}://{Region}/{Account}/{name}?endpoint={Uri.EscapeDataString(emulator.Endpoint)}";

    [Fact]
    public async Task Cloud_Events_Should_Be_Delivered_To_A_FIFO_Queue_And_Consumed_In_Order()
    {
        // arrange
        var events = Enumerable.Range(1, 12).Select(i => CloudTransportTestHelper.Event($"fifo-{i}", "order-1")).ToList();

        // act
        await emulator.Transport.SendAsync(TransportAddress.Parse(new Uri(this.Address("sqs", "orders.fifo"))), emulator.Credentials, events, CloudTransportTestHelper.Headers);
        // a redelivery within the deduplication interval is dropped
        await emulator.Transport.SendAsync(TransportAddress.Parse(new Uri(this.Address("sqs", "orders.fifo"))), emulator.Credentials, [events[0]], CloudTransportTestHelper.Headers);
        var (consumed, headers, _) = await CloudTransportTestHelper.ConsumeAsync(emulator.Transport, this.Address("sqs", "orders.fifo") + "&wait=1", emulator.Credentials, 12);

        // assert
        Assert.Equal(events.Select(e => e.Id), consumed.Select(e => e.Id));
        Assert.Equal("orders", headers.Single(h => h.Key == "cloudstreams-subscription").Value);
        Assert.Equal("42", headers.Single(h => h.Key == "cloudstreams-offset").Value);
    }

    [Fact]
    public async Task A_Message_That_Is_Not_Handled_Should_Be_Consumed_Again()
    {
        // arrange
        var events = new[] { CloudTransportTestHelper.Event("retried-1", "order-1"), CloudTransportTestHelper.Event("retried-2", "order-2") };
        await emulator.Transport.SendAsync(TransportAddress.Parse(new Uri(this.Address("sqs", "retried"))), emulator.Credentials, events, CloudTransportTestHelper.Headers);

        // act
        var (consumed, _, receipts) = await CloudTransportTestHelper.ConsumeAsync(emulator.Transport, this.Address("sqs", "retried") + "&wait=1", emulator.Credentials, 2, refuseFirst: "retried-1");

        // assert
        Assert.Equal(["retried-1", "retried-2"], consumed.Select(e => e.Id).Order());
        Assert.Equal(2, receipts["retried-1"]);
        Assert.Equal(1, receipts["retried-2"]);
    }

    [Fact]
    public async Task Cloud_Events_Published_To_A_Topic_Should_Be_Consumed_From_The_Queues_It_Notifies()
    {
        // act
        await emulator.Transport.SendAsync(TransportAddress.Parse(new Uri(this.Address("sns", "orders"))), emulator.Credentials, [CloudTransportTestHelper.Event("notified-1", "order-1")], CloudTransportTestHelper.Headers);
        var (consumed, headers, _) = await CloudTransportTestHelper.ConsumeAsync(emulator.Transport, this.Address("sqs", "notified") + "&wait=1", emulator.Credentials, 1);

        // assert
        var e = Assert.Single(consumed);
        Assert.Equal(("notified-1", "order.placed", "order-1"), (e.Id, e.Type, e.Subject));
        Assert.Equal("orders", headers.Single(h => h.Key == "cloudstreams-subscription").Value);
    }

    [Fact]
    public async Task A_Queue_That_Does_Not_Exist_Should_Fail_The_Delivery()
    {
        await Assert.ThrowsAnyAsync<Exception>(() => emulator.Transport.SendAsync(TransportAddress.Parse(new Uri(this.Address("sqs", "missing"))), emulator.Credentials, [CloudTransportTestHelper.Event("missing-1", "order-1")], CloudTransportTestHelper.Headers));
    }

}

/// <summary>
/// Verifies the delivery of cloud events to Google Cloud Pub/Sub topics, and their consumption from Pub/Sub subscriptions, against the Pub/Sub emulator
/// </summary>
[Collection(CloudEmulatorCollection.Name)]
public sealed class PubSubTransportTests(PubSubTransportTests.Emulator emulator)
    : IClassFixture<PubSubTransportTests.Emulator>
{

    const string Project = "cloud-streams-e2e";

    /// <summary>
    /// The Pub/Sub emulator, with a topic, and an ordered subscription to it
    /// </summary>
    public sealed class Emulator
        : IAsyncLifetime
    {

        readonly PubSubContainer _pubSub = new PubSubBuilder("gcr.io/google.com/cloudsdktool/google-cloud-cli:emulators").Build();

        public string Endpoint { get; private set; } = null!;

        public PubSubTransport Transport { get; } = new(NullLogger<PubSubTransport>.Instance, JsonSerializer.Default);

        public async Task InitializeAsync()
        {
            await this._pubSub.StartAsync();
            this.Endpoint = this._pubSub.GetEmulatorEndpoint().Replace("http://", string.Empty).TrimEnd('/');
            var publisher = await new PublisherServiceApiClientBuilder() { Endpoint = this.Endpoint, ChannelCredentials = ChannelCredentials.Insecure }.BuildAsync();
            var subscriber = await new SubscriberServiceApiClientBuilder() { Endpoint = this.Endpoint, ChannelCredentials = ChannelCredentials.Insecure }.BuildAsync();
            foreach (var name in new[] { "orders", "retried" })
            {
                var topic = await publisher.CreateTopicAsync(TopicName.FromProjectTopic(Project, name));
                await subscriber.CreateSubscriptionAsync(new Subscription() { SubscriptionName = SubscriptionName.FromProjectSubscription(Project, $"{name}-gateway"), TopicAsTopicName = topic.TopicName, EnableMessageOrdering = true, AckDeadlineSeconds = 10 });
            }
        }

        public async Task DisposeAsync() => await this._pubSub.DisposeAsync();

    }

    string Address(string path) => $"pubsub://{Project}/{path}?emulator={emulator.Endpoint}";

    [Fact]
    public async Task Cloud_Events_Should_Be_Published_With_Their_Ordering_Key_And_Consumed_In_Order()
    {
        // arrange
        var events = Enumerable.Range(1, 20).Select(i => CloudTransportTestHelper.Event($"ordered-{i}", "order-1")).ToList();

        // act
        await emulator.Transport.SendAsync(TransportAddress.Parse(new Uri(this.Address("topics/orders") + "&ordering=true")), null, events, CloudTransportTestHelper.Headers);
        var (consumed, headers, _) = await CloudTransportTestHelper.ConsumeAsync(emulator.Transport, this.Address("subscriptions/orders-gateway"), null, 20);

        // assert
        Assert.Equal(events.Select(e => e.Id), consumed.Select(e => e.Id));
        Assert.Equal("orders", headers.Single(h => h.Key == "cloudstreams-subscription").Value);
    }

    [Fact]
    public async Task A_Message_That_Is_Not_Handled_Should_Be_Consumed_Again()
    {
        // act
        await emulator.Transport.SendAsync(TransportAddress.Parse(new Uri(this.Address("topics/retried"))), null, [CloudTransportTestHelper.Event("retried-1", "order-1")], CloudTransportTestHelper.Headers);
        var (consumed, _, receipts) = await CloudTransportTestHelper.ConsumeAsync(emulator.Transport, this.Address("subscriptions/retried-gateway"), null, 1, refuseFirst: "retried-1");

        // assert
        Assert.Equal("retried-1", Assert.Single(consumed).Id);
        Assert.Equal(2, receipts["retried-1"]);
    }

    [Fact]
    public async Task A_Topic_That_Does_Not_Exist_Should_Fail_The_Delivery()
    {
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => emulator.Transport.SendAsync(TransportAddress.Parse(new Uri(this.Address("topics/missing"))), null, [CloudTransportTestHelper.Event("missing-1", "order-1")], CloudTransportTestHelper.Headers));
        Assert.Contains("'missing'", ex.Message);
    }

}

/// <summary>
/// Verifies the delivery of cloud events to Azure Service Bus queues and topics, and their consumption from queues and subscriptions, against the Service Bus emulator
/// </summary>
[Collection(CloudEmulatorCollection.Name)]
public sealed class ServiceBusTransportTests(ServiceBusTransportTests.Emulator emulator)
    : IClassFixture<ServiceBusTransportTests.Emulator>
{

    /// <summary>
    /// The Service Bus emulator, whose license is accepted, with a queue, a session-enabled queue, and a topic with a subscription
    /// </summary>
    public sealed class Emulator
        : IAsyncLifetime
    {

        const string Config = """
        {
          "UserConfig": {
            "Namespaces": [
              {
                "Name": "sbemulatorns",
                "Queues": [
                  { "Name": "orders", "Properties": { "DeadLetteringOnMessageExpiration": false, "DefaultMessageTimeToLive": "PT1H", "DuplicateDetectionHistoryTimeWindow": "PT20S", "ForwardDeadLetteredMessagesTo": "", "ForwardTo": "", "LockDuration": "PT1M", "MaxDeliveryCount": 10, "RequiresDuplicateDetection": false, "RequiresSession": false } },
                  { "Name": "sessions", "Properties": { "DeadLetteringOnMessageExpiration": false, "DefaultMessageTimeToLive": "PT1H", "DuplicateDetectionHistoryTimeWindow": "PT20S", "ForwardDeadLetteredMessagesTo": "", "ForwardTo": "", "LockDuration": "PT1M", "MaxDeliveryCount": 10, "RequiresDuplicateDetection": false, "RequiresSession": true } }
                ],
                "Topics": [
                  {
                    "Name": "events",
                    "Properties": { "DefaultMessageTimeToLive": "PT1H", "DuplicateDetectionHistoryTimeWindow": "PT20S", "RequiresDuplicateDetection": false },
                    "Subscriptions": [
                      { "Name": "gateway", "Properties": { "DeadLetteringOnMessageExpiration": false, "DefaultMessageTimeToLive": "PT1H", "LockDuration": "PT1M", "MaxDeliveryCount": 10, "ForwardDeadLetteredMessagesTo": "", "ForwardTo": "", "RequiresSession": false }, "Rules": [] }
                    ]
                  }
                ]
              }
            ],
            "Logging": { "Type": "File" }
          }
        }
        """;

        readonly string _configPath = Path.Combine(Path.GetTempPath(), $"servicebus-{Guid.NewGuid():N}.json");

        ServiceBusContainer _serviceBus = null!;

        public string Namespace { get; private set; } = null!;

        public TransportCredentials Credentials { get; private set; } = null!;

        public ServiceBusTransport Transport { get; } = new(NullLogger<ServiceBusTransport>.Instance, JsonSerializer.Default);

        public async Task InitializeAsync()
        {
            await File.WriteAllTextAsync(this._configPath, Config);
            // the license of the emulator, and of the SQL Server it stores entities in, is accepted for these tests
            this._serviceBus = new ServiceBusBuilder("mcr.microsoft.com/azure-messaging/servicebus-emulator:latest").WithAcceptLicenseAgreement(true).WithConfig(this._configPath).Build();
            await this._serviceBus.StartAsync();
            var connectionString = this._serviceBus.GetConnectionString();
            this.Namespace = ServiceBusTransport.GetNamespace(connectionString)!;
            this.Credentials = TransportCredentials.ApiKeyCredentials(connectionString, null);
        }

        public async Task DisposeAsync()
        {
            await this.Transport.DisposeAsync();
            if (this._serviceBus != null) await this._serviceBus.DisposeAsync();
            File.Delete(this._configPath);
        }

    }

    string Address(string path) => $"servicebus://{emulator.Namespace}/{path}";

    [Fact]
    public async Task Cloud_Events_Should_Be_Sent_To_A_Queue_And_Consumed_Again_When_Not_Handled()
    {
        // arrange
        var events = Enumerable.Range(1, 5).Select(i => CloudTransportTestHelper.Event($"queued-{i}", $"order-{i}")).ToList();

        // act
        await emulator.Transport.SendAsync(TransportAddress.Parse(new Uri(this.Address("orders"))), emulator.Credentials, events, CloudTransportTestHelper.Headers);
        var (consumed, headers, receipts) = await CloudTransportTestHelper.ConsumeAsync(emulator.Transport, this.Address("orders"), emulator.Credentials, 5, refuseFirst: "queued-3");

        // assert
        Assert.Equal(events.Select(e => e.Id).Order(), consumed.Select(e => e.Id).Order());
        Assert.Equal(2, receipts["queued-3"]);
        Assert.Equal("42", headers.Single(h => h.Key == "cloudstreams-offset").Value);
    }

    [Fact]
    public async Task Cloud_Events_Should_Be_Sent_In_Sessions_And_Consumed_In_Order_Per_Session()
    {
        // arrange
        var events = Enumerable.Range(1, 10).Select(i => CloudTransportTestHelper.Event($"session-{i}", i % 2 == 0 ? "order-even" : "order-odd")).ToList();

        // act
        await emulator.Transport.SendAsync(TransportAddress.Parse(new Uri(this.Address("sessions") + "?sessions=true")), emulator.Credentials, events, CloudTransportTestHelper.Headers);
        var (consumed, _, _) = await CloudTransportTestHelper.ConsumeAsync(emulator.Transport, this.Address("sessions") + "?sessions=true", emulator.Credentials, 10);

        // assert
        foreach (var session in new[] { "order-even", "order-odd" }) Assert.Equal(events.Where(e => e.Subject == session).Select(e => e.Id), consumed.Where(e => e.Subject == session).Select(e => e.Id));
    }

    [Fact]
    public async Task Cloud_Events_Sent_To_A_Topic_Should_Be_Consumed_From_Its_Subscriptions()
    {
        // act
        await emulator.Transport.SendAsync(TransportAddress.Parse(new Uri(this.Address("events"))), emulator.Credentials, [CloudTransportTestHelper.Event("topic-1", "order-1")], CloudTransportTestHelper.Headers);
        var (consumed, _, _) = await CloudTransportTestHelper.ConsumeAsync(emulator.Transport, this.Address("events") + "?subscription=gateway", emulator.Credentials, 1);

        // assert
        Assert.Equal("topic-1", Assert.Single(consumed).Id);
    }

    [Fact]
    public async Task A_Connection_String_Of_Another_Namespace_Should_Be_Refused()
    {
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => emulator.Transport.SendAsync(TransportAddress.Parse(new Uri("servicebus://other.servicebus.windows.net/orders")), emulator.Credentials, [CloudTransportTestHelper.Event("other-1", "order-1")], CloudTransportTestHelper.Headers));
        Assert.Contains("not to 'other.servicebus.windows.net'", ex.Message);
    }

}
