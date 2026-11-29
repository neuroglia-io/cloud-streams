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

using CloudStreams.Core.Application.Configuration;
using CloudStreams.Core.Application.Services;
using FluentValidation;
using Microsoft.Extensions.Options;
using Neuroglia.Data.Expressions.Services;
using Neuroglia.Data.Infrastructure.EventSourcing;
using Neuroglia.Serialization;

namespace CloudStreams.Core.Application.Queries.Streams;

/// <summary>
/// Represents the query used to trace a recorded cloud event: how it was ingested, and what happened to it for every subscription of its namespace
/// </summary>
/// <param name="id">The id of the cloud event to trace</param>
/// <param name="source">The source of the cloud event to trace, if any, which tells it apart from cloud events of other sources with the same id</param>
/// <param name="namespace">The namespace of the cloud event</param>
/// <param name="maxScanned">The maximum amount of the most recent cloud events of the namespace, and of each partition, to look the cloud event for among</param>
public class TraceCloudEventQuery(string id, string? source, string? @namespace, ulong? maxScanned = null)
    : Query<CloudEventTrace>
{

    /// <summary>
    /// Gets the maximum amount of cloud events looked through, by default
    /// </summary>
    public const ulong DefaultMaxScanned = 10_000;

    /// <summary>
    /// Gets the id of the cloud event to trace
    /// </summary>
    public string Id { get; } = id;

    /// <summary>
    /// Gets the source of the cloud event to trace, if any
    /// </summary>
    public string? Source { get; } = string.IsNullOrWhiteSpace(source) ? null : source;

    /// <summary>
    /// Gets the namespace of the cloud event
    /// </summary>
    public string Namespace { get; } = string.IsNullOrWhiteSpace(@namespace) ? Neuroglia.Data.Infrastructure.ResourceOriented.Namespace.DefaultNamespaceName : @namespace;

    /// <summary>
    /// Gets the maximum amount of the most recent cloud events looked through
    /// </summary>
    public ulong MaxScanned { get; } = maxScanned ?? DefaultMaxScanned;

}

/// <summary>
/// Represents the service used to handle <see cref="TraceCloudEventQuery"/> instances
/// </summary>
/// <remarks>
/// Nothing is recorded per delivery: what happened to the cloud event for a subscription is inferred from the state of the subscription. Whether the cloud event is in
/// the partition it consumes and matches its filter, which are evaluated as its broker does, its acknowledged offset, its fault, its pending acknowledgement and its
/// dead letters. A subscription that is past the cloud event therefore delivered it, or had an operator skip it, and a replayed one tells the state of its replay
/// </remarks>
/// <param name="eventStore">The service used to read cloud events</param>
/// <param name="resources">The service used to manage resources</param>
/// <param name="deadLetters">The service used to read dead letters</param>
/// <param name="expressionEvaluator">The service used to evaluate the filters of subscriptions</param>
/// <param name="validators">The services used to validate cloud events</param>
/// <param name="serializer">The service used to serialize and deserialize objects</param>
/// <param name="tracing">The options used to link traces to the tracing backend</param>
public class TraceCloudEventQueryHandler(ICloudEventStore eventStore, IResourceRepository resources, IDeadLetterStore deadLetters, IExpressionEvaluator expressionEvaluator,
    IEnumerable<IValidator<CloudEvent>> validators, IJsonSerializer serializer, IOptions<TracingOptions> tracing)
    : IQueryHandler<TraceCloudEventQuery, CloudEventTrace>
{

    /// <summary>
    /// Gets the maximum amount of cloud events looked through, at most
    /// </summary>
    public const ulong MaxScannedLimit = 100_000;

    /// <summary>
    /// Gets the maximum amount of the most recent dead letters of a subscription looked the cloud event for among
    /// </summary>
    public const ulong MaxDeadLettersScanned = 1_000;

    /// <summary>
    /// Gets the name of the context attribute that holds the identifier of the trace of a cloud event's ingestion
    /// </summary>
    public const string TraceIdAttribute = "$traceId";

    /// <summary>
    /// Gets the type of the problem that describes a cloud event that could not be found
    /// </summary>
    public static readonly Uri CloudEventNotFoundProblemType = new("https://cloud-streams.io/problems/cloud-event-not-found");

    const ulong PageSize = 100;

    /// <summary>
    /// Gets the order in which subscriptions are listed by their outcome: those that need attention first, those the cloud event doesn't concern last
    /// </summary>
    public static readonly CloudEventDeliveryOutcome[] OutcomeOrder =
    [
        CloudEventDeliveryOutcome.Faulted,
        CloudEventDeliveryOutcome.DeadLettered,
        CloudEventDeliveryOutcome.AwaitingAcknowledgement,
        CloudEventDeliveryOutcome.Pending,
        CloudEventDeliveryOutcome.Unknown,
        CloudEventDeliveryOutcome.Delivered,
        CloudEventDeliveryOutcome.NotSubscribed,
        CloudEventDeliveryOutcome.FilteredOut,
        CloudEventDeliveryOutcome.NotSelected
    ];

    /// <inheritdoc/>
    public virtual async Task<IOperationResult<CloudEventTrace>> HandleAsync(TraceCloudEventQuery query, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(query.Id)) return Failure(HttpStatusCode.BadRequest, "Bad Request", "The id of the cloud event to trace is required");
        if (query.MaxScanned is < 1 or > MaxScannedLimit) return Failure(HttpStatusCode.BadRequest, "Bad Request", $"'maxScanned' must be between 1 and {MaxScannedLimit}");
        var record = await this.FindAsync(eventStore.ReadAsync(query.Namespace, StreamReadDirection.Backwards, StreamPosition.EndOfStream, PageSize, cancellationToken), offset => eventStore.ReadAsync(query.Namespace, StreamReadDirection.Backwards, offset, PageSize, cancellationToken), query, cancellationToken).ConfigureAwait(false);
        if (record == null)
        {
            var source = query.Source == null ? string.Empty : $" from the source '{query.Source}'";
            return Failure(HttpStatusCode.NotFound, "Not Found", $"No cloud event with the id '{query.Id}'{source} is among the {query.MaxScanned} most recent of the namespace '{query.Namespace}'. It may be older, have expired, or never have been recorded, e.g. because the gateway refused it, or ignored it as a duplicate or a loop");
        }
        var traceId = record.Metadata.ContextAttributes.TryGetValue(TraceIdAttribute, out var value) ? value?.ToString() : null;
        var trace = new CloudEventTrace()
        {
            Offset = record.Sequence,
            RecordedAt = record.Timestamp,
            Gateway = record.Metadata.ContextAttributes.TryGetValue(SplitHorizonPolicy.DefaultAttributeName, out var origin) ? origin?.ToString() : null,
            TraceId = traceId,
            TraceUri = tracing.Value.GetTraceUri(traceId),
            Event = record.ToCloudEvent(),
            Partitions = [.. CloudEventStore.GetPartitions(record.Metadata)]
        };
        // nothing is sent: the client is only there because the pipeline requires one
        using var client = new HttpClient();
        var pipeline = new SubscriptionEventPipeline(expressionEvaluator, validators, client, serializer);
        var partitionOffsets = new Dictionary<PartitionReference, ulong?>();
        await foreach (var subscription in resources.GetAllAsync<Subscription>(query.Namespace, cancellationToken: cancellationToken).ConfigureAwait(false))
        {
            ulong? offset;
            if (subscription.Spec.Partition is not { } partition) offset = record.Sequence;
            else if (!trace.Partitions.Contains(partition)) offset = null;
            else if (!partitionOffsets.TryGetValue(partition, out offset))
            {
                var found = await this.FindAsync(eventStore.ReadPartitionAsync(query.Namespace, partition, StreamReadDirection.Backwards, StreamPosition.EndOfStream, PageSize, cancellationToken), o => eventStore.ReadPartitionAsync(query.Namespace, partition, StreamReadDirection.Backwards, o, PageSize, cancellationToken), query, cancellationToken).ConfigureAwait(false);
                partitionOffsets[partition] = offset = found?.Sequence;
            }
            trace.Subscriptions.Add(await this.TraceAsync(subscription, record, offset, pipeline, query, cancellationToken).ConfigureAwait(false));
        }
        trace.Subscriptions = [.. trace.Subscriptions.OrderBy(s => Array.IndexOf(OutcomeOrder, s.Outcome)).ThenBy(s => s.Name, StringComparer.Ordinal)];
        return new OperationResult<CloudEventTrace>((int)HttpStatusCode.OK, trace);
    }

    /// <summary>
    /// Infers what happened to the specified cloud event for the specified subscription
    /// </summary>
    /// <param name="subscription">The subscription to trace the cloud event for</param>
    /// <param name="record">The record of the cloud event</param>
    /// <param name="offset">The offset of the cloud event in the stream or partition the subscription consumes, or null if it isn't in it, or wasn't found in it</param>
    /// <param name="pipeline">The pipeline used to evaluate the subscription's filter</param>
    /// <param name="query">The query to handle</param>
    /// <param name="cancellationToken">A <see cref="CancellationToken"/></param>
    /// <returns>A new <see cref="SubscriptionDeliveryTrace"/></returns>
    protected virtual async Task<SubscriptionDeliveryTrace> TraceAsync(Subscription subscription, CloudEventRecord record, ulong? offset, SubscriptionEventPipeline pipeline, TraceCloudEventQuery query, CancellationToken cancellationToken)
    {
        var partition = subscription.Spec.Partition;
        var trace = new SubscriptionDeliveryTrace()
        {
            Name = subscription.GetName(),
            Stream = partition?.GetStreamName(query.Namespace) ?? StreamNameHelper.ByNamespace(query.Namespace),
            Offset = offset,
            AckedOffset = subscription.Status?.Stream?.AckedOffset,
            Suspended = subscription.Spec.Suspended == true
        };
        SubscriptionDeliveryTrace With(CloudEventDeliveryOutcome outcome, string detail)
        {
            trace.Outcome = outcome;
            trace.Detail = detail;
            return trace;
        }
        if (partition != null && !CloudEventStore.GetPartitions(record.Metadata).Contains(partition)) return With(CloudEventDeliveryOutcome.NotSelected, $"The cloud event isn't in the partition '{EnumHelper.Stringify(partition.Type)}:{partition.Id}' the subscription consumes");
        bool matches;
        try { matches = await pipeline.FiltersAsync(subscription, record, cancellationToken).ConfigureAwait(false); }
        catch (Exception ex) when (ex is not OperationCanceledException) { return With(CloudEventDeliveryOutcome.Unknown, $"The filter of the subscription could not be evaluated: {ex.Message}"); }
        if (!matches) return With(CloudEventDeliveryOutcome.FilteredOut, "The cloud event doesn't match the filter of the subscription");
        if (offset == null) return With(CloudEventDeliveryOutcome.Unknown, $"The cloud event isn't among the {query.MaxScanned} most recent of the partition the subscription consumes");
        if (subscription.Status?.Stream is { FaultedOffset: { } faulted, Fault: { } fault } && faulted == offset)
        {
            trace.Fault = fault;
            return With(CloudEventDeliveryOutcome.Faulted, "The delivery of the cloud event faulted the subscription, which is stuck on it: resume the subscription to retry it, or skip it");
        }
        if (subscription.Status?.Subscriber?.PendingAck is { } pending && pending.Offset == offset) return With(CloudEventDeliveryOutcome.AwaitingAcknowledgement, "The cloud event has been delivered, and the subscriber has deferred its acknowledgement");
        if (subscription.Spec.Stream == null) return With(CloudEventDeliveryOutcome.Unknown, "The subscription doesn't track its offset: it delivered the cloud event live, if its broker was running when it was recorded");
        var acked = trace.AckedOffset;
        if (acked.HasValue && acked.Value > offset.Value)
        {
            await foreach (var deadLetter in deadLetters.ReadAsync(subscription.GetQualifiedName(), StreamReadDirection.Backwards, StreamPosition.EndOfStream, MaxDeadLettersScanned, cancellationToken).ConfigureAwait(false))
            {
                if (deadLetter.EventOffset != offset) continue;
                trace.DeadLetter = deadLetter;
                return With(CloudEventDeliveryOutcome.DeadLettered, "The cloud event could not be delivered, and has been dead-lettered: it can be redelivered");
            }
            // a subscription that started from the end of its stream after the cloud event was recorded never had it to deliver
            if ((subscription.Spec.Stream.Offset ?? StreamPosition.EndOfStream) == StreamPosition.EndOfStream && subscription.Metadata.CreationTimestamp is { } created && record.Timestamp.HasValue && created > record.Timestamp.Value)
                return With(CloudEventDeliveryOutcome.NotSubscribed, "The cloud event was recorded before the subscription started, from the end of its stream");
            return With(CloudEventDeliveryOutcome.Delivered, "The subscription is past the cloud event, which it delivered, unless an operator skipped it");
        }
        if (!acked.HasValue && (subscription.Spec.Stream.Offset ?? StreamPosition.EndOfStream) == StreamPosition.EndOfStream && subscription.Metadata.CreationTimestamp is { } createdAt && record.Timestamp.HasValue && createdAt > record.Timestamp.Value)
            return With(CloudEventDeliveryOutcome.NotSubscribed, "The cloud event was recorded before the subscription started, from the end of its stream");
        trace.Ahead = offset.Value - (acked ?? 0);
        var reason = trace.Suspended ? "the subscription is suspended" : subscription.Status?.Stream?.Fault != null ? "the subscription is faulted by an earlier cloud event" : subscription.Status?.Subscriber?.State == SubscriberState.Unreachable ? "its subscriber is unreachable" : null;
        return With(CloudEventDeliveryOutcome.Pending, $"The subscription has yet to deliver the cloud event{(trace.Ahead > 0 ? $", behind {trace.Ahead} record(s)" : string.Empty)}{(reason == null ? string.Empty : $": {reason}")}");
    }

    /// <summary>
    /// Looks for the cloud event the specified query traces, reading a stream backwards
    /// </summary>
    /// <param name="first">The first page of records</param>
    /// <param name="next">A function that reads the page of records that precedes the specified offset</param>
    /// <param name="query">The query to handle</param>
    /// <param name="cancellationToken">A <see cref="CancellationToken"/></param>
    /// <returns>The record of the cloud event, or null if it isn't among the most recent records of the stream</returns>
    protected virtual async Task<CloudEventRecord?> FindAsync(IAsyncEnumerable<CloudEventRecord> first, Func<long, IAsyncEnumerable<CloudEventRecord>> next, TraceCloudEventQuery query, CancellationToken cancellationToken)
    {
        ulong scanned = 0;
        var page = first;
        while (true)
        {
            ulong read = 0;
            ulong? oldest = null;
            await foreach (var record in page.WithCancellation(cancellationToken).ConfigureAwait(false))
            {
                read++;
                scanned++;
                oldest = record.Sequence;
                if (Matches(record, query)) return record;
                if (scanned >= query.MaxScanned) return null;
            }
            // a page shorter than requested, or that ends at the start of the stream, is its beginning
            if (read < PageSize || oldest is null or 0) return null;
            page = next((long)oldest.Value - 1);
        }
    }

    static bool Matches(CloudEventRecord record, TraceCloudEventQuery query)
    {
        var attributes = record.Metadata.ContextAttributes;
        if (!attributes.TryGetValue(CloudEventAttributes.Id, out var id) || id?.ToString() != query.Id) return false;
        if (query.Source == null) return true;
        return attributes.TryGetValue(CloudEventAttributes.Source, out var source) && (source is Uri uri ? uri.OriginalString : source?.ToString()) == query.Source;
    }

    static OperationResult<CloudEventTrace> Failure(HttpStatusCode status, string title, string detail) => new((int)status, errors: [new Error(status == HttpStatusCode.NotFound ? CloudEventNotFoundProblemType : SearchCloudEventsQueryHandler.InvalidSearchProblemType, title, (int)status, detail)]);

}
