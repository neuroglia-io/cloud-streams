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

using CloudStreams.Core.Resources;
using Neuroglia.Serialization.Json.Converters;

namespace CloudStreams.Core;

/// <summary>
/// Enumerates what happened to a cloud event for a subscription, as inferred from the state of the subscription
/// </summary>
[TypeConverter(typeof(EnumMemberTypeConverter))]
[JsonConverter(typeof(StringEnumConverter))]
public enum CloudEventDeliveryOutcome
{
    /// <summary>
    /// Indicates that the cloud event isn't in the partition the subscription consumes
    /// </summary>
    [EnumMember(Value = "not-selected")]
    NotSelected = 1,
    /// <summary>
    /// Indicates that the cloud event doesn't match the subscription's filter
    /// </summary>
    [EnumMember(Value = "filtered-out")]
    FilteredOut = 2,
    /// <summary>
    /// Indicates that the cloud event was recorded before the subscription started, from the end of its stream
    /// </summary>
    [EnumMember(Value = "not-subscribed")]
    NotSubscribed = 3,
    /// <summary>
    /// Indicates that the cloud event has yet to be delivered: the subscription is behind it
    /// </summary>
    [EnumMember(Value = "pending")]
    Pending = 4,
    /// <summary>
    /// Indicates that the cloud event has been delivered, and that the subscriber has deferred its acknowledgement
    /// </summary>
    [EnumMember(Value = "awaiting-ack")]
    AwaitingAcknowledgement = 5,
    /// <summary>
    /// Indicates that the delivery of the cloud event faulted the subscription, which is stuck on it
    /// </summary>
    [EnumMember(Value = "faulted")]
    Faulted = 6,
    /// <summary>
    /// Indicates that the cloud event could not be delivered, and has been dead-lettered
    /// </summary>
    [EnumMember(Value = "dead-lettered")]
    DeadLettered = 7,
    /// <summary>
    /// Indicates that the subscription is past the cloud event, which it delivered, or which an operator skipped
    /// </summary>
    [EnumMember(Value = "delivered")]
    Delivered = 8,
    /// <summary>
    /// Indicates that what happened to the cloud event can't be told, e.g. because the subscription doesn't track its offset
    /// </summary>
    [EnumMember(Value = "unknown")]
    Unknown = 9
}

/// <summary>
/// Describes the path of a recorded cloud event: how it was ingested, and what happened to it for every subscription of its namespace
/// </summary>
[DataContract]
public record CloudEventTrace
{

    /// <summary>
    /// Gets/sets the offset of the cloud event in the stream of its namespace
    /// </summary>
    [DataMember(Order = 1, Name = "offset"), JsonPropertyOrder(1), JsonPropertyName("offset"), JsonIgnore(Condition = JsonIgnoreCondition.Never), YamlMember(Order = 1, Alias = "offset")]
    public virtual ulong Offset { get; set; }

    /// <summary>
    /// Gets/sets the date and time at which the cloud event was recorded
    /// </summary>
    [DataMember(Order = 2, Name = "recordedAt"), JsonPropertyOrder(2), JsonPropertyName("recordedAt"), YamlMember(Order = 2, Alias = "recordedAt")]
    public virtual DateTimeOffset? RecordedAt { get; set; }

    /// <summary>
    /// Gets/sets the gateway that ingested the cloud event, as its split-horizon policy recorded it, e.g. <c>orders.tenant-a</c>, if known
    /// </summary>
    [DataMember(Order = 3, Name = "gateway"), JsonPropertyOrder(3), JsonPropertyName("gateway"), YamlMember(Order = 3, Alias = "gateway")]
    public virtual string? Gateway { get; set; }

    /// <summary>
    /// Gets/sets the identifier of the trace of the cloud event's ingestion, if it was traced
    /// </summary>
    [DataMember(Order = 4, Name = "traceId"), JsonPropertyOrder(4), JsonPropertyName("traceId"), YamlMember(Order = 4, Alias = "traceId")]
    public virtual string? TraceId { get; set; }

    /// <summary>
    /// Gets/sets the address of the trace in the tracing backend, if one is configured
    /// </summary>
    [DataMember(Order = 5, Name = "traceUri"), JsonPropertyOrder(5), JsonPropertyName("traceUri"), YamlMember(Order = 5, Alias = "traceUri")]
    public virtual Uri? TraceUri { get; set; }

    /// <summary>
    /// Gets/sets the traced cloud event
    /// </summary>
    [DataMember(Order = 6, Name = "event"), JsonPropertyOrder(6), JsonPropertyName("event"), YamlMember(Order = 6, Alias = "event")]
    public virtual CloudEvent Event { get; set; } = null!;

    /// <summary>
    /// Gets/sets the partitions the cloud event belongs to
    /// </summary>
    [DataMember(Order = 7, Name = "partitions"), JsonPropertyOrder(7), JsonPropertyName("partitions"), YamlMember(Order = 7, Alias = "partitions")]
    public virtual List<PartitionReference> Partitions { get; set; } = [];

    /// <summary>
    /// Gets/sets what happened to the cloud event for every subscription of its namespace
    /// </summary>
    [DataMember(Order = 8, Name = "subscriptions"), JsonPropertyOrder(8), JsonPropertyName("subscriptions"), YamlMember(Order = 8, Alias = "subscriptions")]
    public virtual List<SubscriptionDeliveryTrace> Subscriptions { get; set; } = [];

}

/// <summary>
/// Describes what happened to a cloud event for a subscription
/// </summary>
[DataContract]
public record SubscriptionDeliveryTrace
{

    /// <summary>
    /// Gets/sets the name of the subscription
    /// </summary>
    [DataMember(Order = 1, Name = "name"), JsonPropertyOrder(1), JsonPropertyName("name"), YamlMember(Order = 1, Alias = "name")]
    public virtual string Name { get; set; } = null!;

    /// <summary>
    /// Gets/sets what happened to the cloud event for the subscription
    /// </summary>
    [DataMember(Order = 2, Name = "outcome"), JsonPropertyOrder(2), JsonPropertyName("outcome"), YamlMember(Order = 2, Alias = "outcome")]
    public virtual CloudEventDeliveryOutcome Outcome { get; set; }

    /// <summary>
    /// Gets/sets a sentence that explains the outcome
    /// </summary>
    [DataMember(Order = 3, Name = "detail"), JsonPropertyOrder(3), JsonPropertyName("detail"), YamlMember(Order = 3, Alias = "detail")]
    public virtual string? Detail { get; set; }

    /// <summary>
    /// Gets/sets the name of the stream or partition the subscription consumes
    /// </summary>
    [DataMember(Order = 4, Name = "stream"), JsonPropertyOrder(4), JsonPropertyName("stream"), YamlMember(Order = 4, Alias = "stream")]
    public virtual string? Stream { get; set; }

    /// <summary>
    /// Gets/sets the offset of the cloud event in the stream or partition the subscription consumes, if it is in it
    /// </summary>
    [DataMember(Order = 5, Name = "offset"), JsonPropertyOrder(5), JsonPropertyName("offset"), JsonIgnore(Condition = JsonIgnoreCondition.Never), YamlMember(Order = 5, Alias = "offset")]
    public virtual ulong? Offset { get; set; }

    /// <summary>
    /// Gets/sets the offset of the next cloud event the subscription is to deliver, if it tracks it
    /// </summary>
    [DataMember(Order = 6, Name = "ackedOffset"), JsonPropertyOrder(6), JsonPropertyName("ackedOffset"), JsonIgnore(Condition = JsonIgnoreCondition.Never), YamlMember(Order = 6, Alias = "ackedOffset")]
    public virtual ulong? AckedOffset { get; set; }

    /// <summary>
    /// Gets/sets the amount of records the subscription has yet to handle before the cloud event, when it is pending
    /// </summary>
    [DataMember(Order = 7, Name = "ahead"), JsonPropertyOrder(7), JsonPropertyName("ahead"), YamlMember(Order = 7, Alias = "ahead")]
    public virtual ulong? Ahead { get; set; }

    /// <summary>
    /// Gets/sets a boolean indicating whether or not the subscription is suspended
    /// </summary>
    [DataMember(Order = 8, Name = "suspended"), JsonPropertyOrder(8), JsonPropertyName("suspended"), YamlMember(Order = 8, Alias = "suspended")]
    public virtual bool Suspended { get; set; }

    /// <summary>
    /// Gets/sets the dead letter of the cloud event, if it has been dead-lettered
    /// </summary>
    [DataMember(Order = 9, Name = "deadLetter"), JsonPropertyOrder(9), JsonPropertyName("deadLetter"), YamlMember(Order = 9, Alias = "deadLetter")]
    public virtual DeadLetter? DeadLetter { get; set; }

    /// <summary>
    /// Gets/sets the fault the cloud event caused, if it faulted the subscription
    /// </summary>
    [DataMember(Order = 10, Name = "fault"), JsonPropertyOrder(10), JsonPropertyName("fault"), YamlMember(Order = 10, Alias = "fault")]
    public virtual ProblemDetails? Fault { get; set; }

}
