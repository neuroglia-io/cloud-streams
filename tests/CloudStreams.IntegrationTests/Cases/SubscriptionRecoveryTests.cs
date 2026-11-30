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
using Neuroglia.Data.Infrastructure.ResourceOriented;
using Neuroglia.Eventing.CloudEvents;
using System.Globalization;
using System.Net;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using Xunit;
using Xunit.Abstractions;

namespace CloudStreams.IntegrationTests.Cases;

/// <summary>
/// Verifies, end to end, how operators recover subscriptions: replaying them from a point in time, and dead-lettering the events they fail to deliver (#207, #211)
/// </summary>
[Collection(CloudStreamsCollection.Name)]
public sealed class SubscriptionRecoveryTests(CloudStreamsFixture fixture, ITestOutputHelper output)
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

    async Task PublishAsync(Uri source, params string[] ids)
    {
        foreach (var id in ids)
        {
            var json = $"{{\"specversion\":\"1.0\",\"id\":\"{id}\",\"source\":\"{source}\",\"type\":\"io.cloud-streams.e2e.v1\",\"data\":{{\"id\":\"{id}\"}}}}";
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

    /// <summary>
    /// Publishes 3 events, then 3 more, and returns a time between the two batches
    /// </summary>
    async Task<DateTimeOffset> PublishTwoBatchesAsync(Uri source)
    {
        await PublishAsync(source, "before-0", "before-1", "before-2");
        // the store's clock may differ from the test's slightly: the time between the batches is taken well after the first one, and well before the second one
        await Task.Delay(1500);
        var between = DateTimeOffset.UtcNow;
        await Task.Delay(1500);
        await PublishAsync(source, "after-0", "after-1", "after-2");
        await fixture.WaitForPartitionAsync(CloudEventPartitionType.BySource, source.OriginalString, 6);
        return between;
    }

    [Fact]
    public async Task The_Events_Api_Should_Take_The_Namespace_From_Its_Path_Only()
    {
        // act
        using var namespaced = await fixture.Gateway.GetAsync("api/resources/v1/namespaces/default/cloudevents/stream");
        using var whole = await fixture.Gateway.GetAsync("api/resources/v1/cloudevents/stream");
        using var queried = await fixture.Gateway.GetAsync("api/resources/v1/cloudevents/stream?namespace=default");
        using var removed = await fixture.Gateway.GetAsync("api/core/v1/cloud-events/stream");
        using var openApi = await fixture.Gateway.GetAsync("api/v1/doc/oas.json");

        // assert - a namespace named by the query would be authorized for that namespace, and answered with the whole stream
        Assert.Equal(HttpStatusCode.OK, namespaced.StatusCode);
        Assert.Equal(HttpStatusCode.OK, whole.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, queried.StatusCode);
        Assert.Contains("namespace-in-query", await queried.Content.ReadAsStringAsync());
        // a path of the API that serves nothing is not answered with the dashboard's page, while the OpenAPI document still is served
        Assert.Equal(HttpStatusCode.NotFound, removed.StatusCode);
        Assert.Contains("problems/not-found", await removed.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.OK, openApi.StatusCode);
    }

    [Fact]
    public async Task The_Stream_Should_Be_Readable_From_A_Point_In_Time()
    {
        // arrange
        var between = await PublishTwoBatchesAsync(Source());
        var time = Uri.EscapeDataString(between.ToString("O", CultureInfo.InvariantCulture));
        var partition = $"partition.type=by-source&partition.id={Uri.EscapeDataString(Source().OriginalString)}";

        // act
        using var forwards = await fixture.Gateway.GetAsync($"api/resources/v1/cloudevents/stream/read?{partition}&time={time}&direction=forwards");
        using var backwards = await fixture.Gateway.GetAsync($"api/resources/v1/cloudevents/stream/read?{partition}&time={time}&direction=backwards");
        using var both = await fixture.Gateway.GetAsync($"api/resources/v1/cloudevents/stream/read?{partition}&time={time}&offset=0");

        // assert
        Assert.Equal(HttpStatusCode.OK, forwards.StatusCode);
        Assert.Equal(["after-0", "after-1", "after-2"], JsonSerializer.Deserialize<JsonElement[]>(await forwards.Content.ReadAsStringAsync())!.Select(e => e.GetProperty("id").GetString()));
        Assert.Equal(["before-2", "before-1", "before-0"], JsonSerializer.Deserialize<JsonElement[]>(await backwards.Content.ReadAsStringAsync())!.Select(e => e.GetProperty("id").GetString()));
        Assert.Equal(HttpStatusCode.BadRequest, both.StatusCode);
    }

    [Fact]
    public async Task A_Subscription_Should_Be_Replayable_From_A_Point_In_Time()
    {
        // arrange
        var between = await PublishTwoBatchesAsync(Source());
        var endpoint = fixture.Subscriber.Register(Name());
        await SubscribeAsync(Name(), Source(), endpoint);
        await endpoint.WaitForAsync(6);

        // act
        var replayed = await fixture.Api.Resources.Subscriptions.ReplayAsync(Name(), between);

        // assert - the offset of the first event recorded after the time, in the partition the subscription consumes
        Assert.Equal(3, replayed.Spec.Stream!.Offset);
        var deliveries = await endpoint.WaitForAsync(9);
        Assert.Equal(["after-0", "after-1", "after-2"], deliveries.Skip(6).Select(d => d.Id));
    }

    [Fact]
    public async Task Events_That_Cannot_Be_Delivered_Should_Be_Dead_Lettered_And_Redeliverable()
    {
        // arrange - the subscriber refuses 'poison' until it is fixed
        var fixedSubscriber = false;
        var endpoint = fixture.Subscriber.Register(Name(), d => d.Id == "poison" && !Volatile.Read(ref fixedSubscriber) ? 400 : 200);
        await SubscribeAsync(Name(), Source(), endpoint, spec =>
        {
            spec.Subscriber.RetryPolicy = new() { MaxAttempts = 0, BackoffDuration = RetryBackoffDuration.Constant(Duration.FromSeconds(0)) };
            spec.DeadLetter = new();
        });

        // act
        await PublishAsync(Source(), "event-0", "poison", "event-2");

        // assert - the subscription carries on after the poison event, which is set aside
        var deliveries = await endpoint.WaitForAsync(3);
        Assert.Equal(["event-0", "poison", "event-2"], deliveries.Select(d => d.Id));
        var deadLetters = await WaitForDeadLettersAsync(Name(), 1);
        var deadLetter = Assert.Single(deadLetters);
        Assert.Equal("poison", deadLetter.Event.Id);
        Assert.Equal(1ul, deadLetter.EventOffset);
        Assert.Contains("BadRequest", deadLetter.Reason.Detail);
        var subscription = await fixture.Api.Resources.Subscriptions.GetAsync(Name());
        Assert.Null(subscription.Status?.Stream?.Fault);

        // act - the subscriber refuses the redelivery, then accepts it once fixed
        var refused = await Assert.ThrowsAsync<ProblemDetailsException>(() => fixture.Api.Resources.Subscriptions.RedeliverDeadLetterAsync(Name(), deadLetter.Offset));
        Volatile.Write(ref fixedSubscriber, true);
        var redelivery = await fixture.Api.Resources.Subscriptions.RedeliverDeadLetterAsync(Name(), deadLetter.Offset);
        var missing = await Assert.ThrowsAsync<ProblemDetailsException>(() => fixture.Api.Resources.Subscriptions.RedeliverDeadLetterAsync(Name(), 42));

        // assert
        Assert.Equal((int)HttpStatusCode.BadGateway, refused.Problem.Status);
        Assert.Equal(200, redelivery.Status);
        Assert.Equal("poison", endpoint.Deliveries[^1].Id);
        Assert.Equal((int)HttpStatusCode.NotFound, missing.Problem.Status);
    }

    [Fact]
    public async Task The_Event_That_Faulted_A_Subscription_Should_Be_Skippable()
    {
        // arrange - without a dead-letter policy, the poison event faults the subscription
        var endpoint = fixture.Subscriber.Register(Name(), d => d.Id == "poison" ? 400 : 200);
        await SubscribeAsync(Name(), Source(), endpoint, spec => spec.Subscriber.RetryPolicy = new() { MaxAttempts = 0, BackoffDuration = RetryBackoffDuration.Constant(Duration.FromSeconds(0)) });
        await PublishAsync(Source(), "event-0", "poison", "event-2");
        var faulted = await WaitForSubscriptionAsync(Name(), s => s.Status?.Stream?.Fault != null);
        Assert.Equal(1ul, faulted.Status!.Stream!.FaultedOffset);

        // act
        var stale = await Assert.ThrowsAsync<ProblemDetailsException>(() => fixture.Api.Resources.Subscriptions.SkipAsync(Name(), 0));
        await fixture.Api.Resources.Subscriptions.SkipAsync(Name(), 1);

        // assert - delivery resumes after the poison event, which is not delivered again
        Assert.Equal((int)HttpStatusCode.Conflict, stale.Problem.Status);
        var deliveries = await endpoint.WaitForAsync(3);
        Assert.Equal(["event-0", "poison", "event-2"], deliveries.Select(d => d.Id));
        var skipped = await WaitForSubscriptionAsync(Name(), s => s.Status?.Stream is { Fault: null, AckedOffset: 3 });
        Assert.Null(skipped.Status!.Stream!.FaultedOffset);
    }

    [Fact]
    public async Task Recorded_Events_Should_Be_Described_By_Activity_Partitions_And_Tests()
    {
        // arrange
        await PublishAsync(Source(), "event-0", "event-1", "event-2");

        // act
        var activity = await fixture.Api.CloudEvents.Stream.GetStreamActivityAsync(TimeSpan.FromHours(1), 6, 1000);
        var partitions = await fixture.Api.CloudEvents.Partitions.ListPartitionMetadataByTypeAsync(CloudEventPartitionType.BySource, Source().OriginalString);
        var test = await fixture.Api.Resources.Subscriptions.TestAsync(new()
        {
            Partition = new(CloudEventPartitionType.BySource, Source().OriginalString),
            Filter = new() { Type = CloudEventFilterType.Expression, Expression = "${ .data.id != \"event-1\" }" },
            Mutation = new() { Type = CloudEventMutationType.Expression, Expression = "${ . + { subject: \"tested\" } }" }
        });

        // assert
        Assert.True(activity.Buckets[^1].Count >= 3);
        Assert.Contains(activity.Sources, s => s.Value == Source().OriginalString && s.Count == 3);
        var partition = Assert.Single(partitions.Items);
        Assert.Equal(3ul, partition.Length);
        Assert.True(partition.LastEvent > DateTimeOffset.UtcNow.AddMinutes(-5));
        Assert.Equal([2ul, 1ul, 0ul], test.Items.Select(i => i.Offset!.Value));
        Assert.Equal([true, false, true], test.Items.Select(i => i.Matched));
        Assert.All(test.Items.Where(i => i.Matched), i => Assert.Equal("tested", i.Mutated!.Subject));
    }

    [Fact]
    public async Task An_Event_Should_Be_Traced_Through_The_Subscriptions_Of_Its_Namespace()
    {
        // arrange - one subscription per outcome
        var name = "trace";
        var delivered = fixture.Subscriber.Register($"{name}-delivered");
        var refusing = fixture.Subscriber.Register($"{name}-dead-lettered", d => d.Id == "trace-me" ? 400 : 200);
        var unused = fixture.Subscriber.Register($"{name}-unused");
        await SubscribeAsync($"{name}-delivered", Source(), delivered);
        await SubscribeAsync($"{name}-dead-lettered", Source(), refusing, spec =>
        {
            spec.Subscriber.RetryPolicy = new() { MaxAttempts = 0, BackoffDuration = RetryBackoffDuration.Constant(Duration.FromSeconds(0)) };
            spec.DeadLetter = new();
        });
        await SubscribeAsync($"{name}-filtered-out", Source(), unused, spec => spec.Filter = new() { Type = CloudEventFilterType.Attributes, Attributes = new Dictionary<string, string>() { ["type"] = "io.cloud-streams.e2e.other.v1" } });
        await SubscribeAsync($"{name}-pending", Source(), unused, spec => spec.Suspended = true);
        await SubscribeAsync($"{name}-not-selected", new Uri("https://elsewhere.cloud-streams.io"), unused);

        // act
        await PublishAsync(Source(), "before", "trace-me");
        await delivered.WaitForAsync(2);
        await WaitForDeadLettersAsync($"{name}-dead-lettered", 1);
        await WaitForSubscriptionAsync($"{name}-delivered", s => s.Status?.Stream?.AckedOffset == 2);
        await WaitForSubscriptionAsync($"{name}-dead-lettered", s => s.Status?.Stream?.AckedOffset == 2);
        var trace = await fixture.Api.CloudEvents.TraceAsync("trace-me", Source().OriginalString);
        var missing = await Assert.ThrowsAsync<ProblemDetailsException>(() => fixture.Api.CloudEvents.TraceAsync("trace-me", "https://unknown.cloud-streams.io"));

        // assert - the event is described as it was ingested
        Assert.Equal("trace-me", trace.Event.Id);
        Assert.Equal(Source(), trace.Event.Source);
        Assert.NotNull(trace.RecordedAt);
        Assert.Contains(trace.Partitions, p => p.Type == CloudEventPartitionType.BySource && p.Id == Source().OriginalString);
        // assert - and what happened to it for each subscription, which consume the partition of its source, where it is the second event
        var outcomes = trace.Subscriptions.Where(s => s.Name.StartsWith($"{name}-", StringComparison.Ordinal)).ToDictionary(s => s.Name);
        Assert.Equal(CloudEventDeliveryOutcome.Delivered, outcomes[$"{name}-delivered"].Outcome);
        Assert.Equal(1ul, outcomes[$"{name}-delivered"].Offset);
        Assert.Equal(CloudEventDeliveryOutcome.DeadLettered, outcomes[$"{name}-dead-lettered"].Outcome);
        Assert.Equal("trace-me", outcomes[$"{name}-dead-lettered"].DeadLetter!.Event.Id);
        Assert.Equal(CloudEventDeliveryOutcome.FilteredOut, outcomes[$"{name}-filtered-out"].Outcome);
        Assert.Equal(CloudEventDeliveryOutcome.Pending, outcomes[$"{name}-pending"].Outcome);
        Assert.True(outcomes[$"{name}-pending"].Suspended);
        Assert.Equal(1ul, outcomes[$"{name}-pending"].Ahead);
        Assert.Equal(CloudEventDeliveryOutcome.NotSelected, outcomes[$"{name}-not-selected"].Outcome);
        Assert.Null(outcomes[$"{name}-not-selected"].Offset);
        Assert.Equal((int)HttpStatusCode.NotFound, missing.Problem.Status);
    }

    async Task<Subscription> WaitForSubscriptionAsync(string name, Func<Subscription, bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (true)
        {
            var subscription = await fixture.Api.Resources.Subscriptions.GetAsync(name);
            if (condition(subscription)) return subscription;
            if (DateTime.UtcNow > deadline) throw new TimeoutException($"The subscription '{name}' did not reach the expected state in time");
            await Task.Delay(250);
        }
    }

    async Task<IReadOnlyList<DeadLetter>> WaitForDeadLettersAsync(string name, int count)
    {
        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (true)
        {
            var deadLetters = await fixture.Api.Resources.Subscriptions.GetDeadLettersAsync(name);
            if (deadLetters.Count >= count || DateTime.UtcNow > deadline) return deadLetters;
            await Task.Delay(250);
        }
    }

}
