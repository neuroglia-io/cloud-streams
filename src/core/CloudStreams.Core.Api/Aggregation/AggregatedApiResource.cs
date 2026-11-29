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

namespace CloudStreams.Core.Api.Aggregation;

/// <summary>
/// Describes a resource, or a subresource, the aggregated API serves
/// </summary>
/// <param name="Resource">The plural name of the resource, e.g. <c>subscriptions</c></param>
/// <param name="Subresource">The name of the subresource, if any, e.g. <c>skip</c></param>
/// <param name="Method">The HTTP method the resource is served with</param>
/// <param name="Verb">The verb of Kubernetes RBAC the user must be granted on the resource: <c>get</c> for what reads, <c>create</c> for what acts, as for <c>pods/log</c> and <c>pods/exec</c></param>
/// <param name="Kind">The kind of the resource, as discovery describes it</param>
public sealed record AggregatedApiResource(string Resource, string? Subresource, string Method, string Verb, string Kind)
{

    /// <summary>
    /// Gets the name of the resource as discovery and RBAC rules name it, e.g. <c>subscriptions/skip</c>
    /// </summary>
    public string Name => this.Subresource == null ? this.Resource : $"{this.Resource}/{this.Subresource}";

}
