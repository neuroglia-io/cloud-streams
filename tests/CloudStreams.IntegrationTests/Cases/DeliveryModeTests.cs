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

using CloudStreams.Core;
using CloudStreams.Core.Resources;
using Neuroglia;
using Neuroglia.Data;
using Neuroglia.Data.Infrastructure.ResourceOriented;
using Neuroglia.Eventing.CloudEvents;
using System.Net;
using System.Runtime.CompilerServices;
using System.Text;
using Xunit;
using Xunit.Abstractions;

namespace CloudStreams.IntegrationTests.Cases;

/// <summary>
/// Verifies, end to end, the delivery of cloud events in batches, and in parallel in order per key (#212)
/// </summary>
[Collection(CloudStreamsCollection.Name)]
public sealed class DeliveryModeTests(CloudStreamsFixture fixture, ITestOutputHelper output)
    : IAsyncLifetime
{

    static Uri Source([CallerMemberName] string test = "") => new($"https://e2e.cloud-streams.io/{test.ToLowerInvariant()}");

    static string Name([CallerMemberName] string test = "") => test.ToLowerInvariant().Replace('_', '-');

    IReadOnlyList<int>? _logs;

    public Task InitializeAsync()
    {
        this._logs = fixture.CheckpointLogs();
        return Task.CompletedTask;
    }

    public Task DisposeAsync()
    {
        output.WriteLine(fixture.GetLogs(this._logs));
        return Task.CompletedTask;
    }

    async Task PublishAsync(Uri source, IEnumerable<(string Id, string? Subject)> events)
    {
        foreach (var (id, subject) in events)
        {
            var json = $"{{\"specversion\":\"1.0\",\"id\":\"{id}\",\"source\":\"{source}\",\"type\":\"io.cloud-streams.e2e.v1\"{(subject == null ? "" : $",\"subject\":\"{subject}\"")},\"data\":{{\"id\":\"{id}\"}}}}";
            using var response = await fixture.Gateway.PostAsync("api/events/pub", new StringContent(json, Encoding.UTF8, CloudEventContentType.Json));
            Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        }
    }

    async Task<Subscription> SubscribeAsync(string name, Uri source, TestSubscriber.Endpoint endpoint, Action<SubscriptionSpec>? configure = null)
    {
        var spec = new SubscriptionSpec() { Partition = new(CloudEventPartitionType.BySource, source.OriginalString), Subscriber = new() { Endpoint = endpoint.Uri }, Stream = new() { Offset = 0 } };
        configure?.Invoke(spec);
        return await fixture.Api.Resources.Subscriptions.CreateAsync(new Subscription() { Metadata = new() { Name = name }, Spec = spec });
    }

    async Task WaitForAckedOffsetAsync(string name, ulong offset)
    {
        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (true)
        {
            var subscription = await fixture.Api.Resources.Subscriptions.GetAsync(name);
            if (subscription.Status?.Stream?.AckedOffset == offset) return;
            if (DateTime.UtcNow > deadline) throw new TimeoutException($"The acknowledged offset of subscription '{name}' did not reach {offset}: {Neuroglia.Serialization.Json.JsonSerializer.Default.SerializeToText(subscription.Status)}");
            await Task.Delay(250);
        }
    }

    [Fact]
    public async Task Events_Should_Be_Delivered_In_Batches()
    {
        // arrange
        var endpoint = fixture.Subscriber.Register(Name());
        await SubscribeAsync(Name(), Source(), endpoint, spec => spec.Subscriber.Batch = new() { MaxSize = 3 });
        string[] ids = [.. Enumerable.Range(0, 7).Select(i => $"event-{i}")];

        // act
        await PublishAsync(Source(), ids.Select(id => (id, (string?)null)));

        // assert
        var deliveries = await endpoint.WaitForAsync(7);
        Assert.Equal(ids, deliveries.Select(d => d.Id));
        Assert.All(deliveries, d => Assert.True(d.Batched));
        await WaitForAckedOffsetAsync(Name(), 7);
    }

    [Fact]
    public async Task Events_Should_Be_Delivered_In_Order_Per_Key()
    {
        // arrange
        var endpoint = fixture.Subscriber.Register(Name());
        await SubscribeAsync(Name(), Source(), endpoint, spec => spec.Subscriber.Ordering = new() { Key = CloudEventAttributes.Subject, MaxConcurrency = 4 });
        (string Id, string? Subject)[] events = [.. Enumerable.Range(0, 12).Select(i => ($"event-{i}", (string?)$"order-{i % 3}"))];

        // act
        await PublishAsync(Source(), events);

        // assert - every event is delivered once, and the events of each order in the order they were published
        var deliveries = await endpoint.WaitForAsync(12);
        Assert.Equal(events.Select(e => e.Id).Order(), deliveries.Select(d => d.Id).Order());
        foreach (var key in events.Select(e => e.Subject).Distinct())
            Assert.Equal(events.Where(e => e.Subject == key).Select(e => e.Id), deliveries.Where(d => d.Event.GetProperty("subject").GetString() == key).Select(d => d.Id));
        await WaitForAckedOffsetAsync(Name(), 12);
    }

    [Fact]
    public async Task A_Subscription_Should_Switch_To_Batches_Without_Losing_Or_Repeating_Events()
    {
        // arrange
        var endpoint = fixture.Subscriber.Register(Name());
        await SubscribeAsync(Name(), Source(), endpoint);
        await PublishAsync(Source(), [("before-0", null), ("before-1", null)]);
        await endpoint.WaitForAsync(2);
        await WaitForAckedOffsetAsync(Name(), 2);

        // act
        await fixture.Api.Resources.Subscriptions.PatchAsync(new Patch(PatchType.JsonMergePatch, new { spec = new { subscriber = new { batch = new { maxSize = 10 } } } }), Name());
        await Task.Delay(1000);
        await PublishAsync(Source(), [("after-0", null), ("after-1", null), ("after-2", null)]);

        // assert
        var deliveries = await endpoint.WaitForAsync(5);
        await WaitForAckedOffsetAsync(Name(), 5);
        await Task.Delay(500);
        Assert.Equal(["before-0", "before-1", "after-0", "after-1", "after-2"], endpoint.Deliveries.Select(d => d.Id));
        Assert.All(endpoint.Deliveries.Skip(2), d => Assert.True(d.Batched));
    }

    [Fact]
    public async Task A_Key_Whose_Delivery_Is_Retried_Should_Not_Hold_Back_The_Other_Keys()
    {
        // arrange - the subscriber refuses the first two attempts at the first event, of key 'slow'. At most 4 events are in flight, so that the 12 events of key
        // 'fast' take several reads
        var attempts = 0;
        var endpoint = fixture.Subscriber.Register(Name(), d => d.Event.GetProperty("subject").GetString() == "slow" && Interlocked.Increment(ref attempts) <= 2 ? 503 : 200);
        await SubscribeAsync(Name(), Source(), endpoint, spec =>
        {
            spec.Subscriber.Ordering = new() { Key = CloudEventAttributes.Subject, MaxConcurrency = 2, MaxInFlight = 4 };
            spec.Subscriber.RetryPolicy = new() { MaxAttempts = 5, BackoffDuration = RetryBackoffDuration.Constant(Duration.FromSeconds(1)) };
        });
        (string Id, string? Subject)[] events = [("slow-0", "slow"), .. Enumerable.Range(0, 12).Select(i => ($"fast-{i}", (string?)"fast"))];

        // act
        await PublishAsync(Source(), events);

        // assert - every event of key 'fast' is delivered while the one of key 'slow' is retried, and the offset waits for it. The subscriber records every attempt,
        // the two it refused included
        var deliveries = await endpoint.WaitForAsync(15);
        Assert.Equal(events.Skip(1).Select(e => e.Id), deliveries.Where(d => d.Id != "slow-0").Select(d => d.Id));
        Assert.Equal(3, deliveries.Count(d => d.Id == "slow-0"));
        Assert.Equal("slow-0", deliveries[^1].Id);
        await WaitForAckedOffsetAsync(Name(), 13);
    }

    [Fact]
    public async Task Deliveries_To_An_Endpoint_That_Signs_Them_Should_Be_Verifiable()
    {
        // arrange - the signing secret is read from the environment of the broker
        var endpoint = fixture.Subscriber.Register(Name());
        await SubscribeAsync(Name(), Source(), endpoint, spec => spec.Subscriber.Endpoint = new(spec.Subscriber.Endpoint!.Uri) { Signing = new() { Use = new(CloudStreamsFixture.SigningSecretName) } });

        // act
        await PublishAsync(Source(), [("signed-0", null), ("signed-1", null)]);

        // assert - each delivery is signed over the bytes received, and identified by its subscription and offset
        var deliveries = await endpoint.WaitForAsync(2);
        var key = CloudStreams.Core.Transports.Authentication.WebhookSignature.DecodeSecret(CloudStreamsFixture.SigningSecret);
        for (var i = 0; i < deliveries.Count; i++)
        {
            var webhook = deliveries[i].Webhook!;
            Assert.Equal($"default/{Name()}/{i}", webhook.Id);
            Assert.True(CloudStreams.Core.Transports.Authentication.WebhookSignature.Verify([key], webhook.Id, webhook.Timestamp, webhook.Signature, webhook.Body, DateTimeOffset.UtcNow, out var reason), reason);
        }
    }

    [Fact]
    public async Task Only_The_Events_A_CloudEvents_Sql_Filter_Selects_Should_Be_Delivered()
    {
        // arrange - events without a subject fail the filter, unless it checks that they have one
        var endpoint = fixture.Subscriber.Register(Name());
        await SubscribeAsync(Name(), Source(), endpoint, spec => spec.Filter = new() { Type = CloudEventFilterType.Sql, Sql = "NOT EXISTS subject OR subject IN ('eu', 'uk')" });

        // act
        await PublishAsync(Source(), [("eu-0", "eu"), ("us-0", "us"), ("none-0", null), ("uk-0", "uk")]);

        // assert - the offset moves past the events filtered out
        var deliveries = await endpoint.WaitForAsync(3);
        Assert.Equal(["eu-0", "none-0", "uk-0"], deliveries.Select(d => d.Id));
        await WaitForAckedOffsetAsync(Name(), 4);
        Assert.Equal(3, endpoint.Deliveries.Count);
    }

    [Fact]
    public async Task A_Subscription_With_An_Invalid_CloudEvents_Sql_Filter_Should_Be_Refused()
    {
        // act
        var exception = await Assert.ThrowsAnyAsync<Exception>(() => SubscribeAsync(Name(), Source(), fixture.Subscriber.Register(Name()), spec => spec.Filter = new() { Type = CloudEventFilterType.Sql, Sql = "subject LIKE" }));

        // assert
        Assert.Contains("spec.filter.sql", exception.Message);
    }

}
