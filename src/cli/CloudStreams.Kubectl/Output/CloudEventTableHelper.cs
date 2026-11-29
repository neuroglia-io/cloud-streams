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
/// Renders records of cloud events and dead letters as tables
/// </summary>
public static class CloudEventTableHelper
{

    /// <summary>
    /// Gets the headers of the table of cloud event records
    /// </summary>
    public static IReadOnlyList<string> RecordHeaders { get; } = ["OFFSET", "TIME", "ID", "TYPE", "SOURCE", "SUBJECT"];

    /// <summary>
    /// Gets the headers of the table of dead letters
    /// </summary>
    public static IReadOnlyList<string> DeadLetterHeaders { get; } = ["OFFSET", "EVENT OFFSET", "TIME", "ID", "TYPE", "SOURCE", "REASON"];

    /// <summary>
    /// Writes records of cloud events as a table
    /// </summary>
    /// <param name="writer">The <see cref="TextWriter"/> to write to</param>
    /// <param name="records">The records to write</param>
    /// <param name="widths">The widths of the columns, when continuing a table whose first rows have already been written (e.g. when following the stream). If set, the headers are not written</param>
    /// <returns>The widths of the columns, to continue the table with</returns>
    public static int[] WriteRecords(TextWriter writer, IEnumerable<JsonNode?> records, int[]? widths = null)
    {
        var rows = records.Select(r => (IReadOnlyList<string?>)
        [
            CloudEventRecordHelper.GetOffset(r)?.ToString(CultureInfo.InvariantCulture),
            CloudEventRecordHelper.GetTime(r),
            CloudEventRecordHelper.GetAttribute(r, "id"),
            CloudEventRecordHelper.GetAttribute(r, "type"),
            CloudEventRecordHelper.GetAttribute(r, "source"),
            CloudEventRecordHelper.GetAttribute(r, "subject")
        ]);
        return TableWriter.Write(writer, RecordHeaders, rows, widths);
    }

    /// <summary>
    /// Writes dead letters as a table
    /// </summary>
    /// <param name="writer">The <see cref="TextWriter"/> to write to</param>
    /// <param name="deadLetters">The dead letters to write</param>
    public static void WriteDeadLetters(TextWriter writer, IEnumerable<JsonNode?> deadLetters)
    {
        var rows = deadLetters.Select(d => (IReadOnlyList<string?>)
        [
            CloudEventRecordHelper.GetOffset(d)?.ToString(CultureInfo.InvariantCulture),
            JsonNodeHelper.GetUInt64(d, "eventOffset")?.ToString(CultureInfo.InvariantCulture),
            JsonNodeHelper.GetString(d, "deadLetteredAt") ?? CloudEventRecordHelper.GetTime(d),
            CloudEventRecordHelper.GetAttribute(d, "id"),
            CloudEventRecordHelper.GetAttribute(d, "type"),
            CloudEventRecordHelper.GetAttribute(d, "source"),
            CloudEventRecordHelper.GetReason(d)
        ]);
        TableWriter.Write(writer, DeadLetterHeaders, rows);
    }

}
