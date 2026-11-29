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

namespace CloudStreams.Kubectl.Services;

/// <summary>
/// Reads <c>subscriptions.cloud-streams.io</c> custom resources, and the Kubernetes events that concern them, through the plain Kubernetes API
/// </summary>
/// <param name="connection">The connection to the Kubernetes API server</param>
public class SubscriptionClient(KubernetesConnection connection)
{

    const string BasePath = $"/apis/{SubscriptionHelper.Group}/{SubscriptionHelper.Version}";

    /// <summary>
    /// Gets the connection to the Kubernetes API server
    /// </summary>
    protected KubernetesConnection Connection { get; } = connection;

    /// <summary>
    /// Gets a subscription
    /// </summary>
    /// <param name="namespace">The namespace of the subscription</param>
    /// <param name="name">The name of the subscription</param>
    /// <param name="cancellationToken">A <see cref="CancellationToken"/></param>
    /// <returns>The subscription</returns>
    public virtual async Task<JsonObject> GetAsync(string @namespace, string name, CancellationToken cancellationToken = default)
    {
        var subscription = await this.SendAsync($"{BasePath}/namespaces/{Uri.EscapeDataString(@namespace)}/{SubscriptionHelper.Plural}/{Uri.EscapeDataString(name)}", cancellationToken).ConfigureAwait(false);
        return subscription as JsonObject ?? throw new CommandException($"the server returned an unexpected payload for {SubscriptionHelper.Reference(name)}");
    }

    /// <summary>
    /// Lists subscriptions
    /// </summary>
    /// <param name="namespace">The namespace of the subscriptions to list, or null to list the subscriptions of all namespaces</param>
    /// <param name="cancellationToken">A <see cref="CancellationToken"/></param>
    /// <returns>The <c>SubscriptionList</c></returns>
    public virtual async Task<JsonObject> ListAsync(string? @namespace, CancellationToken cancellationToken = default)
    {
        var path = @namespace == null ? $"{BasePath}/{SubscriptionHelper.Plural}" : $"{BasePath}/namespaces/{Uri.EscapeDataString(@namespace)}/{SubscriptionHelper.Plural}";
        var list = await this.SendAsync(path, cancellationToken).ConfigureAwait(false) as JsonObject ?? throw new CommandException("the server returned an unexpected payload for the list of subscriptions");
        if (list["items"] is not JsonArray) list["items"] = new JsonArray();
        return list;
    }

    /// <summary>
    /// Lists the Kubernetes events that concern a subscription
    /// </summary>
    /// <param name="namespace">The namespace of the subscription</param>
    /// <param name="uid">The uid of the subscription</param>
    /// <param name="cancellationToken">A <see cref="CancellationToken"/></param>
    /// <returns>The events that concern the subscription, sorted from the oldest</returns>
    public virtual async Task<IReadOnlyList<JsonNode>> ListEventsAsync(string @namespace, string uid, CancellationToken cancellationToken = default)
    {
        var fieldSelector = Uri.EscapeDataString($"involvedObject.uid={uid}");
        var list = await this.Connection.SendAsync(HttpMethod.Get, $"/api/v1/namespaces/{Uri.EscapeDataString(@namespace)}/events?fieldSelector={fieldSelector}", null, cancellationToken).ConfigureAwait(false);
        return [.. (JsonNodeHelper.Get(list, "items") as JsonArray ?? []).OfType<JsonNode>().OrderBy(EventHelper.GetLastSeen)];
    }

    async Task<JsonNode?> SendAsync(string path, CancellationToken cancellationToken)
    {
        try
        {
            return await this.Connection.SendAsync(HttpMethod.Get, path, null, cancellationToken).ConfigureAwait(false);
        }
        catch (KubernetesApiException ex) when (ex.StatusCode == HttpStatusCode.NotFound && ex.Message.StartsWith("the server could not find the requested resource", StringComparison.Ordinal))
        {
            throw new KubernetesApiException(ex.StatusCode, ex.Reason, $"the server doesn't have a resource type \"{SubscriptionHelper.Plural}.{SubscriptionHelper.Group}\": is Cloud Streams installed in this cluster?");
        }
    }

}
