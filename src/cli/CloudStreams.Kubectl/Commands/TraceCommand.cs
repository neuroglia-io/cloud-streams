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
/// Represents the <c>trace &lt;id&gt;</c> command, which tells where a cloud event is: how it was ingested, and what happened to it for every subscription of its
/// namespace
/// </summary>
public sealed class TraceCommand
    : ClusterCommand
{

    readonly Argument<string> id = new("id") { Description = "The id of the cloud event to trace" };
    readonly Option<string?> source = new("--source") { Description = "The source of the cloud event, when several sources may use the same id", HelpName = "uri" };
    readonly Option<bool> all = new("--all") { Description = "Also list the subscriptions the cloud event doesn't concern: those it isn't in the partition of, that filter it out, or that started after it" };
    readonly Option<string> output = ConnectionOptionSet.CreateOutputOption("Output format. One of: table, json, yaml");

    /// <summary>
    /// Initializes a new <see cref="TraceCommand"/>
    /// </summary>
    /// <param name="environment">The environment the command runs in</param>
    /// <param name="connectionOptions">The global options that select the cluster and the namespace to act on</param>
    public TraceCommand(CommandEnvironment environment, ConnectionOptionSet connectionOptions)
        : base("trace", "Tell where a cloud event is: how it was ingested, and whether each subscription of its namespace delivered it, has yet to, dead-lettered it, or is stuck on it", environment, connectionOptions)
    {
        this.Arguments.Add(this.id);
        this.Options.Add(this.source);
        this.Options.Add(this.all);
        this.Options.Add(this.output);
    }

    /// <summary>
    /// Gets the outcomes of the subscriptions a cloud event doesn't concern, which are only listed with <c>--all</c>
    /// </summary>
    public static IReadOnlySet<string> UnconcernedOutcomes { get; } = new HashSet<string>(StringComparer.Ordinal) { "not-selected", "filtered-out", "not-subscribed" };

    /// <inheritdoc/>
    protected override async Task<int> ExecuteAsync(CommandContext context, ParseResult parseResult, CancellationToken cancellationToken)
    {
        var format = OutputHelper.ParseFormat(parseResult.GetValue(this.output));
        var trace = await context.AggregatedApi.TraceAsync(context.Namespace, parseResult.GetValue(this.id)!, parseResult.GetValue(this.source), cancellationToken).ConfigureAwait(false);
        if (format != OutputFormat.Table)
        {
            OutputHelper.WriteDocument(context.Out, trace, format);
            return 0;
        }
        Write(context.Out, trace, parseResult.GetValue(this.all), context.Now);
        return 0;
    }

    /// <summary>
    /// Writes the specified trace as text
    /// </summary>
    /// <param name="writer">The writer to write to</param>
    /// <param name="trace">The trace to write</param>
    /// <param name="all">A boolean indicating whether or not to also list the subscriptions the cloud event doesn't concern</param>
    /// <param name="now">The current date and time</param>
    public static void Write(TextWriter writer, JsonNode? trace, bool all, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(writer);
        var e = JsonNodeHelper.Get(trace, "event");
        var recordedAt = JsonNodeHelper.GetDateTime(trace, "recordedAt");
        writer.WriteLine($"Event:      {JsonNodeHelper.GetString(e, "id")} ({JsonNodeHelper.GetString(e, "type")}) from {JsonNodeHelper.GetString(e, "source")}");
        writer.WriteLine($"Offset:     {JsonNodeHelper.GetUInt64(trace, "offset") ?? 0}");
        writer.WriteLine($"Recorded:   {(recordedAt.HasValue ? $"{recordedAt.Value:O} ({AgeHelper.Format(recordedAt, now)} ago)" : "<unknown>")}");
        writer.WriteLine($"Gateway:    {JsonNodeHelper.GetString(trace, "gateway") ?? "<unknown>"}");
        var traceId = JsonNodeHelper.GetString(trace, "traceId");
        var traceUri = JsonNodeHelper.GetString(trace, "traceUri");
        writer.WriteLine($"Trace:      {(traceId == null ? "<none>" : traceUri == null ? traceId : $"{traceId} {traceUri}")}");
        var partitions = (JsonNodeHelper.Get(trace, "partitions") as JsonArray ?? []).Select(p => $"{JsonNodeHelper.GetString(p, "type")}:{JsonNodeHelper.GetString(p, "id")}").ToList();
        writer.WriteLine($"Partitions: {(partitions.Count == 0 ? "<none>" : string.Join(", ", partitions))}");
        var subscriptions = (JsonNodeHelper.Get(trace, "subscriptions") as JsonArray ?? []).Where(s => s != null).Select(s => s!).ToList();
        var outcomes = subscriptions.GroupBy(s => JsonNodeHelper.GetString(s, "outcome") ?? "unknown").Select(g => $"{g.Count()} {g.Key}");
        writer.WriteLine($"Outcomes:   {(subscriptions.Count == 0 ? "no subscription in the namespace" : string.Join(", ", outcomes))}");
        var listed = all ? subscriptions : [.. subscriptions.Where(s => !UnconcernedOutcomes.Contains(JsonNodeHelper.GetString(s, "outcome") ?? string.Empty))];
        if (listed.Count > 0)
        {
            writer.WriteLine();
            TableWriter.Write(writer, ["SUBSCRIPTION", "OUTCOME", "OFFSET", "ACKED", "AHEAD", "DETAIL"], listed.Select(s => (IReadOnlyList<string?>)
            [
                JsonNodeHelper.GetString(s, "name"),
                JsonNodeHelper.GetString(s, "outcome"),
                JsonNodeHelper.GetUInt64(s, "offset")?.ToString(CultureInfo.InvariantCulture),
                JsonNodeHelper.GetUInt64(s, "ackedOffset")?.ToString(CultureInfo.InvariantCulture),
                JsonNodeHelper.GetUInt64(s, "ahead")?.ToString(CultureInfo.InvariantCulture),
                Describe(s)
            ]));
        }
        var hidden = subscriptions.Count - listed.Count;
        if (hidden > 0) writer.WriteLine($"{System.Environment.NewLine}{hidden} subscription(s) not concerned by the event are hidden: use --all to list them.");
    }

    static string? Describe(JsonNode subscription)
    {
        var detail = JsonNodeHelper.GetString(subscription, "detail");
        var reason = JsonNodeHelper.GetString(subscription, "deadLetter", "reason", "detail") ?? JsonNodeHelper.GetString(subscription, "deadLetter", "reason", "title")
            ?? JsonNodeHelper.GetString(subscription, "fault", "detail") ?? JsonNodeHelper.GetString(subscription, "fault", "title");
        if (JsonNodeHelper.GetBoolean(subscription, "suspended") == true) detail = $"[suspended] {detail}";
        return reason == null ? detail : $"{detail} ({reason})";
    }

}
