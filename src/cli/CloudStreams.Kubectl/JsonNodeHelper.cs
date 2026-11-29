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

namespace CloudStreams.Kubectl;

/// <summary>
/// Defines helpers to read the loosely typed JSON payloads of the Kubernetes and Cloud Streams APIs
/// </summary>
public static class JsonNodeHelper
{

    /// <summary>
    /// Gets the node at the specified path
    /// </summary>
    /// <param name="node">The node to read</param>
    /// <param name="path">The names of the properties to walk through</param>
    /// <returns>The node at the specified path, if any</returns>
    public static JsonNode? Get(JsonNode? node, params string[] path)
    {
        foreach (var segment in path)
        {
            if (node is not JsonObject obj || !obj.TryGetPropertyValue(segment, out node)) return null;
        }
        return node;
    }

    /// <summary>
    /// Gets the string representation of the scalar at the specified path
    /// </summary>
    /// <param name="node">The node to read</param>
    /// <param name="path">The names of the properties to walk through</param>
    /// <returns>The string representation of the scalar at the specified path, if any</returns>
    public static string? GetString(JsonNode? node, params string[] path) => ToScalarString(Get(node, path));

    /// <summary>
    /// Gets the unsigned integer at the specified path
    /// </summary>
    /// <param name="node">The node to read</param>
    /// <param name="path">The names of the properties to walk through</param>
    /// <returns>The unsigned integer at the specified path, if any</returns>
    public static ulong? GetUInt64(JsonNode? node, params string[] path)
    {
        if (Get(node, path) is not JsonValue value) return null;
        if (value.GetValueKind() == JsonValueKind.Number)
        {
            if (value.TryGetValue<ulong>(out var integer)) return integer;
            if (value.TryGetValue<double>(out var number) && number >= 0 && number == Math.Floor(number)) return (ulong)number;
            return ulong.TryParse(value.ToJsonString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out integer) ? integer : null;
        }
        return value.GetValueKind() == JsonValueKind.String && ulong.TryParse(value.GetValue<string>(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed) ? parsed : null;
    }

    /// <summary>
    /// Gets the date and time at the specified path
    /// </summary>
    /// <param name="node">The node to read</param>
    /// <param name="path">The names of the properties to walk through</param>
    /// <returns>The date and time at the specified path, if any</returns>
    public static DateTimeOffset? GetDateTime(JsonNode? node, params string[] path)
    {
        var text = GetString(node, path);
        return DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var result) ? result : null;
    }

    /// <summary>
    /// Gets the boolean at the specified path
    /// </summary>
    /// <param name="node">The node to read</param>
    /// <param name="path">The names of the properties to walk through</param>
    /// <returns>The boolean at the specified path, if any</returns>
    public static bool? GetBoolean(JsonNode? node, params string[] path) => Get(node, path) is JsonValue value && value.TryGetValue<bool>(out var result) ? result : null;

    /// <summary>
    /// Gets the string representation of a scalar node
    /// </summary>
    /// <param name="node">The node to convert</param>
    /// <returns>The string representation of the scalar, or null if the node is not a scalar</returns>
    public static string? ToScalarString(JsonNode? node)
    {
        if (node is not JsonValue value) return null;
        return value.GetValueKind() switch
        {
            JsonValueKind.String => value.GetValue<string>(),
            JsonValueKind.True => "true",
            JsonValueKind.False => "false",
            JsonValueKind.Null or JsonValueKind.Undefined => null,
            _ => value.ToJsonString()
        };
    }

}
