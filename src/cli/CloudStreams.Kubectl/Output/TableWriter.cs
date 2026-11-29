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
/// Writes kubectl-style tables: left-aligned columns separated by three spaces
/// </summary>
public static class TableWriter
{

    const string ColumnSeparator = "   ";

    /// <summary>
    /// Writes a table
    /// </summary>
    /// <param name="writer">The <see cref="TextWriter"/> to write to</param>
    /// <param name="headers">The headers of the table's columns</param>
    /// <param name="rows">The rows of the table</param>
    /// <param name="widths">The widths of the columns, when continuing a table whose first rows have already been written. If set, the headers are not written</param>
    /// <returns>The widths of the columns, to continue the table with</returns>
    public static int[] Write(TextWriter writer, IReadOnlyList<string> headers, IEnumerable<IReadOnlyList<string?>> rows, int[]? widths = null)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(headers);
        ArgumentNullException.ThrowIfNull(rows);
        var cells = rows.Select(r => headers.Select((_, i) => Sanitize(i < r.Count ? r[i] : null)).ToArray()).ToList();
        var continued = widths != null;
        widths ??= [.. headers.Select((h, i) => Math.Max(h.Length, cells.Count == 0 ? 0 : cells.Max(r => r[i].Length)))];
        if (!continued) WriteRow(writer, headers, widths);
        foreach (var row in cells) WriteRow(writer, row, widths);
        return widths;
    }

    static void WriteRow(TextWriter writer, IReadOnlyList<string> row, int[] widths)
    {
        var line = new StringBuilder();
        for (var i = 0; i < row.Count; i++)
        {
            if (i > 0) line.Append(ColumnSeparator);
            line.Append(i == row.Count - 1 ? row[i] : row[i].PadRight(widths[i]));
        }
        writer.WriteLine(line.ToString().TrimEnd());
    }

    static string Sanitize(string? value) => string.IsNullOrEmpty(value) ? string.Empty : value.ReplaceLineEndings(" ").Replace('\t', ' ');

}
