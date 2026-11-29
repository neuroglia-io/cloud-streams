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
/// Defines the fundamentals of the service used to record what happens to resources, e.g. as the Kubernetes events that <c>kubectl describe</c> lists, in Kubernetes mode
/// </summary>
/// <remarks>
/// Recording never fails nor waits: an event that can't be recorded is dropped. Repeats of an event are aggregated, and the events of a resource are rate-limited, so
/// that a failure that repeats doesn't flood the store of events
/// </remarks>
public interface IResourceEventRecorder
{

    /// <summary>
    /// Records an event of the specified resource
    /// </summary>
    /// <param name="resource">The resource the event is about</param>
    /// <param name="type">The type of the event, a <see cref="ResourceEventType"/></param>
    /// <param name="reason">The reason of the event, in UpperCamelCase, e.g. 'SubscriberUnreachable'</param>
    /// <param name="action">What the process did, or failed to do, in UpperCamelCase, e.g. 'Deliver'</param>
    /// <param name="note">A human-readable description of the event. Repeats of an event are those of the same resource, type, reason, action and note</param>
    void Record(IResource resource, string type, string reason, string action, string note);

}
