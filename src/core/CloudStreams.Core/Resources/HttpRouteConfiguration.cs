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

namespace CloudStreams.Core.Resources;

/// <summary>
/// Represents an object used to configure the Gateway API HTTPRoute that exposes an endpoint of a gateway, through a Kubernetes Gateway that already runs in the
/// cluster
/// </summary>
/// <remarks>The operator creates the route only: the Kubernetes Gateway it attaches to belongs to the cluster's gateway controller</remarks>
[DataContract]
public record HttpRouteConfiguration
{

    /// <summary>
    /// Gets/sets the Kubernetes Gateways the route attaches to
    /// </summary>
    [Required, MinLength(1)]
    [DataMember(Order = 1, Name = "parentRefs"), JsonPropertyOrder(1), JsonPropertyName("parentRefs"), YamlMember(Order = 1, Alias = "parentRefs")]
    public virtual EquatableList<HttpRouteParentReference> ParentRefs { get; set; } = [];

    /// <summary>
    /// Gets/sets the hostnames the route matches, if any. Defaults to those of the Kubernetes Gateways' listeners
    /// </summary>
    [DataMember(Order = 2, Name = "hostnames"), JsonPropertyOrder(2), JsonPropertyName("hostnames"), YamlMember(Order = 2, Alias = "hostnames")]
    public virtual EquatableList<string>? Hostnames { get; set; }

}
