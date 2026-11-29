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

using CloudStreams.Core.Application.Services;
using k8s.Models;

namespace CloudStreams.Core.Api.Services;

/// <summary>
/// Represents an event of a Kubernetes object, to record
/// </summary>
/// <param name="Regarding">The object the event is about. Its unique identifier is read from Kubernetes if it isn't set</param>
/// <param name="Plural">The plural name of the kind of the object, which its unique identifier is read with, if it isn't set</param>
/// <param name="Type">The type of the event, a <see cref="ResourceEventType"/></param>
/// <param name="Reason">The reason of the event, in UpperCamelCase</param>
/// <param name="Action">What the component did, or failed to do, in UpperCamelCase</param>
/// <param name="Note">A human-readable description of the event</param>
public record KubernetesEventOccurrence(V1ObjectReference Regarding, string? Plural, string Type, string Reason, string Action, string Note);
