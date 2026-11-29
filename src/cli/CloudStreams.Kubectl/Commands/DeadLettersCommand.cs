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
/// Represents the <c>dead-letters &lt;name&gt;</c> command, which lists the dead letters of a subscription
/// </summary>
public sealed class DeadLettersCommand
    : SubscriptionCommand
{

    readonly Option<int> limit = new("--limit")
    {
        Description = "The maximum amount of dead letters to list",
        DefaultValueFactory = _ => 20,
        HelpName = "count"
    };
    readonly Option<bool> forwards = new("--forwards") { Description = "List the oldest dead letters first, rather than the most recent ones" };
    readonly Option<ulong?> offset = new("--offset")
    {
        Description = "The offset of the dead letter to start listing from. Defaults to the most recent one, or to the oldest one with --forwards",
        HelpName = "offset"
    };

    /// <summary>
    /// Initializes a new <see cref="DeadLettersCommand"/>
    /// </summary>
    /// <param name="environment">The environment the command runs in</param>
    /// <param name="connectionOptions">The global options that select the cluster and the namespace to act on</param>
    public DeadLettersCommand(CommandEnvironment environment, ConnectionOptionSet connectionOptions)
        : base("dead-letters", "List the dead letters of a subscription: the events it failed to deliver and set aside", environment, connectionOptions)
    {
        this.Aliases.Add("deadletters");
        this.Options.Add(this.limit);
        this.Options.Add(this.forwards);
        this.Options.Add(this.offset);
        this.limit.Validators.Add(result =>
        {
            if (result.GetValueOrDefault<int>() < 1) result.AddError("--limit must be greater than 0");
        });
    }

    /// <inheritdoc/>
    protected override async Task<int> ExecuteAsync(CommandContext context, ParseResult parseResult, string name, OutputFormat format, CancellationToken cancellationToken)
    {
        var deadLetters = await context.AggregatedApi.ListDeadLettersAsync(context.Namespace, name, parseResult.GetValue(this.forwards), parseResult.GetValue(this.offset), parseResult.GetValue(this.limit), cancellationToken).ConfigureAwait(false);
        if (format != OutputFormat.Table)
        {
            OutputHelper.WriteDocument(context.Out, deadLetters, format);
            return 0;
        }
        if (deadLetters.Count == 0)
        {
            await context.Error.WriteLineAsync($"No dead letters found for {SubscriptionHelper.Reference(name)}.").ConfigureAwait(false);
            return 0;
        }
        CloudEventTableHelper.WriteDeadLetters(context.Out, deadLetters);
        return 0;
    }

}
