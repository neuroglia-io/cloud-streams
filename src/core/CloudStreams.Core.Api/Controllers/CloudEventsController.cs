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

using CloudStreams.Core.Application.Queries.Streams;
using CloudStreams.Core.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Neuroglia.Eventing.CloudEvents;

namespace CloudStreams.Core.Api.Controllers;

/// <summary>
/// Represents the API controller used to search and publish cloud events on behalf of management API users (see #222 and #223)
/// </summary>
/// <param name="mediator">The service used to mediate calls</param>
/// <param name="serviceProvider">The service used to resolve the cloud event publisher, which only gateways provide</param>
[RejectNamespaceQuery]
public class CloudEventsController(IMediator mediator, IServiceProvider serviceProvider)
    : ApiController(mediator)
{

    /// <summary>
    /// Searches the cloud event stream, or a partition
    /// </summary>
    /// <param name="options">The options of the search. Attributes are passed as <c>attributes[name]=pattern</c></param>
    /// <param name="namespace">The namespace whose cloud events to search, which the route names, or null to search the whole stream, which requires access to the whole cluster</param>
    /// <param name="cancellationToken">A <see cref="CancellationToken"/></param>
    /// <returns>A new <see cref="IActionResult"/> whose body is the records found, and the offset to continue the search from</returns>
    [HttpGet("api/resources/v1/cloudevents/search")]
    [HttpGet("api/resources/v1/namespaces/{namespace}/cloudevents/search")]
    [ProducesResponseType(typeof(CloudEventSearchResult), (int)HttpStatusCode.OK)]
    [ProducesErrorResponseType(typeof(Neuroglia.ProblemDetails))]
    public virtual async Task<IActionResult> Search([FromQuery] CloudEventSearchOptions options, [FromRoute(Name = "namespace")] string? @namespace = null, CancellationToken cancellationToken = default)
    {
        var result = await this.Mediator.ExecuteAsync(new SearchCloudEventsQuery(options, @namespace), cancellationToken).ConfigureAwait(false);
        return result.Status is < 200 or >= 300 ? this.Problem(result) : this.Process(result);
    }

    /// <summary>
    /// Traces a recorded cloud event: how it was ingested, and what happened to it for every subscription of its namespace
    /// </summary>
    /// <param name="id">The id of the cloud event to trace</param>
    /// <param name="source">The source of the cloud event, if any, which tells it apart from cloud events of other sources with the same id</param>
    /// <param name="namespace">The namespace of the cloud event, which the route names</param>
    /// <param name="maxScanned">The maximum amount of the most recent cloud events of the namespace, and of each partition, to look the cloud event for among</param>
    /// <param name="cancellationToken">A <see cref="CancellationToken"/></param>
    /// <returns>A new <see cref="IActionResult"/> whose body is the trace of the cloud event, or <c>404 Not Found</c> if it isn't among the most recent ones</returns>
    /// <remarks>What happened to the cloud event is inferred from the state of the subscriptions: nothing is recorded per delivery</remarks>
    [HttpGet("api/resources/v1/namespaces/{namespace}/cloudevents/trace")]
    [ProducesResponseType(typeof(CloudEventTrace), (int)HttpStatusCode.OK)]
    [ProducesErrorResponseType(typeof(Neuroglia.ProblemDetails))]
    public virtual async Task<IActionResult> Trace([FromRoute(Name = "namespace")] string @namespace, [FromQuery] string id, [FromQuery] string? source = null, [FromQuery] ulong? maxScanned = null, CancellationToken cancellationToken = default)
    {
        var result = await this.Mediator.ExecuteAsync(new TraceCloudEventQuery(id, source, @namespace, maxScanned), cancellationToken).ConfigureAwait(false);
        return result.Status is < 200 or >= 300 ? this.Problem(result) : this.Process(result);
    }

    /// <summary>
    /// Publishes the specified cloud event, as the calling user, through the gateway's admission pipeline, e.g. to test a subscription
    /// </summary>
    /// <param name="cloudEvent">The cloud event to publish</param>
    /// <param name="cancellationToken">A <see cref="CancellationToken"/></param>
    /// <returns>A new <see cref="IActionResult"/> whose body describes what became of the cloud event</returns>
    /// <remarks>Requires the operator role in the namespace of the gateway, and is only available on gateways</remarks>
    [HttpPost("api/resources/v1/cloudevents/publish")]
    [Authorize(Policy = CloudStreamsAuthenticationDefaults.OperatePolicy)]
    [NamespaceFiltered]
    [ProducesResponseType(typeof(CloudEventPublication), (int)HttpStatusCode.OK)]
    [ProducesErrorResponseType(typeof(Neuroglia.ProblemDetails))]
    public virtual async Task<IActionResult> Publish([FromBody] CloudEvent cloudEvent, CancellationToken cancellationToken = default)
    {
        var publisher = serviceProvider.GetService<ICloudEventPublisher>();
        if (publisher == null) return new ObjectResult(new Neuroglia.ProblemDetails(new Uri("https://cloud-streams.io/problems/not-a-gateway"), "Not Implemented", (int)HttpStatusCode.NotImplemented, "Cloud events can only be published through a gateway"))
        {
            StatusCode = (int)HttpStatusCode.NotImplemented
        };
        var result = await publisher.PublishAsync(cloudEvent, this.User, cancellationToken).ConfigureAwait(false);
        if (result.Status is < 200 or >= 300) return this.Problem(result);
        return this.Ok(new CloudEventPublication()
        {
            Outcome = result.Status switch
            {
                (int)HttpStatusCode.Accepted => CloudStreamsHeaders.Outcomes.Ignored,
                (int)HttpStatusCode.OK => CloudStreamsHeaders.Outcomes.Duplicate,
                _ => CloudStreamsHeaders.Outcomes.Stored
            }
        });
    }

}
