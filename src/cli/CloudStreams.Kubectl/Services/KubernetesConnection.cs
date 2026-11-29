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

using k8s;
using k8s.Authentication;
using k8s.KubeConfigModels;
using System.Net.Http.Headers;

namespace CloudStreams.Kubectl.Services;

/// <summary>
/// Represents a connection to the API server of a Kubernetes cluster, through which raw requests are sent
/// </summary>
/// <remarks>
/// Requests go through the <see cref="HttpClient"/> of the <see cref="Kubernetes"/> client, and are authenticated by its credentials, so that every authentication method of kubeconfig files works (client certificates, tokens, exec plugins, ...)
/// </remarks>
public sealed class KubernetesConnection
    : IDisposable
{

    readonly ServiceClientCredentials? credentials;
    readonly IDisposable? owner;

    /// <summary>
    /// Initializes a new <see cref="KubernetesConnection"/>
    /// </summary>
    /// <param name="httpClient">The <see cref="System.Net.Http.HttpClient"/> used to send requests to the API server</param>
    /// <param name="baseUri">The base address of the API server</param>
    /// <param name="defaultNamespace">The namespace of the current context</param>
    /// <param name="credentials">The credentials used to authenticate requests, if they are not handled by the <see cref="System.Net.Http.HttpClient"/> itself</param>
    /// <param name="owner">The object, if any, that owns the <see cref="System.Net.Http.HttpClient"/> and that is disposed with the connection</param>
    public KubernetesConnection(HttpClient httpClient, Uri baseUri, string defaultNamespace, ServiceClientCredentials? credentials = null, IDisposable? owner = null)
    {
        ArgumentNullException.ThrowIfNull(httpClient);
        ArgumentNullException.ThrowIfNull(baseUri);
        ArgumentException.ThrowIfNullOrWhiteSpace(defaultNamespace);
        this.HttpClient = httpClient;
        this.BaseUri = baseUri;
        this.DefaultNamespace = defaultNamespace;
        this.credentials = credentials;
        this.owner = owner;
    }

    /// <summary>
    /// Gets the <see cref="System.Net.Http.HttpClient"/> used to send requests to the API server
    /// </summary>
    public HttpClient HttpClient { get; }

    /// <summary>
    /// Gets the base address of the API server
    /// </summary>
    public Uri BaseUri { get; }

    /// <summary>
    /// Gets the namespace of the current context, or <c>default</c>
    /// </summary>
    public string DefaultNamespace { get; }

    /// <summary>
    /// Connects to the cluster described by a kubeconfig
    /// </summary>
    /// <param name="kubeconfig">The path of the kubeconfig file to use. Defaults to the files listed by the <c>KUBECONFIG</c> environment variable, or to <c>~/.kube/config</c></param>
    /// <param name="context">The name of the kubeconfig context to use. Defaults to the current context</param>
    /// <returns>A new <see cref="KubernetesConnection"/></returns>
    public static KubernetesConnection Create(string? kubeconfig, string? context)
    {
        KubernetesClientConfiguration configuration;
        try
        {
            configuration = BuildConfiguration(kubeconfig, context);
        }
        catch (Exception ex) when (ex is k8s.Exceptions.KubeConfigException or FileNotFoundException or DirectoryNotFoundException or IOException)
        {
            throw new CommandException($"failed to load the kubeconfig: {ex.Message}");
        }
        var client = new Kubernetes(configuration);
        var defaultNamespace = string.IsNullOrWhiteSpace(configuration.Namespace) ? "default" : configuration.Namespace;
        return new KubernetesConnection(client.HttpClient, client.BaseUri, defaultNamespace, client.Credentials, client);
    }

    static KubernetesClientConfiguration BuildConfiguration(string? kubeconfig, string? context)
    {
        context = string.IsNullOrWhiteSpace(context) ? null : context;
        if (!string.IsNullOrWhiteSpace(kubeconfig)) return KubernetesClientConfiguration.BuildConfigFromConfigFile(kubeconfig, context);
        var paths = (Environment.GetEnvironmentVariable("KUBECONFIG") ?? string.Empty)
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(File.Exists)
            .ToArray();
        if (paths.Length > 1) return KubernetesClientConfiguration.BuildConfigFromConfigObject(MergeKubeConfigs(paths), context);
        if (paths.Length == 1) return KubernetesClientConfiguration.BuildConfigFromConfigFile(paths[0], context);
        if (context == null && !File.Exists(KubernetesClientConfiguration.KubeConfigDefaultLocation) && KubernetesClientConfiguration.IsInCluster()) return KubernetesClientConfiguration.InClusterConfig();
        return KubernetesClientConfiguration.BuildConfigFromConfigFile(KubernetesClientConfiguration.KubeConfigDefaultLocation, context);
    }

    /// <summary>
    /// Merges the specified kubeconfig files the way kubectl does: the first file to define a cluster, a user, a context or the current context wins
    /// </summary>
    /// <param name="paths">The paths of the kubeconfig files to merge</param>
    /// <returns>The merged kubeconfig</returns>
    static K8SConfiguration MergeKubeConfigs(IEnumerable<string> paths)
    {
        var configurations = paths.Select(p => KubernetesClientConfiguration.LoadKubeConfig(new FileInfo(p), useRelativePaths: true)).ToList();
        var merged = configurations[0];
        merged.CurrentContext = configurations.Select(c => c.CurrentContext).FirstOrDefault(c => !string.IsNullOrWhiteSpace(c));
        merged.Clusters = [.. configurations.SelectMany(c => c.Clusters ?? []).DistinctBy(c => c.Name)];
        merged.Users = [.. configurations.SelectMany(c => c.Users ?? []).DistinctBy(u => u.Name)];
        merged.Contexts = [.. configurations.SelectMany(c => c.Contexts ?? []).DistinctBy(c => c.Name)];
        return merged;
    }

    /// <summary>
    /// Sends a request to the API server
    /// </summary>
    /// <param name="method">The HTTP method of the request</param>
    /// <param name="path">The path, and query if any, of the request, relative to the base address of the API server</param>
    /// <param name="body">The JSON body of the request, if any</param>
    /// <param name="cancellationToken">A <see cref="CancellationToken"/></param>
    /// <returns>The JSON body of the response, if any</returns>
    /// <exception cref="KubernetesApiException">The server responded with a status code that does not indicate success</exception>
    public async Task<JsonNode?> SendAsync(HttpMethod method, string path, JsonNode? body = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(method);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        using var request = new HttpRequestMessage(method, this.BuildUri(path));
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        if (body != null) request.Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");
        if (this.credentials != null) await this.credentials.ProcessHttpRequestAsync(request, cancellationToken).ConfigureAwait(false);
        HttpResponseMessage response;
        try
        {
            response = await this.HttpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);
        }
        catch (HttpRequestException ex)
        {
            throw new CommandException($"failed to reach the Kubernetes API server at {this.BaseUri}: {ex.Message}");
        }
        using (response)
        {
            var content = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode) throw KubernetesApiException.FromResponse(response.StatusCode, content);
            if (string.IsNullOrWhiteSpace(content)) return null;
            try
            {
                return JsonNode.Parse(content);
            }
            catch (JsonException ex)
            {
                throw new CommandException($"the server returned a body that is not valid JSON: {ex.Message}");
            }
        }
    }

    /// <summary>
    /// Builds the absolute address of a request, preserving the path of the base address, if any (e.g. behind a proxy such as Rancher's)
    /// </summary>
    /// <param name="path">The path, and query if any, relative to the base address of the API server</param>
    /// <returns>The absolute address of the request</returns>
    internal Uri BuildUri(string path) => new($"{this.BaseUri.AbsoluteUri.TrimEnd('/')}/{path.TrimStart('/')}");

    /// <inheritdoc/>
    public void Dispose() => this.owner?.Dispose();

}
