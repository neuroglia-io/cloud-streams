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

using CloudStreams.Core.Api.Configuration;
using CloudStreams.Core.Application.Queries.Gateways;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace CloudStreams.Core.Api.Controllers;

/// <summary>
/// Represents the <see cref="ApiController"/> used to describe the gateways and the subscriptions of a namespace as an AsyncAPI document
/// </summary>
/// <param name="mediator">The service used to mediate calls</param>
/// <param name="yamlSerializer">The service used to serialize documents to YAML</param>
[Route("api/resources/v1/namespaces/{namespace}/asyncapi")]
public class AsyncApiController(IMediator mediator, IYamlSerializer yamlSerializer)
    : ApiController(mediator)
{

    /// <summary>
    /// Gets the media type of YAML AsyncAPI documents
    /// </summary>
    public const string YamlMediaType = "application/yaml";

    static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    /// <summary>
    /// Describes the gateways and the subscriptions of the specified namespace as an AsyncAPI 3.0 document
    /// </summary>
    /// <param name="namespace">The namespace to describe</param>
    /// <param name="gateway">The name of the only gateway to describe, if any</param>
    /// <param name="format">The format of the document, <c>json</c> or <c>yaml</c>. Defaults to what the <c>Accept</c> header asks for, and otherwise to JSON</param>
    /// <param name="cancellationToken">A <see cref="CancellationToken"/></param>
    /// <returns>A new <see cref="IActionResult"/> whose body is the AsyncAPI document</returns>
    /// <remarks>Requires the reader role in the namespace, like reading its resources</remarks>
    [HttpGet]
    [Produces(MediaTypeNames.Application.Json, YamlMediaType)]
    [ProducesResponseType(typeof(JsonObject), (int)HttpStatusCode.OK)]
    [ProducesErrorResponseType(typeof(Neuroglia.ProblemDetails))]
    public virtual async Task<IActionResult> GetAsyncApiDocument(string @namespace, [FromQuery] string? gateway = null, [FromQuery] string? format = null, CancellationToken cancellationToken = default)
    {
        var yaml = format == null ? AcceptsYaml(this.Request) : format.Equals("yaml", StringComparison.OrdinalIgnoreCase);
        if (format != null && !yaml && !format.Equals("json", StringComparison.OrdinalIgnoreCase)) return this.Problem(new OperationResult((int)HttpStatusCode.BadRequest, errors: [new Error(new Uri("https://cloud-streams.io/problems/invalid-format"), "Bad Request", (int)HttpStatusCode.BadRequest, $"'{format}' is not a format: use 'json' or 'yaml'")]));
        var authentication = this.HttpContext.RequestServices.GetService<CloudStreamsAuthenticationOptions>();
        var result = await this.Mediator.ExecuteAsync(new GetAsyncApiDocumentQuery(@namespace, gateway, authentication?.Ingestion.Enabled == true), cancellationToken).ConfigureAwait(false);
        if (result.Status is < 200 or >= 300 || result.Data == null) return this.Problem(result);
        var json = result.Data.ToJsonString(Indented);
        return yaml ? this.Content(yamlSerializer.ConvertFromJson(json), YamlMediaType) : this.Content(json, MediaTypeNames.Application.Json);
    }

    static bool AcceptsYaml(HttpRequest request) => request.Headers.Accept.ToString().Split(',').Select(v => v.Split(';')[0].Trim()).Any(m => m is YamlMediaType or "application/x-yaml" or "text/yaml");

}
