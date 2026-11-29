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
/// Reads the records of cloud events and the dead letters returned by the Cloud Streams aggregated API, tolerating variations of their shape
/// </summary>
public static class CloudEventRecordHelper
{

    /// <summary>
    /// Gets the offset of a record or of a dead letter
    /// </summary>
    /// <param name="record">The record to read</param>
    /// <returns>The offset of the record, if any</returns>
    public static ulong? GetOffset(JsonNode? record) => JsonNodeHelper.GetUInt64(record, "offset") ?? JsonNodeHelper.GetUInt64(record, "sequence");

    /// <summary>
    /// Gets the cloud event of a record or of a dead letter
    /// </summary>
    /// <param name="record">The record to read</param>
    /// <returns>The cloud event, or its context attributes, if any</returns>
    public static JsonNode? GetEvent(JsonNode? record)
    {
        var cloudEvent = JsonNodeHelper.Get(record, "event") ?? JsonNodeHelper.Get(record, "cloudEvent") ?? JsonNodeHelper.Get(record, "metadata", "contextAttributes");
        if (cloudEvent != null) return cloudEvent;
        return JsonNodeHelper.Get(record, "specversion") != null ? record : null;
    }

    /// <summary>
    /// Gets the time of a record or of a dead letter: the time of its cloud event, or the time it was recorded or dead-lettered at
    /// </summary>
    /// <param name="record">The record to read</param>
    /// <returns>The time of the record, if any</returns>
    public static string? GetTime(JsonNode? record) => JsonNodeHelper.GetString(GetEvent(record), "time") ?? JsonNodeHelper.GetString(record, "timestamp") ?? JsonNodeHelper.GetString(record, "deadLetteredAt");

    /// <summary>
    /// Gets the context attribute of the cloud event of a record or of a dead letter
    /// </summary>
    /// <param name="record">The record to read</param>
    /// <param name="attribute">The name of the context attribute to get</param>
    /// <returns>The value of the context attribute, if any</returns>
    public static string? GetAttribute(JsonNode? record, string attribute) => JsonNodeHelper.GetString(GetEvent(record), attribute);

    /// <summary>
    /// Gets the reason why a dead letter was dead-lettered
    /// </summary>
    /// <param name="deadLetter">The dead letter to read</param>
    /// <returns>The reason, if any</returns>
    public static string? GetReason(JsonNode? deadLetter) => SubscriptionHelper.DescribeProblem(JsonNodeHelper.Get(deadLetter, "reason") ?? JsonNodeHelper.Get(deadLetter, "error"));

}
