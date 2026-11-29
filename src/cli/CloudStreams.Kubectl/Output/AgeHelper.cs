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
/// Formats ages the way kubectl does, e.g. <c>45s</c>, <c>5m30s</c>, <c>3h</c> or <c>12d</c>
/// </summary>
public static class AgeHelper
{

    /// <summary>
    /// Formats the age of something created at the specified time
    /// </summary>
    /// <param name="since">The time the thing was created at, if known</param>
    /// <param name="now">The current time</param>
    /// <returns>The formatted age, or <c>&lt;unknown&gt;</c></returns>
    public static string Format(DateTimeOffset? since, DateTimeOffset now) => since.HasValue ? Format(now - since.Value) : "<unknown>";

    /// <summary>
    /// Formats a duration the way kubectl formats ages
    /// </summary>
    /// <param name="duration">The duration to format</param>
    /// <returns>The formatted duration</returns>
    public static string Format(TimeSpan duration)
    {
        var seconds = (long)Math.Max(0, Math.Floor(duration.TotalSeconds));
        if (seconds < 60 * 2) return $"{seconds}s";
        var minutes = seconds / 60;
        if (minutes < 10)
        {
            var remainder = seconds % 60;
            return remainder == 0 ? $"{minutes}m" : $"{minutes}m{remainder}s";
        }
        if (minutes < 60 * 3) return $"{minutes}m";
        var hours = minutes / 60;
        if (hours < 8)
        {
            var remainder = minutes % 60;
            return remainder == 0 ? $"{hours}h" : $"{hours}h{remainder}m";
        }
        if (hours < 48) return $"{hours}h";
        if (hours < 24 * 8)
        {
            var remainder = hours % 24;
            return remainder == 0 ? $"{hours / 24}d" : $"{hours / 24}d{remainder}h";
        }
        if (hours < 24 * 365 * 2) return $"{hours / 24}d";
        var years = hours / (24 * 365);
        if (years < 8)
        {
            var days = hours / 24 % 365;
            return days == 0 ? $"{years}y" : $"{years}y{days}d";
        }
        return $"{years}y";
    }

}
