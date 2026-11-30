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

using Azure.Core;
using Azure.Identity;
using Azure.Messaging.ServiceBus;
using CloudStreams.Core.Transports.Authentication;
using Microsoft.Extensions.Logging;
using Neuroglia.Eventing.CloudEvents;
using Neuroglia.Serialization;
using System.Collections.Concurrent;

namespace CloudStreams.Core.Transports.Services;

/// <summary>
/// Delivers cloud events to Azure Service Bus queues and topics, and consumes cloud events from queues and the subscriptions of topics
/// </summary>
/// <param name="logger">The service used to perform logging</param>
/// <param name="serializer">The service used to serialize cloud events</param>
/// <remarks>
/// <para>
/// Cloud events are sent as structured cloud events, whose application properties carry the headers of the delivery, and whose message id is the cloud event's id,
/// so that an entity with duplicate detection drops redeliveries. With the address' <c>sessions=true</c>, the session of a message is the cloud event's partition key
/// or subject, so that a session-enabled entity delivers the cloud events of a key in order
/// </para>
/// <para>
/// Messages are consumed with peek-lock: a message is completed once its cloud event has been handled, and abandoned otherwise, after a backoff, so that Service Bus
/// redelivers it, until its maximum delivery count dead-letters it. From a session-enabled entity, with <c>sessions=true</c>, each session is consumed in order
/// </para>
/// <para>
/// Without credentials, <see cref="DefaultAzureCredential"/> is used, e.g. AKS' Workload Identity or a managed identity. With an API key, the key is a connection
/// string, e.g. with a shared access signature, or one of the emulator. With OAuth2 or OIDC, the token is issued for the scope <c>https://servicebus.azure.net/.default</c>
/// </para>
/// </remarks>
public sealed class ServiceBusTransport(ILogger<ServiceBusTransport> logger, IJsonSerializer serializer)
    : ICloudEventSink, ICloudEventFeedConsumer, IAsyncDisposable
{

    readonly ConcurrentDictionary<string, ServiceBusClient> _clients = new();
    readonly ConcurrentDictionary<string, ServiceBusSender> _senders = new();
    readonly Lazy<DefaultAzureCredential> _defaultCredential = new(() => new DefaultAzureCredential());

    /// <inheritdoc/>
    public IReadOnlyList<string> Schemes { get; } = [TransportSchemes.ServiceBus];

    /// <inheritdoc/>
    public async Task SendAsync(TransportAddress address, TransportCredentials? credentials, IReadOnlyList<CloudEvent> events, IReadOnlyList<KeyValuePair<string, string>> headers, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(address);
        ArgumentNullException.ThrowIfNull(events);
        ArgumentNullException.ThrowIfNull(headers);
        var (client, key) = this.GetClient(address, credentials);
        var sender = this._senders.GetOrAdd($"{key}|{address.Path}", _ => client.CreateSender(address.Path));
        var sessions = bool.TryParse(address.GetParameter("sessions"), out var enabled) && enabled;
        var pending = new Queue<ServiceBusMessage>(events.Select(e =>
        {
            var message = new ServiceBusMessage(TransportMessageEncoding.Encode(e, serializer)) { ContentType = CloudEventContentType.Json, MessageId = e.Id };
            foreach (var (header, value) in headers) if (!string.IsNullOrEmpty(value)) message.ApplicationProperties[header] = value;
            if (sessions) message.SessionId = TransportMessageEncoding.GetKey(e) ?? "default";
            return message;
        }));
        try
        {
            while (pending.Count > 0)
            {
                using var batch = await sender.CreateMessageBatchAsync(cancellationToken).ConfigureAwait(false);
                while (pending.Count > 0 && batch.TryAddMessage(pending.Peek())) pending.Dequeue();
                if (batch.Count == 0) throw new InvalidOperationException($"The cloud event '{pending.Peek().MessageId}' is larger than the {batch.MaxSizeInBytes} bytes a message of '{address.Path}' may have");
                await sender.SendMessagesAsync(batch, cancellationToken).ConfigureAwait(false);
            }
        }
        catch (ServiceBusException ex) when (ex.Reason is ServiceBusFailureReason.MessagingEntityNotFound or ServiceBusFailureReason.MessageSizeExceeded or ServiceBusFailureReason.MessagingEntityDisabled)
        {
            throw new InvalidOperationException($"Service Bus refused the cloud events sent to '{address.Path}': {ex.Message}", ex);
        }
    }

    /// <inheritdoc/>
    public async Task ConsumeAsync(TransportAddress address, TransportCredentials? credentials, string group, string name, Func<TransportMessage, CancellationToken, Task<bool>> handler, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(address);
        ArgumentNullException.ThrowIfNull(handler);
        var (client, _) = this.GetClient(address, credentials);
        var entity = address.GetParameter("subscription") is { } subscription ? $"{address.Path}/subscriptions/{subscription}" : address.Path;
        var stopped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        async Task HandleAsync(ServiceBusReceivedMessage message, Func<ServiceBusReceivedMessage, Task> complete, Func<ServiceBusReceivedMessage, Task> abandon)
        {
            var transportMessage = ToMessage(entity, message);
            bool handled;
            try { handled = await handler(transportMessage, cancellationToken).ConfigureAwait(false); }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { return; }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Failed to handle {message}", transportMessage.Description);
                handled = false;
            }
            if (handled)
            {
                await complete(message).ConfigureAwait(false);
                return;
            }
            // abandoning immediately would redeliver the message as fast as it fails
            try { await Task.Delay(TimeSpan.FromSeconds(Math.Min(5, message.DeliveryCount)), cancellationToken).ConfigureAwait(false); }
            catch (OperationCanceledException) { }
            await abandon(message).ConfigureAwait(false);
        }
        Task OnErrorAsync(ProcessErrorEventArgs e)
        {
            // an entity that doesn't exist, or that may not be read, stops the consumption, so that it is restarted, and the feed reports why
            if (e.Exception is ServiceBusException { Reason: ServiceBusFailureReason.MessagingEntityNotFound or ServiceBusFailureReason.MessagingEntityDisabled } || e.Exception is UnauthorizedAccessException)
                stopped.TrySetException(new InvalidOperationException($"The consumption of '{entity}' stopped: {e.Exception.Message}", e.Exception));
            else logger.LogWarning(e.Exception, "An error occurred while consuming '{entity}', during {source}", entity, e.ErrorSource);
            return Task.CompletedTask;
        }
        var subscriptionName = address.GetParameter("subscription");
        if (bool.TryParse(address.GetParameter("sessions"), out var sessions) && sessions)
        {
            var options = new ServiceBusSessionProcessorOptions() { AutoCompleteMessages = false, MaxConcurrentSessions = 8, MaxConcurrentCallsPerSession = 1, Identifier = $"cloud-streams-{group}-{name}" };
            await using var processor = subscriptionName == null ? client.CreateSessionProcessor(address.Path, options) : client.CreateSessionProcessor(address.Path, subscriptionName, options);
            processor.ProcessMessageAsync += e => HandleAsync(e.Message, m => e.CompleteMessageAsync(m, CancellationToken.None), m => e.AbandonMessageAsync(m, cancellationToken: CancellationToken.None));
            processor.ProcessErrorAsync += OnErrorAsync;
            await processor.StartProcessingAsync(cancellationToken).ConfigureAwait(false);
            await WaitAsync(stopped, cancellationToken).ConfigureAwait(false);
            await processor.StopProcessingAsync(CancellationToken.None).ConfigureAwait(false);
        }
        else
        {
            var options = new ServiceBusProcessorOptions() { AutoCompleteMessages = false, MaxConcurrentCalls = 1, PrefetchCount = 16, Identifier = $"cloud-streams-{group}-{name}" };
            await using var processor = subscriptionName == null ? client.CreateProcessor(address.Path, options) : client.CreateProcessor(address.Path, subscriptionName, options);
            processor.ProcessMessageAsync += e => HandleAsync(e.Message, m => e.CompleteMessageAsync(m, CancellationToken.None), m => e.AbandonMessageAsync(m, cancellationToken: CancellationToken.None));
            processor.ProcessErrorAsync += OnErrorAsync;
            await processor.StartProcessingAsync(cancellationToken).ConfigureAwait(false);
            await WaitAsync(stopped, cancellationToken).ConfigureAwait(false);
            await processor.StopProcessingAsync(CancellationToken.None).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Converts the specified Service Bus message into a <see cref="TransportMessage"/>
    /// </summary>
    /// <param name="entity">The path of the entity the message was received from</param>
    /// <param name="message">The message to convert</param>
    /// <returns>A new <see cref="TransportMessage"/></returns>
    public static TransportMessage ToMessage(string entity, ServiceBusReceivedMessage message)
    {
        ArgumentNullException.ThrowIfNull(message);
        var headers = message.ApplicationProperties.Select(p => new KeyValuePair<string, string?>(TransportMessageEncoding.NormalizeHeader(p.Key), TransportMessageEncoding.DecodeHeaderValue(p.Value))).ToList();
        var contentType = message.ContentType;
        // a message without a content type is a structured cloud event, unless it carries the attributes of one
        if (string.IsNullOrWhiteSpace(contentType) && !headers.Any(h => h.Key == "ce-specversion")) contentType = CloudEventContentType.Json;
        return new(contentType, headers, message.Body.ToArray(), $"the message '{message.MessageId}' of '{entity}'");
    }

    /// <summary>
    /// Gets the fully qualified namespace the specified connection string refers to
    /// </summary>
    /// <param name="connectionString">The connection string to read</param>
    /// <returns>The host of the connection string's endpoint, if any</returns>
    public static string? GetNamespace(string connectionString)
    {
        ArgumentNullException.ThrowIfNull(connectionString);
        foreach (var part in connectionString.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var separator = part.IndexOf('=');
            if (separator < 0 || !part[..separator].Equals("Endpoint", StringComparison.OrdinalIgnoreCase)) continue;
            return Uri.TryCreate(part[(separator + 1)..], UriKind.Absolute, out var endpoint) ? endpoint.Host : null;
        }
        return null;
    }

    static async Task WaitAsync(TaskCompletionSource stopped, CancellationToken cancellationToken)
    {
        using var registration = cancellationToken.Register(() => stopped.TrySetResult());
        await stopped.Task.ConfigureAwait(false);
    }

    (ServiceBusClient Client, string Key) GetClient(TransportAddress address, TransportCredentials? credentials)
    {
        if (TransportAddress.CheckCredentials(address, credentials?.Scheme) is { } error) throw new InvalidOperationException(error);
        var key = $"{address.Uri.Host}|{credentials?.Fingerprint}";
        var client = this._clients.GetOrAdd(key, _ =>
        {
            if (credentials == null) return new ServiceBusClient(address.Uri.Host, this._defaultCredential.Value);
            if (credentials.Scheme == Resources.AuthenticationScheme.ApiKey)
            {
                var connectionString = credentials.ApiKey ?? throw new InvalidOperationException("The API key of a Service Bus endpoint must be a connection string");
                // a connection string of another namespace would silently send the cloud events there
                if (!string.Equals(GetNamespace(connectionString), address.Uri.Host, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException($"The connection string of the endpoint refers to the namespace '{GetNamespace(connectionString)}', not to '{address.Uri.Host}'");
                return new ServiceBusClient(connectionString);
            }
            if (!credentials.IsToken) throw new NotSupportedException($"The '{credentials.Scheme}' authentication scheme is not supported by '{address.Scheme}': use apiKey, whose key is a connection string, oauth2 or oidc, or no authentication to use the default Azure credentials");
            return new ServiceBusClient(address.Uri.Host, new TransportTokenCredential(credentials));
        });
        return (client, key);
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        foreach (var sender in this._senders.Values) await sender.DisposeAsync().ConfigureAwait(false);
        foreach (var client in this._clients.Values) await client.DisposeAsync().ConfigureAwait(false);
        this._senders.Clear();
        this._clients.Clear();
    }

    /// <summary>
    /// Represents the <see cref="TokenCredential"/> that authenticates with the tokens of <see cref="TransportCredentials"/>, e.g. issued with the OAuth2 client
    /// credentials of an Entra ID application
    /// </summary>
    /// <param name="credentials">The credentials whose tokens to use</param>
    sealed class TransportTokenCredential(TransportCredentials credentials)
        : TokenCredential
    {

        public override Azure.Core.AccessToken GetToken(TokenRequestContext requestContext, CancellationToken cancellationToken) => this.GetTokenAsync(requestContext, cancellationToken).AsTask().GetAwaiter().GetResult();

        public override async ValueTask<Azure.Core.AccessToken> GetTokenAsync(TokenRequestContext requestContext, CancellationToken cancellationToken)
        {
            var token = await credentials.GetTokenAsync(cancellationToken).ConfigureAwait(false);
            return new(token.Value, token.ExpiresAt == DateTimeOffset.MaxValue ? DateTimeOffset.UtcNow.AddHours(1) : token.ExpiresAt);
        }

    }

}
