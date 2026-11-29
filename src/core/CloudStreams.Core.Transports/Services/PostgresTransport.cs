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

using CloudStreams.Core.Transports.Authentication;
using Neuroglia.Eventing.CloudEvents;
using Microsoft.Extensions.Logging;
using Npgsql;
using Npgsql.Replication;
using Npgsql.Replication.PgOutput;
using Npgsql.Replication.PgOutput.Messages;
using NpgsqlTypes;
using System.Collections.Concurrent;
using System.Diagnostics.Metrics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace CloudStreams.Core.Transports.Services;

/// <summary>
/// Represents the transport that gateways consume PostgreSQL databases with: the cloud events an application writes to a transactional outbox, or the changes of the
/// tables of a publication, captured through logical replication
/// </summary>
/// <param name="logger">The service used to perform logging</param>
/// <remarks>
/// <para>
/// An outbox is a table with an <c>id</c> column, which orders its rows, and an <c>event</c> column, which holds a cloud event in the structured content mode, as
/// <c>jsonb</c>, <c>json</c> or <c>text</c>. Its rows are consumed in order, and deleted once their cloud event has been stored, unless the <c>keep</c> parameter names
/// the column to set instead. Only the consumer that holds the outbox's advisory lock consumes it, so that its order is kept, and another one takes over when it stops.
/// </para>
/// <para>
/// Changes are captured with the built-in <c>pgoutput</c> plugin, through a replication slot, which is created if it does not exist. The position of the slot only
/// moves past a transaction once the cloud events of its changes have all been stored, so that a consumer that stops resumes where it left off. Their ids are derived
/// from the position of their transaction, so that the gateway's deduplication drops those consumed again. A slot only accepts one consumer at a time
/// </para>
/// </remarks>
public sealed class PostgresTransport(ILogger<PostgresTransport> logger)
    : ICloudEventFeedConsumer
{

    /// <summary>
    /// Gets the default amount of outbox rows read at once
    /// </summary>
    public const int DefaultBatchSize = 100;

    // the application sets its activity source when it starts: the meter falls back to the name of the assembly otherwise, e.g. in tests
    static readonly Meter Meter = new(CloudStreamsDefaults.Telemetry.ActivitySource?.Name ?? typeof(PostgresTransport).Assembly.GetName().Name!, CloudStreamsDefaults.Telemetry.ActivitySource?.Version);
    static readonly ConcurrentDictionary<string, long> Lags = new();
    static readonly ObservableGauge<long> LagGauge = Meter.CreateObservableGauge("cloud_streams_gateway_feed_replication_lag_bytes", ObserveLags, "By",
        "How far, in bytes of WAL, the replication slot of a PostgreSQL feed is behind its database");

    /// <summary>
    /// Gets how long a consumer that cannot take the outbox's lock or the slot waits before trying again
    /// </summary>
    public TimeSpan StandbyInterval { get; init; } = TimeSpan.FromSeconds(5);

    /// <summary>
    /// Gets how often an outbox is polled, when no notification wakes its consumer earlier
    /// </summary>
    public TimeSpan PollingInterval { get; init; } = TimeSpan.FromSeconds(1);

    /// <inheritdoc/>
    public IReadOnlyList<string> Schemes { get; } = [TransportSchemes.Postgres];

    /// <inheritdoc/>
    public Task ConsumeAsync(TransportAddress address, TransportCredentials? credentials, string group, string name, Func<TransportMessage, CancellationToken, Task<bool>> handler, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(address);
        ArgumentNullException.ThrowIfNull(handler);
        var connectionString = GetConnectionString(address, credentials);
        return address.GetParameter("outbox") is { } outbox
            ? this.ConsumeOutboxAsync(address, connectionString, outbox, group, handler, cancellationToken)
            : this.CaptureChangesAsync(address, connectionString, address.GetParameter("publication")!, address.GetParameter("slot") ?? GetSlotName(group, name), handler, cancellationToken);
    }

    /// <summary>
    /// Gets the connection string of the specified address
    /// </summary>
    /// <param name="address">The address of the database</param>
    /// <param name="credentials">The credentials to authenticate with, if any</param>
    /// <returns>The connection string of the database</returns>
    public static string GetConnectionString(TransportAddress address, TransportCredentials? credentials)
    {
        ArgumentNullException.ThrowIfNull(address);
        var builder = new NpgsqlConnectionStringBuilder()
        {
            Host = address.Uri.Host,
            Port = address.Uri.IsDefaultPort || address.Uri.Port < 0 ? 5432 : address.Uri.Port,
            Database = address.Path,
            ApplicationName = "cloud-streams",
            Pooling = false
        };
        if (credentials?.Username != null) builder.Username = credentials.Username;
        if (credentials?.Password != null) builder.Password = credentials.Password;
        if (address.GetParameter("sslmode") is { } sslMode) builder.SslMode = Enum.Parse<SslMode>(sslMode.Replace("-", string.Empty), true);
        return builder.ConnectionString;
    }

    /// <summary>
    /// Gets the name of the replication slot of the specified consumer, when its address does not set one
    /// </summary>
    /// <param name="group">The group of the consumer, i.e. its gateway</param>
    /// <param name="name">The name of the consumer, i.e. its feed</param>
    /// <returns>A replication slot name, made of lower-case letters, digits and underscores</returns>
    public static string GetSlotName(string group, string name)
    {
        var slot = new StringBuilder("cloudstreams_");
        foreach (var c in $"{group}_{name}".ToLowerInvariant()) slot.Append(char.IsAsciiLetterOrDigit(c) ? c : '_');
        return slot.Length > 63 ? slot.ToString(0, 63) : slot.ToString();
    }

    async Task ConsumeOutboxAsync(TransportAddress address, string connectionString, string table, string group, Func<TransportMessage, CancellationToken, Task<bool>> handler, CancellationToken cancellationToken)
    {
        var keep = address.GetParameter("keep");
        var notify = address.GetParameter("notify");
        var batch = int.TryParse(address.GetParameter("batch"), out var size) ? size : DefaultBatchSize;
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        // the lock is held by the session: it is released when the connection closes, which lets another consumer take over
        var lockKey = $"cloudstreams:{group}:{table}";
        var standby = false;
        while (true)
        {
            await using (var command = new NpgsqlCommand("SELECT pg_try_advisory_lock(hashtextextended(@key, 0))", connection))
            {
                command.Parameters.AddWithValue("key", lockKey);
                if ((bool)(await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false))!) break;
            }
            if (!standby) logger.LogInformation("Another consumer is consuming the outbox '{table}' of '{database}': standing by until it stops", table, address.Path);
            standby = true;
            await Task.Delay(this.StandbyInterval, cancellationToken).ConfigureAwait(false);
        }
        logger.LogInformation("Consuming the outbox '{table}' of '{database}'", table, address.Path);
        if (notify != null)
        {
            await using var listen = new NpgsqlCommand($"LISTEN {notify}", connection);
            await listen.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }
        // identifiers are validated by the address: they are made of letters, digits, underscores and a dot
        var select = $"SELECT id, event::text FROM {table}{(keep == null ? string.Empty : $" WHERE {keep} IS NULL")} ORDER BY id LIMIT {batch}";
        var acknowledge = keep == null ? $"DELETE FROM {table} WHERE id = @id" : $"UPDATE {table} SET {keep} = now() WHERE id = @id";
        while (!cancellationToken.IsCancellationRequested)
        {
            var rows = new List<(object Id, string Event)>(batch);
            await using (var command = new NpgsqlCommand(select, connection))
            await using (var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false))
            {
                while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false)) rows.Add((reader.GetValue(0), reader.IsDBNull(1) ? string.Empty : reader.GetString(1)));
            }
            foreach (var (id, e) in rows)
            {
                var message = new TransportMessage(CloudEventContentType.Json, [], Encoding.UTF8.GetBytes(e), $"the row {id} of the outbox '{table}'");
                // a cloud event that cannot be stored for now is consumed again, from the same row, so that the outbox's order is kept
                if (!await handler(message, cancellationToken).ConfigureAwait(false)) throw new InvalidOperationException($"The cloud event of the row {id} of the outbox '{table}' could not be stored, and will be consumed again");
                await using var command = new NpgsqlCommand(acknowledge, connection);
                command.Parameters.AddWithValue("id", id);
                await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            }
            if (rows.Count == batch) continue;
            if (notify == null) await Task.Delay(this.PollingInterval, cancellationToken).ConfigureAwait(false);
            // notifications wake the consumer as soon as rows are added, and it still polls, in case one is missed
            else await connection.WaitAsync(this.PollingInterval * 5, cancellationToken).ConfigureAwait(false);
        }
    }

    async Task CaptureChangesAsync(TransportAddress address, string connectionString, string publication, string slotName, Func<TransportMessage, CancellationToken, Task<bool>> handler, CancellationToken cancellationToken)
    {
        var source = $"postgres://{address.Uri.Host}{(address.Uri.IsDefaultPort || address.Uri.Port < 0 ? string.Empty : $":{address.Uri.Port}")}/{address.Path}";
        var prefix = address.GetParameter("typeprefix") ?? string.Empty;
        await using var connection = new LogicalReplicationConnection(connectionString);
        await connection.Open(cancellationToken).ConfigureAwait(false);
        try { await connection.CreatePgOutputReplicationSlot(slotName, slotSnapshotInitMode: LogicalSlotSnapshotInitMode.NoExport, cancellationToken: cancellationToken).ConfigureAwait(false); }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.DuplicateObject) { }
        using var monitoring = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var key = $"{source}#{slotName}";
        // the primary key identifies the rows: the replica identity may be all of their columns
        var keys = new Dictionary<uint, IReadOnlyList<string>>();
        async Task<IReadOnlyList<string>> KeyOfAsync(RelationMessage relation)
        {
            if (!keys.TryGetValue(relation.RelationId, out var columns)) keys[relation.RelationId] = columns = await GetPrimaryKeyAsync(connectionString, relation, cancellationToken).ConfigureAwait(false);
            return columns;
        }
        var monitor = this.MonitorLagAsync(connectionString, slotName, key, monitoring.Token);
        try
        {
            NpgsqlLogSequenceNumber transaction = default;
            DateTimeOffset? committedAt = null;
            uint xid = 0;
            var index = 0;
            var started = false;
            IAsyncEnumerable<PgOutputReplicationMessage> messages;
            try { messages = connection.StartReplication(new PgOutputReplicationSlot(slotName), new PgOutputReplicationOptions(publication, PgOutputProtocolVersion.V1), cancellationToken); }
            catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.ObjectInUse) { throw this.InUse(slotName, ex); }
            var enumerator = messages.GetAsyncEnumerator(cancellationToken);
            try
            {
                while (true)
                {
                    try { if (!await enumerator.MoveNextAsync().ConfigureAwait(false)) break; }
                    catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.ObjectInUse) { throw this.InUse(slotName, ex); }
                    if (!started)
                    {
                        logger.LogInformation("Capturing the changes of the publication '{publication}' of '{database}', with the replication slot '{slot}'", publication, address.Path, slotName);
                        started = true;
                    }
                    var message = enumerator.Current;
                    switch (message)
                    {
                        case BeginMessage begin:
                            transaction = begin.TransactionFinalLsn;
                            committedAt = new DateTimeOffset(DateTime.SpecifyKind(begin.TransactionCommitTimestamp, DateTimeKind.Utc));
                            xid = begin.TransactionXid;
                            index = 0;
                            break;
                        case InsertMessage insert:
                            await this.HandleChangeAsync(handler, source, prefix, "insert", insert.Relation, await KeyOfAsync(insert.Relation).ConfigureAwait(false), null, await ReadAsync(insert.Relation, insert.NewRow, cancellationToken).ConfigureAwait(false), transaction, index++, xid, committedAt, cancellationToken).ConfigureAwait(false);
                            break;
                        case UpdateMessage update:
                            var before = update switch
                            {
                                FullUpdateMessage full => await ReadAsync(update.Relation, full.OldRow, cancellationToken).ConfigureAwait(false),
                                IndexUpdateMessage indexed => await ReadAsync(update.Relation, indexed.Key, cancellationToken).ConfigureAwait(false),
                                _ => null
                            };
                            await this.HandleChangeAsync(handler, source, prefix, "update", update.Relation, await KeyOfAsync(update.Relation).ConfigureAwait(false), before, await ReadAsync(update.Relation, update.NewRow, cancellationToken).ConfigureAwait(false), transaction, index++, xid, committedAt, cancellationToken).ConfigureAwait(false);
                            break;
                        case DeleteMessage delete:
                            var deleted = delete switch
                            {
                                FullDeleteMessage full => await ReadAsync(delete.Relation, full.OldRow, cancellationToken).ConfigureAwait(false),
                                KeyDeleteMessage keyed => await ReadAsync(delete.Relation, keyed.Key, cancellationToken).ConfigureAwait(false),
                                _ => null
                            };
                            await this.HandleChangeAsync(handler, source, prefix, "delete", delete.Relation, await KeyOfAsync(delete.Relation).ConfigureAwait(false), deleted, null, transaction, index++, xid, committedAt, cancellationToken).ConfigureAwait(false);
                            break;
                        case TruncateMessage truncate:
                            logger.LogWarning("Ignored the truncation of {tables} by the publication '{publication}' of '{database}': truncations are not captured", string.Join(", ", truncate.Relations.Select(r => $"{r.Namespace}.{r.RelationName}")), publication, address.Path);
                            break;
                        case CommitMessage commit:
                            // the slot only moves past a transaction once the cloud events of all its changes have been stored
                            connection.SetReplicationStatus(commit.TransactionEndLsn);
                            await connection.SendStatusUpdate(cancellationToken).ConfigureAwait(false);
                            break;
                    }
                }
            }
            finally { await enumerator.DisposeAsync().ConfigureAwait(false); }
        }
        finally
        {
            await monitoring.CancelAsync().ConfigureAwait(false);
            try { await monitor.ConfigureAwait(false); } catch (OperationCanceledException) { }
            Lags.TryRemove(key, out _);
        }
    }

    Exception InUse(string slot, Exception inner)
    {
        logger.LogInformation("The replication slot '{slot}' is used by another consumer: standing by until it stops", slot);
        return new InvalidOperationException($"The replication slot '{slot}' is used by another consumer", inner);
    }

    async Task HandleChangeAsync(Func<TransportMessage, CancellationToken, Task<bool>> handler, string source, string prefix, string operation, RelationMessage relation, IReadOnlyList<string> keyColumns, JsonObject? before, JsonObject? after,
        NpgsqlLogSequenceNumber transaction, int index, uint xid, DateTimeOffset? committedAt, CancellationToken cancellationToken)
    {
        var table = $"{relation.Namespace}.{relation.RelationName}";
        var row = after ?? before;
        JsonObject? key = null;
        if (row != null && keyColumns.Count > 0)
        {
            key = [];
            foreach (var column in keyColumns) key[column] = row[column]?.DeepClone();
        }
        // a key tuple only holds the columns of the replica identity: the others are not known, rather than null
        var identity = relation.Columns.Where(c => c.Flags.HasFlag(RelationMessage.Column.ColumnFlags.PartOfKey)).Select(c => c.ColumnName).ToHashSet();
        if (before != null && relation.ReplicaIdentity != RelationMessage.ReplicaIdentitySetting.AllColumns && identity.Count > 0)
        {
            foreach (var column in before.Select(p => p.Key).Where(c => !identity.Contains(c)).ToList()) before.Remove(column);
        }
        var e = new JsonObject()
        {
            ["specversion"] = "1.0",
            ["id"] = $"{transaction}/{index.ToString(CultureInfo.InvariantCulture)}",
            ["source"] = source,
            ["type"] = $"{prefix}{table}.{operation}",
            ["datacontenttype"] = "application/json",
            ["pglsn"] = transaction.ToString(),
            ["pgtable"] = table,
            ["pgoperation"] = operation
        };
        if (key != null) e["subject"] = string.Join(',', key.Select(k => k.Value is JsonValue value && value.TryGetValue<string>(out var text) ? text : k.Value?.ToJsonString() ?? string.Empty));
        if (committedAt.HasValue) e["time"] = committedAt.Value.ToString("O", CultureInfo.InvariantCulture);
        if (xid != 0) e["pgxid"] = xid.ToString(CultureInfo.InvariantCulture);
        e["data"] = new JsonObject()
        {
            ["operation"] = operation,
            ["schema"] = relation.Namespace,
            ["table"] = relation.RelationName,
            ["key"] = key,
            ["before"] = before,
            ["after"] = after
        };
        var message = new TransportMessage(CloudEventContentType.Json, [], Encoding.UTF8.GetBytes(e.ToJsonString()), $"the {operation} of {table} at {transaction}");
        if (!await handler(message, cancellationToken).ConfigureAwait(false)) throw new InvalidOperationException($"The cloud event of {message.Description} could not be stored: the transaction will be captured again");
    }

    /// <summary>
    /// Gets the columns of the primary key of the specified table, or the columns of its replica identity if it has none, unless that identity is all of its columns
    /// </summary>
    static async Task<IReadOnlyList<string>> GetPrimaryKeyAsync(string connectionString, RelationMessage relation, CancellationToken cancellationToken)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = new NpgsqlCommand("SELECT a.attname FROM pg_index i JOIN pg_attribute a ON a.attrelid = i.indrelid AND a.attnum = ANY(i.indkey) WHERE i.indrelid = @relation AND i.indisprimary ORDER BY array_position(i.indkey, a.attnum)", connection);
        command.Parameters.AddWithValue("relation", NpgsqlDbType.Oid, relation.RelationId);
        var columns = new List<string>();
        await using (var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false))
        {
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false)) columns.Add(reader.GetString(0));
        }
        if (columns.Count > 0 || relation.ReplicaIdentity == RelationMessage.ReplicaIdentitySetting.AllColumns) return columns;
        return [.. relation.Columns.Where(c => c.Flags.HasFlag(RelationMessage.Column.ColumnFlags.PartOfKey)).Select(c => c.ColumnName)];
    }

    /// <summary>
    /// Reads the specified tuple into a JSON object, whose properties are its columns: numbers, booleans and JSON keep their type, and anything else is a string.
    /// Unchanged TOAST values, which logical replication does not send, are left out
    /// </summary>
    static async Task<JsonObject?> ReadAsync(RelationMessage relation, ReplicationTuple? tuple, CancellationToken cancellationToken)
    {
        if (tuple == null) return null;
        var row = new JsonObject();
        var index = 0;
        await foreach (var value in tuple.WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            var column = relation.Columns[index++];
            if (value.IsUnchangedToastedValue) continue;
            if (value.IsDBNull)
            {
                row[column.ColumnName] = null;
                continue;
            }
            var text = await value.Get<string>(cancellationToken).ConfigureAwait(false);
            row[column.ColumnName] = ToNode(column.DataTypeId, text);
        }
        return row;
    }

    static JsonNode? ToNode(uint type, string text)
    {
        switch (type)
        {
            case 16: // bool
                return JsonValue.Create(text is "t" or "true");
            case 20 or 21 or 23 or 26: // int8, int2, int4, oid
                return long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var integer) ? JsonValue.Create(integer) : JsonValue.Create(text);
            case 700 or 701 or 1700: // float4, float8, numeric
                return decimal.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) ? JsonValue.Create(number) : JsonValue.Create(text);
            case 114 or 3802: // json, jsonb
                try { return JsonNode.Parse(text); }
                catch (JsonException) { return JsonValue.Create(text); }
            default:
                return JsonValue.Create(text);
        }
    }

    async Task MonitorLagAsync(string connectionString, string slot, string key, CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                await using var connection = new NpgsqlConnection(connectionString);
                await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
                await using var command = new NpgsqlCommand("SELECT pg_wal_lsn_diff(pg_current_wal_lsn(), confirmed_flush_lsn)::bigint FROM pg_replication_slots WHERE slot_name = @slot", connection);
                command.Parameters.AddWithValue("slot", slot);
                if (await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) is long lag) Lags[key] = lag;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { return; }
            catch (Exception ex) { logger.LogDebug("Cannot read the lag of the replication slot '{slot}': {reason}", slot, ex.Message); }
            await Task.Delay(TimeSpan.FromSeconds(30), cancellationToken).ConfigureAwait(false);
        }
    }

    static IEnumerable<Measurement<long>> ObserveLags()
    {
        foreach (var (feed, lag) in Lags) yield return new(lag, new KeyValuePair<string, object?>("feed", feed));
    }

}
