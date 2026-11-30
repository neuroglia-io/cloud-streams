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
/// Represents where a resource receives cloud events, in the shape of the <c>status.address</c> of Knative's Addressable duck type
/// </summary>
[DataContract]
public record Addressable
{

    /// <summary>
    /// Gets/sets the URL cloud events are posted to
    /// </summary>
    [DataMember(Order = 1, Name = "url"), JsonPropertyOrder(1), JsonPropertyName("url"), YamlMember(Order = 1, Alias = "url")]
    public virtual Uri Url { get; set; } = null!;

}
