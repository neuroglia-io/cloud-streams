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

namespace CloudStreams.Dashboard.Pages.CloudEvents.Trace;

/// <summary>
/// Represents the state of the view that traces a cloud event through the subscriptions of its namespace
/// </summary>
public record CloudEventTraceState
{

    /// <summary>
    /// Gets/sets the id of the cloud event to trace
    /// </summary>
    public string? Id { get; init; }

    /// <summary>
    /// Gets/sets the source of the cloud event to trace, if any, which tells it apart from cloud events of other sources with the same id
    /// </summary>
    public string? Source { get; init; }

    /// <summary>
    /// Gets/sets a boolean indicating whether or not the cloud event is being traced
    /// </summary>
    public bool Tracing { get; init; }

    /// <summary>
    /// Gets/sets the trace of the cloud event, if it has been traced
    /// </summary>
    public CloudEventTrace? Trace { get; init; }

    /// <summary>
    /// Gets/sets the namespace the cloud event has been traced in, if it has been traced
    /// </summary>
    public string? Namespace { get; init; }

    /// <summary>
    /// Gets/sets the reason why the cloud event could not be traced, if any
    /// </summary>
    public string? Error { get; init; }

    /// <summary>
    /// Gets/sets a boolean indicating whether or not the cloud event could not be traced because it isn't among the most recent ones of its namespace
    /// </summary>
    public bool NotFound { get; init; }

    /// <summary>
    /// Gets/sets a boolean indicating whether or not the subscriptions the cloud event doesn't concern are shown
    /// </summary>
    public bool ShowNotConcerned { get; init; }

}
