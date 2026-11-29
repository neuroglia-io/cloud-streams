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
using StackExchange.Redis;
using Xunit;
using Xunit.Abstractions;

namespace CloudStreams.IntegrationTests.Cases;

/// <summary>
/// Verifies, end to end, that the replicas of a broker share its subscriptions, so that a replica that is added, e.g. by an autoscaler, takes over its share of them
/// </summary>
[Collection(CloudStreamsCollection.Name)]
public sealed class BrokerScalingTests(CloudStreamsFixture fixture, ITestOutputHelper output)
    : IAsyncLifetime
{

    // the broker runs the subscriptions of its own namespace only, which no other test uses (see #215)
    const string Namespace = "scale-out";
    const string Broker = "broker-scale-out";
    const int SubscriptionCount = 4;

    // the prefix of the Redis keys of the leases on subscriptions, see RedisSubscriptionLeaseManager.KeyPrefix
    const string LeaseKeyPrefix = "cloud-streams:leases:subscriptions:";

    static readonly TimeSpan Timeout = TimeSpan.FromSeconds(90);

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

    [Fact]
    public async Task The_Replicas_Of_A_Broker_Should_Share_Its_Subscriptions()
    {
        // arrange
        using var first = await fixture.StartBrokerAsync(Broker, Namespace);
        var endpoint = fixture.Subscriber.Register("scale-out");
        var names = Enumerable.Range(0, SubscriptionCount).Select(i => $"scale-out-{i}").ToList();
        foreach (var name in names)
        {
            var spec = new SubscriptionSpec() { Partition = new(CloudEventPartitionType.BySource, "https://e2e.cloud-streams.io/scale-out"), Subscriber = new() { Endpoint = endpoint.Uri } };
            await fixture.Api.Resources.Subscriptions.CreateAsync(new Subscription() { Metadata = new() { Name = name, Namespace = Namespace }, Spec = spec });
        }
        await using var redis = await ConnectionMultiplexer.ConnectAsync(fixture.RedisConnectionString);
        try
        {
            // act & assert: the only replica handles every subscription
            var owners = await WaitForOwnersAsync(redis, names, o => o.Distinct().Count() == 1);
            var survivor = owners[0];

            // act & assert: a second replica takes over half of them
            using (var second = await fixture.StartBrokerAsync(Broker, Namespace))
            {
                await WaitForOwnersAsync(redis, names, o => o.GroupBy(owner => owner).Select(g => g.Count()).Order().SequenceEqual([SubscriptionCount / 2, SubscriptionCount / 2]));
            }

            // act & assert: once the second replica dies, and its leases expire, the first takes its subscriptions back
            await WaitForOwnersAsync(redis, names, o => o.All(owner => owner == survivor));
        }
        finally
        {
            foreach (var name in names) await fixture.Api.Resources.Subscriptions.DeleteAsync(name, Namespace);
        }
    }

    /// <summary>
    /// Waits until the owners of the leases on the specified subscriptions match the specified condition
    /// </summary>
    /// <param name="redis">The connection to the Redis that holds the leases</param>
    /// <param name="names">The names of the subscriptions</param>
    /// <param name="condition">The condition the owners of the leases, one per subscription, must match</param>
    /// <returns>The owner of the lease on each subscription</returns>
    async Task<IReadOnlyList<string>> WaitForOwnersAsync(IConnectionMultiplexer redis, IReadOnlyList<string> names, Func<IReadOnlyList<string>, bool> condition)
    {
        var deadline = DateTime.UtcNow + Timeout;
        IReadOnlyList<string?> owners = [];
        while (DateTime.UtcNow < deadline)
        {
            var values = await redis.GetDatabase().StringGetAsync([.. names.Select(n => (RedisKey)$"{LeaseKeyPrefix}{Namespace}.{n}")]);
            owners = [.. values.Select(v => v.HasValue ? v.ToString() : null)];
            if (owners.All(o => o != null) && condition([.. owners.Select(o => o!)])) return [.. owners.Select(o => o!)];
            await Task.Delay(500);
        }
        throw new TimeoutException($"The leases on the subscriptions did not match the expected owners within {Timeout}: {string.Join(", ", owners.Select((o, i) => $"{names[i]}={o ?? "none"}"))}");
    }

}
