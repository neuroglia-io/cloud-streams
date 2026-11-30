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
/// Represents a reference to a Kubernetes object of the namespace that is addressable: a Knative Service, Broker or Channel, a Cloud Streams gateway, a
/// Kubernetes service, or any object that reports where it receives cloud events in its <c>status.address.url</c>, as Knative's Addressable duck type does
/// </summary>
/// <remarks>Only available in Kubernetes mode. The object belongs to the namespace of the resource that refers to it</remarks>
[DataContract]
public record AddressableReference
{

    /// <summary>
    /// Initializes a new <see cref="AddressableReference"/>
    /// </summary>
    public AddressableReference() { }

    /// <summary>
    /// Initializes a new <see cref="AddressableReference"/>
    /// </summary>
    /// <param name="apiVersion">The API version of the referenced object, e.g. <c>serving.knative.dev/v1</c></param>
    /// <param name="kind">The kind of the referenced object, e.g. <c>Service</c></param>
    /// <param name="name">The name of the referenced object</param>
    public AddressableReference(string apiVersion, string kind, string name)
    {
        this.ApiVersion = apiVersion;
        this.Kind = kind;
        this.Name = name;
    }

    /// <summary>
    /// Gets/sets the API version of the referenced object, e.g. <c>serving.knative.dev/v1</c>, or <c>v1</c> for a Kubernetes service
    /// </summary>
    [DataMember(Order = 1, Name = "apiVersion"), JsonPropertyOrder(1), JsonPropertyName("apiVersion"), YamlMember(Order = 1, Alias = "apiVersion")]
    public virtual string ApiVersion { get; set; } = null!;

    /// <summary>
    /// Gets/sets the kind of the referenced object, e.g. <c>Service</c>
    /// </summary>
    [DataMember(Order = 2, Name = "kind"), JsonPropertyOrder(2), JsonPropertyName("kind"), YamlMember(Order = 2, Alias = "kind")]
    public virtual string Kind { get; set; } = null!;

    /// <summary>
    /// Gets/sets the name of the referenced object
    /// </summary>
    [DataMember(Order = 3, Name = "name"), JsonPropertyOrder(3), JsonPropertyName("name"), YamlMember(Order = 3, Alias = "name")]
    public virtual string Name { get; set; } = null!;

    /// <summary>
    /// Gets the group of the referenced object's API, empty for the core API of Kubernetes
    /// </summary>
    [IgnoreDataMember, JsonIgnore, YamlIgnore]
    public virtual string Group => this.ApiVersion?.Contains('/') == true ? this.ApiVersion[..this.ApiVersion.IndexOf('/')] : string.Empty;

    /// <summary>
    /// Gets the version of the referenced object's API
    /// </summary>
    [IgnoreDataMember, JsonIgnore, YamlIgnore]
    public virtual string Version => this.ApiVersion?.Contains('/') == true ? this.ApiVersion[(this.ApiVersion.IndexOf('/') + 1)..] : this.ApiVersion ?? string.Empty;

    /// <inheritdoc/>
    public override string ToString() => $"{this.Kind}.{this.ApiVersion} '{this.Name}'";

}
