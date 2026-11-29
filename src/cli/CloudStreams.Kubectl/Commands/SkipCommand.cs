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
/// Represents the <c>skip &lt;name&gt; [--offset N]</c> command, which skips the cloud event a subscription faulted on
/// </summary>
public sealed class SkipCommand
    : SubscriptionCommand
{

    readonly Option<ulong?> offset = new("--offset")
    {
        Description = "The offset of the event to skip, which must be the one the subscription faulted on. Defaults to the faulted offset of the subscription",
        HelpName = "offset"
    };

    /// <summary>
    /// Initializes a new <see cref="SkipCommand"/>
    /// </summary>
    /// <param name="environment">The environment the command runs in</param>
    /// <param name="connectionOptions">The global options that select the cluster and the namespace to act on</param>
    public SkipCommand(CommandEnvironment environment, ConnectionOptionSet connectionOptions)
        : base("skip", "Skip the event a faulted subscription faulted on, and resume its delivery from the next one", environment, connectionOptions)
    {
        this.Options.Add(this.offset);
    }

    /// <inheritdoc/>
    protected override async Task<int> ExecuteAsync(CommandContext context, ParseResult parseResult, string name, OutputFormat format, CancellationToken cancellationToken)
    {
        var (offset, subscription) = await SkipAsync(context, name, parseResult.GetValue(this.offset), cancellationToken).ConfigureAwait(false);
        WriteResult(context, format, $"{SubscriptionHelper.Reference(name)} skipped event {offset.ToString(CultureInfo.InvariantCulture)}", subscription);
        return 0;
    }

    /// <summary>
    /// Skips the event a subscription faulted on
    /// </summary>
    /// <param name="context">The context of the execution</param>
    /// <param name="name">The name of the subscription</param>
    /// <param name="offset">The offset of the event to skip, if specified. Defaults to the faulted offset of the subscription</param>
    /// <param name="cancellationToken">A <see cref="CancellationToken"/></param>
    /// <returns>The offset of the skipped event, and the subscription returned by the server</returns>
    /// <exception cref="CommandException">No offset was specified, and the subscription is not faulted</exception>
    internal static async Task<(ulong Offset, JsonNode? Subscription)> SkipAsync(CommandContext context, string name, ulong? offset, CancellationToken cancellationToken)
    {
        if (!offset.HasValue)
        {
            var subscription = await context.Subscriptions.GetAsync(context.Namespace, name, cancellationToken).ConfigureAwait(false);
            offset = SubscriptionHelper.GetFaultedOffset(subscription) ?? throw new CommandException($"{SubscriptionHelper.Reference(name)} is not faulted: there is no event to skip");
        }
        var result = await context.AggregatedApi.SkipAsync(context.Namespace, name, offset.Value, cancellationToken).ConfigureAwait(false);
        return (offset.Value, result);
    }

}
