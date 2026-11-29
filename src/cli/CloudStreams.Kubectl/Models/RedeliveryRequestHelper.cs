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
/// Builds the bodies of the requests sent to the <c>redeliver</c> subresource of subscriptions
/// </summary>
public static class RedeliveryRequestHelper
{

    /// <summary>
    /// Builds the body of a request to redeliver a dead letter once
    /// </summary>
    /// <param name="deadLetterOffset">The offset of the dead letter to redeliver</param>
    /// <returns>A new <see cref="JsonObject"/></returns>
    public static JsonObject ForDeadLetter(ulong deadLetterOffset) => new()
    {
        ["deadLetter"] = deadLetterOffset
    };

    /// <summary>
    /// Builds the body of a request to redeliver a recorded cloud event once
    /// </summary>
    /// <param name="offset">The offset of the cloud event to redeliver, in the partition if one is specified, otherwise in the stream</param>
    /// <param name="partition">The partition the offset belongs to, if any</param>
    /// <returns>A new <see cref="JsonObject"/></returns>
    public static JsonObject ForEvent(ulong offset, PartitionReference? partition = null)
    {
        var body = new JsonObject { ["offset"] = offset };
        if (partition != null) body["partition"] = partition.ToJson();
        return body;
    }

}
