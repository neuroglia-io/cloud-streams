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

namespace CloudStreams.Kubectl.Models;

/// <summary>
/// Represents a reference to a partition of the cloud event stream, written <c>type:id</c> on the command line
/// </summary>
/// <param name="Type">The type of the partition, such as <c>by-source</c> or <c>by-type</c></param>
/// <param name="Id">The id of the partition, such as the source or the type of the cloud events it contains</param>
public sealed record PartitionReference(string Type, string Id)
{

    /// <summary>
    /// Gets the known partition types
    /// </summary>
    public static IReadOnlyList<string> KnownTypes { get; } = ["by-source", "by-type", "by-subject", "by-correlation-id", "by-causation-id"];

    /// <summary>
    /// Parses a partition reference written <c>type:id</c>, such as <c>by-source:https://orders.example.com</c>. The <c>by-</c> prefix of the type may be omitted
    /// </summary>
    /// <param name="value">The value to parse</param>
    /// <returns>The parsed <see cref="PartitionReference"/></returns>
    /// <exception cref="FormatException">The value is not a valid partition reference</exception>
    public static PartitionReference Parse(string value)
    {
        if (TryParse(value, out var reference, out var error)) return reference;
        throw new FormatException(error);
    }

    /// <summary>
    /// Attempts to parse a partition reference written <c>type:id</c>
    /// </summary>
    /// <param name="value">The value to parse</param>
    /// <param name="reference">The parsed <see cref="PartitionReference"/>, if any</param>
    /// <param name="error">The reason why the value could not be parsed, if any</param>
    /// <returns>A boolean indicating whether the value could be parsed</returns>
    public static bool TryParse(string? value, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out PartitionReference? reference, [System.Diagnostics.CodeAnalysis.NotNullWhen(false)] out string? error)
    {
        reference = null;
        error = null;
        var separator = value?.IndexOf(':') ?? -1;
        if (value == null || separator <= 0 || separator == value.Length - 1)
        {
            error = $"invalid partition '{value}': expected 'type:id', where type is one of {string.Join(", ", KnownTypes)}";
            return false;
        }
        var type = value[..separator].Trim().ToLowerInvariant();
        var id = value[(separator + 1)..];
        if (!type.StartsWith("by-", StringComparison.Ordinal)) type = $"by-{type}";
        if (!KnownTypes.Contains(type))
        {
            error = $"invalid partition type '{value[..separator]}': expected one of {string.Join(", ", KnownTypes)}";
            return false;
        }
        if (string.IsNullOrWhiteSpace(id))
        {
            error = $"invalid partition '{value}': the id must not be empty";
            return false;
        }
        reference = new PartitionReference(type, id);
        return true;
    }

    /// <summary>
    /// Converts the <see cref="PartitionReference"/> into the JSON object the Cloud Streams API expects
    /// </summary>
    /// <returns>A new <see cref="JsonObject"/></returns>
    public JsonObject ToJson() => new()
    {
        ["type"] = this.Type,
        ["id"] = this.Id
    };

    /// <inheritdoc/>
    public override string ToString() => $"{this.Type}:{this.Id}";

}
