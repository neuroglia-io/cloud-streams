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
/// Converts JSON nodes into block-style YAML, quoting the strings that YAML would otherwise read as something else
/// </summary>
public static class YamlWriter
{

    const int IndentSize = 2;
    static readonly JsonSerializerOptions QuotingOptions = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    static readonly HashSet<string> ReservedWords = new(StringComparer.OrdinalIgnoreCase) { "true", "false", "yes", "no", "on", "off", "y", "n", "null", "~", "" };

    /// <summary>
    /// Converts a JSON node into YAML
    /// </summary>
    /// <param name="node">The node to convert</param>
    /// <returns>The YAML representation of the node, ending with a new line</returns>
    public static string Serialize(JsonNode? node)
    {
        var lines = new List<string>();
        WriteNode(lines, node, 0);
        var builder = new StringBuilder();
        foreach (var line in lines) builder.Append(line).Append('\n');
        return builder.ToString();
    }

    static void WriteNode(List<string> lines, JsonNode? node, int indent)
    {
        switch (node)
        {
            case JsonObject obj when obj.Count > 0:
                WriteObject(lines, obj, indent);
                break;
            case JsonArray array when array.Count > 0:
                WriteArray(lines, array, indent);
                break;
            default:
                lines.Add(new string(' ', indent) + FormatScalar(node));
                break;
        }
    }

    static void WriteObject(List<string> lines, JsonObject obj, int indent)
    {
        var padding = new string(' ', indent);
        foreach (var (key, value) in obj)
        {
            var prefix = $"{padding}{FormatString(key)}:";
            switch (value)
            {
                case JsonObject child when child.Count > 0:
                    lines.Add(prefix);
                    WriteObject(lines, child, indent + IndentSize);
                    break;
                case JsonArray array when array.Count > 0:
                    lines.Add(prefix);
                    WriteArray(lines, array, indent);
                    break;
                default:
                    lines.Add($"{prefix} {FormatScalar(value)}");
                    break;
            }
        }
    }

    static void WriteArray(List<string> lines, JsonArray array, int indent)
    {
        var padding = new string(' ', indent);
        foreach (var item in array)
        {
            if (item is JsonObject { Count: > 0 } or JsonArray { Count: > 0 })
            {
                var itemLines = new List<string>();
                WriteNode(itemLines, item, indent + IndentSize);
                itemLines[0] = $"{padding}- {itemLines[0][(indent + IndentSize)..]}";
                lines.AddRange(itemLines);
            }
            else lines.Add($"{padding}- {FormatScalar(item)}");
        }
    }

    static string FormatScalar(JsonNode? node) => node switch
    {
        null => "null",
        JsonObject => "{}",
        JsonArray => "[]",
        JsonValue value when value.GetValueKind() == JsonValueKind.String => FormatString(value.GetValue<string>()),
        _ => JsonNodeHelper.ToScalarString(node) ?? "null"
    };

    /// <summary>
    /// Formats a string as a YAML scalar, quoting it if it would otherwise be read as something else
    /// </summary>
    /// <param name="value">The string to format</param>
    /// <returns>The YAML scalar</returns>
    internal static string FormatString(string value) => RequiresQuotes(value) ? JsonValue.Create(value).ToJsonString(QuotingOptions) : value;

    static bool RequiresQuotes(string value)
    {
        if (ReservedWords.Contains(value)) return true;
        if (char.IsWhiteSpace(value[0]) || char.IsWhiteSpace(value[^1])) return true;
        if ("-?:,[]{}#&*!|>'\"%@`".Contains(value[0])) return true;
        if (value.Contains(": ", StringComparison.Ordinal) || value.Contains(" #", StringComparison.Ordinal) || value.EndsWith(':')) return true;
        if (value.Any(char.IsControl)) return true;
        if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out _)) return true;
        // dates, times and sexagesimal numbers, which YAML 1.1 parsers read as such
        if (char.IsDigit(value[0]) && (value.Contains(':') || value.Contains('-'))) return true;
        if (value.StartsWith("0x", StringComparison.OrdinalIgnoreCase) || value.StartsWith("0o", StringComparison.OrdinalIgnoreCase)) return true;
        if (value is ".inf" or "-.inf" or ".nan" or ".Inf" or ".NaN") return true;
        return false;
    }

}
