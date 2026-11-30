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
/// Represents where cloud events are sent: an endpoint, a <see cref="Resources.Sink"/>, or an addressable Kubernetes object. Exactly one of the three must be set
/// </summary>
[DataContract]
public record Destination
{

    /// <summary>
    /// Gets/sets the endpoint to send cloud events to, if any: an address, or an object with an address and how to authenticate to it
    /// </summary>
    [DataMember(Order = 1, Name = "endpoint"), JsonPropertyOrder(1), JsonPropertyName("endpoint"), YamlMember(Order = 1, Alias = "endpoint")]
    public virtual Endpoint? Endpoint { get; set; }

    /// <summary>
    /// Gets/sets the name of the <see cref="Resources.Sink"/> to send cloud events to, if any
    /// </summary>
    [DataMember(Order = 2, Name = "sink"), JsonPropertyOrder(2), JsonPropertyName("sink"), YamlMember(Order = 2, Alias = "sink")]
    public virtual string? Sink { get; set; }

    /// <summary>
    /// Gets/sets the addressable Kubernetes object to send cloud events to, if any, e.g. a gateway of the namespace (see <see cref="AddressableReference"/>)
    /// </summary>
    [DataMember(Order = 3, Name = "ref"), JsonPropertyOrder(3), JsonPropertyName("ref"), YamlMember(Order = 3, Alias = "ref")]
    public virtual AddressableReference? Ref { get; set; }

}
