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
/// Represents the failure of a request to the Kubernetes API server, described by the Kubernetes <c>Status</c> it returned
/// </summary>
/// <param name="statusCode">The HTTP status code of the response</param>
/// <param name="reason">The machine-readable reason of the failure, such as <c>NotFound</c> or <c>Conflict</c></param>
/// <param name="message">The human-readable description of the failure</param>
public class KubernetesApiException(HttpStatusCode statusCode, string reason, string message)
    : Exception(message)
{

    /// <summary>
    /// Gets the HTTP status code of the response
    /// </summary>
    public HttpStatusCode StatusCode { get; } = statusCode;

    /// <summary>
    /// Gets the machine-readable reason of the failure, such as <c>NotFound</c> or <c>Conflict</c>
    /// </summary>
    public string Reason { get; } = reason;

    /// <summary>
    /// Gets a boolean indicating whether the failure is due to the Cloud Streams aggregated API not being installed
    /// </summary>
    public bool IsAggregatedApiMissing { get; init; }

    /// <summary>
    /// Creates a new <see cref="KubernetesApiException"/> from the response of a failed request
    /// </summary>
    /// <param name="statusCode">The HTTP status code of the response</param>
    /// <param name="content">The body of the response, a Kubernetes <c>Status</c> if the server followed the conventions of the Kubernetes API</param>
    /// <returns>A new <see cref="KubernetesApiException"/></returns>
    public static KubernetesApiException FromResponse(HttpStatusCode statusCode, string? content)
    {
        string? message = null;
        string? reason = null;
        if (!string.IsNullOrWhiteSpace(content))
        {
            try
            {
                if (JsonNode.Parse(content) is JsonObject status)
                {
                    message = JsonNodeHelper.GetString(status, "message");
                    reason = JsonNodeHelper.GetString(status, "reason");
                    // ASP.NET problem details, in case a proxy or the backing server answers with one
                    message ??= JsonNodeHelper.GetString(status, "detail") ?? JsonNodeHelper.GetString(status, "title");
                }
            }
            catch (JsonException)
            {
                message = content.Trim();
            }
        }
        reason ??= DefaultReasonOf(statusCode);
        message ??= $"the server responded with {(int)statusCode} {reason}";
        return new KubernetesApiException(statusCode, reason, message);
    }

    static string DefaultReasonOf(HttpStatusCode statusCode) => statusCode switch
    {
        HttpStatusCode.BadRequest => "BadRequest",
        HttpStatusCode.Unauthorized => "Unauthorized",
        HttpStatusCode.Forbidden => "Forbidden",
        HttpStatusCode.NotFound => "NotFound",
        HttpStatusCode.Conflict => "Conflict",
        HttpStatusCode.UnprocessableEntity => "Invalid",
        HttpStatusCode.TooManyRequests => "TooManyRequests",
        HttpStatusCode.BadGateway => "BadGateway",
        HttpStatusCode.ServiceUnavailable => "ServiceUnavailable",
        HttpStatusCode.GatewayTimeout => "Timeout",
        _ => statusCode.ToString()
    };

}
