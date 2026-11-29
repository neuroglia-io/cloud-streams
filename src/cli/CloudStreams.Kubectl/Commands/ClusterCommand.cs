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
/// Represents the base class of the commands that act on a cluster. It connects to the cluster, and prints errors the way kubectl does
/// </summary>
public abstract class ClusterCommand
    : Command
{

    /// <summary>
    /// Initializes a new <see cref="ClusterCommand"/>
    /// </summary>
    /// <param name="name">The name of the command</param>
    /// <param name="description">The description of the command</param>
    /// <param name="environment">The environment the command runs in</param>
    /// <param name="connectionOptions">The global options that select the cluster and the namespace to act on</param>
    protected ClusterCommand(string name, string description, CommandEnvironment environment, ConnectionOptionSet connectionOptions)
        : base(name, description)
    {
        ArgumentNullException.ThrowIfNull(environment);
        ArgumentNullException.ThrowIfNull(connectionOptions);
        this.Environment = environment;
        this.ConnectionOptions = connectionOptions;
        this.SetAction(this.InvokeAsync);
    }

    /// <summary>
    /// Gets the environment the command runs in
    /// </summary>
    protected CommandEnvironment Environment { get; }

    /// <summary>
    /// Gets the global options that select the cluster and the namespace to act on
    /// </summary>
    protected ConnectionOptionSet ConnectionOptions { get; }

    /// <summary>
    /// Executes the command
    /// </summary>
    /// <param name="context">The context of the execution</param>
    /// <param name="parseResult">The result of the parsing of the command line</param>
    /// <param name="cancellationToken">A <see cref="CancellationToken"/></param>
    /// <returns>The exit code of the command</returns>
    protected abstract Task<int> ExecuteAsync(CommandContext context, ParseResult parseResult, CancellationToken cancellationToken);

    async Task<int> InvokeAsync(ParseResult parseResult, CancellationToken cancellationToken)
    {
        try
        {
            using var connection = this.Environment.ConnectionFactory(parseResult.GetValue(this.ConnectionOptions.Kubeconfig), parseResult.GetValue(this.ConnectionOptions.Context));
            var @namespace = parseResult.GetValue(this.ConnectionOptions.Namespace);
            var context = new CommandContext(this.Environment, connection, string.IsNullOrWhiteSpace(@namespace) ? connection.DefaultNamespace : @namespace);
            return await this.ExecuteAsync(context, parseResult, cancellationToken).ConfigureAwait(false);
        }
        catch (KubernetesApiException ex)
        {
            await this.Environment.Error.WriteLineAsync($"Error from server ({ex.Reason}): {ex.Message}").ConfigureAwait(false);
            return 1;
        }
        catch (CommandException ex)
        {
            await this.Environment.Error.WriteLineAsync($"error: {ex.Message}").ConfigureAwait(false);
            return ex.ExitCode;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return 130;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            await this.Environment.Error.WriteLineAsync($"error: {ex.Message}").ConfigureAwait(false);
            return 1;
        }
    }

    /// <summary>
    /// Writes a kubectl-style confirmation of an action, or the object returned by the action if JSON or YAML was requested
    /// </summary>
    /// <param name="context">The context of the execution</param>
    /// <param name="format">The requested output format</param>
    /// <param name="confirmation">The confirmation to write, e.g. <c>subscription.cloud-streams.io/orders suspended</c></param>
    /// <param name="result">The object returned by the action</param>
    protected static void WriteResult(CommandContext context, OutputFormat format, string confirmation, JsonNode? result)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (format == OutputFormat.Table) context.Out.WriteLine(confirmation);
        else OutputHelper.WriteDocument(context.Out, result, format);
    }

}
