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
/// Represents the <c>replay &lt;name&gt; [--from date-time]</c> command, which redelivers the cloud events of a subscription from the start of the stream, or from a point in time
/// </summary>
public sealed class ReplayCommand
    : SubscriptionCommand
{

    readonly Option<string?> from = new("--from")
    {
        Description = "The ISO 8601 date and time to replay from, e.g. 2026-01-31T12:00:00Z: the replay starts at the first event recorded at or after it. Defaults to the start of the stream",
        HelpName = "date-time"
    };
    readonly Option<bool> yes = new("--yes", "-y") { Description = "Replay without asking for confirmation" };

    /// <summary>
    /// Initializes a new <see cref="ReplayCommand"/>
    /// </summary>
    /// <param name="environment">The environment the command runs in</param>
    /// <param name="connectionOptions">The global options that select the cluster and the namespace to act on</param>
    public ReplayCommand(CommandEnvironment environment, ConnectionOptionSet connectionOptions)
        : base("replay", "Replay a subscription from the start of the stream, or from a point in time. This redelivers events to its subscriber", environment, connectionOptions)
    {
        this.Options.Add(this.from);
        this.Options.Add(this.yes);
    }

    /// <inheritdoc/>
    protected override async Task<int> ExecuteAsync(CommandContext context, ParseResult parseResult, string name, OutputFormat format, CancellationToken cancellationToken)
    {
        var from = ParseFrom(parseResult.GetValue(this.from));
        var origin = from.HasValue ? $"from {from.Value.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ss.FFFFFFFZ", CultureInfo.InvariantCulture)}" : "from the start of the stream";
        if (!parseResult.GetValue(this.yes))
        {
            if (!context.Environment.IsInteractive) throw new CommandException($"replaying {SubscriptionHelper.Reference(name)} redelivers events to its subscriber: pass --yes to confirm");
            // the prompt goes to the standard error, so that it does not pollute the JSON or YAML printed to the standard output
            await context.Error.WriteAsync($"Replay {SubscriptionHelper.Reference(name)} {origin}? This redelivers events to its subscriber [y/N]: ").ConfigureAwait(false);
            await context.Error.FlushAsync(cancellationToken).ConfigureAwait(false);
            var answer = (await context.Environment.In.ReadLineAsync(cancellationToken).ConfigureAwait(false))?.Trim();
            if (!string.Equals(answer, "y", StringComparison.OrdinalIgnoreCase) && !string.Equals(answer, "yes", StringComparison.OrdinalIgnoreCase))
            {
                await context.Error.WriteLineAsync("Replay cancelled").ConfigureAwait(false);
                return 1;
            }
        }
        var subscription = await context.AggregatedApi.ReplayAsync(context.Namespace, name, from, cancellationToken).ConfigureAwait(false);
        WriteResult(context, format, $"{SubscriptionHelper.Reference(name)} replayed {origin}", subscription);
        return 0;
    }

    static DateTimeOffset? ParseFrom(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        if (DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var result)) return result;
        throw new CommandException($"invalid value '{value}' for --from: expected an ISO 8601 date and time, e.g. 2026-01-31T12:00:00Z");
    }

}
