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

using Neuroglia.Serialization;
using System.Reflection;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace CloudStreams.Core.Application.Services;

/// <summary>
/// Represents the resources an <see cref="AsyncApiDocumentBuilder"/> describes
/// </summary>
/// <param name="Namespace">The namespace the resources belong to</param>
/// <param name="Gateways">The gateways of the namespace, or the one to describe</param>
/// <param name="Subscriptions">The subscriptions of the namespace</param>
/// <param name="Schemas">The registered schemas, which the gateways' events may be bound to</param>
/// <param name="IngestionAuthenticated">A boolean indicating whether or not the cluster's ingestion authentication is enabled, in which case publishers may present bearer tokens</param>
public sealed record AsyncApiDocumentSource(string Namespace, IReadOnlyList<Gateway> Gateways, IReadOnlyList<Subscription> Subscriptions, IReadOnlyList<Schema> Schemas, bool IngestionAuthenticated);

/// <summary>
/// Represents the service used to describe the gateways and the subscriptions of a namespace as an <see href="https://www.asyncapi.com/docs/reference/specification/v3.0.0">AsyncAPI 3.0</see> document
/// </summary>
/// <remarks>
/// <para>
/// The document describes what applications can do with Cloud Streams: publishers <c>send</c> the cloud events the gateways declare, in <c>spec.events</c>, to
/// their ingestion endpoint, and subscribers <c>receive</c> the cloud events their subscriptions deliver to them.
/// </para>
/// <para>
/// Messages are cloud events in the structured content mode, whose <c>data</c> is described by the schema the gateway binds to them, if any. Filters, partitions
/// and delivery modes are described by <c>x-cloud-streams-*</c> extensions, as they are
/// </para>
/// </remarks>
/// <param name="serializer">The service used to serialize resources</param>
public class AsyncApiDocumentBuilder(IJsonSerializer serializer)
{

    /// <summary>
    /// Gets the version of the AsyncAPI specification the documents conform to
    /// </summary>
    public const string Version = "3.0.0";
    /// <summary>
    /// Gets the path, relative to the base address of a gateway, cloud events are published to
    /// </summary>
    public const string PublishPath = "/api/events/pub";
    /// <summary>
    /// Gets the format of the schemas of the messages
    /// </summary>
    public const string SchemaFormat = "application/schema+json;version=draft-07";
    /// <summary>
    /// Gets the host of the servers of gateways whose public address is unknown
    /// </summary>
    public const string UnknownHost = "gateway.example.com";

    /// <summary>
    /// Builds the AsyncAPI document that describes the specified resources
    /// </summary>
    /// <param name="source">The resources to describe</param>
    /// <returns>A new <see cref="JsonObject"/> that represents the AsyncAPI document</returns>
    public virtual JsonObject Build(AsyncApiDocumentSource source)
    {
        ArgumentNullException.ThrowIfNull(source);
        var servers = new JsonObject();
        var channels = new JsonObject();
        var operations = new JsonObject();
        var messages = new JsonObject();
        var securitySchemes = new JsonObject();
        var schemas = new JsonObject() { ["CloudEvent"] = Envelope(null) };
        var messageKeys = new List<string>();
        foreach (var gateway in source.Gateways.OrderBy(g => g.GetName(), StringComparer.Ordinal))
        {
            var gatewayKey = Key("gateway", gateway.GetName());
            servers[gatewayKey] = this.DescribeServer(gateway, source, securitySchemes);
            var channelKey = $"{gatewayKey}-publish";
            var channelMessages = new JsonObject();
            var events = gateway.Spec.Events ?? [];
            for (var i = 0; i < events.Count; i++)
            {
                var configuration = events[i];
                var messageKey = Key(gateway.GetName(), Literal(configuration.Type) ?? $"event-{i}");
                // events of the same type, from different sources, are told apart by their position
                if (messages.ContainsKey(messageKey)) messageKey = $"{messageKey}-{i}";
                messages[messageKey] = this.DescribeMessage(gateway, configuration, source.Schemas);
                messageKeys.Add(messageKey);
                channelMessages[messageKey] = Ref($"#/components/messages/{messageKey}");
                operations[$"publish-{messageKey}"] = new JsonObject()
                {
                    ["action"] = "send",
                    ["title"] = $"Publish {configuration.Type}",
                    ["summary"] = $"Publishes a cloud event of type '{configuration.Type}' to the gateway '{gateway.GetName()}'",
                    ["channel"] = Ref($"#/channels/{channelKey}"),
                    ["messages"] = new JsonArray(Ref($"#/channels/{channelKey}/messages/{messageKey}"))
                };
            }
            channels[channelKey] = new JsonObject()
            {
                ["address"] = PublishPath,
                ["title"] = $"Gateway '{gateway.GetName()}'",
                ["description"] = events.Count == 0
                    ? $"The ingestion endpoint of the gateway '{gateway.GetName()}', which declares no events: it admits those its policies admit"
                    : $"The ingestion endpoint of the gateway '{gateway.GetName()}', which accepts cloud events one at a time, as application/cloudevents+json, or in batches, as application/cloudevents-batch+json",
                ["servers"] = new JsonArray(Ref($"#/servers/{gatewayKey}")),
                ["messages"] = channelMessages
            };
        }
        foreach (var subscription in source.Subscriptions.OrderBy(s => s.GetName(), StringComparer.Ordinal))
        {
            var subscriptionKey = Key("subscription", subscription.GetName());
            servers[subscriptionKey] = DescribeSubscriber(subscription);
            var channelMessages = new JsonObject();
            foreach (var messageKey in messageKeys) channelMessages[messageKey] = Ref($"#/components/messages/{messageKey}");
            channels[subscriptionKey] = new JsonObject()
            {
                ["address"] = subscription.Spec.Subscriber.Sink != null ? $"sink:{subscription.Spec.Subscriber.Sink}" : subscription.Spec.Subscriber.Ref is { } reference ? $"ref:{reference.ApiVersion}/{reference.Kind}/{reference.Name}" : subscription.Spec.Subscriber.Endpoint?.Uri?.OriginalString ?? string.Empty,
                ["title"] = $"Subscription '{subscription.GetName()}'",
                ["description"] = $"Where the subscription '{subscription.GetName()}' delivers cloud events. It may deliver any of the namespace's events its partition and filter select",
                ["servers"] = new JsonArray(Ref($"#/servers/{subscriptionKey}")),
                ["messages"] = channelMessages
            };
            var operation = new JsonObject()
            {
                ["action"] = "receive",
                ["title"] = $"Receive the cloud events of '{subscription.GetName()}'",
                ["summary"] = $"Receives the cloud events the subscription '{subscription.GetName()}' delivers",
                ["channel"] = Ref($"#/channels/{subscriptionKey}"),
                ["messages"] = new JsonArray([.. messageKeys.Select(k => (JsonNode)Ref($"#/channels/{subscriptionKey}/messages/{k}"))])
            };
            if (subscription.Spec.Partition != null) operation["x-cloud-streams-partition"] = this.ToNode(subscription.Spec.Partition);
            if (subscription.Spec.Filter != null) operation["x-cloud-streams-filter"] = this.ToNode(subscription.Spec.Filter);
            operation["x-cloud-streams-delivery"] = this.DescribeDelivery(subscription);
            operations[$"receive-{subscriptionKey}"] = operation;
        }
        var components = new JsonObject() { ["schemas"] = schemas, ["messages"] = messages };
        if (securitySchemes.Count > 0) components["securitySchemes"] = securitySchemes;
        var document = new JsonObject()
        {
            ["asyncapi"] = Version,
            ["info"] = new JsonObject()
            {
                ["title"] = $"Cloud Streams — {source.Namespace}",
                ["version"] = GetApplicationVersion(),
                ["description"] = $"The cloud events of the namespace '{source.Namespace}': those its gateways admit, which publishers send, and those its subscriptions deliver, which subscribers receive. Generated by Cloud Streams"
            },
            ["defaultContentType"] = CloudEventContentType.Json
        };
        if (servers.Count > 0) document["servers"] = servers;
        document["channels"] = channels;
        document["operations"] = operations;
        document["components"] = components;
        return document;
    }

    /// <summary>
    /// Describes the server of the specified gateway, and registers the security schemes of its publishers
    /// </summary>
    /// <param name="gateway">The gateway to describe</param>
    /// <param name="source">The resources being described</param>
    /// <param name="securitySchemes">The security schemes of the document, which the gateway's are added to</param>
    /// <returns>A new <see cref="JsonObject"/> that describes the gateway's server</returns>
    protected virtual JsonObject DescribeServer(Gateway gateway, AsyncApiDocumentSource source, JsonObject securitySchemes)
    {
        var (protocol, host, known) = GetPublicAddress(gateway);
        var server = new JsonObject()
        {
            ["host"] = host,
            ["protocol"] = protocol,
            ["title"] = $"Gateway '{gateway.GetName()}'",
            ["description"] = known
                ? $"The public endpoint of the gateway '{gateway.GetName()}'"
                : $"The gateway '{gateway.GetName()}', whose public address is unknown: it is set by 'spec.workload.endpoints.public' when the operator deploys the gateway. Replace '{UnknownHost}' with its address",
            ["x-cloud-streams-gateway"] = gateway.GetName()
        };
        var security = new JsonArray();
        void Add(string key, JsonObject scheme)
        {
            securitySchemes[key] ??= scheme;
            if (!security.Any(s => s?["$ref"]?.GetValue<string>() == $"#/components/securitySchemes/{key}")) security.Add(Ref($"#/components/securitySchemes/{key}"));
        }
        foreach (var publisher in gateway.Spec.Ingestion?.Publishers ?? [])
        {
            if (publisher.ApiKey != null)
            {
                var header = string.IsNullOrWhiteSpace(publisher.ApiKey.Header) ? ApiKeyAuthenticationPolicy.DefaultHeader : publisher.ApiKey.Header;
                Add(Key("api-key", header), new JsonObject() { ["type"] = "httpApiKey", ["name"] = header, ["in"] = "header", ["description"] = $"The API key of a publisher, in the '{header}' header" });
            }
            else if (publisher.Signature != null)
            {
                Add("standard-webhooks", new JsonObject()
                {
                    ["type"] = "httpApiKey",
                    ["name"] = "webhook-signature",
                    ["in"] = "header",
                    ["description"] = "A Standard Webhooks signature (https://www.standardwebhooks.com/), made with the publisher's secret, with the 'webhook-id' and 'webhook-timestamp' headers it signs. The timestamp must be within 5 minutes of the gateway's clock"
                });
            }
            else if (publisher.UsesToken) Add("bearer", Bearer());
        }
        if (source.IngestionAuthenticated) Add("bearer", Bearer());
        if (security.Count > 0) server["security"] = security;
        return server;
    }

    /// <summary>
    /// Describes the message of the specified event a gateway declares
    /// </summary>
    /// <param name="gateway">The gateway that declares the event</param>
    /// <param name="configuration">The configuration of the event</param>
    /// <param name="schemas">The registered schemas</param>
    /// <returns>A new <see cref="JsonObject"/> that describes the message</returns>
    protected virtual JsonObject DescribeMessage(Gateway gateway, CloudEventIngestionConfiguration configuration, IReadOnlyList<Schema> schemas)
    {
        JsonNode? data = null;
        string? dataDescription = null;
        if (configuration.Schema is { } reference)
        {
            var version = schemas.FirstOrDefault(s => s.GetName() == reference.Name)?.Spec.GetVersion(reference.Version);
            if (version == null) dataDescription = $"Validated against the schema '{reference.Name}'{(reference.Version.HasValue ? $", version {reference.Version}" : string.Empty)}, which is not registered";
            else
            {
                data = this.ToNode(version.Schema);
                dataDescription = $"Validated against the schema '{reference.Name}', version {version.Version}";
            }
        }
        var message = new JsonObject()
        {
            ["name"] = Literal(configuration.Type) ?? configuration.Type,
            ["title"] = Literal(configuration.Type) ?? $"Cloud events of type '{configuration.Type}'",
            ["summary"] = $"A cloud event of type '{configuration.Type}' from a source matching '{configuration.Source}', admitted by the gateway '{gateway.GetName()}'",
            ["contentType"] = CloudEventContentType.Json,
            ["payload"] = new JsonObject() { ["schemaFormat"] = SchemaFormat, ["schema"] = Envelope(configuration, data, dataDescription) },
            ["x-cloud-streams-gateway"] = gateway.GetName(),
            ["x-cloud-streams-source"] = configuration.Source,
            ["x-cloud-streams-type"] = configuration.Type
        };
        if (configuration.Schema is { } schema) message["x-cloud-streams-schema"] = this.ToNode(schema);
        return message;
    }

    /// <summary>
    /// Describes how the specified subscription delivers cloud events
    /// </summary>
    /// <param name="subscription">The subscription to describe</param>
    /// <returns>A new <see cref="JsonObject"/> that describes how the subscription delivers cloud events</returns>
    protected virtual JsonObject DescribeDelivery(Subscription subscription)
    {
        var subscriber = subscription.Spec.Subscriber;
        var delivery = new JsonObject() { ["mode"] = subscriber.Batch != null ? "batch" : subscriber.Ordering != null ? "parallel" : "sequential" };
        if (subscriber.Batch != null) delivery["batch"] = this.ToNode(subscriber.Batch);
        if (subscriber.Ordering != null) delivery["ordering"] = this.ToNode(subscriber.Ordering);
        if (subscriber.Sink != null) delivery["sink"] = subscriber.Sink;
        if (subscriber.Ref != null) delivery["ref"] = this.ToNode(subscriber.Ref);
        if (subscriber.Reply != null) delivery["reply"] = subscriber.Reply.Sink != null ? $"sink:{subscriber.Reply.Sink}"
            : subscriber.Reply.Ref is { } reply ? $"ref:{reply.ApiVersion}/{reply.Kind}/{reply.Name}"
            : subscriber.Reply.Endpoint?.Uri?.OriginalString;
        delivery["signed"] = subscriber.Endpoint?.Signing != null;
        return delivery;
    }

    /// <summary>
    /// Describes the server of the subscriber of the specified subscription
    /// </summary>
    static JsonObject DescribeSubscriber(Subscription subscription)
    {
        var subscriber = subscription.Spec.Subscriber;
        if (subscriber.Sink != null) return new JsonObject()
        {
            ["host"] = subscriber.Sink,
            ["protocol"] = "cloud-streams-sink",
            ["title"] = $"Sink '{subscriber.Sink}'",
            ["description"] = $"The sink '{subscriber.Sink}' of the namespace, whose endpoint the subscription '{subscription.GetName()}' delivers to"
        };
        if (subscriber.Ref != null) return new JsonObject()
        {
            ["host"] = subscriber.Ref.Name,
            ["protocol"] = "http",
            ["title"] = $"{subscriber.Ref.Kind} '{subscriber.Ref.Name}'",
            ["description"] = $"The {subscriber.Ref.Kind} '{subscriber.Ref.Name}' ({subscriber.Ref.ApiVersion}) of the namespace, which the subscription '{subscription.GetName()}' delivers to at the address its status reports"
        };
        var uri = subscriber.Endpoint?.Uri;
        var server = new JsonObject()
        {
            ["host"] = uri is { IsAbsoluteUri: true } ? uri.Authority : uri?.OriginalString ?? string.Empty,
            ["protocol"] = uri is { IsAbsoluteUri: true } ? (uri.Scheme == TransportSchemes.PubSub ? "googlepubsub" : uri.Scheme) : "http",
            ["title"] = $"Subscriber of '{subscription.GetName()}'"
        };
        if (uri is { IsAbsoluteUri: true } && uri.AbsolutePath.Length > 1) server["pathname"] = uri.AbsolutePath;
        if (subscriber.Endpoint?.Signing != null) server["description"] = "Deliveries are signed following the Standard Webhooks specification (https://www.standardwebhooks.com/): the 'webhook-id', 'webhook-timestamp' and 'webhook-signature' headers";
        return server;
    }

    /// <summary>
    /// Gets the public address of the specified gateway, if it is known
    /// </summary>
    static (string Protocol, string Host, bool Known) GetPublicAddress(Gateway gateway)
    {
        var exposure = gateway.Spec.Workload?.Endpoints?.Public;
        if (exposure?.Ingress is { Hosts.Count: > 0 } ingress) return (string.IsNullOrWhiteSpace(ingress.TlsSecretName) ? "http" : "https", ingress.Hosts[0], true);
        if (exposure?.HttpRoute?.Hostnames is { Count: > 0 } hostnames) return ("https", hostnames[0], true);
        return ("https", UnknownHost, false);
    }

    /// <summary>
    /// Describes the structured envelope of cloud events, whose data is described by the specified schema, if any
    /// </summary>
    static JsonObject Envelope(CloudEventIngestionConfiguration? configuration, JsonNode? data = null, string? dataDescription = null)
    {
        var properties = new JsonObject()
        {
            ["specversion"] = new JsonObject() { ["type"] = "string", ["const"] = "1.0" },
            ["id"] = new JsonObject() { ["type"] = "string", ["minLength"] = 1 },
            ["source"] = Pattern(new JsonObject() { ["type"] = "string", ["format"] = "uri-reference", ["minLength"] = 1 }, configuration?.Source),
            ["type"] = Pattern(new JsonObject() { ["type"] = "string", ["minLength"] = 1 }, configuration?.Type),
            ["subject"] = new JsonObject() { ["type"] = "string" },
            ["time"] = new JsonObject() { ["type"] = "string", ["format"] = "date-time" },
            ["datacontenttype"] = new JsonObject() { ["type"] = "string" },
            ["dataschema"] = new JsonObject() { ["type"] = "string", ["format"] = "uri" }
        };
        var dataSchema = data?.DeepClone() as JsonObject ?? new JsonObject();
        if (dataDescription != null && dataSchema["description"] == null) dataSchema["description"] = dataDescription;
        properties["data"] = dataSchema;
        return new JsonObject()
        {
            ["type"] = "object",
            ["description"] = "A cloud event, in the structured content mode (https://github.com/cloudevents/spec/blob/v1.0.2/cloudevents/formats/json-format.md). Extension attributes are allowed",
            ["required"] = new JsonArray("specversion", "id", "source", "type"),
            ["properties"] = properties,
            ["additionalProperties"] = true
        };
    }

    /// <summary>
    /// Adds the specified pattern to the specified string schema, unless it matches anything
    /// </summary>
    static JsonObject Pattern(JsonObject schema, string? pattern)
    {
        if (string.IsNullOrWhiteSpace(pattern) || pattern is "*" or ".*") return schema;
        // a literal is described as a constant, anything else as the regular expression the gateway matches it against
        if (Literal(pattern) is { } literal) schema["const"] = literal;
        else schema["pattern"] = pattern;
        return schema;
    }

    /// <summary>
    /// Gets the literal the specified pattern matches, if it only matches one, e.g. <c>order.placed</c> or <c>^order\.placed$</c>
    /// </summary>
    static string? Literal(string? pattern)
    {
        if (string.IsNullOrWhiteSpace(pattern)) return null;
        var trimmed = pattern;
        if (trimmed.StartsWith('^')) trimmed = trimmed[1..];
        if (trimmed.EndsWith('$') && !trimmed.EndsWith("\\$", StringComparison.Ordinal)) trimmed = trimmed[..^1];
        string unescaped;
        try { unescaped = Regex.Unescape(trimmed); }
        catch (ArgumentException) { return null; }
        // a pattern is a literal if escaping what it matches yields it back, so that it contains no metacharacter but escaped ones. An unanchored pattern
        // that contains no metacharacter but '.', such as 'order.placed', is taken as the literal it was most likely meant to be
        if (Regex.Escape(unescaped) == trimmed) return unescaped;
        if (!trimmed.Any(c => "\\*+?()[]{}|^$".Contains(c))) return trimmed;
        return null;
    }

    static JsonObject Bearer() => new() { ["type"] = "http", ["scheme"] = "bearer", ["bearerFormat"] = "JWT", ["description"] = "A bearer token, issued by the authority Cloud Streams trusts" };

    static JsonObject Ref(string reference) => new() { ["$ref"] = reference };

    /// <summary>
    /// Builds a key of the document's maps, which may only contain letters, digits, dots, dashes and underscores
    /// </summary>
    static string Key(params string[] parts)
    {
        var builder = new StringBuilder();
        foreach (var part in parts)
        {
            if (builder.Length > 0) builder.Append('-');
            foreach (var c in part) builder.Append(char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_' ? c : '_');
        }
        return builder.ToString();
    }

    JsonNode? ToNode(object value) => JsonNode.Parse(serializer.SerializeToText(value));

    static string GetApplicationVersion()
    {
        var version = typeof(AsyncApiDocumentBuilder).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
            ?? typeof(AsyncApiDocumentBuilder).Assembly.GetName().Version?.ToString()
            ?? "0.0.0";
        var metadata = version.IndexOf('+');
        return metadata < 0 ? version : version[..metadata];
    }

}
