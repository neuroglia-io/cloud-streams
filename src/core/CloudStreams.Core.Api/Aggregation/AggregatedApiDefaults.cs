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

using System.Text.Json.Nodes;

namespace CloudStreams.Core.Api.Aggregation;

/// <summary>
/// Exposes the defaults of the aggregated API, and the discovery documents the Kubernetes API server reads from it
/// </summary>
public static class AggregatedApiDefaults
{

    /// <summary>
    /// Gets the API group of the aggregated API
    /// </summary>
    public const string Group = "subresources.cloud-streams.io";

    /// <summary>
    /// Gets the version of the aggregated API
    /// </summary>
    public const string Version = "v1";

    /// <summary>
    /// Gets the group and version of the aggregated API, e.g. <c>subresources.cloud-streams.io/v1</c>
    /// </summary>
    public const string GroupVersion = Group + "/" + Version;

    /// <summary>
    /// Gets the path the resources of the aggregated API are served under
    /// </summary>
    public const string BasePath = "/apis/" + GroupVersion;

    /// <summary>
    /// Gets the resources the aggregated API serves. The subresources of subscriptions are served under
    /// <c>/apis/subresources.cloud-streams.io/v1/namespaces/{namespace}/subscriptions/{name}/{subresource}</c>, and the cloud events of a namespace under
    /// <c>/apis/subresources.cloud-streams.io/v1/namespaces/{namespace}/cloudevents</c>, and the trace of one of them, by its id, under
    /// <c>/apis/subresources.cloud-streams.io/v1/namespaces/{namespace}/cloudevents/{id}/trace</c>, and the AsyncAPI document of a namespace under
    /// <c>/apis/subresources.cloud-streams.io/v1/namespaces/{namespace}/asyncapi</c>
    /// </summary>
    public static IReadOnlyList<AggregatedApiResource> Resources { get; } =
    [
        new("subscriptions", "health", HttpMethods.Get, "get", "SubscriptionHealth"),
        new("subscriptions", "deadletters", HttpMethods.Get, "get", "DeadLetter"),
        new("subscriptions", "suspend", HttpMethods.Post, "create", "Subscription"),
        new("subscriptions", "resume", HttpMethods.Post, "create", "Subscription"),
        new("subscriptions", "skip", HttpMethods.Post, "create", "Subscription"),
        new("subscriptions", "replay", HttpMethods.Post, "create", "Subscription"),
        new("subscriptions", "redeliver", HttpMethods.Post, "create", "CloudEventRedelivery"),
        new("cloudevents", null, HttpMethods.Get, "get", "CloudEvent"),
        new("cloudevents", "trace", HttpMethods.Get, "get", "CloudEventTrace"),
        new("asyncapi", null, HttpMethods.Get, "get", "AsyncAPIDocument")
    ];

    /// <summary>
    /// Creates the <c>APIGroupList</c> served at <c>/apis</c>
    /// </summary>
    /// <returns>A new <see cref="JsonObject"/></returns>
    public static JsonObject CreateGroupList() => new()
    {
        ["kind"] = "APIGroupList",
        ["apiVersion"] = "v1",
        ["groups"] = new JsonArray(CreateGroup())
    };

    /// <summary>
    /// Creates the <c>APIGroup</c> served at <c>/apis/subresources.cloud-streams.io</c>
    /// </summary>
    /// <returns>A new <see cref="JsonObject"/></returns>
    public static JsonObject CreateGroup() => new()
    {
        ["kind"] = "APIGroup",
        ["apiVersion"] = "v1",
        ["name"] = Group,
        ["versions"] = new JsonArray(new JsonObject() { ["groupVersion"] = GroupVersion, ["version"] = Version }),
        ["preferredVersion"] = new JsonObject() { ["groupVersion"] = GroupVersion, ["version"] = Version }
    };

    /// <summary>
    /// Creates the <c>APIResourceList</c> served at <c>/apis/subresources.cloud-streams.io/v1</c>
    /// </summary>
    /// <returns>A new <see cref="JsonObject"/></returns>
    /// <remarks>
    /// No resource can be listed nor deleted, so that the namespace controller of Kubernetes, which deletes what a namespace holds when it is deleted, has nothing to
    /// do here
    /// </remarks>
    public static JsonObject CreateResourceList() => new()
    {
        ["kind"] = "APIResourceList",
        ["apiVersion"] = "v1",
        ["groupVersion"] = GroupVersion,
        ["resources"] = new JsonArray([.. Resources.Select(r => (JsonNode)new JsonObject()
        {
            ["name"] = r.Name,
            ["singularName"] = "",
            ["namespaced"] = true,
            ["kind"] = r.Kind,
            ["verbs"] = new JsonArray(r.Verb)
        })])
    };

    /// <summary>
    /// Creates a Kubernetes <c>Status</c> that describes a failure
    /// </summary>
    /// <param name="code">The HTTP status code of the failure</param>
    /// <param name="message">The message that describes the failure</param>
    /// <returns>A new <see cref="JsonObject"/></returns>
    public static JsonObject CreateFailure(int code, string message) => new()
    {
        ["kind"] = "Status",
        ["apiVersion"] = "v1",
        ["metadata"] = new JsonObject(),
        ["status"] = "Failure",
        ["message"] = message,
        ["reason"] = GetReason(code),
        ["code"] = code
    };

    /// <summary>
    /// Gets the reason of a Kubernetes <c>Status</c> for the specified HTTP status code
    /// </summary>
    /// <param name="code">The HTTP status code</param>
    /// <returns>The reason, e.g. <c>NotFound</c></returns>
    public static string GetReason(int code) => code switch
    {
        400 => "BadRequest",
        401 => "Unauthorized",
        403 => "Forbidden",
        404 => "NotFound",
        405 => "MethodNotAllowed",
        409 => "Conflict",
        422 => "Invalid",
        429 => "TooManyRequests",
        503 => "ServiceUnavailable",
        504 => "Timeout",
        _ => code >= 500 ? "InternalError" : "Unknown"
    };

}
