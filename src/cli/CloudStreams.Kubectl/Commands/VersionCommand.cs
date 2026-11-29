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

using System.Reflection;

namespace CloudStreams.Kubectl.Commands;

/// <summary>
/// Represents the <c>version</c> command, which prints the version of the plugin
/// </summary>
public sealed class VersionCommand
    : Command
{

    /// <summary>
    /// Initializes a new <see cref="VersionCommand"/>
    /// </summary>
    /// <param name="environment">The environment the command runs in</param>
    public VersionCommand(CommandEnvironment environment)
        : base("version", "Print the version of the plugin")
    {
        ArgumentNullException.ThrowIfNull(environment);
        this.SetAction(_ =>
        {
            environment.Out.WriteLine($"kubectl-cloud_streams {PluginVersion}");
            return 0;
        });
    }

    /// <summary>
    /// Gets the version of the plugin, as the informational version of its assembly
    /// </summary>
    public static string PluginVersion { get; } = typeof(VersionCommand).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
        ?? typeof(VersionCommand).Assembly.GetName().Version?.ToString()
        ?? "unknown";

}
