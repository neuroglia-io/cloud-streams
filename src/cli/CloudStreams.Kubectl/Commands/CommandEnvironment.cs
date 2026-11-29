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
/// Represents the environment commands run in: their standard streams, the way they connect to the cluster, and the clock
/// </summary>
public sealed class CommandEnvironment
{

    /// <summary>
    /// Gets the <see cref="TextWriter"/> results are printed to
    /// </summary>
    public required TextWriter Out { get; init; }

    /// <summary>
    /// Gets the <see cref="TextWriter"/> errors and warnings are printed to
    /// </summary>
    public required TextWriter Error { get; init; }

    /// <summary>
    /// Gets the <see cref="TextReader"/> confirmations are read from
    /// </summary>
    public required TextReader In { get; init; }

    /// <summary>
    /// Gets a boolean indicating whether the standard input is a terminal, from which a confirmation can be asked
    /// </summary>
    public required bool IsInteractive { get; init; }

    /// <summary>
    /// Gets the function used to connect to the cluster, given the path of the kubeconfig file and the name of the context to use, if any
    /// </summary>
    public required Func<string?, string?, KubernetesConnection> ConnectionFactory { get; init; }

    /// <summary>
    /// Gets the <see cref="System.TimeProvider"/> used to compute ages and to wait between polls
    /// </summary>
    public TimeProvider TimeProvider { get; init; } = TimeProvider.System;

    /// <summary>
    /// Gets the interval at which the cloud event stream is polled when following it
    /// </summary>
    public TimeSpan PollingInterval { get; init; } = TimeSpan.FromSeconds(1);

    /// <summary>
    /// Creates the environment of the process: the console, and the kubeconfig
    /// </summary>
    /// <returns>A new <see cref="CommandEnvironment"/></returns>
    public static CommandEnvironment CreateDefault() => new()
    {
        Out = Console.Out,
        Error = Console.Error,
        In = Console.In,
        IsInteractive = !Console.IsInputRedirected,
        ConnectionFactory = KubernetesConnection.Create
    };

}
