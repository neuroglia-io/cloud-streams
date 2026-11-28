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
/// Represents a reference to a Kubernetes Gateway, of the Gateway API, that an HTTPRoute attaches to
/// </summary>
[DataContract]
public record HttpRouteParentReference
{

    /// <summary>
    /// Gets/sets the name of the Kubernetes Gateway
    /// </summary>
    [Required, MinLength(1)]
    [DataMember(Order = 1, Name = "name"), JsonPropertyOrder(1), JsonPropertyName("name"), YamlMember(Order = 1, Alias = "name")]
    public virtual string Name { get; set; } = null!;

    /// <summary>
    /// Gets/sets the Kubernetes namespace of the Kubernetes Gateway, if not the gateway's. Its listeners must then allow routes of the gateway's namespace
    /// </summary>
    [DataMember(Order = 2, Name = "namespace"), JsonPropertyOrder(2), JsonPropertyName("namespace"), YamlMember(Order = 2, Alias = "namespace")]
    public virtual string? Namespace { get; set; }

    /// <summary>
    /// Gets/sets the name of the listener of the Kubernetes Gateway to attach to, if not all of them
    /// </summary>
    [DataMember(Order = 3, Name = "sectionName"), JsonPropertyOrder(3), JsonPropertyName("sectionName"), YamlMember(Order = 3, Alias = "sectionName")]
    public virtual string? SectionName { get; set; }

}
