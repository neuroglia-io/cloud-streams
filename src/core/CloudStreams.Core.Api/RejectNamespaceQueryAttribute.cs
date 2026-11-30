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

using Microsoft.AspNetCore.Mvc.Filters;

namespace CloudStreams.Core.Api;

/// <summary>
/// Refuses the requests to the endpoints of the cloud events that name a namespace with a <c>namespace</c> query parameter, rather than with their path
/// </summary>
/// <remarks>
/// The namespace of these endpoints is the one their path names, e.g. <c>api/resources/v1/namespaces/{namespace}/cloudevents/stream</c>, or none, for the whole
/// stream. Authorization also reads the <c>namespace</c> query parameter: a request to the whole stream that named a namespace with it would otherwise be authorized
/// for that namespace only, and answered with the whole stream
/// </remarks>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = false, Inherited = true)]
public sealed class RejectNamespaceQueryAttribute
    : ActionFilterAttribute
{

    /// <inheritdoc/>
    public override void OnActionExecuting(ActionExecutingContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (!context.HttpContext.Request.Query.ContainsKey("namespace")) return;
        context.Result = new ObjectResult(new Neuroglia.ProblemDetails(new Uri("https://cloud-streams.io/problems/namespace-in-query"), "Bad Request", (int)HttpStatusCode.BadRequest,
            "The namespace is named by the path, e.g. 'api/resources/v1/namespaces/{namespace}/cloudevents/...', not by a 'namespace' query parameter"))
        { StatusCode = (int)HttpStatusCode.BadRequest };
    }

}
