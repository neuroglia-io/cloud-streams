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

using System.Collections.Concurrent;

namespace CloudStreams.UnitTests.Services;

/// <summary>
/// Represents an <see cref="IResourceEventRecorder"/> that keeps the events it's asked to record, for tests to assert
/// </summary>
public sealed class RecordingResourceEventRecorder
    : IResourceEventRecorder
{

    readonly ConcurrentQueue<(string Resource, string Type, string Reason, string Action, string Note)> _events = new();

    /// <summary>
    /// Gets the recorded events, in the order they were recorded
    /// </summary>
    public IReadOnlyList<(string Resource, string Type, string Reason, string Action, string Note)> All => [.. this._events];

    /// <summary>
    /// Gets the reasons of the recorded events, in the order they were recorded
    /// </summary>
    public IReadOnlyList<string> Reasons => [.. this._events.Select(e => e.Reason)];

    /// <inheritdoc/>
    public void Record(IResource resource, string type, string reason, string action, string note) => this._events.Enqueue((resource.GetQualifiedName(), type, reason, action, note));

    /// <summary>
    /// Forgets the recorded events
    /// </summary>
    public void Clear() => this._events.Clear();

}
