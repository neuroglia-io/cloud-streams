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
/// Represents the <c>resume &lt;name&gt;</c> command, which resumes the delivery of a subscription, and clears its fault, if any, so that the event it faulted on is retried
/// </summary>
/// <param name="environment">The environment the command runs in</param>
/// <param name="connectionOptions">The global options that select the cluster and the namespace to act on</param>
public sealed class ResumeCommand(CommandEnvironment environment, ConnectionOptionSet connectionOptions)
    : SubscriptionCommand("resume", "Resume a suspended or faulted subscription. A fault is cleared, so the event the subscription faulted on is retried", environment, connectionOptions)
{

    /// <inheritdoc/>
    protected override async Task<int> ExecuteAsync(CommandContext context, ParseResult parseResult, string name, OutputFormat format, CancellationToken cancellationToken)
    {
        var subscription = await context.AggregatedApi.ResumeAsync(context.Namespace, name, cancellationToken).ConfigureAwait(false);
        WriteResult(context, format, $"{SubscriptionHelper.Reference(name)} resumed", subscription);
        return 0;
    }

}
