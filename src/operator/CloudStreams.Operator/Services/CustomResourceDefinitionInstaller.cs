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

using CloudStreams.Core.Kubernetes;
using k8s.Autorest;

namespace CloudStreams.Operator.Services;

/// <summary>
/// Represents the service that installs and updates the CustomResourceDefinitions of Cloud Streams, which <c>helm upgrade</c> leaves as they are
/// </summary>
/// <remarks>
/// <para>
/// The leader applies the definitions its version generates, when it starts leading: upgrading the operator upgrades them, whichever tool deploys it. A definition
/// carries the version that applied it, in <see cref="VersionAnnotation"/>, and one applied by a newer version is kept, so that an older operator, e.g. of another
/// release of the cluster, never removes the fields of a newer one
/// </para>
/// <para>The other services of the leader wait for the definitions to be installed, so that they never write fields the definitions would prune</para>
/// </remarks>
/// <param name="logger">The service used to perform logging</param>
/// <param name="leadership">The service that elects the replica that leads the operator</param>
/// <param name="kubernetes">The service used to interact with the Kubernetes API</param>
/// <param name="options">The options of the operator</param>
public class CustomResourceDefinitionInstaller(ILogger<CustomResourceDefinitionInstaller> logger, OperatorLeadership leadership, IKubernetes kubernetes, IOptions<OperatorOptions> options)
    : LeaderService(logger, leadership)
{

    /// <summary>
    /// Gets the annotation of a CustomResourceDefinition that holds the version of Cloud Streams that applied it, e.g. <c>0.90.0</c>
    /// </summary>
    public const string VersionAnnotation = "cloud-streams.io/version";

    /// <summary>
    /// Gets how long a new definition is waited for to be established, after which its resources may be served
    /// </summary>
    static readonly TimeSpan EstablishmentTimeout = TimeSpan.FromSeconds(30);

    readonly TaskCompletionSource _installed = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>
    /// Waits until the definitions have been installed, or are left to the cluster's administrators
    /// </summary>
    /// <param name="cancellationToken">A <see cref="CancellationToken"/></param>
    /// <returns>A new awaitable <see cref="Task"/></returns>
    public virtual Task WaitUntilInstalledAsync(CancellationToken cancellationToken = default) => this._installed.Task.WaitAsync(cancellationToken);

    /// <inheritdoc/>
    protected override async Task RunAsLeaderAsync(CancellationToken cancellationToken)
    {
        if (!options.Value.ManageCustomResourceDefinitions)
        {
            this._installed.TrySetResult();
            return;
        }
        var version = CustomResourceDefinitionGenerator.Version;
        foreach (var definition in CustomResourceDefinitionGenerator.GenerateAllDefinitions())
        {
            await this.ApplyAsync(definition, version, cancellationToken).ConfigureAwait(false);
        }
        this._installed.TrySetResult();
    }

    /// <summary>
    /// Applies the specified definition, unless the cluster has one applied by a newer version
    /// </summary>
    /// <param name="definition">The definition to apply</param>
    /// <param name="version">The version of Cloud Streams that generated it</param>
    /// <param name="cancellationToken">A <see cref="CancellationToken"/></param>
    /// <returns>A new awaitable <see cref="Task"/></returns>
    protected virtual async Task ApplyAsync(JsonObject definition, string version, CancellationToken cancellationToken)
    {
        var name = definition["metadata"]!["name"]!.GetValue<string>();
        V1CustomResourceDefinition? current = null;
        try { current = await kubernetes.ApiextensionsV1.ReadCustomResourceDefinitionAsync(name, cancellationToken: cancellationToken).ConfigureAwait(false); }
        catch (HttpOperationException ex) when (ex.Response.StatusCode == HttpStatusCode.NotFound) { }
        if (current?.Metadata.Annotations?.TryGetValue(VersionAnnotation, out var applied) == true && IsNewer(applied, version))
        {
            this.Logger.LogWarning("The CustomResourceDefinition '{name}' was applied by Cloud Streams {applied}, which is newer than this operator's {version}: it is kept as it is", name, applied, version);
            return;
        }
        var metadata = definition["metadata"]!.AsObject();
        var annotations = metadata["annotations"] as JsonObject ?? [];
        annotations[VersionAnnotation] = version;
        metadata["annotations"] = annotations;
        // the definitions installed by 'helm install' or 'kubectl apply' belong to other field managers, whose fields are taken over
        await kubernetes.ApiextensionsV1.PatchCustomResourceDefinitionAsync(new V1Patch(definition.ToJsonString(), V1Patch.PatchType.ApplyPatch), name, fieldManager: OperatorOptions.FieldManager, force: true, cancellationToken: cancellationToken).ConfigureAwait(false);
        if (current == null) await this.WaitUntilEstablishedAsync(name, cancellationToken).ConfigureAwait(false);
        this.Logger.LogInformation("The CustomResourceDefinition '{name}' of Cloud Streams {version} has been {action}", name, version, current == null ? "installed" : "applied");
    }

    /// <summary>
    /// Waits until the specified definition is established, i.e. until its resources are served, or for <see cref="EstablishmentTimeout"/> at most
    /// </summary>
    /// <param name="name">The name of the definition to wait for</param>
    /// <param name="cancellationToken">A <see cref="CancellationToken"/></param>
    /// <returns>A new awaitable <see cref="Task"/></returns>
    protected virtual async Task WaitUntilEstablishedAsync(string name, CancellationToken cancellationToken)
    {
        var deadline = DateTime.UtcNow + EstablishmentTimeout;
        while (DateTime.UtcNow < deadline)
        {
            var definition = await kubernetes.ApiextensionsV1.ReadCustomResourceDefinitionAsync(name, cancellationToken: cancellationToken).ConfigureAwait(false);
            if (definition.Status?.Conditions?.Any(c => c.Type == "Established" && c.Status == "True") == true) return;
            await Task.Delay(TimeSpan.FromSeconds(1), cancellationToken).ConfigureAwait(false);
        }
        this.Logger.LogWarning("The CustomResourceDefinition '{name}' is not established after {timeout}", name, EstablishmentTimeout);
    }

    /// <summary>
    /// Determines whether the specified version of Cloud Streams is newer than another
    /// </summary>
    /// <param name="version">The version to compare, e.g. <c>0.91.0</c></param>
    /// <param name="other">The version to compare it to, e.g. <c>0.90.0</c></param>
    /// <returns>A boolean indicating whether <paramref name="version"/> is newer than <paramref name="other"/>. A version that can't be read is never newer</returns>
    public static bool IsNewer(string? version, string other) => Version.TryParse(version, out var v) && Version.TryParse(other, out var o) && v > o;

}
