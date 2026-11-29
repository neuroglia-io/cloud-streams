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
/// Represents the <c>events</c> command, which reads the cloud event stream of a namespace, or one of its partitions, and optionally follows it
/// </summary>
public sealed class EventsCommand
    : ClusterCommand
{

    const int FollowBatchSize = 100;

    readonly Option<PartitionReference?> partition = PartitionOptionHelper.Create("The partition to read, written type:id, e.g. by-type:com.example.order.placed.v1. Defaults to the whole stream");
    readonly Option<ulong?> from = new("--from")
    {
        Description = "The offset to read forwards from. Defaults to reading the most recent events",
        HelpName = "offset"
    };
    readonly Option<int> limit = new("--limit")
    {
        Description = "The maximum amount of events to read before following, if --follow is set",
        DefaultValueFactory = _ => 20,
        HelpName = "count"
    };
    readonly Option<bool> follow = new("--follow", "-f") { Description = "Keep reading the events appended to the stream, polling it every second, until interrupted" };
    readonly Option<string> output = ConnectionOptionSet.CreateOutputOption("Output format. One of: table, json, yaml. While following, json prints one record per line and yaml one document per record");

    /// <summary>
    /// Initializes a new <see cref="EventsCommand"/>
    /// </summary>
    /// <param name="environment">The environment the command runs in</param>
    /// <param name="connectionOptions">The global options that select the cluster and the namespace to act on</param>
    public EventsCommand(CommandEnvironment environment, ConnectionOptionSet connectionOptions)
        : base("events", "Read the cloud events recorded in the stream of a namespace, or in one of its partitions", environment, connectionOptions)
    {
        this.Options.Add(this.partition);
        this.Options.Add(this.from);
        this.Options.Add(this.limit);
        this.Options.Add(this.follow);
        this.Options.Add(this.output);
        this.limit.Validators.Add(result =>
        {
            if (result.GetValueOrDefault<int>() < 1) result.AddError("--limit must be greater than 0");
        });
    }

    /// <inheritdoc/>
    protected override async Task<int> ExecuteAsync(CommandContext context, ParseResult parseResult, CancellationToken cancellationToken)
    {
        var format = OutputHelper.ParseFormat(parseResult.GetValue(this.output));
        var partition = parseResult.GetValue(this.partition);
        var from = parseResult.GetValue(this.from);
        var limit = parseResult.GetValue(this.limit);
        var follow = parseResult.GetValue(this.follow);

        var records = from.HasValue
            ? await context.AggregatedApi.ReadCloudEventsAsync(context.Namespace, new StreamReadQuery(from, limit, true, partition), cancellationToken).ConfigureAwait(false)
            : [.. (await context.AggregatedApi.ReadCloudEventsAsync(context.Namespace, new StreamReadQuery(null, limit, false, partition), cancellationToken).ConfigureAwait(false)).Select(r => r?.DeepClone()).Reverse()];
        if (!follow)
        {
            if (format != OutputFormat.Table) OutputHelper.WriteDocument(context.Out, records, format);
            else if (records.Count == 0) await context.Error.WriteLineAsync($"No events found in {context.Namespace} namespace.").ConfigureAwait(false);
            else CloudEventTableHelper.WriteRecords(context.Out, records);
            return 0;
        }

        int[]? widths = null;
        var next = from ?? 0;
        try
        {
            while (true)
            {
                if (records.Count > 0)
                {
                    if (format == OutputFormat.Table) widths = CloudEventTableHelper.WriteRecords(context.Out, records, widths);
                    else foreach (var record in records) OutputHelper.WriteStreamItem(context.Out, record, format);
                    await context.Out.FlushAsync(cancellationToken).ConfigureAwait(false);
                    next = NextOffset(records, next);
                }
                else if (widths == null && format == OutputFormat.Table)
                {
                    widths = CloudEventTableHelper.WriteRecords(context.Out, records);
                    await context.Out.FlushAsync(cancellationToken).ConfigureAwait(false);
                }
                await Task.Delay(context.Environment.PollingInterval, context.Environment.TimeProvider, cancellationToken).ConfigureAwait(false);
                records = await context.AggregatedApi.ReadCloudEventsAsync(context.Namespace, new StreamReadQuery(next, FollowBatchSize, true, partition), cancellationToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return 0;
        }
    }

    /// <summary>
    /// Gets the offset to read forwards from after the specified records
    /// </summary>
    /// <param name="records">The records that have been read</param>
    /// <param name="current">The offset the records have been read from</param>
    /// <returns>The offset that follows the last record read</returns>
    internal static ulong NextOffset(JsonArray records, ulong current)
    {
        var last = records.Select(CloudEventRecordHelper.GetOffset).Where(o => o.HasValue).Select(o => o!.Value).DefaultIfEmpty().Max();
        return records.Count == 0 ? current : Math.Max(current, last + 1);
    }

}
