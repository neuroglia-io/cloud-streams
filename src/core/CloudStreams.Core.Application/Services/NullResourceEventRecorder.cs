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

namespace CloudStreams.Core.Application.Services;

/// <summary>
/// Represents the <see cref="IResourceEventRecorder"/> that records nothing, e.g. in Redis mode, where resources have no events
/// </summary>
public sealed class NullResourceEventRecorder
    : IResourceEventRecorder
{

    /// <summary>
    /// Gets the shared instance of the <see cref="NullResourceEventRecorder"/>
    /// </summary>
    public static NullResourceEventRecorder Instance { get; } = new();

    /// <inheritdoc/>
    public void Record(IResource resource, string type, string reason, string action, string note) { }

}
