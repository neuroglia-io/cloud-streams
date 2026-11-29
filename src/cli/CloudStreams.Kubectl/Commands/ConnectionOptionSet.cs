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
/// Holds the global options that select the cluster and the namespace commands act on, as kubectl's do
/// </summary>
public sealed class ConnectionOptionSet
{

    /// <summary>
    /// Gets the <c>--kubeconfig</c> option
    /// </summary>
    public Option<string?> Kubeconfig { get; } = new("--kubeconfig")
    {
        Description = "Path to the kubeconfig file to use. Defaults to the files listed by the KUBECONFIG environment variable, or to ~/.kube/config",
        Recursive = true
    };

    /// <summary>
    /// Gets the <c>--context</c> option
    /// </summary>
    public Option<string?> Context { get; } = new("--context")
    {
        Description = "The name of the kubeconfig context to use. Defaults to the current context",
        Recursive = true
    };

    /// <summary>
    /// Gets the <c>--namespace</c> option
    /// </summary>
    public Option<string?> Namespace { get; } = new("--namespace", "-n")
    {
        Description = "The namespace to act on. Defaults to the namespace of the current context",
        Recursive = true
    };

    /// <summary>
    /// Adds the options to the specified root command
    /// </summary>
    /// <param name="command">The root command to add the options to</param>
    public void AddTo(Command command)
    {
        ArgumentNullException.ThrowIfNull(command);
        command.Options.Add(this.Kubeconfig);
        command.Options.Add(this.Context);
        command.Options.Add(this.Namespace);
    }

    /// <summary>
    /// Creates a new <c>--output</c> option
    /// </summary>
    /// <param name="description">The description of the option</param>
    /// <returns>A new <c>--output</c> option</returns>
    public static Option<string> CreateOutputOption(string description = "Output format. One of: table, json, yaml")
    {
        var option = new Option<string>("--output", "-o")
        {
            Description = description,
            DefaultValueFactory = _ => "table",
            HelpName = "format"
        };
        option.AcceptOnlyFromAmong("table", "json", "yaml");
        return option;
    }

}
