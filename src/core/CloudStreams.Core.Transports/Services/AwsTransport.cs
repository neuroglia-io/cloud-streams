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

using Amazon;
using Amazon.Runtime;
using Amazon.SimpleNotificationService;
using Amazon.SimpleNotificationService.Model;
using Amazon.SQS;
using Amazon.SQS.Model;
using CloudStreams.Core.Transports.Authentication;
using Microsoft.Extensions.Logging;
using Neuroglia.Eventing.CloudEvents;
using Neuroglia.Serialization;
using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using SnsMessageAttribute = Amazon.SimpleNotificationService.Model.MessageAttributeValue;
using SqsMessageAttribute = Amazon.SQS.Model.MessageAttributeValue;

namespace CloudStreams.Core.Transports.Services;

/// <summary>
/// Delivers cloud events to Amazon SQS queues and SNS topics, and consumes cloud events from SQS queues
/// </summary>
/// <param name="logger">The service used to perform logging</param>
/// <param name="serializer">The service used to serialize cloud events</param>
/// <remarks>
/// <para>
/// Cloud events are sent as structured cloud events, whose message attributes carry the headers of the delivery, in batches of up to 10. To a FIFO queue or topic,
/// the message group is the value of the context attribute the address' <c>group</c> parameter names, by default the cloud event's partition key or subject, and
/// the deduplication id is its id, so that a redelivery within 5 minutes is dropped
/// </para>
/// <para>
/// A consumed message is deleted once its cloud event has been handled. One that is not is made visible again after a backoff, and, from a FIFO queue, the
/// messages received after it are too, so that their order is kept. Messages that SNS delivered without raw message delivery are unwrapped
/// </para>
/// <para>
/// Without credentials, the default credentials of the AWS SDK are used: the environment, an EKS Pod Identity or a web identity, e.g. IAM roles for service
/// accounts, or the instance's profile
/// </para>
/// </remarks>
public sealed class AwsTransport(ILogger<AwsTransport> logger, IJsonSerializer serializer)
    : ICloudEventSink, ICloudEventFeedConsumer, IDisposable
{

    /// <summary>
    /// Gets the maximum amount of messages SQS and SNS accept in a batch
    /// </summary>
    public const int MaxBatchCount = 10;

    /// <summary>
    /// Gets the maximum size, in bytes, of the messages of a batch, a little less than the 256 KiB SQS and SNS accept, to leave room for the attributes
    /// </summary>
    public const int MaxBatchSize = 240 * 1024;

    /// <summary>
    /// Gets the name of the message attribute that carries the content type of the message
    /// </summary>
    public const string ContentTypeAttribute = TransportMessageEncoding.ContentTypeHeader;

    readonly ConcurrentDictionary<string, AmazonSQSClient> _sqs = new();
    readonly ConcurrentDictionary<string, AmazonSimpleNotificationServiceClient> _sns = new();

    /// <inheritdoc/>
    public IReadOnlyList<string> Schemes { get; } = [TransportSchemes.Sqs, TransportSchemes.Sns];

    /// <summary>
    /// Gets the URL of the specified SQS queue
    /// </summary>
    /// <param name="address">The address of the queue</param>
    /// <returns>The URL of the queue</returns>
    public static string GetQueueUrl(TransportAddress address)
    {
        ArgumentNullException.ThrowIfNull(address);
        var (region, account, name) = Split(address);
        var endpoint = address.GetParameter("endpoint")?.TrimEnd('/') ?? $"https://sqs.{region}.{(region.StartsWith("cn-", StringComparison.Ordinal) ? "amazonaws.com.cn" : "amazonaws.com")}";
        return $"{endpoint}/{account}/{name}";
    }

    /// <summary>
    /// Gets the ARN of the specified SNS topic
    /// </summary>
    /// <param name="address">The address of the topic</param>
    /// <returns>The ARN of the topic</returns>
    public static string GetTopicArn(TransportAddress address)
    {
        ArgumentNullException.ThrowIfNull(address);
        var (region, account, name) = Split(address);
        var partition = region.StartsWith("cn-", StringComparison.Ordinal) ? "aws-cn" : region.StartsWith("us-gov-", StringComparison.Ordinal) ? "aws-us-gov" : "aws";
        return $"arn:{partition}:sns:{region}:{account}:{name}";
    }

    /// <summary>
    /// Gets the message group of the specified cloud event, sent to a FIFO queue or topic
    /// </summary>
    /// <param name="address">The address of the queue or topic</param>
    /// <param name="e">The cloud event to get the message group of</param>
    /// <returns>The message group of the cloud event</returns>
    public static string GetMessageGroup(TransportAddress address, CloudEvent e)
    {
        ArgumentNullException.ThrowIfNull(address);
        ArgumentNullException.ThrowIfNull(e);
        string? group = null;
        if (address.GetParameter("group") is { } attribute) group = e.TryGetAttribute(attribute, out var value) ? (value is Uri uri ? uri.OriginalString : value?.ToString()) : null;
        else group = TransportMessageEncoding.GetKey(e);
        return ToMessageId(string.IsNullOrWhiteSpace(group) ? "default" : group);
    }

    /// <summary>
    /// Converts the specified value into a valid message group or deduplication id: up to 128 printable ASCII characters, or a hash of the value
    /// </summary>
    /// <param name="value">The value to convert</param>
    /// <returns>A valid message group or deduplication id</returns>
    public static string ToMessageId(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (value.Length <= 128 && value.All(c => c is >= '!' and <= '~')) return value;
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value))).ToLowerInvariant();
    }

    /// <inheritdoc/>
    public async Task SendAsync(TransportAddress address, TransportCredentials? credentials, IReadOnlyList<CloudEvent> events, IReadOnlyList<KeyValuePair<string, string>> headers, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(address);
        ArgumentNullException.ThrowIfNull(events);
        ArgumentNullException.ThrowIfNull(headers);
        var fifo = Split(address).Name.EndsWith(".fifo", StringComparison.Ordinal);
        foreach (var batch in this.Batch(events))
        {
            if (address.Scheme == TransportSchemes.Sqs)
            {
                var response = await this.GetSqs(address, credentials).SendMessageBatchAsync(new SendMessageBatchRequest()
                {
                    QueueUrl = GetQueueUrl(address),
                    Entries = [.. batch.Select((item, index) => new SendMessageBatchRequestEntry()
                    {
                        Id = index.ToString(System.Globalization.CultureInfo.InvariantCulture),
                        MessageBody = item.Body,
                        MessageAttributes = Attributes(headers, h => new SqsMessageAttribute() { DataType = "String", StringValue = h }),
                        MessageGroupId = fifo ? GetMessageGroup(address, item.Event) : null,
                        MessageDeduplicationId = fifo ? ToMessageId(item.Event.Id) : null
                    })]
                }, cancellationToken).ConfigureAwait(false);
                if (response.Failed is { Count: > 0 } failed) throw new InvalidOperationException($"SQS refused {failed.Count} of the {batch.Count} cloud event(s): {string.Join("; ", failed.Select(f => $"{f.Code}: {f.Message}"))}");
            }
            else
            {
                var response = await this.GetSns(address, credentials).PublishBatchAsync(new PublishBatchRequest()
                {
                    TopicArn = GetTopicArn(address),
                    PublishBatchRequestEntries = [.. batch.Select((item, index) => new PublishBatchRequestEntry()
                    {
                        Id = index.ToString(System.Globalization.CultureInfo.InvariantCulture),
                        Message = item.Body,
                        MessageAttributes = Attributes(headers, h => new SnsMessageAttribute() { DataType = "String", StringValue = h }),
                        MessageGroupId = fifo ? GetMessageGroup(address, item.Event) : null,
                        MessageDeduplicationId = fifo ? ToMessageId(item.Event.Id) : null
                    })]
                }, cancellationToken).ConfigureAwait(false);
                if (response.Failed is { Count: > 0 } failed) throw new InvalidOperationException($"SNS refused {failed.Count} of the {batch.Count} cloud event(s): {string.Join("; ", failed.Select(f => $"{f.Code}: {f.Message}"))}");
            }
        }
    }

    /// <inheritdoc/>
    public async Task ConsumeAsync(TransportAddress address, TransportCredentials? credentials, string group, string name, Func<TransportMessage, CancellationToken, Task<bool>> handler, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(address);
        ArgumentNullException.ThrowIfNull(handler);
        if (address.Scheme != TransportSchemes.Sqs) throw new NotSupportedException($"Cloud events can't be consumed from '{address.Scheme}' addresses: subscribe an SQS queue to the topic, and consume the queue");
        var client = this.GetSqs(address, credentials);
        var queueUrl = GetQueueUrl(address);
        var queue = Split(address).Name;
        var fifo = queue.EndsWith(".fifo", StringComparison.Ordinal);
        var wait = int.TryParse(address.GetParameter("wait"), out var seconds) ? seconds : 20;
        int? visibility = int.TryParse(address.GetParameter("visibility"), out var timeout) ? timeout : null;
        while (!cancellationToken.IsCancellationRequested)
        {
            ReceiveMessageResponse response;
            try
            {
                response = await client.ReceiveMessageAsync(new ReceiveMessageRequest()
                {
                    QueueUrl = queueUrl,
                    MaxNumberOfMessages = MaxBatchCount,
                    WaitTimeSeconds = wait,
                    VisibilityTimeout = visibility,
                    MessageAttributeNames = ["All"],
                    MessageSystemAttributeNames = ["ApproximateReceiveCount"]
                }, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { return; }
            var messages = response.Messages ?? [];
            for (var index = 0; index < messages.Count; index++)
            {
                var message = messages[index];
                var transportMessage = ToMessage(queue, message);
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
                    await client.DeleteMessageAsync(queueUrl, message.ReceiptHandle, CancellationToken.None).ConfigureAwait(false);
                    continue;
                }
                // the message is consumed again after a backoff, which grows with its receive count, rather than as fast as it fails
                var received = message.Attributes != null && message.Attributes.TryGetValue("ApproximateReceiveCount", out var count) && int.TryParse(count, out var parsed) ? parsed : 1;
                await client.ChangeMessageVisibilityAsync(queueUrl, message.ReceiptHandle, Math.Min(received * 5, 300), CancellationToken.None).ConfigureAwait(false);
                if (!fifo) continue;
                // the messages of a FIFO queue received after it are consumed again after it, so that their order is kept
                foreach (var next in messages.Skip(index + 1)) await client.ChangeMessageVisibilityAsync(queueUrl, next.ReceiptHandle, 0, CancellationToken.None).ConfigureAwait(false);
                break;
            }
        }
    }

    /// <summary>
    /// Converts the specified SQS message into a <see cref="TransportMessage"/>, unwrapping the envelope of a message SNS delivered without raw message delivery
    /// </summary>
    /// <param name="queue">The name of the queue the message was received from</param>
    /// <param name="message">The message to convert</param>
    /// <returns>A new <see cref="TransportMessage"/></returns>
    public static TransportMessage ToMessage(string queue, Message message)
    {
        ArgumentNullException.ThrowIfNull(message);
        var body = message.Body ?? string.Empty;
        var attributes = (message.MessageAttributes ?? []).Select(a => new KeyValuePair<string, string?>(a.Key, a.Value.StringValue)).ToList();
        if (TryUnwrapNotification(body, out var notification, out var notificationAttributes))
        {
            body = notification;
            attributes = notificationAttributes;
        }
        var contentType = attributes.FirstOrDefault(a => string.Equals(a.Key, ContentTypeAttribute, StringComparison.OrdinalIgnoreCase)).Value;
        var headers = attributes.Where(a => !string.Equals(a.Key, ContentTypeAttribute, StringComparison.OrdinalIgnoreCase)).Select(a => new KeyValuePair<string, string?>(TransportMessageEncoding.NormalizeHeader(a.Key), a.Value)).ToList();
        // a message without a content type is a structured cloud event, unless it carries the attributes of one
        if (contentType == null && !headers.Any(h => h.Key == "ce-specversion")) contentType = CloudEventContentType.Json;
        return new(contentType, headers, Encoding.UTF8.GetBytes(body), $"the message '{message.MessageId}' of queue '{queue}'");
    }

    static bool TryUnwrapNotification(string body, out string message, out List<KeyValuePair<string, string?>> attributes)
    {
        message = body;
        attributes = [];
        if (!body.TrimStart().StartsWith('{')) return false;
        JsonNode? node;
        try { node = JsonNode.Parse(body); }
        catch (JsonException) { return false; }
        if (node is not JsonObject envelope || envelope["Type"]?.GetValue<string>() != "Notification" || envelope["TopicArn"] == null || envelope["Message"] is not JsonValue inner) return false;
        message = inner.GetValue<string>();
        if (envelope["MessageAttributes"] is JsonObject values)
        {
            foreach (var (key, value) in values) attributes.Add(new(key, value?["Value"]?.GetValue<string>()));
        }
        return true;
    }

    static Dictionary<string, TAttribute> Attributes<TAttribute>(IReadOnlyList<KeyValuePair<string, string>> headers, Func<string, TAttribute> create)
    {
        var attributes = new Dictionary<string, TAttribute>() { [ContentTypeAttribute] = create(CloudEventContentType.Json) };
        foreach (var (key, value) in headers) if (!string.IsNullOrEmpty(value)) attributes[key] = create(value);
        return attributes;
    }

    IEnumerable<List<(CloudEvent Event, string Body)>> Batch(IReadOnlyList<CloudEvent> events)
    {
        var batch = new List<(CloudEvent, string)>();
        var size = 0;
        foreach (var e in events)
        {
            var body = Encoding.UTF8.GetString(TransportMessageEncoding.Encode(e, serializer));
            var length = Encoding.UTF8.GetByteCount(body);
            if (batch.Count > 0 && (batch.Count == MaxBatchCount || size + length > MaxBatchSize))
            {
                yield return batch;
                batch = [];
                size = 0;
            }
            batch.Add((e, body));
            size += length;
        }
        if (batch.Count > 0) yield return batch;
    }

    static (string Region, string Account, string Name) Split(TransportAddress address)
    {
        var segments = address.Path.Split('/');
        return (address.Uri.Host, segments[0], segments[1]);
    }

    static (AWSCredentials? Credentials, string Key) GetCredentials(TransportAddress address, TransportCredentials? credentials)
    {
        if (TransportAddress.CheckCredentials(address, credentials?.Scheme) is { } error) throw new InvalidOperationException(error);
        var key = $"{address.Scheme}|{address.Uri.Host}|{address.GetParameter("endpoint")}|{credentials?.Fingerprint}";
        if (credentials == null) return (null, key);
        if (credentials.Scheme != Resources.AuthenticationScheme.Basic) throw new NotSupportedException($"The '{credentials.Scheme}' authentication scheme is not supported by '{address.Scheme}': use basic, with an access key id and its secret, or no authentication to use the default credentials of the AWS SDK");
        return (new BasicAWSCredentials(credentials.Username, credentials.Password), key);
    }

    AmazonSQSClient GetSqs(TransportAddress address, TransportCredentials? credentials)
    {
        var (awsCredentials, key) = GetCredentials(address, credentials);
        return this._sqs.GetOrAdd(key, _ =>
        {
            var configuration = new AmazonSQSConfig();
            Configure(configuration, address);
            return awsCredentials == null ? new AmazonSQSClient(configuration) : new AmazonSQSClient(awsCredentials, configuration);
        });
    }

    AmazonSimpleNotificationServiceClient GetSns(TransportAddress address, TransportCredentials? credentials)
    {
        var (awsCredentials, key) = GetCredentials(address, credentials);
        return this._sns.GetOrAdd(key, _ =>
        {
            var configuration = new AmazonSimpleNotificationServiceConfig();
            Configure(configuration, address);
            return awsCredentials == null ? new AmazonSimpleNotificationServiceClient(configuration) : new AmazonSimpleNotificationServiceClient(awsCredentials, configuration);
        });
    }

    static void Configure(ClientConfig configuration, TransportAddress address)
    {
        if (address.GetParameter("endpoint") is { } endpoint)
        {
            configuration.ServiceURL = endpoint;
            configuration.AuthenticationRegion = address.Uri.Host;
        }
        else configuration.RegionEndpoint = RegionEndpoint.GetBySystemName(address.Uri.Host);
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        foreach (var client in this._sqs.Values) client.Dispose();
        foreach (var client in this._sns.Values) client.Dispose();
        this._sqs.Clear();
        this._sns.Clear();
    }

}
