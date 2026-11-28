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
/// Represents an object used to configure how an endpoint of a gateway is exposed outside the cluster: by a Gateway API HTTPRoute, a Kubernetes ingress, both,
/// or neither, in which case it's only reachable through the gateway's service
/// </summary>
[DataContract]
public record EndpointExposureConfiguration
{

    /// <summary>
    /// Gets/sets the Gateway API HTTPRoute that exposes the endpoint, if any
    /// </summary>
    [DataMember(Order = 1, Name = "httpRoute"), JsonPropertyOrder(1), JsonPropertyName("httpRoute"), YamlMember(Order = 1, Alias = "httpRoute")]
    public virtual HttpRouteConfiguration? HttpRoute { get; set; }

    /// <summary>
    /// Gets/sets the Kubernetes ingress that exposes the endpoint, if any
    /// </summary>
    [DataMember(Order = 2, Name = "ingress"), JsonPropertyOrder(2), JsonPropertyName("ingress"), YamlMember(Order = 2, Alias = "ingress")]
    public virtual IngressConfiguration? Ingress { get; set; }

}
