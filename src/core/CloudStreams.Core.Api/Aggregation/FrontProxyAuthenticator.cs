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
using k8s;
using Microsoft.Extensions.Options;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;

namespace CloudStreams.Core.Api.Aggregation;

/// <summary>
/// Represents the user a request to the aggregated API comes from, as the Kubernetes API server authenticated them
/// </summary>
/// <param name="Name">The name of the user</param>
/// <param name="Groups">The groups the user belongs to</param>
/// <param name="Extra">The extra information about the user, e.g. the scopes of their token</param>
public sealed record KubernetesUser(string Name, IReadOnlyList<string> Groups, IReadOnlyDictionary<string, IReadOnlyList<string>> Extra);

/// <summary>
/// Represents how the Kubernetes API server authenticates to aggregated APIs, as the <c>extension-apiserver-authentication</c> ConfigMap describes it
/// </summary>
/// <param name="ClientCertificateAuthorities">The CAs the client certificate of the API server's front proxy is signed by</param>
/// <param name="AllowedNames">The common names the client certificate may have, or none if any is allowed</param>
/// <param name="UsernameHeaders">The headers that carry the name of the user, in the order they are looked for</param>
/// <param name="GroupHeaders">The headers that carry the groups of the user</param>
/// <param name="ExtraHeaderPrefixes">The prefixes of the headers that carry the extra information about the user</param>
public sealed record FrontProxyConfiguration(X509Certificate2Collection ClientCertificateAuthorities, IReadOnlySet<string> AllowedNames, IReadOnlyList<string> UsernameHeaders,
    IReadOnlyList<string> GroupHeaders, IReadOnlyList<string> ExtraHeaderPrefixes)
{

    /// <summary>
    /// Reads the configuration from the data of the <c>extension-apiserver-authentication</c> ConfigMap
    /// </summary>
    /// <param name="data">The data of the ConfigMap</param>
    /// <returns>A new <see cref="FrontProxyConfiguration"/></returns>
    public static FrontProxyConfiguration Parse(IDictionary<string, string>? data)
    {
        string? Read(string key) => data != null && data.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value) ? value : null;
        IReadOnlyList<string> ReadList(string key, params string[] defaults)
        {
            var value = Read(key);
            if (value == null) return defaults;
            try { return JsonSerializer.Deserialize<List<string>>(value)?.Where(v => !string.IsNullOrWhiteSpace(v)).ToList() ?? [.. defaults]; }
            catch (JsonException) { return [.. value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)]; }
        }
        var authorities = new X509Certificate2Collection();
        if (Read("requestheader-client-ca-file") is string pem) authorities.ImportFromPem(pem);
        return new(authorities, new HashSet<string>(ReadList("requestheader-allowed-names"), StringComparer.Ordinal), ReadList("requestheader-username-headers", "X-Remote-User"),
            ReadList("requestheader-group-headers", "X-Remote-Group"), ReadList("requestheader-extra-headers-prefix", "X-Remote-Extra-"));
    }

}

/// <summary>
/// Defines the fundamentals of a service used to authenticate the requests the Kubernetes API server proxies to the aggregated API
/// </summary>
public interface IFrontProxyAuthenticator
{

    /// <summary>
    /// Authenticates the specified request
    /// </summary>
    /// <param name="context">The <see cref="HttpContext"/> of the request</param>
    /// <param name="cancellationToken">A <see cref="CancellationToken"/></param>
    /// <returns>The user the request comes from, or null if it wasn't proxied by the Kubernetes API server</returns>
    Task<KubernetesUser?> AuthenticateAsync(HttpContext context, CancellationToken cancellationToken = default);

}

/// <summary>
/// Represents the default implementation of the <see cref="IFrontProxyAuthenticator"/> interface
/// </summary>
/// <remarks>
/// A request comes from the Kubernetes API server when it presents a client certificate signed by its request header CA, whose common name is allowed: the headers
/// it then sets tell who the user is. They are trusted from no one else, since anyone may set them. The configuration is read from the
/// <c>extension-apiserver-authentication</c> ConfigMap, and read again periodically, since the API server rotates its CA
/// </remarks>
/// <param name="kubernetes">The service used to interact with the Kubernetes API</param>
/// <param name="options">The options of the aggregated API</param>
/// <param name="timeProvider">The service used to tell the time</param>
/// <param name="logger">The service used to perform logging</param>
public class FrontProxyAuthenticator(IKubernetes kubernetes, IOptions<AggregatedApiOptions> options, TimeProvider timeProvider, ILogger<FrontProxyAuthenticator> logger)
    : IFrontProxyAuthenticator
{

    /// <summary>
    /// Gets the object identifier of the extended key usage of client authentication
    /// </summary>
    public const string ClientAuthenticationOid = "1.3.6.1.5.5.7.3.2";

    readonly SemaphoreSlim _lock = new(1, 1);
    FrontProxyConfiguration? _configuration;
    DateTimeOffset _readAt;

    /// <inheritdoc/>
    public virtual async Task<KubernetesUser?> AuthenticateAsync(HttpContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        var certificate = context.Connection.ClientCertificate ?? await context.Connection.GetClientCertificateAsync(cancellationToken).ConfigureAwait(false);
        if (certificate == null) return null;
        var configuration = await this.GetConfigurationAsync(cancellationToken).ConfigureAwait(false);
        if (configuration == null) return null;
        return Authenticate(configuration, certificate, context.Request.Headers, timeProvider.GetUtcNow());
    }

    /// <summary>
    /// Authenticates a request with the specified client certificate and headers
    /// </summary>
    /// <param name="configuration">How the Kubernetes API server authenticates to aggregated APIs</param>
    /// <param name="certificate">The client certificate the request was made with</param>
    /// <param name="headers">The headers of the request</param>
    /// <param name="now">The current date and time</param>
    /// <returns>The user the request comes from, or null if the certificate isn't the one of the Kubernetes API server's front proxy, or names no user</returns>
    public static KubernetesUser? Authenticate(FrontProxyConfiguration configuration, X509Certificate2 certificate, IHeaderDictionary headers, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(certificate);
        ArgumentNullException.ThrowIfNull(headers);
        if (configuration.ClientCertificateAuthorities.Count < 1) return null;
        using (var chain = new X509Chain())
        {
            chain.ChainPolicy.TrustMode = X509ChainTrustMode.CustomRootTrust;
            chain.ChainPolicy.CustomTrustStore.AddRange(configuration.ClientCertificateAuthorities);
            chain.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
            chain.ChainPolicy.VerificationTime = now.UtcDateTime;
            chain.ChainPolicy.ApplicationPolicy.Add(new Oid(ClientAuthenticationOid));
            if (!chain.Build(certificate)) return null;
        }
        if (configuration.AllowedNames.Count > 0 && !configuration.AllowedNames.Contains(certificate.GetNameInfo(X509NameType.SimpleName, false))) return null;
        var name = configuration.UsernameHeaders.Select(h => headers[h].FirstOrDefault(v => !string.IsNullOrWhiteSpace(v))).FirstOrDefault(v => v != null);
        if (string.IsNullOrWhiteSpace(name)) return null;
        var groups = configuration.GroupHeaders.SelectMany(h => headers[h]).Where(v => !string.IsNullOrWhiteSpace(v)).Select(v => v!).Distinct(StringComparer.Ordinal).ToList();
        var extra = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
        foreach (var header in headers)
        {
            var prefix = configuration.ExtraHeaderPrefixes.FirstOrDefault(p => header.Key.StartsWith(p, StringComparison.OrdinalIgnoreCase));
            if (prefix == null || header.Key.Length == prefix.Length) continue;
            // the keys of extra information are percent-encoded, and case-insensitive (see https://kubernetes.io/docs/tasks/extend-kubernetes/configure-aggregation-layer/)
            var key = Uri.UnescapeDataString(header.Key[prefix.Length..]).ToLowerInvariant();
            extra[key] = [.. (extra.TryGetValue(key, out var values) ? values : []).Concat(header.Value.Where(v => v != null).Select(v => v!))];
        }
        return new(name, groups, extra);
    }

    /// <summary>
    /// Gets how the Kubernetes API server authenticates to aggregated APIs, reading it again once it has been cached for long enough
    /// </summary>
    /// <param name="cancellationToken">A <see cref="CancellationToken"/></param>
    /// <returns>The configuration, or null if it can't be read and never was</returns>
    protected virtual async Task<FrontProxyConfiguration?> GetConfigurationAsync(CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        if (this._configuration != null && now - this._readAt < options.Value.RefreshInterval) return this._configuration;
        await this._lock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (this._configuration != null && now - this._readAt < options.Value.RefreshInterval) return this._configuration;
            try
            {
                var configMap = await kubernetes.CoreV1.ReadNamespacedConfigMapAsync(options.Value.AuthenticationConfigMapName, options.Value.AuthenticationConfigMapNamespace, cancellationToken: cancellationToken).ConfigureAwait(false);
                this._configuration = FrontProxyConfiguration.Parse(configMap.Data);
                this._readAt = now;
                if (this._configuration.ClientCertificateAuthorities.Count < 1) logger.LogWarning("The ConfigMap '{namespace}/{name}' has no 'requestheader-client-ca-file': the aggregated API can't authenticate the Kubernetes API server, whose aggregation layer must be enabled", options.Value.AuthenticationConfigMapNamespace, options.Value.AuthenticationConfigMapName);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // the last configuration read remains in use until the next attempt: the CA it trusts is most likely still valid. Without one, the next request retries
                logger.LogWarning(ex, "Failed to read the ConfigMap '{namespace}/{name}', which describes how the Kubernetes API server authenticates to the aggregated API", options.Value.AuthenticationConfigMapNamespace, options.Value.AuthenticationConfigMapName);
                if (this._configuration != null) this._readAt = now;
            }
            return this._configuration;
        }
        finally
        {
            this._lock.Release();
        }
    }

}
