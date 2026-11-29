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
/// Enumerates the types of the events of resources
/// </summary>
public static class ResourceEventType
{

    /// <summary>
    /// Gets the type of the events that report what happens as expected
    /// </summary>
    public const string Normal = "Normal";

    /// <summary>
    /// Gets the type of the events that report a problem
    /// </summary>
    public const string Warning = "Warning";

}
