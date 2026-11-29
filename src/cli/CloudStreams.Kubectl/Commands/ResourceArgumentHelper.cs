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
/// Resolves the kubectl-style <c>[type] [name]</c> arguments of the <c>get</c> and <c>describe</c> commands
/// </summary>
public static class ResourceArgumentHelper
{

    /// <summary>
    /// Resolves the name of the subscription designated by the specified arguments: <c>[subscriptions] [name]</c>, or <c>subscriptions/name</c>
    /// </summary>
    /// <param name="arguments">The arguments to resolve</param>
    /// <param name="required">A boolean indicating whether a name is required</param>
    /// <returns>The name of the subscription, if any</returns>
    /// <exception cref="CommandException">The arguments do not designate subscriptions</exception>
    public static string? ResolveName(IReadOnlyList<string> arguments, bool required)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        string? name = null;
        switch (arguments.Count)
        {
            case 0:
                break;
            case 1:
                var argument = arguments[0];
                var separator = argument.IndexOf('/');
                if (separator > 0)
                {
                    EnsureResourceType(argument[..separator]);
                    name = argument[(separator + 1)..];
                }
                else if (!IsResourceType(argument)) name = argument;
                break;
            case 2:
                EnsureResourceType(arguments[0]);
                name = arguments[1];
                break;
            default:
                throw new CommandException("expected at most a resource type and a name");
        }
        if (required && string.IsNullOrWhiteSpace(name)) throw new CommandException("you must specify the name of the subscription");
        return string.IsNullOrWhiteSpace(name) ? null : name;
    }

    static bool IsResourceType(string value) => SubscriptionHelper.Aliases.Contains(value, StringComparer.OrdinalIgnoreCase);

    static void EnsureResourceType(string value)
    {
        if (!IsResourceType(value)) throw new CommandException($"the server doesn't have a resource type \"{value}\": the cloud-streams plugin only handles subscriptions");
    }

}
