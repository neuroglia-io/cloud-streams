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

using Neuroglia.Serialization.Json.Converters;

namespace CloudStreams.Core;

/// <summary>
/// Enumerates how subscribers acknowledge the cloud events delivered to them
/// </summary>
[TypeConverter(typeof(EnumMemberTypeConverter))]
[JsonConverter(typeof(StringEnumConverter))]
public enum AcknowledgementMode
{
    /// <summary>
    /// Indicates that a success status code acknowledges the cloud event, <c>202 Accepted</c> included. This is the default
    /// </summary>
    [EnumMember(Value = "immediate")]
    Immediate = 1,
    /// <summary>
    /// Indicates that a subscriber may defer the acknowledgement of a cloud event by responding <c>202 Accepted</c>, and calling the acknowledgement endpoint back
    /// once it has processed it. Delivery is suspended in the meantime
    /// </summary>
    [EnumMember(Value = "deferred")]
    Deferred = 2
}
