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

using CloudStreams.Core.Api.Services;
using CloudStreams.Core.Application;
using CloudStreams.Core.Application.Commands.Subscriptions;
using CloudStreams.Core.Application.Queries.Gateways;
using CloudStreams.Core.Application.Queries.Streams;
using CloudStreams.Core.Application.Queries.Subscriptions;
using Neuroglia.Data.Infrastructure.EventSourcing;
using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace CloudStreams.Core.Api.Aggregation;

/// <summary>
/// Represents a request to a resource of the aggregated API
/// </summary>
/// <param name="Resource">The requested resource</param>
/// <param name="Namespace">The Kubernetes namespace of the resource</param>
/// <param name="Name">The name of the resource, if any</param>
public sealed record AggregatedApiRequest(AggregatedApiResource Resource, string Namespace, string? Name)
{

    /// <summary>
    /// Parses the path of a request to a resource of the aggregated API
    /// </summary>
    /// <param name="path">The path to parse, e.g. <c>/apis/subresources.cloud-streams.io/v1/namespaces/orders/subscriptions/shipping/skip</c></param>
    /// <param name="method">The HTTP method of the request</param>
    /// <param name="request">The parsed request, if the path is one of a resource and the method is the one it is served with</param>
    /// <returns>The HTTP status code to respond with when the request can't be served, i.e. <c>404</c> or <c>405</c>, or 0 if it can</returns>
    public static int TryParse(string path, string method, out AggregatedApiRequest? request)
    {
        request = null;
        if (!path.StartsWith(AggregatedApiDefaults.BasePath + "/", StringComparison.Ordinal)) return StatusCodes.Status404NotFound;
        var segments = path[(AggregatedApiDefaults.BasePath.Length + 1)..].TrimEnd('/').Split('/');
        if (segments.Length < 3 || segments[0] != "namespaces" || string.IsNullOrWhiteSpace(segments[1])) return StatusCodes.Status404NotFound;
        var (resourceName, name, subresource) = segments.Length switch
        {
            3 => (segments[2], (string?)null, (string?)null),
            5 => (segments[2], segments[3], segments[4]),
            _ => (null, null, null)
        };
        var resource = AggregatedApiDefaults.Resources.FirstOrDefault(r => r.Resource == resourceName && r.Subresource == subresource && (r.Subresource == null) == (name == null));
        if (resource == null || (name != null && string.IsNullOrWhiteSpace(name))) return StatusCodes.Status404NotFound;
        if (!HttpMethods.Equals(resource.Method, method)) return StatusCodes.Status405MethodNotAllowed;
        request = new(resource, Uri.UnescapeDataString(segments[1]), name == null ? null : Uri.UnescapeDataString(name));
        return 0;
    }

}

/// <summary>
/// Serves the aggregated API: its discovery documents, and its resources, which perform the operations of the management API once Kubernetes RBAC has allowed them
/// </summary>
/// <remarks>
/// Every request must have been proxied by the Kubernetes API server, which authenticated the user. Whether the user may perform it is asked to the API server with
/// a SubjectAccessReview, and the policies of the roles of Cloud Streams don't apply. Failures are described by Kubernetes <c>Status</c> objects, which kubectl and
/// client libraries understand
/// </remarks>
/// <param name="authenticator">The service used to authenticate the requests proxied by the Kubernetes API server</param>
/// <param name="reviewer">The service used to review whether users may access resources</param>
/// <param name="database">The database that maps Kubernetes namespaces to namespaces of Cloud Streams</param>
/// <param name="serializer">The service used to serialize the responses</param>
/// <param name="logger">The service used to perform logging</param>
public class AggregatedApiHandler(IFrontProxyAuthenticator authenticator, IAccessReviewer reviewer, KubernetesResourceDatabase database, IJsonSerializer serializer, ILogger<AggregatedApiHandler> logger)
{

    /// <summary>
    /// Gets the name of the authentication type of the users the aggregated API authenticates
    /// </summary>
    public const string AuthenticationType = "KubernetesFrontProxy";

    /// <summary>
    /// Handles the specified request
    /// </summary>
    /// <param name="context">The <see cref="HttpContext"/> of the request</param>
    /// <returns>A new awaitable <see cref="Task"/></returns>
    public virtual async Task HandleAsync(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var path = context.Request.Path.Value ?? "/";
        var cancellationToken = context.RequestAborted;
        try
        {
            if (path is "/healthz" or "/livez" or "/readyz")
            {
                await context.Response.WriteAsync("ok", cancellationToken).ConfigureAwait(false);
                return;
            }
            if (!path.StartsWith("/apis", StringComparison.Ordinal))
            {
                await this.WriteFailureAsync(context, StatusCodes.Status404NotFound, "The aggregated API only serves '/apis'").ConfigureAwait(false);
                return;
            }
            var user = await authenticator.AuthenticateAsync(context, cancellationToken).ConfigureAwait(false);
            if (user == null)
            {
                await this.WriteFailureAsync(context, StatusCodes.Status401Unauthorized, "The aggregated API only serves the requests the Kubernetes API server proxies").ConfigureAwait(false);
                return;
            }
            context.User = new ClaimsPrincipal(new ClaimsIdentity([new(ClaimTypes.Name, user.Name), .. user.Groups.Select(g => new Claim(ClaimTypes.GroupSid, g))], AuthenticationType, ClaimTypes.Name, ClaimTypes.Role));
            var discovery = path.TrimEnd('/') switch
            {
                "/apis" => AggregatedApiDefaults.CreateGroupList(),
                "/apis/" + AggregatedApiDefaults.Group => AggregatedApiDefaults.CreateGroup(),
                AggregatedApiDefaults.BasePath => AggregatedApiDefaults.CreateResourceList(),
                _ => null
            };
            if (discovery != null)
            {
                if (!HttpMethods.IsGet(context.Request.Method)) await this.WriteFailureAsync(context, StatusCodes.Status405MethodNotAllowed, "Discovery is only served to GET requests").ConfigureAwait(false);
                else await WriteJsonAsync(context, StatusCodes.Status200OK, discovery.ToJsonString()).ConfigureAwait(false);
                return;
            }
            var status = AggregatedApiRequest.TryParse(path, context.Request.Method, out var request);
            if (request == null)
            {
                await this.WriteFailureAsync(context, status, status == StatusCodes.Status405MethodNotAllowed ? $"The method '{context.Request.Method}' is not allowed on '{path}'" : $"The path '{path}' is not served by the aggregated API").ConfigureAwait(false);
                return;
            }
            var review = await reviewer.ReviewAsync(user, request.Resource, request.Namespace, request.Name, cancellationToken).ConfigureAwait(false);
            if (!review.Allowed)
            {
                var target = request.Name == null ? $"{request.Resource.Resource}.{AggregatedApiDefaults.Group}" : $"{request.Resource.Resource}.{AggregatedApiDefaults.Group} \"{request.Name}\"";
                await this.WriteFailureAsync(context, StatusCodes.Status403Forbidden, $"{target} is forbidden: User \"{user.Name}\" cannot {request.Resource.Verb} resource \"{request.Resource.Name}\" in API group \"{AggregatedApiDefaults.Group}\" in the namespace \"{request.Namespace}\"{(string.IsNullOrWhiteSpace(review.Reason) ? string.Empty : $": {review.Reason}")}").ConfigureAwait(false);
                return;
            }
            var @namespace = database.FromKubernetesNamespace(request.Namespace)!;
            if (!database.IsServed(@namespace))
            {
                await this.WriteFailureAsync(context, StatusCodes.Status404NotFound, $"The namespace \"{request.Namespace}\" is not served by Cloud Streams").ConfigureAwait(false);
                return;
            }
            var mediator = context.RequestServices.GetRequiredService<IMediator>();
            var result = await this.ExecuteAsync(context, mediator, request, @namespace, cancellationToken).ConfigureAwait(false);
            if (result == null) return;
            if (result.Status is < 200 or >= 300)
            {
                var error = result.Errors?.FirstOrDefault();
                await this.WriteFailureAsync(context, result.Status, error?.Detail ?? error?.Title ?? ReasonPhrases(result.Status)).ConfigureAwait(false);
                return;
            }
            string json;
            switch (result.Data)
            {
                case JsonObject document:
                    json = document.ToJsonString();
                    break;
                case IAsyncEnumerable<DeadLetter> deadLetters:
                    // offsets are always written, even the first ones, which the serializer omits as default values
                    var letters = new JsonArray();
                    await foreach (var deadLetter in deadLetters.WithCancellation(cancellationToken).ConfigureAwait(false))
                    {
                        var node = JsonNode.Parse(serializer.SerializeToText(deadLetter))!.AsObject();
                        node["offset"] = deadLetter.Offset;
                        letters.Add(node);
                    }
                    json = letters.ToJsonString();
                    break;
                case IAsyncEnumerable<object> records:
                    var events = new JsonArray();
                    await foreach (var record in records.WithCancellation(cancellationToken).ConfigureAwait(false))
                    {
                        if (record is not CloudEventRecord cloudEvent) continue;
                        events.Add(new JsonObject()
                        {
                            ["offset"] = cloudEvent.Sequence,
                            ["timestamp"] = cloudEvent.Timestamp,
                            ["event"] = JsonNode.Parse(serializer.SerializeToText(cloudEvent.ToCloudEvent()))
                        });
                    }
                    json = events.ToJsonString();
                    break;
                case IEnumerable<SubscriptionHealth> health:
                    var subscription = health.FirstOrDefault(h => h.Name == request.Name);
                    if (subscription == null)
                    {
                        await this.WriteFailureAsync(context, StatusCodes.Status404NotFound, $"subscriptions.cloud-streams.io \"{request.Name}\" not found").ConfigureAwait(false);
                        return;
                    }
                    json = serializer.SerializeToText(subscription);
                    break;
                default:
                    json = serializer.SerializeToText(result.Data);
                    break;
            }
            await WriteJsonAsync(context, StatusCodes.Status200OK, json).ConfigureAwait(false);
        }
        catch (ProblemDetailsException ex)
        {
            await this.WriteFailureAsync(context, ex.Problem.Status, ex.Problem.Detail ?? ex.Problem.Title ?? ex.Message).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is BadHttpRequestException or FormatException or JsonException or ArgumentException)
        {
            await this.WriteFailureAsync(context, StatusCodes.Status400BadRequest, ex.Message).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { }
        catch (Exception ex)
        {
            logger.LogError(ex, "An error occurred while serving '{method} {path}' on the aggregated API", context.Request.Method, path);
            if (!context.Response.HasStarted) await this.WriteFailureAsync(context, StatusCodes.Status500InternalServerError, "An internal error occurred").ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Executes the operation the specified request asks for
    /// </summary>
    /// <param name="context">The <see cref="HttpContext"/> of the request</param>
    /// <param name="mediator">The service used to execute the operation</param>
    /// <param name="request">The request to serve</param>
    /// <param name="namespace">The namespace of Cloud Streams of the resource</param>
    /// <param name="cancellationToken">A <see cref="CancellationToken"/></param>
    /// <returns>The result of the operation, or null if a response has already been written</returns>
    protected virtual async Task<IOperationResult?> ExecuteAsync(HttpContext context, IMediator mediator, AggregatedApiRequest request, string @namespace, CancellationToken cancellationToken)
    {
        var query = context.Request.Query;
        var name = request.Name!;
        switch (request.Resource.Subresource)
        {
            case "health":
                return await mediator.ExecuteAsync(new GetSubscriptionsHealthQuery(@namespace, null), cancellationToken).ConfigureAwait(false);
            case "deadletters":
                return await mediator.ExecuteAsync(new ReadSubscriptionDeadLettersQuery(name, ParseDirection(query["direction"], StreamReadDirection.Backwards), ParseLong(query["offset"]), ParseLength(query["length"]), @namespace), cancellationToken).ConfigureAwait(false);
            case "suspend":
                return await mediator.ExecuteAsync(new SuspendSubscriptionCommand(name, @namespace), cancellationToken).ConfigureAwait(false);
            case "resume":
                return await mediator.ExecuteAsync(new ResumeSubscriptionCommand(name, @namespace), cancellationToken).ConfigureAwait(false);
            case "skip":
                var offset = ParseLong(query["offset"]);
                if (offset is not >= 0)
                {
                    await this.WriteFailureAsync(context, StatusCodes.Status400BadRequest, "The 'offset' of the cloud event to skip is required: it must be the subscription's 'status.stream.faultedOffset'").ConfigureAwait(false);
                    return null;
                }
                return await mediator.ExecuteAsync(new SkipSubscriptionEventCommand(name, (ulong)offset.Value, @namespace), cancellationToken).ConfigureAwait(false);
            case "replay":
                DateTimeOffset? from = string.IsNullOrWhiteSpace(query["from"]) ? null : DateTimeOffset.Parse(query["from"]!, System.Globalization.CultureInfo.InvariantCulture);
                return await mediator.ExecuteAsync(new ReplaySubscriptionCommand(name, from, @namespace), cancellationToken).ConfigureAwait(false);
            case "redeliver":
                var body = await JsonNode.ParseAsync(context.Request.Body, cancellationToken: cancellationToken).ConfigureAwait(false) as JsonObject
                    ?? throw new FormatException("The body must be an object: either '{ \"deadLetter\": <offset> }' or '{ \"offset\": <offset>, \"partition\": { \"type\": ..., \"id\": ... } }'");
                if (body["deadLetter"] is JsonValue deadLetter) return await mediator.ExecuteAsync(new RedeliverDeadLetterCommand(name, deadLetter.GetValue<ulong>(), @namespace), cancellationToken).ConfigureAwait(false);
                var redelivery = serializer.Deserialize<CloudEventRedeliveryRequest>(body.ToJsonString()) ?? throw new FormatException("The body must describe the cloud event to redeliver");
                return await mediator.ExecuteAsync(new RedeliverCloudEventCommand(name, redelivery, @namespace), cancellationToken).ConfigureAwait(false);
            case "trace":
                return await mediator.ExecuteAsync(new TraceCloudEventQuery(name, query["source"], @namespace, string.IsNullOrWhiteSpace(query["maxScanned"]) ? null : ulong.Parse(query["maxScanned"]!, System.Globalization.CultureInfo.InvariantCulture)), cancellationToken).ConfigureAwait(false);
            case null when request.Resource.Resource == "asyncapi":
                var authentication = context.RequestServices.GetService<CloudStreams.Core.Api.Configuration.CloudStreamsAuthenticationOptions>();
                return await mediator.ExecuteAsync(new GetAsyncApiDocumentQuery(@namespace, query["gateway"], authentication?.Ingestion.Enabled == true), cancellationToken).ConfigureAwait(false);
            case null when request.Resource.Resource == "cloudevents":
                var options = new StreamReadOptions(ParseDirection(query["direction"], StreamReadDirection.Forwards), ParseLong(query["offset"]), ParseLength(query["length"]), StreamReadOutputFormat.Record);
                if (!string.IsNullOrWhiteSpace(query["partitionType"]) || !string.IsNullOrWhiteSpace(query["partitionId"]))
                {
                    if (string.IsNullOrWhiteSpace(query["partitionType"]) || string.IsNullOrWhiteSpace(query["partitionId"])) throw new FormatException("Both 'partitionType' and 'partitionId' are required to read a partition");
                    options.Partition = new(ParsePartitionType(query["partitionType"]!), query["partitionId"]!);
                }
                return await mediator.ExecuteAsync(new ReadEventStreamQuery(options, @namespace), cancellationToken).ConfigureAwait(false);
            default:
                await this.WriteFailureAsync(context, StatusCodes.Status404NotFound, $"The resource '{request.Resource.Name}' is not served").ConfigureAwait(false);
                return null;
        }
    }

    /// <summary>
    /// Writes a Kubernetes <c>Status</c> that describes a failure
    /// </summary>
    /// <param name="context">The <see cref="HttpContext"/> of the request</param>
    /// <param name="code">The HTTP status code of the failure</param>
    /// <param name="message">The message that describes the failure</param>
    /// <returns>A new awaitable <see cref="Task"/></returns>
    protected virtual Task WriteFailureAsync(HttpContext context, int code, string message) => WriteJsonAsync(context, code, AggregatedApiDefaults.CreateFailure(code, message).ToJsonString());

    static async Task WriteJsonAsync(HttpContext context, int code, string json)
    {
        context.Response.StatusCode = code;
        context.Response.ContentType = MediaTypeNames.Application.Json;
        await context.Response.WriteAsync(json, context.RequestAborted).ConfigureAwait(false);
    }

    static string ReasonPhrases(int code) => Microsoft.AspNetCore.WebUtilities.ReasonPhrases.GetReasonPhrase(code);

    static long? ParseLong(string? value) => string.IsNullOrWhiteSpace(value) ? null : long.Parse(value, System.Globalization.CultureInfo.InvariantCulture);

    static ulong ParseLength(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return StreamReadOptions.MaxLength;
        var length = ulong.Parse(value, System.Globalization.CultureInfo.InvariantCulture);
        if (length is < 1 or > StreamReadOptions.MaxLength) throw new FormatException($"The 'length' must be between 1 and {StreamReadOptions.MaxLength}");
        return length;
    }

    static StreamReadDirection ParseDirection(string? value, StreamReadDirection defaultDirection) => string.IsNullOrWhiteSpace(value) ? defaultDirection : value.ToLowerInvariant() switch
    {
        "forwards" or "forward" => StreamReadDirection.Forwards,
        "backwards" or "backward" => StreamReadDirection.Backwards,
        _ => throw new FormatException($"The 'direction' must be 'forwards' or 'backwards', not '{value}'")
    };

    static CloudEventPartitionType ParsePartitionType(string value)
    {
        foreach (var type in Enum.GetValues<CloudEventPartitionType>()) if (string.Equals(EnumHelper.Stringify(type), value, StringComparison.OrdinalIgnoreCase)) return type;
        throw new FormatException($"The 'partitionType' must be one of {string.Join(", ", Enum.GetValues<CloudEventPartitionType>().Select(t => $"'{EnumHelper.Stringify(t)}'"))}, not '{value}'");
    }

}
