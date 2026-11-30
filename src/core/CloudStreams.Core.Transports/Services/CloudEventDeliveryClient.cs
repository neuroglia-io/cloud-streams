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
using CloudStreams.Core.Transports.Authentication;
using CloudStreams.Core.Transports.Secrets;
using Neuroglia.Eventing.CloudEvents;
using System.Net;

namespace CloudStreams.Core.Transports.Services;

/// <summary>
/// Represents where cloud events are delivered: an endpoint, the name of a <see cref="Resources.Sink"/>, or an addressable Kubernetes object
/// </summary>
/// <param name="Endpoint">The endpoint to deliver to, if any</param>
/// <param name="Sink">The name of the sink to deliver to, if any</param>
/// <param name="Namespace">The namespace of the resource that delivers, in which its sink, its addressable object and the secrets of its endpoint are looked for</param>
public sealed record DeliveryTarget(Endpoint? Endpoint, string? Sink, string? Namespace = null)
{

    /// <summary>
    /// Gets the addressable Kubernetes object to deliver to, if any
    /// </summary>
    public AddressableReference? Ref { get; init; }

    /// <summary>
    /// Gets where to send the cloud events the recipient responds with, if anywhere
    /// </summary>
    public DeliveryTarget? Reply { get; init; }

    /// <summary>
    /// Gets the target of the specified subscriber
    /// </summary>
    public static DeliveryTarget Of(Subscriber subscriber, string? @namespace) => new(subscriber.Endpoint, subscriber.Sink, @namespace)
    {
        Ref = subscriber.Ref,
        Reply = subscriber.Reply == null ? null : Of(subscriber.Reply, @namespace)
    };

    /// <summary>
    /// Gets the target of the specified destination
    /// </summary>
    public static DeliveryTarget Of(Destination destination, string? @namespace) => new(destination.Endpoint, destination.Sink, @namespace) { Ref = destination.Ref };

    /// <summary>
    /// Gets the target of the specified dead-letter policy
    /// </summary>
    public static DeliveryTarget Of(DeadLetterPolicy deadLetter, string? @namespace) => new(deadLetter.Endpoint, deadLetter.Sink, @namespace) { Ref = deadLetter.Ref };

    /// <inheritdoc/>
    public override string ToString() => this.Sink != null ? $"sink '{this.Sink}'" : this.Ref != null ? this.Ref.ToString() : $"'{this.Endpoint}'";

}

/// <summary>
/// Represents the service used to deliver cloud events, or batches of cloud events, to subscribers and dead-letter services: to endpoints or sinks, over HTTP or
/// over the transport the scheme of their address selects, authenticated as their endpoint configures (see #163, #218)
/// </summary>
/// <param name="httpClient">The service used to perform HTTP requests</param>
/// <param name="sinks">The transports, other than HTTP, cloud events can be delivered over</param>
/// <param name="credentials">The service used to resolve the credentials of endpoints, if any</param>
/// <param name="endpoints">The service used to resolve the endpoints of sinks, if any</param>
/// <param name="secrets">The service used to read the signing secrets of endpoints, if any</param>
/// <param name="timeProvider">The service used to tell the time requests are signed at</param>
/// <param name="addressables">The service used to resolve the addresses of the Kubernetes objects targets refer to, if any, which only Kubernetes mode has</param>
/// <remarks>
/// <para>
/// Whatever the transport, a failed delivery is reported as an <see cref="HttpRequestException"/>: with the status code the subscriber responded with, if it refused the
/// cloud events, or without one if it could not be reached, or if its sink, its secret or its token could not be resolved, which retry policies always retry.
/// Retries, circuit breakers and dead letters therefore work the same with every transport
/// </para>
/// <para>
/// Endpoints that configure signing are signed following the Standard Webhooks specification, over the exact bytes sent: the <c>webhook-id</c> header, which callers
/// set, is then signed with the time of the attempt
/// </para>
/// <para>
/// A target that refers to an addressable Kubernetes object is delivered to over HTTP, at the address the object reports. A target with a reply destination reads
/// the cloud events the recipient responds with, as Knative subscribers reply, and sends them there: a reply that can't be sent fails the delivery
/// </para>
/// </remarks>
public class CloudEventDeliveryClient(HttpClient httpClient, IEnumerable<ICloudEventSink>? sinks = null, ICredentialResolver? credentials = null, IEndpointResolver? endpoints = null, ISecretStore? secrets = null, TimeProvider? timeProvider = null, IAddressableResolver? addressables = null)
{

    /// <summary>
    /// Gets the maximum size, in bytes, of a response read for the cloud events a subscriber replies with
    /// </summary>
    public const int MaxReplySize = 4 * 1024 * 1024;

    /// <summary>
    /// Gets the service used to perform HTTP requests
    /// </summary>
    protected HttpClient HttpClient { get; } = httpClient;

    /// <summary>
    /// Gets the transports, other than HTTP, cloud events can be delivered over
    /// </summary>
    protected IReadOnlyList<ICloudEventSink> Sinks { get; } = sinks?.ToList() ?? [];

    /// <summary>
    /// Delivers the specified cloud event
    /// </summary>
    /// <param name="target">Where to deliver the cloud event</param>
    /// <param name="e">The cloud event to deliver</param>
    /// <param name="headers">The headers to send</param>
    /// <param name="description">A description of the recipient, used in error messages</param>
    /// <param name="cancellationToken">A <see cref="CancellationToken"/>, which may bound the duration of the delivery</param>
    /// <returns>The success status code the recipient responded with, or <see cref="HttpStatusCode.OK"/> if the transport has no status codes</returns>
    /// <exception cref="HttpRequestException">The recipient could not be reached, or refused the cloud event</exception>
    public virtual Task<HttpStatusCode> SendAsync(DeliveryTarget target, CloudEvent e, IEnumerable<KeyValuePair<string, string>> headers, string description, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(e);
        return this.DeliverAsync(target, [e], false, headers, description, cancellationToken);
    }

    /// <summary>
    /// Delivers the specified cloud events, as a batch
    /// </summary>
    /// <param name="target">Where to deliver the cloud events</param>
    /// <param name="events">The cloud events to deliver, in order</param>
    /// <param name="headers">The headers to send</param>
    /// <param name="description">A description of the recipient, used in error messages</param>
    /// <param name="cancellationToken">A <see cref="CancellationToken"/>, which may bound the duration of the delivery</param>
    /// <returns>The success status code the recipient responded with, or <see cref="HttpStatusCode.OK"/> if the transport has no status codes</returns>
    /// <exception cref="HttpRequestException">The recipient could not be reached, or refused the cloud events</exception>
    /// <remarks>Over HTTP, the batch is posted as <c>application/cloudevents-batch+json</c>. Over transports without batches, each cloud event is a message of its own</remarks>
    public virtual Task<HttpStatusCode> SendBatchAsync(DeliveryTarget target, IReadOnlyList<CloudEvent> events, IEnumerable<KeyValuePair<string, string>> headers, string description, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(events);
        return this.DeliverAsync(target, events, true, headers, description, cancellationToken);
    }

    /// <summary>
    /// Delivers the specified cloud events
    /// </summary>
    protected virtual async Task<HttpStatusCode> DeliverAsync(DeliveryTarget target, IReadOnlyList<CloudEvent> events, bool batch, IEnumerable<KeyValuePair<string, string>> headers, string description, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(headers);
        Endpoint endpoint;
        TransportCredentials? resolvedCredentials;
        IReadOnlyList<byte[]>? signingKeys = null;
        try
        {
            endpoint = target.Endpoint
                ?? (target.Sink != null ? (endpoints == null ? throw new InvalidOperationException($"The sink '{target.Sink}' cannot be resolved here")
                    : await endpoints.GetSinkEndpointAsync(target.Sink, target.Namespace, cancellationToken).ConfigureAwait(false))
                : target.Ref != null ? new Endpoint(addressables == null ? throw new InvalidOperationException($"The {target.Ref} cannot be resolved here: references to Kubernetes objects are only resolved in Kubernetes mode")
                    : await addressables.ResolveAsync(target.Ref, target.Namespace, cancellationToken).ConfigureAwait(false))
                : throw new InvalidOperationException($"{description} has neither an endpoint, a sink nor a reference to a Kubernetes object"));
            resolvedCredentials = endpoint.Authentication == null ? null
                : credentials == null ? throw new InvalidOperationException("Authenticated endpoints cannot be delivered to here")
                : await credentials.ResolveAsync(endpoint.Authentication, target.Namespace, cancellationToken).ConfigureAwait(false);
            if (endpoint.Signing != null && !TransportAddress.IsTransport(endpoint.Uri)) signingKeys = await WebhookSignature.ResolveKeysAsync(secrets, endpoint.Signing, target.Namespace, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // a missing sink, secret or token may be fixed by an operator: the delivery fails, and is retried, rather than faulting the subscription at once
            throw new HttpRequestException($"{description} at {target} could not be delivered to: {ex.Message}", ex);
        }
        var uri = endpoint.Uri;
        if (!TransportAddress.IsTransport(uri))
        {
            using var content = batch ? events.ToBatchHttpContent() : events[0].ToHttpContent();
            using var request = new HttpRequestMessage(HttpMethod.Post, uri) { Content = content };
            foreach (var (name, value) in headers) request.Headers.TryAddWithoutValidation(name, value);
            try { if (resolvedCredentials != null) await resolvedCredentials.AuthenticateAsync(request, cancellationToken).ConfigureAwait(false); }
            catch (Exception ex) when (ex is not OperationCanceledException) { throw new HttpRequestException($"{description} at {target} could not be authenticated to: {ex.Message}", ex); }
            if (signingKeys != null) await SignAsync(request, signingKeys, (timeProvider ?? TimeProvider.System).GetUtcNow(), cancellationToken).ConfigureAwait(false);
            if (target.Reply == null) return await this.SendAsync(request, description, cancellationToken).ConfigureAwait(false);
            var (status, replies) = await this.SendAndReadRepliesAsync(request, description, cancellationToken).ConfigureAwait(false);
            if (replies.Count > 0) await this.ReplyAsync(target, replies, description, cancellationToken).ConfigureAwait(false);
            return status;
        }
        if (!TransportAddress.TryParse(uri, false, out var address, out var error)) throw new HttpRequestException($"{description} has an invalid address '{uri}': {error}");
        var sink = this.Sinks.FirstOrDefault(s => s.Schemes.Contains(address.Scheme)) ?? throw new HttpRequestException($"The '{address.Scheme}' transport, which {description.ToLowerInvariant()} at '{uri}' uses, is not supported here");
        try
        {
            await sink.SendAsync(address, resolvedCredentials, events, [.. headers], cancellationToken).ConfigureAwait(false);
            return HttpStatusCode.OK;
        }
        catch (Exception ex) when (ex is not HttpRequestException && ex is not OperationCanceledException)
        {
            throw new HttpRequestException($"{description} at '{uri}' could not be delivered to: {ex.Message}", ex);
        }
    }

    /// <summary>
    /// Sends the specified HTTP request
    /// </summary>
    /// <param name="request">The request to send</param>
    /// <param name="description">A description of the recipient, used in error messages</param>
    /// <param name="cancellationToken">A <see cref="CancellationToken"/>, which may bound the duration of the request</param>
    /// <returns>The success status code the recipient responded with</returns>
    /// <exception cref="HttpRequestException">The recipient could not be reached, or responded with a non-success status code, which the exception carries</exception>
    protected virtual async Task<HttpStatusCode> SendAsync(HttpRequestMessage request, string description, CancellationToken cancellationToken)
    {
        using var response = await this.HttpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);
        await EnsureSuccessAsync(response, description, cancellationToken).ConfigureAwait(false);
        return response.StatusCode;
    }

    /// <summary>
    /// Sends the specified HTTP request, and reads the cloud events the recipient replies with, as Knative subscribers do
    /// </summary>
    /// <param name="request">The request to send</param>
    /// <param name="description">A description of the recipient, used in error messages</param>
    /// <param name="cancellationToken">A <see cref="CancellationToken"/>, which may bound the duration of the request</param>
    /// <returns>The success status code the recipient responded with, and the cloud events its response carries, if any</returns>
    /// <exception cref="HttpRequestException">The recipient could not be reached, responded with a non-success status code, or with invalid cloud events</exception>
    protected virtual async Task<(HttpStatusCode Status, IReadOnlyList<CloudEvent> Replies)> SendAndReadRepliesAsync(HttpRequestMessage request, string description, CancellationToken cancellationToken)
    {
        using var response = await this.HttpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        await EnsureSuccessAsync(response, description, cancellationToken).ConfigureAwait(false);
        if (response.Content.Headers.ContentLength > MaxReplySize) throw new HttpRequestException($"{description} replied with {response.Content.Headers.ContentLength} bytes, more than the {MaxReplySize} a reply may have");
        byte[] body;
        await using (var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false))
        {
            using var buffer = new MemoryStream();
            var chunk = new byte[81920];
            int read;
            while ((read = await stream.ReadAsync(chunk, cancellationToken).ConfigureAwait(false)) > 0)
            {
                if (buffer.Length + read > MaxReplySize) throw new HttpRequestException($"{description} replied with more than the {MaxReplySize} bytes a reply may have");
                buffer.Write(chunk, 0, read);
            }
            body = buffer.ToArray();
        }
        var headers = response.Headers.Concat(response.Content.Headers).Select(h => new KeyValuePair<string, string?>(h.Key, string.Join(',', h.Value)));
        try { return (response.StatusCode, CloudEventHttpBinding.ReadMessage(response.Content.Headers.ContentType?.ToString(), headers, body, Neuroglia.Serialization.Json.JsonSerializer.Default)); }
        catch (FormatException ex) { throw new HttpRequestException($"{description} replied with an invalid cloud event: {ex.Message}", ex); }
    }

    /// <summary>
    /// Sends the cloud events a recipient replied with to where the target's replies go
    /// </summary>
    /// <param name="target">The target that replied</param>
    /// <param name="replies">The cloud events the target replied with</param>
    /// <param name="description">A description of the recipient that replied, used in error messages</param>
    /// <param name="cancellationToken">A <see cref="CancellationToken"/></param>
    /// <returns>A new awaitable <see cref="Task"/></returns>
    /// <exception cref="HttpRequestException">The replies could not be sent, which fails the delivery they answer, so that it is retried</exception>
    protected virtual async Task ReplyAsync(DeliveryTarget target, IReadOnlyList<CloudEvent> replies, string description, CancellationToken cancellationToken)
    {
        // the replies are not replied to: a reply destination's own response is ignored
        var destination = target.Reply! with { Reply = null };
        try
        {
            if (replies.Count == 1) await this.DeliverAsync(destination, replies, false, [], "The reply destination", cancellationToken).ConfigureAwait(false);
            else await this.DeliverAsync(destination, replies, true, [], "The reply destination", cancellationToken).ConfigureAwait(false);
        }
        catch (HttpRequestException ex)
        {
            // the status code of the reply destination is not the subscriber's: a refused reply is retried, whatever the retry policy of the subscriber's status codes
            throw new HttpRequestException($"{description} replied with {(replies.Count == 1 ? "a cloud event" : $"{replies.Count} cloud events")}, which could not be sent to {destination}: {ex.Message}", ex);
        }
    }

    /// <summary>
    /// Ensures that the specified response has a success status code
    /// </summary>
    static async Task EnsureSuccessAsync(HttpResponseMessage response, string description, CancellationToken cancellationToken)
    {
        if (response.IsSuccessStatusCode) return;
        var reason = $"{description} responded with a non-success status code '{response.StatusCode}'";
        var responseContent = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        if (!string.IsNullOrWhiteSpace(responseContent)) reason = $"{reason}: {responseContent}";
        throw new HttpRequestException(reason, null, response.StatusCode);
    }

    /// <summary>
    /// Signs the specified request, following the Standard Webhooks specification
    /// </summary>
    /// <param name="request">The request to sign</param>
    /// <param name="keys">The keys to sign the request with</param>
    /// <param name="now">The time the request is sent at</param>
    /// <param name="cancellationToken">A <see cref="CancellationToken"/></param>
    /// <returns>A new awaitable <see cref="Task"/></returns>
    /// <remarks>A request without a <c>webhook-id</c> header is given a new one, which a retry of it does not share</remarks>
    protected static async Task SignAsync(HttpRequestMessage request, IReadOnlyList<byte[]> keys, DateTimeOffset now, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(keys);
        string id;
        if (request.Headers.TryGetValues(WebhookSignature.IdHeader, out var ids)) id = ids.First();
        else
        {
            id = $"msg_{Guid.NewGuid():N}";
            request.Headers.TryAddWithoutValidation(WebhookSignature.IdHeader, id);
        }
        var body = request.Content == null ? [] : await request.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
        var timestamp = now.ToUnixTimeSeconds();
        request.Headers.Remove(WebhookSignature.TimestampHeader);
        request.Headers.Remove(WebhookSignature.SignatureHeader);
        request.Headers.TryAddWithoutValidation(WebhookSignature.TimestampHeader, timestamp.ToString(System.Globalization.CultureInfo.InvariantCulture));
        request.Headers.TryAddWithoutValidation(WebhookSignature.SignatureHeader, WebhookSignature.Sign(keys, id, timestamp, body));
    }

}
