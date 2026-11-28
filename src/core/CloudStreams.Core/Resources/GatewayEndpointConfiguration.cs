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
/// Represents an object used to configure the endpoints of a gateway: the public one, which ingests events, and the management one
/// </summary>
[DataContract]
public record GatewayEndpointConfiguration
{

    /// <summary>
    /// Gets/sets how the public endpoint, i.e. ingestion, acknowledgements and health checks, is exposed. It's always served, on the gateway's port
    /// </summary>
    [DataMember(Order = 1, Name = "public"), JsonPropertyOrder(1), JsonPropertyName("public"), YamlMember(Order = 1, Alias = "public")]
    public virtual EndpointExposureConfiguration? Public { get; set; }

    /// <summary>
    /// Gets/sets whether, on which port and how the management endpoint is served and exposed
    /// </summary>
    [DataMember(Order = 2, Name = "management"), JsonPropertyOrder(2), JsonPropertyName("management"), YamlMember(Order = 2, Alias = "management")]
    public virtual ManagementEndpointConfiguration? Management { get; set; }

}
