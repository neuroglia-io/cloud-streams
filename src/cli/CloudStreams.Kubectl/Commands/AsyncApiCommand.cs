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
/// Represents the <c>asyncapi</c> command, which describes the gateways and the subscriptions of a namespace as an AsyncAPI 3.0 document
/// </summary>
public sealed class AsyncApiCommand
    : ClusterCommand
{

    readonly Option<string?> gateway = new("--gateway") { Description = "The name of the only gateway to describe. Describes every gateway of the namespace if not set", HelpName = "name" };
    readonly Option<string> output = CreateOutputOption();

    /// <summary>
    /// Initializes a new <see cref="AsyncApiCommand"/>
    /// </summary>
    /// <param name="environment">The environment the command runs in</param>
    /// <param name="connectionOptions">The global options that select the cluster and the namespace to act on</param>
    public AsyncApiCommand(CommandEnvironment environment, ConnectionOptionSet connectionOptions)
        : base("asyncapi", "Describe the cloud events of the namespace as an AsyncAPI 3.0 document: what its gateways admit, with the schemas of their data, and what its subscriptions deliver", environment, connectionOptions)
    {
        this.Options.Add(this.gateway);
        this.Options.Add(this.output);
    }

    /// <inheritdoc/>
    protected override async Task<int> ExecuteAsync(CommandContext context, ParseResult parseResult, CancellationToken cancellationToken)
    {
        var format = OutputHelper.ParseFormat(parseResult.GetValue(this.output));
        var document = await context.AggregatedApi.GetAsyncApiDocumentAsync(context.Namespace, parseResult.GetValue(this.gateway), cancellationToken).ConfigureAwait(false);
        OutputHelper.WriteDocument(context.Out, document, format);
        return 0;
    }

    static Option<string> CreateOutputOption()
    {
        var option = new Option<string>("--output", "-o")
        {
            Description = "Output format. One of: yaml, json",
            DefaultValueFactory = _ => "yaml",
            HelpName = "format"
        };
        option.AcceptOnlyFromAmong("yaml", "json");
        return option;
    }

}
