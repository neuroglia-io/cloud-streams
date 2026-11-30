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

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace CloudStreams.Core.Api;

/// <summary>
/// Defines extensions for <see cref="IEndpointRouteBuilder"/>s
/// </summary>
public static class IEndpointRouteBuilderExtensions
{

    /// <summary>
    /// Gets the type of the problem a request to a path of the API that serves nothing is answered with
    /// </summary>
    public static readonly Uri NotFoundProblemType = new("https://cloud-streams.io/problems/not-found");

    /// <summary>
    /// Answers the requests to the paths of the API that serve nothing with <c>404 Not Found</c>, rather than with the dashboard's page, which the fallback of the
    /// dashboard would otherwise serve, e.g. to a client still calling a path that moved
    /// </summary>
    /// <param name="endpoints">The <see cref="IEndpointRouteBuilder"/> to configure</param>
    /// <returns>The configured <see cref="IEndpointRouteBuilder"/></returns>
    /// <remarks>The route is a catch-all, of the lowest precedence: every endpoint of the API, and its hubs, take precedence over it</remarks>
    public static IEndpointRouteBuilder MapApiNotFound(this IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);
        endpoints.Map("api/{**path}", (HttpContext context) => Results.Problem(
            type: NotFoundProblemType.OriginalString,
            title: "Not Found",
            statusCode: StatusCodes.Status404NotFound,
            detail: $"No endpoint of the API is served at '{context.Request.Path}'. The endpoints of the cloud events moved to 'api/resources/v1/namespaces/{{namespace}}/cloudevents/...' in 1.0: see UPGRADING.md"));
        return endpoints;
    }

}
