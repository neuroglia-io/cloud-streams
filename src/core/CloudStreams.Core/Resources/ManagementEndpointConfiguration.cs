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
/// Represents an object used to configure the management endpoint of a gateway: the management API, the dashboard, its hubs and the MCP endpoint, for the
/// resources of the gateway's namespace only
/// </summary>
/// <remarks>It's served on a port of its own, never on the public one, so that exposing the public endpoints never exposes it</remarks>
[DataContract]
public record ManagementEndpointConfiguration
    : EndpointExposureConfiguration
{

    /// <summary>
    /// Gets/sets a boolean indicating whether or not the gateway serves the management endpoint. Defaults to false
    /// </summary>
    [DataMember(Order = 10, Name = "enabled"), JsonPropertyOrder(10), JsonPropertyName("enabled"), YamlMember(Order = 10, Alias = "enabled")]
    public virtual bool? Enabled { get; set; }

    /// <summary>
    /// Gets/sets the port the management endpoint is served on. Defaults to the operator's configuration
    /// </summary>
    [Range(1, 65535)]
    [DataMember(Order = 11, Name = "port"), JsonPropertyOrder(11), JsonPropertyName("port"), YamlMember(Order = 11, Alias = "port")]
    public virtual int? Port { get; set; }

}
