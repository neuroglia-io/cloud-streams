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
/// Represents the client of the Cloud Streams aggregated API (<c>subresources.cloud-streams.io/v1</c>), served through the Kubernetes API server
/// </summary>
/// <param name="connection">The connection to the Kubernetes API server</param>
public class AggregatedApiClient(KubernetesConnection connection)
{

    /// <summary>
    /// Gets the API group of the Cloud Streams aggregated API
    /// </summary>
    public const string Group = "subresources.cloud-streams.io";
    /// <summary>
    /// Gets the API version of the Cloud Streams aggregated API
    /// </summary>
    public const string Version = "v1";
    /// <summary>
    /// Gets the path of the Cloud Streams aggregated API
    /// </summary>
    public const string BasePath = $"/apis/{Group}/{Version}";
    /// <summary>
    /// Gets the message printed when the Cloud Streams aggregated API is not installed
    /// </summary>
    public const string NotInstalledMessage = $"the Cloud Streams aggregated API ({Group}/{Version}) is not installed in this cluster: install the Cloud Streams chart with the value 'api.aggregation.enabled=true'";

    Task<bool>? discovery;

    /// <summary>
    /// Gets the connection to the Kubernetes API server
    /// </summary>
    protected KubernetesConnection Connection { get; } = connection;

    /// <summary>
    /// Gets the health of a subscription
    /// </summary>
    /// <param name="namespace">The namespace of the subscription</param>
    /// <param name="name">The name of the subscription</param>
    /// <param name="cancellationToken">A <see cref="CancellationToken"/></param>
    /// <returns>The health of the subscription</returns>
    public virtual Task<JsonNode?> GetHealthAsync(string @namespace, string name, CancellationToken cancellationToken = default) => this.SendAsync(HttpMethod.Get, SubresourcePath(@namespace, name, "health"), null, cancellationToken);

    /// <summary>
    /// Suspends a subscription
    /// </summary>
    /// <param name="namespace">The namespace of the subscription</param>
    /// <param name="name">The name of the subscription</param>
    /// <param name="cancellationToken">A <see cref="CancellationToken"/></param>
    /// <returns>The suspended subscription</returns>
    public virtual Task<JsonNode?> SuspendAsync(string @namespace, string name, CancellationToken cancellationToken = default) => this.SendAsync(HttpMethod.Post, SubresourcePath(@namespace, name, "suspend"), null, cancellationToken);

    /// <summary>
    /// Resumes a subscription, clearing its fault if it is faulted, so that the event it faulted on is retried
    /// </summary>
    /// <param name="namespace">The namespace of the subscription</param>
    /// <param name="name">The name of the subscription</param>
    /// <param name="cancellationToken">A <see cref="CancellationToken"/></param>
    /// <returns>The resumed subscription</returns>
    public virtual Task<JsonNode?> ResumeAsync(string @namespace, string name, CancellationToken cancellationToken = default) => this.SendAsync(HttpMethod.Post, SubresourcePath(@namespace, name, "resume"), null, cancellationToken);

    /// <summary>
    /// Skips the cloud event a subscription faulted on
    /// </summary>
    /// <param name="namespace">The namespace of the subscription</param>
    /// <param name="name">The name of the subscription</param>
    /// <param name="offset">The offset of the cloud event to skip, which must be the faulted offset of the subscription</param>
    /// <param name="cancellationToken">A <see cref="CancellationToken"/></param>
    /// <returns>The subscription</returns>
    public virtual Task<JsonNode?> SkipAsync(string @namespace, string name, ulong offset, CancellationToken cancellationToken = default) => this.SendAsync(HttpMethod.Post, $"{SubresourcePath(@namespace, name, "skip")}?offset={offset.ToString(CultureInfo.InvariantCulture)}", null, cancellationToken);

    /// <summary>
    /// Replays the cloud events of a subscription
    /// </summary>
    /// <param name="namespace">The namespace of the subscription</param>
    /// <param name="name">The name of the subscription</param>
    /// <param name="from">The date and time from which to replay, if any. Defaults to the start of the stream</param>
    /// <param name="cancellationToken">A <see cref="CancellationToken"/></param>
    /// <returns>The subscription</returns>
    public virtual Task<JsonNode?> ReplayAsync(string @namespace, string name, DateTimeOffset? from = null, CancellationToken cancellationToken = default)
    {
        var path = SubresourcePath(@namespace, name, "replay");
        if (from.HasValue) path += $"?from={Uri.EscapeDataString(from.Value.ToString("o", CultureInfo.InvariantCulture))}";
        return this.SendAsync(HttpMethod.Post, path, null, cancellationToken);
    }

    /// <summary>
    /// Lists the dead letters of a subscription
    /// </summary>
    /// <param name="namespace">The namespace of the subscription</param>
    /// <param name="name">The name of the subscription</param>
    /// <param name="forwards">A boolean indicating whether to read the dead letters from the oldest, rather than from the most recent</param>
    /// <param name="offset">The offset of the dead letter to start reading from, if any</param>
    /// <param name="length">The maximum amount of dead letters to read, if any</param>
    /// <param name="cancellationToken">A <see cref="CancellationToken"/></param>
    /// <returns>The dead letters</returns>
    public virtual async Task<JsonArray> ListDeadLettersAsync(string @namespace, string name, bool forwards, ulong? offset, int? length, CancellationToken cancellationToken = default)
    {
        var query = new StreamReadQuery(offset, length, forwards).ToQueryString();
        return AsArray(await this.SendAsync(HttpMethod.Get, $"{SubresourcePath(@namespace, name, "deadletters")}{query}", null, cancellationToken).ConfigureAwait(false));
    }

    /// <summary>
    /// Redelivers a dead letter, or a recorded cloud event, once to the subscriber of a subscription
    /// </summary>
    /// <param name="namespace">The namespace of the subscription</param>
    /// <param name="name">The name of the subscription</param>
    /// <param name="request">The body of the request, built by <see cref="RedeliveryRequestHelper"/></param>
    /// <param name="cancellationToken">A <see cref="CancellationToken"/></param>
    /// <returns>The description of the redelivery</returns>
    public virtual Task<JsonNode?> RedeliverAsync(string @namespace, string name, JsonObject request, CancellationToken cancellationToken = default) => this.SendAsync(HttpMethod.Post, SubresourcePath(@namespace, name, "redeliver"), request, cancellationToken);

    /// <summary>
    /// Reads the cloud event stream, or one of its partitions
    /// </summary>
    /// <param name="namespace">The namespace whose cloud events to read</param>
    /// <param name="query">The read to perform</param>
    /// <param name="cancellationToken">A <see cref="CancellationToken"/></param>
    /// <returns>The records read</returns>
    public virtual async Task<JsonArray> ReadCloudEventsAsync(string @namespace, StreamReadQuery query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);
        return AsArray(await this.SendAsync(HttpMethod.Get, $"{BasePath}/namespaces/{Uri.EscapeDataString(@namespace)}/cloudevents{query.ToQueryString()}", null, cancellationToken).ConfigureAwait(false));
    }

    /// <summary>
    /// Traces a recorded cloud event: how it was ingested, and what happened to it for every subscription of its namespace
    /// </summary>
    /// <param name="namespace">The namespace of the cloud event</param>
    /// <param name="id">The id of the cloud event</param>
    /// <param name="source">The source of the cloud event, if any</param>
    /// <param name="cancellationToken">A <see cref="CancellationToken"/></param>
    /// <returns>The trace of the cloud event</returns>
    public virtual Task<JsonNode?> TraceAsync(string @namespace, string id, string? source, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        var query = string.IsNullOrWhiteSpace(source) ? string.Empty : $"?source={Uri.EscapeDataString(source)}";
        return this.SendAsync(HttpMethod.Get, $"{BasePath}/namespaces/{Uri.EscapeDataString(@namespace)}/cloudevents/{Uri.EscapeDataString(id)}/trace{query}", null, cancellationToken);
    }

    /// <summary>
    /// Gets the AsyncAPI document that describes the gateways and the subscriptions of the specified namespace
    /// </summary>
    /// <param name="namespace">The namespace to describe</param>
    /// <param name="gateway">The name of the only gateway to describe, if any</param>
    /// <param name="cancellationToken">A <see cref="CancellationToken"/></param>
    /// <returns>The AsyncAPI document</returns>
    public virtual Task<JsonNode?> GetAsyncApiDocumentAsync(string @namespace, string? gateway, CancellationToken cancellationToken = default)
    {
        var query = string.IsNullOrWhiteSpace(gateway) ? string.Empty : $"?gateway={Uri.EscapeDataString(gateway)}";
        return this.SendAsync(HttpMethod.Get, $"{BasePath}/namespaces/{Uri.EscapeDataString(@namespace)}/asyncapi{query}", null, cancellationToken);
    }

    /// <summary>
    /// Determines whether the Cloud Streams aggregated API is installed, by requesting its discovery document. The result is cached
    /// </summary>
    /// <param name="cancellationToken">A <see cref="CancellationToken"/></param>
    /// <returns>A boolean indicating whether the Cloud Streams aggregated API is installed</returns>
    public virtual Task<bool> IsInstalledAsync(CancellationToken cancellationToken = default) => this.discovery ??= this.DiscoverAsync(cancellationToken);

    async Task<bool> DiscoverAsync(CancellationToken cancellationToken)
    {
        try
        {
            await this.Connection.SendAsync(HttpMethod.Get, BasePath, null, cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (KubernetesApiException ex) when (ex.StatusCode == HttpStatusCode.NotFound)
        {
            return false;
        }
        catch (KubernetesApiException)
        {
            // the group is registered but cannot be discovered (e.g. its backing service is unavailable): the error of the request itself is more telling
            return true;
        }
    }

    /// <summary>
    /// Sends a request to the Cloud Streams aggregated API, translating the errors that denote its absence or unavailability
    /// </summary>
    /// <param name="method">The HTTP method of the request</param>
    /// <param name="path">The path, and query if any, of the request</param>
    /// <param name="body">The JSON body of the request, if any</param>
    /// <param name="cancellationToken">A <see cref="CancellationToken"/></param>
    /// <returns>The JSON body of the response, if any</returns>
    protected virtual async Task<JsonNode?> SendAsync(HttpMethod method, string path, JsonNode? body, CancellationToken cancellationToken)
    {
        // actions always carry a JSON body, an empty object if they take no parameters
        if (body == null && method == HttpMethod.Post) body = new JsonObject();
        try
        {
            return await this.Connection.SendAsync(method, path, body, cancellationToken).ConfigureAwait(false);
        }
        catch (KubernetesApiException ex) when (ex.StatusCode == HttpStatusCode.NotFound)
        {
            if (!await this.IsInstalledAsync(cancellationToken).ConfigureAwait(false)) throw new KubernetesApiException(ex.StatusCode, ex.Reason, NotInstalledMessage) { IsAggregatedApiMissing = true };
            throw;
        }
        catch (KubernetesApiException ex) when (ex.StatusCode == HttpStatusCode.ServiceUnavailable)
        {
            throw new KubernetesApiException(ex.StatusCode, ex.Reason, $"{ex.Message} (the Cloud Streams aggregated API is registered, but its backing service is unavailable: check the Cloud Streams API pods and 'kubectl get apiservice {Version}.{Group}')");
        }
    }

    static string SubresourcePath(string @namespace, string name, string subresource) => $"{BasePath}/namespaces/{Uri.EscapeDataString(@namespace)}/subscriptions/{Uri.EscapeDataString(name)}/{subresource}";

    static JsonArray AsArray(JsonNode? node) => node switch
    {
        JsonArray array => array,
        JsonObject list when list["items"] is JsonArray items => items,
        null => [],
        _ => throw new CommandException($"the server returned an unexpected payload: expected an array, got {node.GetValueKind().ToString().ToLowerInvariant()}")
    };

}
