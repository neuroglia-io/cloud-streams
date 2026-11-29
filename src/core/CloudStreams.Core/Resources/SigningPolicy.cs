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
/// Represents the configuration of the signatures of HTTP requests, following the <see href="https://www.standardwebhooks.com/">Standard Webhooks</see>
/// specification: the <c>webhook-id</c>, <c>webhook-timestamp</c> and <c>webhook-signature</c> headers, the latter an HMAC-SHA256 of the request
/// </summary>
/// <remarks>
/// Secrets are the base64 encoding of 24 to 64 random bytes, optionally prefixed with <c>whsec_</c>. While a <see cref="Previous"/> secret is set, requests are
/// signed with both, so that the secret can be rotated without interruption
/// </remarks>
[DataContract]
public record SigningPolicy
{

    /// <summary>
    /// Gets/sets the reference to the secret that holds the policy's values, if any: its <c>secret</c> key, and its <c>previous</c> one while rotating it. Values the
    /// secret holds take precedence over those of the policy
    /// </summary>
    [DataMember(Order = 1, Name = "use"), JsonPropertyOrder(1), JsonPropertyName("use"), YamlMember(Order = 1, Alias = "use")]
    public virtual SecretReference? Use { get; set; }

    /// <summary>
    /// Gets/sets the secret. Not recommended: anyone allowed to read the resource can see it. Use a secret instead
    /// </summary>
    [DataMember(Order = 2, Name = "secret"), JsonPropertyOrder(2), JsonPropertyName("secret"), YamlMember(Order = 2, Alias = "secret")]
    public virtual string? Secret { get; set; }

    /// <summary>
    /// Gets/sets the previous secret, while rotating it, if any. Not recommended: anyone allowed to read the resource can see it. Use a secret instead
    /// </summary>
    [DataMember(Order = 3, Name = "previous"), JsonPropertyOrder(3), JsonPropertyName("previous"), YamlMember(Order = 3, Alias = "previous")]
    public virtual string? Previous { get; set; }

}
