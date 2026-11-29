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
/// Represents the <c>suspend &lt;name&gt;</c> command, which stops the delivery of a subscription, keeping its offset
/// </summary>
/// <param name="environment">The environment the command runs in</param>
/// <param name="connectionOptions">The global options that select the cluster and the namespace to act on</param>
public sealed class SuspendCommand(CommandEnvironment environment, ConnectionOptionSet connectionOptions)
    : SubscriptionCommand("suspend", "Suspend a subscription: nothing is delivered until it is resumed, and its offset is kept", environment, connectionOptions)
{

    /// <inheritdoc/>
    protected override async Task<int> ExecuteAsync(CommandContext context, ParseResult parseResult, string name, OutputFormat format, CancellationToken cancellationToken)
    {
        var subscription = await context.AggregatedApi.SuspendAsync(context.Namespace, name, cancellationToken).ConfigureAwait(false);
        WriteResult(context, format, $"{SubscriptionHelper.Reference(name)} suspended", subscription);
        return 0;
    }

}
