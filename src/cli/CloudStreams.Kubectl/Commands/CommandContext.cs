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

namespace CloudStreams.Kubectl.Commands;

/// <summary>
/// Represents the context of the execution of a command against a cluster
/// </summary>
/// <param name="environment">The environment the command runs in</param>
/// <param name="connection">The connection to the cluster</param>
/// <param name="namespace">The namespace the command acts on</param>
public sealed class CommandContext(CommandEnvironment environment, KubernetesConnection connection, string @namespace)
{

    /// <summary>
    /// Gets the environment the command runs in
    /// </summary>
    public CommandEnvironment Environment { get; } = environment;

    /// <summary>
    /// Gets the connection to the cluster
    /// </summary>
    public KubernetesConnection Connection { get; } = connection;

    /// <summary>
    /// Gets the namespace the command acts on
    /// </summary>
    public string Namespace { get; } = @namespace;

    /// <summary>
    /// Gets the client of the Cloud Streams aggregated API
    /// </summary>
    public AggregatedApiClient AggregatedApi { get; } = new(connection);

    /// <summary>
    /// Gets the client of the subscription custom resources
    /// </summary>
    public SubscriptionClient Subscriptions { get; } = new(connection);

    /// <summary>
    /// Gets the <see cref="TextWriter"/> results are printed to
    /// </summary>
    public TextWriter Out => this.Environment.Out;

    /// <summary>
    /// Gets the <see cref="TextWriter"/> errors and warnings are printed to
    /// </summary>
    public TextWriter Error => this.Environment.Error;

    /// <summary>
    /// Gets the current time
    /// </summary>
    public DateTimeOffset Now => this.Environment.TimeProvider.GetUtcNow();

}
