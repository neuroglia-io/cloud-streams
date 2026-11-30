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

using CloudStreams.Core.Api.Configuration;
using CloudStreams.Core.Resources;
using CloudStreams.Core.Transports.Services;
using k8s;
using k8s.Autorest;
using System.Collections.Concurrent;
using System.Text.Json;

namespace CloudStreams.Core.Api.Services;

/// <summary>
/// Represents the <see cref="IAddressableResolver"/> that reads the address of Kubernetes objects from the Kubernetes API, in Kubernetes mode, as Knative resolves
/// the destinations of its sources and triggers
/// </summary>
/// <remarks>
/// <para>
/// A Kubernetes service is addressed by its cluster-local host name. Any other object, e.g. a Knative Service, Broker or Channel, or a gateway, by the
/// <c>status.address.url</c> it reports, as Knative's Addressable duck type defines. The resource of a kind is guessed from it, as Knative guesses it, e.g.
/// <c>Service</c> becomes <c>services</c>, so that whatever Knative can resolve can be resolved here
/// </para>
/// <para>Addresses are cached for <see cref="CacheDuration"/>, so that a change is picked up within seconds, without a read per delivery</para>
/// </remarks>
/// <param name="kubernetes">The service used to interact with the Kubernetes API</param>
/// <param name="options">The options of the Kubernetes store of resources</param>
/// <param name="timeProvider">The service used to get the current time</param>
public class KubernetesAddressableResolver(IKubernetes kubernetes, KubernetesResourceStoreOptions options, TimeProvider timeProvider)
    : IAddressableResolver
{

    /// <summary>
    /// Gets the duration addresses are cached for
    /// </summary>
    public static readonly TimeSpan CacheDuration = TimeSpan.FromSeconds(5);

    readonly ConcurrentDictionary<string, (Uri Url, DateTimeOffset ExpiresAt)> _cache = new();

    /// <summary>
    /// Guesses the plural resource name of the specified kind, as Kubernetes' <c>UnsafeGuessKindToResource</c> does, except that a vowel followed by a "y" is
    /// pluralized with an "s", e.g. <c>Gateway</c> becomes <c>gateways</c>, as CRDs name them
    /// </summary>
    /// <param name="kind">The kind to guess the resource of</param>
    /// <returns>The plural resource name of the kind</returns>
    public static string GuessResource(string kind)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(kind);
        var name = kind.ToLowerInvariant();
        return name[^1] switch
        {
            's' => name + "es",
            'y' when name.Length > 1 && !"aeiou".Contains(name[^2]) => name[..^1] + "ies",
            _ => name + "s"
        };
    }

    /// <inheritdoc/>
    public virtual async Task<Uri> ResolveAsync(AddressableReference reference, string? @namespace, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(reference);
        var kubernetesNamespace = options.GetKubernetesNamespace(@namespace);
        var key = $"{kubernetesNamespace}/{reference.ApiVersion}/{reference.Kind}/{reference.Name}";
        var now = timeProvider.GetUtcNow();
        if (this._cache.TryGetValue(key, out var cached) && cached.ExpiresAt > now) return cached.Url;
        var url = await this.ReadAddressAsync(reference, kubernetesNamespace, cancellationToken).ConfigureAwait(false);
        this._cache[key] = (url, now + CacheDuration);
        return url;
    }

    /// <summary>
    /// Reads the address of the specified object from the Kubernetes API
    /// </summary>
    /// <param name="reference">The reference to the object</param>
    /// <param name="kubernetesNamespace">The Kubernetes namespace of the object</param>
    /// <param name="cancellationToken">A <see cref="CancellationToken"/></param>
    /// <returns>The address of the object</returns>
    protected virtual async Task<Uri> ReadAddressAsync(AddressableReference reference, string kubernetesNamespace, CancellationToken cancellationToken)
    {
        var resource = GuessResource(reference.Kind);
        var description = $"The {reference} of the Kubernetes namespace '{kubernetesNamespace}'";
        try
        {
            if (string.IsNullOrEmpty(reference.Group))
            {
                if (reference.Version != "v1" || reference.Kind != "Service") throw new InvalidOperationException($"{description} is not addressable: of the core API, only a 'Service' of version 'v1' is");
                await kubernetes.CoreV1.ReadNamespacedServiceAsync(reference.Name, kubernetesNamespace, cancellationToken: cancellationToken).ConfigureAwait(false);
                return new Uri($"http://{reference.Name}.{kubernetesNamespace}.svc.{options.ClusterDomain}/");
            }
            var value = await kubernetes.CustomObjects.GetNamespacedCustomObjectAsync(reference.Group, reference.Version, kubernetesNamespace, resource, reference.Name, cancellationToken).ConfigureAwait(false);
            var node = value is JsonElement element ? element : JsonSerializer.SerializeToElement(value);
            if (!node.TryGetProperty("status", out var status) || status.ValueKind != JsonValueKind.Object
                || !status.TryGetProperty("address", out var address) || address.ValueKind != JsonValueKind.Object
                || !address.TryGetProperty("url", out var urlProperty) || urlProperty.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(urlProperty.GetString()))
                throw new InvalidOperationException($"{description} is not addressable, or not yet: it reports no 'status.address.url'");
            var url = urlProperty.GetString()!;
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
                throw new InvalidOperationException($"{description} reports an address, '{url}', which is not an absolute HTTP or HTTPS URL");
            return uri;
        }
        catch (HttpOperationException ex) when (ex.Response.StatusCode == System.Net.HttpStatusCode.NotFound)
        {
            throw new InvalidOperationException($"{description} does not exist", ex);
        }
        catch (HttpOperationException ex) when (ex.Response.StatusCode == System.Net.HttpStatusCode.Forbidden)
        {
            var target = string.IsNullOrEmpty(reference.Group) ? resource : $"{resource}.{reference.Group}";
            throw new InvalidOperationException($"{description} may not be read: the process' service account must be allowed to get '{target}', e.g. by a ClusterRole labelled 'duck.knative.dev/addressable: \"true\"', as Knative's addressable kinds are", ex);
        }
    }

}
