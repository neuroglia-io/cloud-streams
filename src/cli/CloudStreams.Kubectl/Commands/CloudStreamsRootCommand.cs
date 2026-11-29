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
/// Represents the root command of the <c>kubectl cloud-streams</c> plugin
/// </summary>
public sealed class CloudStreamsRootCommand
    : RootCommand
{

    readonly CommandEnvironment environment;

    /// <summary>
    /// Initializes a new <see cref="CloudStreamsRootCommand"/>
    /// </summary>
    /// <param name="environment">The environment the commands run in</param>
    public CloudStreamsRootCommand(CommandEnvironment environment)
        : base("Operate Cloud Streams subscriptions and read cloud event streams from kubectl. Run as 'kubectl cloud-streams <command>'")
    {
        ArgumentNullException.ThrowIfNull(environment);
        this.environment = environment;
        var connectionOptions = new ConnectionOptionSet();
        connectionOptions.AddTo(this);
        this.Subcommands.Add(new GetCommand(environment, connectionOptions));
        this.Subcommands.Add(new DescribeCommand(environment, connectionOptions));
        this.Subcommands.Add(new SuspendCommand(environment, connectionOptions));
        this.Subcommands.Add(new ResumeCommand(environment, connectionOptions));
        this.Subcommands.Add(new SkipCommand(environment, connectionOptions));
        this.Subcommands.Add(new ReplayCommand(environment, connectionOptions));
        this.Subcommands.Add(new DeadLettersCommand(environment, connectionOptions));
        this.Subcommands.Add(new RedeliverCommand(environment, connectionOptions));
        this.Subcommands.Add(new EventsCommand(environment, connectionOptions));
        this.Subcommands.Add(new TraceCommand(environment, connectionOptions));
        this.Subcommands.Add(new AsyncApiCommand(environment, connectionOptions));
        this.Subcommands.Add(new VersionCommand(environment));
    }

    /// <summary>
    /// Parses and invokes the specified command line
    /// </summary>
    /// <param name="args">The arguments of the command line</param>
    /// <param name="cancellationToken">A <see cref="CancellationToken"/></param>
    /// <returns>The exit code of the command</returns>
    public Task<int> InvokeAsync(string[] args, CancellationToken cancellationToken = default)
    {
        var configuration = new InvocationConfiguration
        {
            Output = this.environment.Out,
            Error = this.environment.Error
        };
        return this.Parse(args).InvokeAsync(configuration, cancellationToken);
    }

}
