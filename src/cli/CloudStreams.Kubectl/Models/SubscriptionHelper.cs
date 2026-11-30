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

namespace CloudStreams.Kubectl.Models;

/// <summary>
/// Reads the fields of <c>subscriptions.cloud-streams.io</c> custom resources
/// </summary>
public static class SubscriptionHelper
{

    /// <summary>
    /// Gets the API group of subscriptions
    /// </summary>
    public const string Group = "cloud-streams.io";
    /// <summary>
    /// Gets the API version of subscriptions
    /// </summary>
    public const string Version = "v1";
    /// <summary>
    /// Gets the plural name of subscriptions
    /// </summary>
    public const string Plural = "subscriptions";
    /// <summary>
    /// Gets the kubectl-style qualified resource name of subscriptions, used to refer to them in messages
    /// </summary>
    public const string ResourceName = "subscription.cloud-streams.io";

    /// <summary>
    /// Gets the names by which subscriptions may be referred to on the command line
    /// </summary>
    public static IReadOnlyList<string> Aliases { get; } = ["subscriptions", "subscription", "sub", "subs", "subscriptions.cloud-streams.io", "subscription.cloud-streams.io"];

    /// <summary>
    /// Gets the kubectl-style reference to a subscription, e.g. <c>subscription.cloud-streams.io/orders</c>
    /// </summary>
    /// <param name="name">The name of the subscription</param>
    /// <returns>The kubectl-style reference to the subscription</returns>
    public static string Reference(string name) => $"{ResourceName}/{name}";

    /// <summary>
    /// Gets the name of a subscription
    /// </summary>
    /// <param name="subscription">The subscription to read</param>
    /// <returns>The name of the subscription</returns>
    public static string GetName(JsonNode? subscription) => JsonNodeHelper.GetString(subscription, "metadata", "name") ?? string.Empty;

    /// <summary>
    /// Gets the namespace of a subscription
    /// </summary>
    /// <param name="subscription">The subscription to read</param>
    /// <returns>The namespace of the subscription</returns>
    public static string GetNamespace(JsonNode? subscription) => JsonNodeHelper.GetString(subscription, "metadata", "namespace") ?? string.Empty;

    /// <summary>
    /// Gets the phase of a subscription
    /// </summary>
    /// <param name="subscription">The subscription to read</param>
    /// <returns>The phase of the subscription, if any</returns>
    public static string? GetPhase(JsonNode? subscription) => JsonNodeHelper.GetString(subscription, "status", "phase");

    /// <summary>
    /// Gets the state of the subscriber of a subscription
    /// </summary>
    /// <param name="subscription">The subscription to read</param>
    /// <returns>The state of the subscriber, if any</returns>
    public static string? GetSubscriberState(JsonNode? subscription) => JsonNodeHelper.GetString(subscription, "status", "subscriber", "state");

    /// <summary>
    /// Gets the offset of the next cloud event the subscription delivers
    /// </summary>
    /// <param name="subscription">The subscription to read</param>
    /// <returns>The acknowledged offset of the subscription, if any</returns>
    public static ulong? GetAckedOffset(JsonNode? subscription) => JsonNodeHelper.GetUInt64(subscription, "status", "stream", "ackedOffset");

    /// <summary>
    /// Gets the offset of the cloud event the subscription faulted on
    /// </summary>
    /// <param name="subscription">The subscription to read</param>
    /// <returns>The faulted offset of the subscription, if it is faulted</returns>
    public static ulong? GetFaultedOffset(JsonNode? subscription) => JsonNodeHelper.GetUInt64(subscription, "status", "stream", "faultedOffset");

    /// <summary>
    /// Gets a description of the fault of a subscription, made out of its title and detail
    /// </summary>
    /// <param name="subscription">The subscription to read</param>
    /// <returns>The description of the fault of the subscription, if it is faulted</returns>
    public static string? GetFault(JsonNode? subscription) => DescribeProblem(JsonNodeHelper.Get(subscription, "status", "stream", "fault"));

    /// <summary>
    /// Gets a description of the subscriber of a subscription: its address, or the sink it delivers to
    /// </summary>
    /// <param name="subscription">The subscription to read</param>
    /// <returns>The description of the subscriber of the subscription, if any</returns>
    public static string? GetSubscriber(JsonNode? subscription)
    {
        var subscriber = JsonNodeHelper.Get(subscription, "spec", "subscriber");
        var address = JsonNodeHelper.GetString(subscriber, "uri") ?? DescribeEndpoint(JsonNodeHelper.Get(subscriber, "endpoint"));
        if (address != null) return address;
        var sink = JsonNodeHelper.GetString(subscriber, "sink");
        return sink == null ? DescribeReference(JsonNodeHelper.Get(subscriber, "ref")) : $"sink/{sink}";
    }

    /// <summary>
    /// Describes a reference to an addressable Kubernetes object as kubectl names objects, e.g. <c>service.serving.knative.dev/billing</c>
    /// </summary>
    /// <param name="reference">The reference to describe</param>
    /// <returns>The description of the reference, if it is one</returns>
    public static string? DescribeReference(JsonNode? reference)
    {
        var apiVersion = JsonNodeHelper.GetString(reference, "apiVersion");
        var kind = JsonNodeHelper.GetString(reference, "kind");
        var name = JsonNodeHelper.GetString(reference, "name");
        if (apiVersion == null || kind == null || name == null) return null;
        var slash = apiVersion.IndexOf('/');
        return slash < 0 ? $"{kind.ToLowerInvariant()}/{name}" : $"{kind.ToLowerInvariant()}.{apiVersion[..slash]}/{name}";
    }

    /// <summary>
    /// Gets a description of the partition a subscription is restricted to
    /// </summary>
    /// <param name="subscription">The subscription to read</param>
    /// <returns>The description of the partition, if any</returns>
    public static string? GetPartition(JsonNode? subscription)
    {
        var type = JsonNodeHelper.GetString(subscription, "spec", "partition", "type");
        var id = JsonNodeHelper.GetString(subscription, "spec", "partition", "id");
        return type == null ? null : $"{type}:{id}";
    }

    /// <summary>
    /// Gets a description of the filter of a subscription
    /// </summary>
    /// <param name="subscription">The subscription to read</param>
    /// <returns>The description of the filter, if any</returns>
    public static string? GetFilter(JsonNode? subscription)
    {
        var filter = JsonNodeHelper.Get(subscription, "spec", "filter");
        if (filter is not JsonObject) return null;
        var type = JsonNodeHelper.GetString(filter, "type");
        if (type == "expression") return $"expression {JsonNodeHelper.GetString(filter, "expression")}";
        if (JsonNodeHelper.Get(filter, "attributes") is JsonObject attributes) return $"attributes {string.Join(", ", attributes.Select(a => $"{a.Key}={JsonNodeHelper.ToScalarString(a.Value) ?? a.Value?.ToJsonString()}"))}";
        return type;
    }

    /// <summary>
    /// Gets a description of the address of an endpoint, which is either a string or an object with an address
    /// </summary>
    /// <param name="endpoint">The endpoint to describe</param>
    /// <returns>The address of the endpoint, if any</returns>
    public static string? DescribeEndpoint(JsonNode? endpoint) => JsonNodeHelper.ToScalarString(endpoint) ?? JsonNodeHelper.GetString(endpoint, "address") ?? JsonNodeHelper.GetString(endpoint, "uri");

    /// <summary>
    /// Describes problem details by their title and detail
    /// </summary>
    /// <param name="problem">The problem details to describe, or a string</param>
    /// <returns>The description of the problem, if any</returns>
    public static string? DescribeProblem(JsonNode? problem)
    {
        if (problem == null) return null;
        if (JsonNodeHelper.ToScalarString(problem) is string text) return text;
        var title = JsonNodeHelper.GetString(problem, "title");
        var detail = JsonNodeHelper.GetString(problem, "detail");
        if (title == null) return detail;
        return detail == null ? title : $"{title}: {detail}";
    }

}
