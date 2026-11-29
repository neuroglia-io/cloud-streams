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

namespace CloudStreams.Kubectl.Commands;

/// <summary>
/// Creates <c>--partition type:id</c> options
/// </summary>
public static class PartitionOptionHelper
{

    /// <summary>
    /// Creates a new <c>--partition</c> option, whose value is parsed into a <see cref="PartitionReference"/>
    /// </summary>
    /// <param name="description">The description of the option</param>
    /// <returns>A new <c>--partition</c> option</returns>
    public static Option<PartitionReference?> Create(string description) => new("--partition")
    {
        Description = description,
        HelpName = "type:id",
        CustomParser = result =>
        {
            var value = result.Tokens.Count == 0 ? null : result.Tokens[^1].Value;
            if (PartitionReference.TryParse(value, out var reference, out var error)) return reference;
            result.AddError(error);
            return null;
        }
    };

}
