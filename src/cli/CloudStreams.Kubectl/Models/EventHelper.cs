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
/// Reads the fields of Kubernetes events, either <c>v1</c> or <c>events.k8s.io/v1</c> ones
/// </summary>
public static class EventHelper
{

    /// <summary>
    /// Gets the last time an event was observed
    /// </summary>
    /// <param name="kubernetesEvent">The event to read</param>
    /// <returns>The last time the event was observed</returns>
    public static DateTimeOffset GetLastSeen(JsonNode? kubernetesEvent) =>
        JsonNodeHelper.GetDateTime(kubernetesEvent, "series", "lastObservedTime")
        ?? JsonNodeHelper.GetDateTime(kubernetesEvent, "lastTimestamp")
        ?? JsonNodeHelper.GetDateTime(kubernetesEvent, "deprecatedLastTimestamp")
        ?? JsonNodeHelper.GetDateTime(kubernetesEvent, "eventTime")
        ?? JsonNodeHelper.GetDateTime(kubernetesEvent, "firstTimestamp")
        ?? JsonNodeHelper.GetDateTime(kubernetesEvent, "metadata", "creationTimestamp")
        ?? DateTimeOffset.MinValue;

    /// <summary>
    /// Gets the type of an event, e.g. <c>Normal</c> or <c>Warning</c>
    /// </summary>
    /// <param name="kubernetesEvent">The event to read</param>
    /// <returns>The type of the event</returns>
    public static string GetType(JsonNode? kubernetesEvent) => JsonNodeHelper.GetString(kubernetesEvent, "type") ?? string.Empty;

    /// <summary>
    /// Gets the reason of an event
    /// </summary>
    /// <param name="kubernetesEvent">The event to read</param>
    /// <returns>The reason of the event</returns>
    public static string GetReason(JsonNode? kubernetesEvent) => JsonNodeHelper.GetString(kubernetesEvent, "reason") ?? string.Empty;

    /// <summary>
    /// Gets the component that reported an event
    /// </summary>
    /// <param name="kubernetesEvent">The event to read</param>
    /// <returns>The component that reported the event</returns>
    public static string GetSource(JsonNode? kubernetesEvent) =>
        JsonNodeHelper.GetString(kubernetesEvent, "source", "component")
        ?? JsonNodeHelper.GetString(kubernetesEvent, "reportingController")
        ?? JsonNodeHelper.GetString(kubernetesEvent, "reportingComponent")
        ?? string.Empty;

    /// <summary>
    /// Gets the message of an event
    /// </summary>
    /// <param name="kubernetesEvent">The event to read</param>
    /// <returns>The message of the event</returns>
    public static string GetMessage(JsonNode? kubernetesEvent) => (JsonNodeHelper.GetString(kubernetesEvent, "message") ?? JsonNodeHelper.GetString(kubernetesEvent, "note") ?? string.Empty).Trim();

}
