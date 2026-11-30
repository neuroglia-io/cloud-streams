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
using Google.Api.Gax;
using Google.Api.Gax.Grpc;
using Google.Apis.Auth.OAuth2;
using Google.Cloud.PubSub.V1;
using Google.Protobuf;
using Grpc.Core;
using Microsoft.Extensions.Logging;
using Neuroglia.Eventing.CloudEvents;
using Neuroglia.Serialization;
using System.Collections.Concurrent;

namespace CloudStreams.Core.Transports.Services;

/// <summary>
/// Delivers cloud events to Google Cloud Pub/Sub topics, and consumes cloud events from Pub/Sub subscriptions
/// </summary>
/// <param name="logger">The service used to perform logging</param>
/// <param name="serializer">The service used to serialize cloud events</param>
/// <remarks>
/// <para>
/// Cloud events are published as structured cloud events, whose attributes carry the headers of the delivery, and each publication is confirmed before the
/// delivery succeeds. With the address' <c>ordering=true</c>, the ordering key of a message is the cloud event's partition key or subject, so that a subscription
/// with message ordering receives the cloud events of a key in order
/// </para>
/// <para>
/// A consumed message is acknowledged once its cloud event has been handled, and negatively acknowledged otherwise, after a backoff, so that Pub/Sub redelivers it
/// following the subscription's retry policy
/// </para>
/// <para>
/// Without credentials, the application default credentials are used, e.g. GKE's Workload Identity. With an API key, the key is the JSON key of a service account.
/// The address' <c>emulator</c> parameter targets a Pub/Sub emulator instead
/// </para>
/// </remarks>
public sealed class PubSubTransport(ILogger<PubSubTransport> logger, IJsonSerializer serializer)
    : ICloudEventSink, ICloudEventFeedConsumer
{

    /// <summary>
    /// Gets the maximum amount of messages published at once
    /// </summary>
    public const int MaxBatchCount = 1000;

    /// <summary>
    /// Gets the maximum amount of messages a consumer handles at once
    /// </summary>
    public const int MaxOutstandingMessages = 16;

    readonly ConcurrentDictionary<string, Lazy<Task<PublisherServiceApiClient>>> _publishers = new();

    /// <inheritdoc/>
    public IReadOnlyList<string> Schemes { get; } = [TransportSchemes.PubSub];

    /// <summary>
    /// Gets the name of the resource, i.e. the topic or the subscription, the specified address refers to
    /// </summary>
    /// <param name="address">The address to get the resource of</param>
    /// <returns>The project, and the name of the resource</returns>
    public static (string Project, string Name) GetResource(TransportAddress address)
    {
        ArgumentNullException.ThrowIfNull(address);
        return (address.Uri.Host, address.Path.Split('/')[1]);
    }

    /// <inheritdoc/>
    public async Task SendAsync(TransportAddress address, TransportCredentials? credentials, IReadOnlyList<CloudEvent> events, IReadOnlyList<KeyValuePair<string, string>> headers, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(address);
        ArgumentNullException.ThrowIfNull(events);
        ArgumentNullException.ThrowIfNull(headers);
        var (project, topic) = GetResource(address);
        var ordering = bool.TryParse(address.GetParameter("ordering"), out var ordered) && ordered;
        var publisher = await this.GetPublisherAsync(address, credentials, cancellationToken).ConfigureAwait(false);
        foreach (var chunk in events.Chunk(MaxBatchCount))
        {
            var messages = chunk.Select(e =>
            {
                var message = new PubsubMessage() { Data = ByteString.CopyFrom(TransportMessageEncoding.Encode(e, serializer)) };
                message.Attributes[TransportMessageEncoding.ContentTypeHeader] = CloudEventContentType.Json;
                foreach (var (header, value) in headers) if (!string.IsNullOrEmpty(value)) message.Attributes[header] = value;
                if (ordering && TransportMessageEncoding.GetKey(e) is { } key) message.OrderingKey = key;
                return message;
            });
            try { await publisher.PublishAsync(TopicName.FromProjectTopic(project, topic), messages, CallSettings.FromCancellationToken(cancellationToken)).ConfigureAwait(false); }
            catch (RpcException ex) when (ex.StatusCode is StatusCode.NotFound or StatusCode.PermissionDenied or StatusCode.InvalidArgument or StatusCode.Unauthenticated)
            {
                throw new InvalidOperationException($"Pub/Sub refused the cloud events published to the topic '{topic}' of the project '{project}': {ex.Status.Detail}", ex);
            }
        }
    }

    /// <inheritdoc/>
    public async Task ConsumeAsync(TransportAddress address, TransportCredentials? credentials, string group, string name, Func<TransportMessage, CancellationToken, Task<bool>> handler, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(address);
        ArgumentNullException.ThrowIfNull(handler);
        var (project, subscription) = GetResource(address);
        var builder = new SubscriberClientBuilder()
        {
            SubscriptionName = SubscriptionName.FromProjectSubscription(project, subscription),
            ClientCount = 1,
            Settings = new SubscriberClient.Settings() { FlowControlSettings = new FlowControlSettings(MaxOutstandingMessages, null) }
        };
        Configure(builder, address, credentials);
        var subscriber = await builder.BuildAsync(cancellationToken).ConfigureAwait(false);
        using var registration = cancellationToken.Register(() => _ = subscriber.StopAsync(new SubscriberClient.ShutdownOptions() { Mode = SubscriberClient.ShutdownMode.NackImmediately, Timeout = TimeSpan.FromSeconds(10) }, CancellationToken.None));
        await subscriber.StartAsync(async (message, token) =>
        {
            var transportMessage = ToMessage(subscription, message);
            bool handled;
            try { handled = await handler(transportMessage, cancellationToken).ConfigureAwait(false); }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { return SubscriberClient.Reply.Nack; }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Failed to handle {message}", transportMessage.Description);
                handled = false;
            }
            if (handled) return SubscriberClient.Reply.Ack;
            // nacking immediately would redeliver the message as fast as it fails, unless the subscription has a retry policy
            try { await Task.Delay(TimeSpan.FromSeconds(Math.Min(5, message.GetDeliveryAttempt() ?? 1)), cancellationToken).ConfigureAwait(false); }
            catch (OperationCanceledException) { }
            return SubscriberClient.Reply.Nack;
        }).ConfigureAwait(false);
    }

    /// <summary>
    /// Converts the specified Pub/Sub message into a <see cref="TransportMessage"/>
    /// </summary>
    /// <param name="subscription">The name of the subscription the message was received from</param>
    /// <param name="message">The message to convert</param>
    /// <returns>A new <see cref="TransportMessage"/></returns>
    public static TransportMessage ToMessage(string subscription, PubsubMessage message)
    {
        ArgumentNullException.ThrowIfNull(message);
        string? contentType = null;
        var headers = new List<KeyValuePair<string, string?>>();
        foreach (var (key, value) in message.Attributes)
        {
            if (string.Equals(key, TransportMessageEncoding.ContentTypeHeader, StringComparison.OrdinalIgnoreCase)) contentType = value;
            else headers.Add(new(TransportMessageEncoding.NormalizeHeader(key), value));
        }
        // a message without a content type is a structured cloud event, unless it carries the attributes of one
        if (contentType == null && !headers.Any(h => h.Key == "ce-specversion")) contentType = CloudEventContentType.Json;
        return new(contentType, headers, message.Data.ToByteArray(), $"the message '{message.MessageId}' of subscription '{subscription}'");
    }

    Task<PublisherServiceApiClient> GetPublisherAsync(TransportAddress address, TransportCredentials? credentials, CancellationToken cancellationToken)
    {
        var key = $"{address.GetParameter("emulator")}|{credentials?.Fingerprint}";
        var publisher = this._publishers.GetOrAdd(key, _ => new(() =>
        {
            var builder = new PublisherServiceApiClientBuilder();
            Configure(builder, address, credentials);
            return builder.BuildAsync(CancellationToken.None);
        }));
        return publisher.Value.WaitAsync(cancellationToken);
    }

    static void Configure<TClient>(ClientBuilderBase<TClient> builder, TransportAddress address, TransportCredentials? credentials)
        where TClient : class
    {
        if (address.GetParameter("emulator") is { } emulator)
        {
            builder.Endpoint = emulator;
            builder.ChannelCredentials = ChannelCredentials.Insecure;
            return;
        }
        if (credentials == null) return;
        if (credentials.Scheme != Resources.AuthenticationScheme.ApiKey || string.IsNullOrWhiteSpace(credentials.ApiKey))
            throw new NotSupportedException($"The '{credentials.Scheme}' authentication scheme is not supported by '{address.Scheme}': use apiKey, whose key is the JSON key of a service account, or no authentication to use the application default credentials");
        builder.GoogleCredential = CredentialFactory.FromJson<ServiceAccountCredential>(credentials.ApiKey).ToGoogleCredential();
    }

}
