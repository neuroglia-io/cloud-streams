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

using CloudStreams.Core.Resources;

namespace CloudStreams.Core.Transports.Services;

/// <summary>
/// Defines the fundamentals of the service that resolves where addressable Kubernetes objects receive cloud events: Knative Services, Brokers and Channels,
/// gateways, Kubernetes services, or any object that reports its address in its <c>status.address.url</c>, as Knative's Addressable duck type does
/// </summary>
/// <remarks>It is only available in Kubernetes mode: elsewhere, references to addressable objects cannot be delivered to</remarks>
public interface IAddressableResolver
{

    /// <summary>
    /// Resolves the address of the specified object
    /// </summary>
    /// <param name="reference">The reference to the object to resolve the address of</param>
    /// <param name="namespace">The namespace of Cloud Streams the object belongs to, which is the namespace of the resource that refers to it</param>
    /// <param name="cancellationToken">A <see cref="CancellationToken"/></param>
    /// <returns>The URL the object receives cloud events at</returns>
    /// <exception cref="InvalidOperationException">The object does not exist, or is not addressable, or not yet</exception>
    Task<Uri> ResolveAsync(AddressableReference reference, string? @namespace, CancellationToken cancellationToken = default);

}
