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
/// Defines helpers to print JSON payloads in the requested <see cref="OutputFormat"/>
/// </summary>
public static class OutputHelper
{

    static readonly JsonSerializerOptions IndentedOptions = new() { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    static readonly JsonSerializerOptions CompactOptions = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>
    /// Parses the value of an <c>--output</c> option
    /// </summary>
    /// <param name="value">The value to parse</param>
    /// <returns>The parsed <see cref="OutputFormat"/></returns>
    /// <exception cref="CommandException">The value is not a supported format</exception>
    public static OutputFormat ParseFormat(string? value) => value?.Trim().ToLowerInvariant() switch
    {
        null or "" or "table" => OutputFormat.Table,
        "json" => OutputFormat.Json,
        "yaml" or "yml" => OutputFormat.Yaml,
        _ => throw new CommandException($"unable to match a printer suitable for the output format \"{value}\", allowed formats are: json, table, yaml")
    };

    /// <summary>
    /// Prints a JSON payload as JSON or YAML
    /// </summary>
    /// <param name="writer">The <see cref="TextWriter"/> to write to</param>
    /// <param name="node">The payload to print</param>
    /// <param name="format">The format to print the payload in. <see cref="OutputFormat.Table"/> is treated as YAML</param>
    public static void WriteDocument(TextWriter writer, JsonNode? node, OutputFormat format)
    {
        ArgumentNullException.ThrowIfNull(writer);
        if (format == OutputFormat.Json) writer.WriteLine(node?.ToJsonString(IndentedOptions) ?? "null");
        else writer.Write(YamlWriter.Serialize(node));
    }

    /// <summary>
    /// Prints a JSON payload as one item of a stream: a single line of JSON, or a YAML document introduced by <c>---</c>
    /// </summary>
    /// <param name="writer">The <see cref="TextWriter"/> to write to</param>
    /// <param name="node">The payload to print</param>
    /// <param name="format">The format to print the payload in</param>
    public static void WriteStreamItem(TextWriter writer, JsonNode? node, OutputFormat format)
    {
        ArgumentNullException.ThrowIfNull(writer);
        if (format == OutputFormat.Json) writer.WriteLine(node?.ToJsonString(CompactOptions) ?? "null");
        else
        {
            writer.WriteLine("---");
            writer.Write(YamlWriter.Serialize(node));
        }
    }

    /// <summary>
    /// Wraps items into a kubectl-style <c>List</c>
    /// </summary>
    /// <param name="items">The items to wrap</param>
    /// <returns>A new <c>List</c></returns>
    public static JsonObject ToList(IEnumerable<JsonNode?> items) => new()
    {
        ["apiVersion"] = "v1",
        ["kind"] = "List",
        ["items"] = new JsonArray([.. items.Select(i => i?.DeepClone())]),
        ["metadata"] = new JsonObject { ["resourceVersion"] = string.Empty }
    };

}
