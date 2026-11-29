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
/// Describes a read of the cloud event stream, or of one of its partitions
/// </summary>
/// <param name="Offset">The offset to start reading from. Defaults to the start of the stream when reading forwards, and to its end when reading backwards</param>
/// <param name="Length">The maximum amount of records to read, if any</param>
/// <param name="Forwards">A boolean indicating whether to read forwards, rather than backwards</param>
/// <param name="Partition">The partition to read, if any</param>
public sealed record StreamReadQuery(ulong? Offset, int? Length, bool Forwards, PartitionReference? Partition = null)
{

    /// <summary>
    /// Builds the query string of the read
    /// </summary>
    /// <returns>The query string of the read, starting with <c>?</c></returns>
    public string ToQueryString()
    {
        var parameters = new List<string> { $"direction={(this.Forwards ? "forwards" : "backwards")}" };
        if (this.Offset.HasValue) parameters.Add($"offset={this.Offset.Value.ToString(CultureInfo.InvariantCulture)}");
        if (this.Length.HasValue) parameters.Add($"length={this.Length.Value.ToString(CultureInfo.InvariantCulture)}");
        if (this.Partition != null)
        {
            parameters.Add($"partitionType={Uri.EscapeDataString(this.Partition.Type)}");
            parameters.Add($"partitionId={Uri.EscapeDataString(this.Partition.Id)}");
        }
        return $"?{string.Join('&', parameters)}";
    }

}
