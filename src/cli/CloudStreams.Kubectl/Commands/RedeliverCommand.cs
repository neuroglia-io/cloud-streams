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
/// Represents the <c>redeliver &lt;name&gt; (--dead-letter N | --offset N [--partition type:id])</c> command, which redelivers a dead letter, or a recorded cloud event, once to the subscriber of a subscription
/// </summary>
public sealed class RedeliverCommand
    : SubscriptionCommand
{

    readonly Option<ulong?> deadLetter = new("--dead-letter")
    {
        Description = "The offset of the dead letter to redeliver, as listed by the dead-letters command",
        HelpName = "offset"
    };
    readonly Option<ulong?> offset = new("--offset")
    {
        Description = "The offset of the recorded event to redeliver, in the stream, or in the partition specified by --partition",
        HelpName = "offset"
    };
    readonly Option<PartitionReference?> partition = PartitionOptionHelper.Create("The partition the offset specified by --offset belongs to, written type:id, e.g. by-source:https://orders.example.com");

    /// <summary>
    /// Initializes a new <see cref="RedeliverCommand"/>
    /// </summary>
    /// <param name="environment">The environment the command runs in</param>
    /// <param name="connectionOptions">The global options that select the cluster and the namespace to act on</param>
    public RedeliverCommand(CommandEnvironment environment, ConnectionOptionSet connectionOptions)
        : base("redeliver", "Redeliver a dead letter, or a recorded event, once to the subscriber of a subscription", environment, connectionOptions)
    {
        this.Options.Add(this.deadLetter);
        this.Options.Add(this.offset);
        this.Options.Add(this.partition);
        this.Validators.Add(result =>
        {
            var deadLetter = result.GetResult(this.deadLetter) is { Implicit: false };
            var offset = result.GetResult(this.offset) is { Implicit: false };
            var partition = result.GetResult(this.partition) is { Implicit: false };
            if (deadLetter == offset) result.AddError("exactly one of --dead-letter and --offset must be specified");
            else if (deadLetter && partition) result.AddError("--partition can only be specified along with --offset");
        });
    }

    /// <inheritdoc/>
    protected override async Task<int> ExecuteAsync(CommandContext context, ParseResult parseResult, string name, OutputFormat format, CancellationToken cancellationToken)
    {
        var (request, description) = BuildRequest(parseResult.GetValue(this.deadLetter), parseResult.GetValue(this.offset), parseResult.GetValue(this.partition));
        JsonNode? redelivery;
        try
        {
            redelivery = await context.AggregatedApi.RedeliverAsync(context.Namespace, name, request, cancellationToken).ConfigureAwait(false);
        }
        catch (KubernetesApiException ex) when (ex.StatusCode == HttpStatusCode.BadGateway)
        {
            throw new CommandException($"the subscriber of {SubscriptionHelper.Reference(name)} refused the redelivery of {description}: {ex.Message}");
        }
        if (format == OutputFormat.Table)
        {
            await context.Out.WriteLineAsync($"{SubscriptionHelper.Reference(name)} redelivered {description}").ConfigureAwait(false);
            if (redelivery is JsonObject { Count: > 0 }) await context.Out.WriteAsync(YamlWriter.Serialize(redelivery)).ConfigureAwait(false);
        }
        else OutputHelper.WriteDocument(context.Out, redelivery, format);
        return 0;
    }

    /// <summary>
    /// Builds the body of the redelivery request, and the description of what is redelivered
    /// </summary>
    /// <param name="deadLetter">The offset of the dead letter to redeliver, if any</param>
    /// <param name="offset">The offset of the recorded event to redeliver, if any</param>
    /// <param name="partition">The partition the offset of the recorded event belongs to, if any</param>
    /// <returns>The body of the request, and the description of what is redelivered</returns>
    internal static (JsonObject Request, string Description) BuildRequest(ulong? deadLetter, ulong? offset, PartitionReference? partition)
    {
        if (deadLetter.HasValue) return (RedeliveryRequestHelper.ForDeadLetter(deadLetter.Value), $"dead letter {deadLetter.Value.ToString(CultureInfo.InvariantCulture)}");
        if (!offset.HasValue) throw new CommandException("exactly one of --dead-letter and --offset must be specified");
        var description = $"event {offset.Value.ToString(CultureInfo.InvariantCulture)}";
        if (partition != null) description += $" of partition {partition}";
        return (RedeliveryRequestHelper.ForEvent(offset.Value, partition), description);
    }

}
