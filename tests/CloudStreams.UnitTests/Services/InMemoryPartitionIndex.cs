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

namespace CloudStreams.UnitTests.Services;

/// <summary>
/// Represents an in-memory <see cref="IPartitionIndex"/>, which sorts and pages ids as the Redis index does
/// </summary>
/// <param name="ids">The ids of the partitions of every type of the default namespace</param>
public sealed class InMemoryPartitionIndex(IEnumerable<string>? ids = null)
    : IPartitionIndex
{

    readonly List<(string Namespace, CloudEventPartitionType Type, string Id)> _entries = [.. (ids ?? []).SelectMany(id => Enum.GetValues<CloudEventPartitionType>().Select(type => (Namespace.DefaultNamespaceName, type, id)))];

    /// <inheritdoc/>
    public Task AddAsync(string @namespace, IEnumerable<PartitionReference> partitions, CancellationToken cancellationToken = default)
    {
        lock (this._entries) foreach (var partition in partitions) this._entries.Add((@namespace, partition.Type, partition.Id));
        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public Task<IReadOnlyList<string>> ListAsync(string @namespace, CloudEventPartitionType partitionType, string? prefix, string? after, int maxResults, CancellationToken cancellationToken = default)
    {
        lock (this._entries)
        {
            IEnumerable<string> ids = this._entries.Where(e => e.Namespace == @namespace && e.Type == partitionType).Select(e => e.Id).Distinct(StringComparer.Ordinal);
            if (!string.IsNullOrEmpty(prefix)) ids = ids.Where(id => id.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
            ids = ids.Order(PartitionIdCollection.Comparer);
            if (after != null) ids = ids.Where(id => PartitionIdCollection.Comparer.Compare(id, after) > 0);
            return Task.FromResult<IReadOnlyList<string>>([.. ids.Take(maxResults)]);
        }
    }

}
