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

namespace CloudStreams.Kubectl.Output;

/// <summary>
/// Renders subscriptions, and their health, as a table
/// </summary>
public static class SubscriptionTableHelper
{

    /// <summary>
    /// Gets the placeholder of the values that are unknown, e.g. the lag of a subscription whose health could not be read
    /// </summary>
    public const string Unknown = "-";

    /// <summary>
    /// Writes subscriptions as a table with the NAME, PHASE, SUBSCRIBER, ACKED, LAG, FAULTED and AGE columns, preceded by NAMESPACE if requested
    /// </summary>
    /// <param name="writer">The <see cref="TextWriter"/> to write to</param>
    /// <param name="subscriptions">The subscriptions to write, each with its health, if it could be read</param>
    /// <param name="showNamespace">A boolean indicating whether to show the NAMESPACE column</param>
    /// <param name="now">The current time, used to compute the age of subscriptions</param>
    public static void Write(TextWriter writer, IEnumerable<(JsonNode Subscription, JsonNode? Health)> subscriptions, bool showNamespace, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(subscriptions);
        List<string> headers = ["NAME", "PHASE", "SUBSCRIBER", "ACKED", "LAG", "FAULTED", "AGE"];
        if (showNamespace) headers.Insert(0, "NAMESPACE");
        var rows = subscriptions.Select(s =>
        {
            List<string?> row =
            [
                SubscriptionHelper.GetName(s.Subscription),
                SubscriptionHelper.GetPhase(s.Subscription) ?? JsonNodeHelper.GetString(s.Health, "phase") ?? Unknown,
                SubscriptionHelper.GetSubscriberState(s.Subscription) ?? JsonNodeHelper.GetString(s.Health, "subscriberState") ?? Unknown,
                Format(SubscriptionHelper.GetAckedOffset(s.Subscription) ?? JsonNodeHelper.GetUInt64(s.Health, "ackedOffset")),
                Format(JsonNodeHelper.GetUInt64(s.Health, "lag")),
                SubscriptionHelper.GetFaultedOffset(s.Subscription)?.ToString(CultureInfo.InvariantCulture) ?? string.Empty,
                AgeHelper.Format(JsonNodeHelper.GetDateTime(s.Subscription, "metadata", "creationTimestamp"), now)
            ];
            if (showNamespace) row.Insert(0, SubscriptionHelper.GetNamespace(s.Subscription));
            return (IReadOnlyList<string?>)row;
        });
        TableWriter.Write(writer, headers, rows);
    }

    static string Format(ulong? value) => value?.ToString(CultureInfo.InvariantCulture) ?? Unknown;

}
