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
using CloudStreams.Core.Transports;
using CloudStreams.Core.Transports.Authentication;
using CloudStreams.Core.Transports.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using System.Collections.Concurrent;
using System.Text;
using System.Text.Json.Nodes;
using Xunit;

namespace CloudStreams.IntegrationTests.Cases;

/// <summary>
/// Covers how PostgreSQL feeds behave when several consumers compete for them, and when a consumer fails, against a real PostgreSQL server
/// </summary>
[Collection(CloudStreamsCollection.Name)]
public sealed class PostgresTransportTests(CloudStreamsFixture fixture)
{

    static readonly TimeSpan Timeout = TimeSpan.FromSeconds(60);

    PostgresTransport Transport() => new(NullLogger<PostgresTransport>.Instance) { StandbyInterval = TimeSpan.FromMilliseconds(250), PollingInterval = TimeSpan.FromMilliseconds(100) };

    TransportCredentials Credentials()
    {
        var builder = new NpgsqlConnectionStringBuilder(fixture.PostgresConnectionString);
        return TransportCredentials.Basic(builder.Username!, builder.Password!);
    }

    TransportAddress Address(string query) => TransportAddress.Parse(new Uri($"postgres://{fixture.PostgresServer}/orders?{query}"), true);

    async Task ExecuteAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(fixture.PostgresConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    static async Task WaitUntilAsync(Func<bool> condition, string description)
    {
        var deadline = DateTime.UtcNow + Timeout;
        while (!condition())
        {
            if (DateTime.UtcNow > deadline) throw new TimeoutException($"Timed out waiting until {description}");
            await Task.Delay(100);
        }
    }

    static string Id() => $"pg_{Guid.NewGuid():N}"[..24];

    static string Event(string id) => $$"""{"specversion":"1.0","id":"{{id}}","source":"https://e2e.cloud-streams.io/pg","type":"io.cloudstreams.e2e"}""";

    [Fact]
    public async Task Only_One_Consumer_Should_Consume_An_Outbox_And_Another_Should_Take_Over_When_It_Stops()
    {
        // arrange
        var table = Id();
        await ExecuteAsync($"CREATE TABLE {table} (id bigserial PRIMARY KEY, event jsonb NOT NULL)");
        var consumed = new ConcurrentQueue<(string Consumer, string Id)>();
        Func<TransportMessage, CancellationToken, Task<bool>> Handler(string consumer) => (message, _) =>
        {
            consumed.Enqueue((consumer, JsonNode.Parse(Encoding.UTF8.GetString(message.Body.Span))!["id"]!.GetValue<string>()));
            return Task.FromResult(true);
        };
        using var first = new CancellationTokenSource();
        using var second = new CancellationTokenSource();
        var address = Address($"outbox={table}");
        var firstConsumer = Transport().ConsumeAsync(address, Credentials(), "gateway", "feed", Handler("first"), first.Token);
        await ExecuteAsync($"INSERT INTO {table} (event) VALUES ('{Event("1")}')");
        await WaitUntilAsync(() => consumed.Count == 1, "the first consumer consumes the outbox");
        var secondConsumer = Transport().ConsumeAsync(address, Credentials(), "gateway", "feed", Handler("second"), second.Token);

        // act - the second consumer stands by while the first one holds the lock, and takes over once it stops
        await ExecuteAsync($"INSERT INTO {table} (event) VALUES ('{Event("2")}')");
        await WaitUntilAsync(() => consumed.Count == 2, "the second event is consumed");
        await first.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => firstConsumer);
        await ExecuteAsync($"INSERT INTO {table} (event) VALUES ('{Event("3")}')");
        await WaitUntilAsync(() => consumed.Count == 3, "the third event is consumed");
        await second.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => secondConsumer);

        // assert
        Assert.Equal([("first", "1"), ("first", "2"), ("second", "3")], consumed);
    }

    [Fact]
    public async Task A_Transaction_Whose_Changes_Could_Not_All_Be_Stored_Should_Be_Captured_Again_With_The_Same_Ids()
    {
        // arrange - the handler refuses the second change of the transaction once
        var table = Id();
        var slot = $"slot_{table}";
        await ExecuteAsync($"CREATE TABLE {table} (id integer PRIMARY KEY)");
        await ExecuteAsync($"CREATE PUBLICATION {table} FOR TABLE {table}");
        var consumed = new ConcurrentQueue<string>();
        var refused = false;
        Task<bool> Handle(TransportMessage message, CancellationToken _)
        {
            var e = JsonNode.Parse(Encoding.UTF8.GetString(message.Body.Span))!;
            if (!refused && e["subject"]!.GetValue<string>() == "2")
            {
                refused = true;
                return Task.FromResult(false);
            }
            consumed.Enqueue($"{e["id"]!.GetValue<string>()}={e["subject"]!.GetValue<string>()}");
            return Task.FromResult(true);
        }
        var address = Address($"publication={table}&slot={slot}");
        using var cancellation = new CancellationTokenSource(Timeout);
        // the slot is created by the first consumption, which captures nothing yet
        using (var warmUp = CancellationTokenSource.CreateLinkedTokenSource(cancellation.Token))
        {
            var consuming = Transport().ConsumeAsync(address, Credentials(), "gateway", "feed", Handle, warmUp.Token);
            await Task.Delay(2000);
            await warmUp.CancelAsync();
            try { await consuming; } catch (OperationCanceledException) { }
        }

        try
        {
            // act - a transaction of two changes, the second of which is refused: the consumption fails, and is started again, as the gateway does
            await ExecuteAsync($"INSERT INTO {table} VALUES (1), (2)");
            var failed = await Record.ExceptionAsync(() => Transport().ConsumeAsync(address, Credentials(), "gateway", "feed", Handle, cancellation.Token));
            using var resumed = CancellationTokenSource.CreateLinkedTokenSource(cancellation.Token);
            var resuming = Transport().ConsumeAsync(address, Credentials(), "gateway", "feed", Handle, resumed.Token);
            await WaitUntilAsync(() => consumed.Count == 3, "the transaction is captured again");
            await resumed.CancelAsync();
            try { await resuming; } catch (OperationCanceledException) { }

            // assert - the first change is captured twice, with the same id, which the gateway's deduplication drops
            Assert.IsType<InvalidOperationException>(failed);
            var changes = consumed.ToList();
            Assert.Equal(changes[0], changes[1]);
            Assert.EndsWith("=1", changes[0]);
            Assert.EndsWith("=2", changes[2]);
        }
        finally
        {
            await ExecuteAsync($"SELECT pg_drop_replication_slot('{slot}')");
        }
    }

}
