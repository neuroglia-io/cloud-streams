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
/// Represents the <c>describe subscription &lt;name&gt;</c> command, which shows the details of a subscription and its recent events
/// </summary>
public sealed class DescribeCommand
    : ClusterCommand
{

    const int LabelWidth = 19;
    const string None = "<none>";

    readonly Argument<string[]> arguments = new("subscription")
    {
        Description = "The resource type, 'subscription' (optional), followed by the name of the subscription to describe",
        Arity = new ArgumentArity(1, 2),
        HelpName = "[subscription] name"
    };

    /// <summary>
    /// Initializes a new <see cref="DescribeCommand"/>
    /// </summary>
    /// <param name="environment">The environment the command runs in</param>
    /// <param name="connectionOptions">The global options that select the cluster and the namespace to act on</param>
    public DescribeCommand(CommandEnvironment environment, ConnectionOptionSet connectionOptions)
        : base("describe", "Show the details of a subscription: its subscriber, partition and filter, its position in the stream, its fault and its recent events", environment, connectionOptions)
    {
        this.Arguments.Add(this.arguments);
    }

    /// <inheritdoc/>
    protected override async Task<int> ExecuteAsync(CommandContext context, ParseResult parseResult, CancellationToken cancellationToken)
    {
        var name = ResourceArgumentHelper.ResolveName(parseResult.GetValue(this.arguments) ?? [], required: true)!;
        var subscription = await context.Subscriptions.GetAsync(context.Namespace, name, cancellationToken).ConfigureAwait(false);
        var health = (await GetCommand.ReadHealthsAsync(context, [subscription], cancellationToken).ConfigureAwait(false))[0];
        IReadOnlyList<JsonNode> events = [];
        string? eventsError = null;
        if (JsonNodeHelper.GetString(subscription, "metadata", "uid") is { Length: > 0 } uid)
        {
            try
            {
                events = await context.Subscriptions.ListEventsAsync(context.Namespace, uid, cancellationToken).ConfigureAwait(false);
            }
            catch (KubernetesApiException ex)
            {
                eventsError = ex.Message;
            }
        }
        Write(context.Out, subscription, health, events, eventsError, context.Now);
        return 0;
    }

    /// <summary>
    /// Writes the description of a subscription
    /// </summary>
    /// <param name="writer">The <see cref="TextWriter"/> to write to</param>
    /// <param name="subscription">The subscription to describe</param>
    /// <param name="health">The health of the subscription, if it could be read</param>
    /// <param name="events">The Kubernetes events that concern the subscription</param>
    /// <param name="eventsError">The reason why the events could not be listed, if any</param>
    /// <param name="now">The current time</param>
    internal static void Write(TextWriter writer, JsonNode subscription, JsonNode? health, IReadOnlyList<JsonNode> events, string? eventsError, DateTimeOffset now)
    {
        var created = JsonNodeHelper.GetDateTime(subscription, "metadata", "creationTimestamp");
        WriteField(writer, "Name", SubscriptionHelper.GetName(subscription));
        WriteField(writer, "Namespace", SubscriptionHelper.GetNamespace(subscription));
        WriteField(writer, "Created", created.HasValue ? $"{created.Value.ToUniversalTime():yyyy-MM-ddTHH:mm:ssZ} ({AgeHelper.Format(created, now)} ago)" : null);
        WriteField(writer, "Subscriber", SubscriptionHelper.GetSubscriber(subscription));
        if (JsonNodeHelper.Get(subscription, "spec", "subscriber", "reply") is JsonObject reply) WriteField(writer, "Replies", JsonNodeHelper.GetString(reply, "sink") is string replySink ? $"sink/{replySink}" : SubscriptionHelper.DescribeReference(JsonNodeHelper.Get(reply, "ref")) ?? SubscriptionHelper.DescribeEndpoint(JsonNodeHelper.Get(reply, "endpoint")));
        WriteField(writer, "Partition", SubscriptionHelper.GetPartition(subscription));
        WriteField(writer, "Filter", SubscriptionHelper.GetFilter(subscription));
        WriteField(writer, "Mutation", JsonNodeHelper.GetString(subscription, "spec", "mutation", "type"));
        WriteField(writer, "Dead Letters", DescribeDeadLetter(subscription));
        WriteField(writer, "Suspended", (JsonNodeHelper.GetBoolean(subscription, "spec", "suspended") ?? false) ? "true" : "false");
        WriteField(writer, "Phase", SubscriptionHelper.GetPhase(subscription) ?? JsonNodeHelper.GetString(health, "phase"));
        var subscriberState = SubscriptionHelper.GetSubscriberState(subscription) ?? JsonNodeHelper.GetString(health, "subscriberState");
        var subscriberReason = JsonNodeHelper.GetString(subscription, "status", "subscriber", "reason") ?? JsonNodeHelper.GetString(health, "subscriberReason");
        WriteField(writer, "Subscriber State", subscriberReason == null ? subscriberState : $"{subscriberState ?? "unknown"} ({subscriberReason})");
        WriteField(writer, "Acked Offset", (SubscriptionHelper.GetAckedOffset(subscription) ?? JsonNodeHelper.GetUInt64(health, "ackedOffset"))?.ToString(CultureInfo.InvariantCulture));
        var lag = JsonNodeHelper.GetUInt64(health, "lag");
        var length = JsonNodeHelper.GetUInt64(health, "partitionLength");
        WriteField(writer, "Lag", health == null ? SubscriptionTableHelper.Unknown : lag.HasValue ? length.HasValue ? $"{lag} (of {length} events)" : lag.Value.ToString(CultureInfo.InvariantCulture) : null);
        WriteField(writer, "Fault", SubscriptionHelper.GetFault(subscription));
        WriteField(writer, "Faulted Offset", SubscriptionHelper.GetFaultedOffset(subscription)?.ToString(CultureInfo.InvariantCulture));
        if (eventsError != null)
        {
            writer.WriteLine($"Events:            <unable to list events: {eventsError}>");
            return;
        }
        if (events.Count == 0)
        {
            writer.WriteLine($"Events:            {None}");
            return;
        }
        writer.WriteLine("Events:");
        var rows = new List<IReadOnlyList<string?>> { new[] { "----", "------", "----", "----", "-------" } };
        rows.AddRange(events.Select(e =>
        {
            var count = JsonNodeHelper.GetUInt64(e, "count") ?? JsonNodeHelper.GetUInt64(e, "series", "count");
            var age = AgeHelper.Format(EventHelper.GetLastSeen(e), now);
            if (count > 1) age = $"{age} (x{count})";
            return (IReadOnlyList<string?>)[EventHelper.GetType(e), EventHelper.GetReason(e), age, EventHelper.GetSource(e), EventHelper.GetMessage(e)];
        }));
        using var table = new StringWriter();
        TableWriter.Write(table, ["Type", "Reason", "Age", "From", "Message"], rows);
        foreach (var line in table.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries)) writer.WriteLine($"  {line.TrimEnd('\r')}");
    }

    static string? DescribeDeadLetter(JsonNode subscription)
    {
        var deadLetter = JsonNodeHelper.Get(subscription, "spec", "deadLetter");
        if (deadLetter is not JsonObject) return null;
        if (JsonNodeHelper.GetString(deadLetter, "sink") is string sink) return $"sink/{sink}";
        if (SubscriptionHelper.DescribeReference(JsonNodeHelper.Get(deadLetter, "ref")) is string reference) return reference;
        return SubscriptionHelper.DescribeEndpoint(JsonNodeHelper.Get(deadLetter, "endpoint")) ?? "dead-letter stream of the subscription";
    }

    static void WriteField(TextWriter writer, string label, string? value) => writer.WriteLine($"{(label + ":").PadRight(LabelWidth)}{(string.IsNullOrWhiteSpace(value) ? None : value)}");

}
