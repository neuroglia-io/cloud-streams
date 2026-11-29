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
/// Represents the base class of the commands that act on a single subscription, designated by its name, and that print their result in the requested format
/// </summary>
public abstract class SubscriptionCommand
    : ClusterCommand
{

    readonly Argument<string> name = new("name") { Description = "The name of the subscription" };
    readonly Option<string> output = ConnectionOptionSet.CreateOutputOption("Output format. One of: table (a one-line confirmation), json, yaml");

    /// <summary>
    /// Initializes a new <see cref="SubscriptionCommand"/>
    /// </summary>
    /// <param name="name">The name of the command</param>
    /// <param name="description">The description of the command</param>
    /// <param name="environment">The environment the command runs in</param>
    /// <param name="connectionOptions">The global options that select the cluster and the namespace to act on</param>
    protected SubscriptionCommand(string name, string description, CommandEnvironment environment, ConnectionOptionSet connectionOptions)
        : base(name, description, environment, connectionOptions)
    {
        this.Arguments.Add(this.name);
        this.Options.Add(this.output);
    }

    /// <inheritdoc/>
    protected override Task<int> ExecuteAsync(CommandContext context, ParseResult parseResult, CancellationToken cancellationToken)
    {
        var name = parseResult.GetValue(this.name);
        if (string.IsNullOrWhiteSpace(name)) throw new CommandException("you must specify the name of the subscription");
        return this.ExecuteAsync(context, parseResult, name, OutputHelper.ParseFormat(parseResult.GetValue(this.output)), cancellationToken);
    }

    /// <summary>
    /// Executes the command
    /// </summary>
    /// <param name="context">The context of the execution</param>
    /// <param name="parseResult">The result of the parsing of the command line</param>
    /// <param name="name">The name of the subscription to act on</param>
    /// <param name="format">The requested output format</param>
    /// <param name="cancellationToken">A <see cref="CancellationToken"/></param>
    /// <returns>The exit code of the command</returns>
    protected abstract Task<int> ExecuteAsync(CommandContext context, ParseResult parseResult, string name, OutputFormat format, CancellationToken cancellationToken);

}
