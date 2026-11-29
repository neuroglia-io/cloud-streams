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

using CloudStreams.Core.Application.Queries.Partitions;
using CloudStreams.Core.Application.Queries.Streams;
using CloudStreams.Core.Application.Services;
using CloudStreams.Core.Api.Configuration;
using Microsoft.AspNetCore.Authorization;
using ModelContextProtocol.Server;
using Neuroglia.Data.Infrastructure.EventSourcing;
using Neuroglia.Eventing.CloudEvents;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace CloudStreams.Core.Api.Tools;

/// <summary>
/// Represents the MCP toolset used to manage <see cref="CloudEvent"/>s
/// </summary>
/// <param name="logger">The service used to perform logging</param>
/// <param name="mediator">The service used to mediate calls</param>
/// <param name="serviceProvider">The current <see cref="IServiceProvider"/></param>
/// <param name="httpContextAccessor">The service used to access the current HTTP context, whose user the tools authorize</param>
[McpServerToolType]
public class CloudEventToolset(ILogger<CloudEventToolset> logger, IMediator mediator, IServiceProvider serviceProvider, IHttpContextAccessor httpContextAccessor)
{

    /// <summary>
    /// Publishes the specified cloud event, as the calling user, through the gateway's admission pipeline (see #217)
    /// </summary>
    /// <param name="cloudEvent">The cloud event to publish</param>
    /// <param name="cancellationToken">A <see cref="CancellationToken"/></param>
    /// <returns>What became of the cloud event: 'stored', 'ignored' or 'duplicate'</returns>
    [McpServerTool(Name = "PublishEvent"), Description("Publishes the specified cloud event, e.g. to test a subscription, through the gateway's admission pipeline, which may refuse it. Requires the operator role, and is only available on gateways")]
    public virtual async Task<string> PublishEventAsync([Description("The cloud event to publish, which must define 'specversion', 'id', 'source' and 'type'")] CloudEvent cloudEvent, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(cloudEvent);
        var publisher = serviceProvider.GetService<ICloudEventPublisher>() ?? throw new NotSupportedException("Cloud events can only be published through a gateway");
        var result = await publisher.PublishAsync(cloudEvent, httpContextAccessor.HttpContext!.User, cancellationToken).ConfigureAwait(false);
        if (!result.IsSuccess())
            throw new InvalidOperationException(result.Errors?.Any() == true ? string.Join(Environment.NewLine, result.Errors.Select(e => $"[{e.Status}] {e.Title}: {e.Detail}")) : $"The cloud event has been refused with status '{result.Status}'");
        return result.Status switch
        {
            (int)HttpStatusCode.Accepted => CloudStreamsHeaders.Outcomes.Ignored,
            (int)HttpStatusCode.OK => CloudStreamsHeaders.Outcomes.Duplicate,
            _ => CloudStreamsHeaders.Outcomes.Stored
        };
    }

    /// <summary>
    /// Gets the service used to perform logging
    /// </summary>
    protected ILogger Logger { get; } = logger;

    /// <summary>
    /// Gets the service used to mediate calls
    /// </summary>
    protected IMediator Mediator { get; } = mediator;

    /// <summary>
    /// Gets the cloud event stream's metadata
    /// </summary>
    /// <param name="namespace">The namespace whose stream to describe, if any</param>
    /// <param name="cancellationToken">A <see cref="CancellationToken"/></param>
    /// <returns>The cloud event stream's metadata</returns>
    [McpServerTool(Name = "GetStreamMetadata"), Description("Gets the cloud event stream's metadata")]
    public virtual async Task<StreamMetadata> GetStreamMetadataAsync([Description("The namespace whose cloud events to read. Reads the whole stream, which requires access to the whole cluster, if not set")] string? @namespace = null, CancellationToken cancellationToken = default)
    {
        ToolAuthorization.EnsureAccess(httpContextAccessor, @namespace, CloudStreamsAccessLevel.Read);
        var result = ProcessResult(await Mediator.ExecuteAsync(new GetEventStreamMetadataQuery(@namespace), cancellationToken).ConfigureAwait(false));
        return result.Data!;
    }

    /// <summary>
    /// Traces a recorded cloud event: how it was ingested, and what happened to it for every subscription of its namespace
    /// </summary>
    /// <param name="id">The id of the cloud event to trace</param>
    /// <param name="source">The source of the cloud event, if any</param>
    /// <param name="namespace">The namespace of the cloud event</param>
    /// <param name="cancellationToken">A <see cref="CancellationToken"/></param>
    /// <returns>The trace of the cloud event</returns>
    [McpServerTool(Name = "TraceEvent"), Description("Answers 'where is my event?': finds a recorded cloud event by its id, among the most recent of its namespace, and tells how it was ingested (offset, time, gateway, trace id) and, for every subscription of the namespace, whether it was delivered, is pending (and behind how many records), awaits its acknowledgement, faulted the subscription, was dead-lettered, was filtered out, or isn't in the partition the subscription consumes, with a sentence that explains why. Outcomes are inferred from the state of the subscriptions: 'delivered' means the subscription is past the event, which an operator may also have skipped")]
    public virtual async Task<CloudEventTrace> TraceEventAsync([Description("The id of the cloud event to trace")] string id, [Description("The source of the cloud event, if several sources may use the same id")] string? source = null, [Description("The namespace of the cloud event. Defaults to 'default'")] string? @namespace = null, CancellationToken cancellationToken = default)
    {
        var resolved = string.IsNullOrWhiteSpace(@namespace) ? Neuroglia.Data.Infrastructure.ResourceOriented.Namespace.DefaultNamespaceName : @namespace;
        ToolAuthorization.EnsureAccess(httpContextAccessor, resolved, CloudStreamsAccessLevel.Read);
        var result = ProcessResult(await Mediator.ExecuteAsync(new TraceCloudEventQuery(id, source, resolved), cancellationToken).ConfigureAwait(false));
        return result.Data!;
    }

    /// <summary>
    /// Describes the gateways and the subscriptions of the specified namespace as an AsyncAPI 3.0 document
    /// </summary>
    /// <param name="namespace">The namespace to describe</param>
    /// <param name="gateway">The name of the only gateway to describe, if any</param>
    /// <param name="cancellationToken">A <see cref="CancellationToken"/></param>
    /// <returns>The AsyncAPI document, as JSON</returns>
    [McpServerTool(Name = "GetAsyncApiDocument"), Description("Describes the cloud events of a namespace as an AsyncAPI 3.0 document: the events its gateways admit, with the JSON schemas of their data, which publishers send, and the subscriptions that deliver them, with their filters, which subscribers receive. Useful to generate typed clients, or to tell what can be published and to whom it is delivered")]
    public virtual async Task<string> GetAsyncApiDocumentAsync([Description("The namespace to describe. Defaults to 'default'")] string? @namespace = null, [Description("The name of the only gateway to describe, if any")] string? gateway = null, CancellationToken cancellationToken = default)
    {
        var resolved = string.IsNullOrWhiteSpace(@namespace) ? Neuroglia.Data.Infrastructure.ResourceOriented.Namespace.DefaultNamespaceName : @namespace;
        ToolAuthorization.EnsureAccess(httpContextAccessor, resolved, CloudStreamsAccessLevel.Read);
        var authentication = serviceProvider.GetService<CloudStreamsAuthenticationOptions>();
        var result = ProcessResult(await Mediator.ExecuteAsync(new CloudStreams.Core.Application.Queries.Gateways.GetAsyncApiDocumentQuery(resolved, gateway, authentication?.Ingestion.Enabled == true), cancellationToken).ConfigureAwait(false));
        return result.Data!.ToJsonString(new System.Text.Json.JsonSerializerOptions() { WriteIndented = true });
    }

    /// <summary>
    /// Gets the cloud event partition's metadata
    /// </summary>
    /// <param name="type">The type of the partition to get the metadata of</param>
    /// <param name="id">The id of the partition to get the metadata of</param>
    /// <param name="namespace">The namespace the partition belongs to</param>
    /// <param name="cancellationToken">A <see cref="CancellationToken"/></param>
    /// <returns>The cloud event partition's metadata</returns>
    [McpServerTool(Name = "GetPartitionMetadata"), Description("Gets the specified cloud event partition's metadata")]
    public virtual async Task<PartitionMetadata> GetStreamMetadataAsync(
        [Description("The type of the partition to get the metadata of")] CloudEventPartitionType type,
        [Description("The id of the partition to get the metadata of")] string id,
        [Description("The namespace the partitions belong to. Defaults to 'default'")] string? @namespace = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        ToolAuthorization.EnsureAccess(httpContextAccessor, @namespace ?? Namespace.DefaultNamespaceName, CloudStreamsAccessLevel.Read);
        var result = ProcessResult(await Mediator.ExecuteAsync(new GetEventPartitionMetadataQuery(new(type, id), @namespace), cancellationToken).ConfigureAwait(false));
        return result.Data!;
    }

    /// <summary>
    /// Lists, page by page, the ids of the cloud event partitions of the specified type, sorted alphabetically
    /// </summary>
    /// <param name="type">The type of the partitions to list the ids of</param>
    /// <param name="prefix">The prefix, matched case-insensitively, the ids to list must start with, if any</param>
    /// <param name="maxResults">The maximum amount of ids to return</param>
    /// <param name="continuationToken">The token returned with the previous page, used to get the next one, if any</param>
    /// <param name="namespace">The namespace the partitions belong to</param>
    /// <param name="cancellationToken">A <see cref="CancellationToken"/></param>
    /// <returns>A new <see cref="PartitionIdCollection"/> containing the requested page of partition ids</returns>
    [McpServerTool(Name = "ListPartitions"), Description("Lists, page by page, the ids of the cloud event partitions of the specified type, sorted alphabetically")]
    public virtual async Task<PartitionIdCollection> ListPartitionsByType(
        [Description("The type of the partitions to list the ids of")] CloudEventPartitionType type,
        [Description("The prefix, matched case-insensitively, the ids to list must start with, if any")] string? prefix = null,
        [Description("The maximum amount of ids to return, between 1 and 1000. Defaults to 100")] int? maxResults = null,
        [Description("The continuation token returned with the previous page, used to get the next one, if any")] string? continuationToken = null,
        [Description("The namespace the partitions belong to. Defaults to 'default'")] string? @namespace = null,
        CancellationToken cancellationToken = default)
    {
        ToolAuthorization.EnsureAccess(httpContextAccessor, @namespace ?? Namespace.DefaultNamespaceName, CloudStreamsAccessLevel.Read);
        var result = ProcessResult(await Mediator.ExecuteAsync(new ListEventPartitionIdsQuery(type, prefix, maxResults, continuationToken, @namespace), cancellationToken).ConfigureAwait(false));
        return result.Data!;
    }

    /// <summary>
    /// Reads events from the specified stream
    /// </summary>
    /// <param name="partitionType">The referenced stream partition's type</param>
    /// <param name="partitionId">The referenced stream partition's id</param>
    /// <param name="direction">The direction in which to read the stream of cloud events</param>
    /// <param name="offset">The offset starting from which to read the stream</param>
    /// <param name="length">The amount of events to read from the stream</param>
    /// <param name="namespace">The namespace whose cloud events to read, if any</param>
    /// <param name="cancellationToken">A <see cref="CancellationToken"/></param>
    /// <returns>A new <see cref="IEnumerable{T}"/> containing the events that have been read</returns>
    [McpServerTool(Name = "ReadStream"), Description("Reads events from the specified stream")]
    public virtual async Task<IEnumerable<CloudEventRecord>> ReadStreamAsync(
        [Description("The referenced stream partition's type")] CloudEventPartitionType? partitionType = null,
        [Description("The referenced stream partition's id")] string? partitionId = null,
        [Description("The direction in which to read the stream of cloud events")] StreamReadDirection direction = StreamReadDirection.Forwards,
        [Description("The offset starting from which to read the stream")] long? offset = null,
        [Description("The amount of events to read from the stream")] ulong length = 100,
        [Description("The namespace whose cloud events to read. Reads the whole stream, which requires access to the whole cluster, if not set")] string? @namespace = null,
        CancellationToken cancellationToken = default)
    {
        ToolAuthorization.EnsureAccess(httpContextAccessor, @namespace, CloudStreamsAccessLevel.Read);
        var partitionReference = partitionType.HasValue && !string.IsNullOrWhiteSpace(partitionId) ? new PartitionReference(partitionType.Value, partitionId) : null;
        var readOptions = new StreamReadOptions(partitionReference!, direction, offset, length, StreamReadOutputFormat.Record);
        var result = ProcessResult(await Mediator.ExecuteAsync(new ReadEventStreamQuery(readOptions, @namespace), cancellationToken).ConfigureAwait(false));
        return await result.Data!.OfType<CloudEventRecord>().ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Processes the specified <see cref="IOperationResult"/>
    /// </summary>
    /// <typeparam name="T">The type of data wrapped by the <see cref="IOperationResult"/> to process</typeparam>
    /// <param name="result">The <see cref="IOperationResult"/> to process</param> 
    /// <param name="callerOperationName">The name of the caller operation</param>
    /// <returns>The processed <see cref="IOperationResult"/></returns>
    protected virtual IOperationResult<T> ProcessResult<T>(IOperationResult<T> result, [CallerMemberName]string? callerOperationName = "Unknown")
    {
        var error = string.Join(Environment.NewLine, result.Errors == null ? "Unknown error" : result.Errors.Select(e => $"[{e.Status}] {e.Title}: {e.Detail}"));
        if (!result.IsSuccess())
        {
            Logger.LogError("An error occurred while executing the operation '{operation}': {error}", callerOperationName, error);
            throw new Exception($"An error occurred while executing the operation '{callerOperationName}': {error}");
        }
        return result;
    }

}
