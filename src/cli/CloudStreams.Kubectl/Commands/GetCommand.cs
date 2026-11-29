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
/// Represents the <c>get [subscriptions] [name]</c> command, which lists subscriptions along with their lag
/// </summary>
public sealed class GetCommand
    : ClusterCommand
{

    const int MaxConcurrentHealthReads = 8;

    readonly Argument<string[]> arguments = new("subscriptions")
    {
        Description = "The resource type, 'subscriptions' (optional), followed by the name of the subscription to get, if any",
        Arity = new ArgumentArity(0, 2),
        HelpName = "[subscriptions] [name]"
    };
    readonly Option<bool> allNamespaces = new("--all-namespaces", "-A") { Description = "List the subscriptions of all namespaces" };
    readonly Option<string> output = ConnectionOptionSet.CreateOutputOption();

    /// <summary>
    /// Initializes a new <see cref="GetCommand"/>
    /// </summary>
    /// <param name="environment">The environment the command runs in</param>
    /// <param name="connectionOptions">The global options that select the cluster and the namespace to act on</param>
    public GetCommand(CommandEnvironment environment, ConnectionOptionSet connectionOptions)
        : base("get", "Display one or many subscriptions, with their lag", environment, connectionOptions)
    {
        this.Arguments.Add(this.arguments);
        this.Options.Add(this.allNamespaces);
        this.Options.Add(this.output);
    }

    /// <inheritdoc/>
    protected override async Task<int> ExecuteAsync(CommandContext context, ParseResult parseResult, CancellationToken cancellationToken)
    {
        var name = ResourceArgumentHelper.ResolveName(parseResult.GetValue(this.arguments) ?? [], required: false);
        var format = OutputHelper.ParseFormat(parseResult.GetValue(this.output));
        var allNamespaces = parseResult.GetValue(this.allNamespaces);
        List<JsonNode> subscriptions;
        if (name != null)
        {
            if (allNamespaces) throw new CommandException("a resource cannot be retrieved by name across all namespaces");
            var subscription = await context.Subscriptions.GetAsync(context.Namespace, name, cancellationToken).ConfigureAwait(false);
            if (format != OutputFormat.Table)
            {
                OutputHelper.WriteDocument(context.Out, subscription, format);
                return 0;
            }
            subscriptions = [subscription];
        }
        else
        {
            var list = await context.Subscriptions.ListAsync(allNamespaces ? null : context.Namespace, cancellationToken).ConfigureAwait(false);
            subscriptions = [.. ((JsonArray)list["items"]!).OfType<JsonNode>()];
            if (format != OutputFormat.Table)
            {
                OutputHelper.WriteDocument(context.Out, OutputHelper.ToList(subscriptions), format);
                return 0;
            }
            if (subscriptions.Count == 0)
            {
                await context.Error.WriteLineAsync(allNamespaces ? "No resources found" : $"No resources found in {context.Namespace} namespace.").ConfigureAwait(false);
                return 0;
            }
        }
        var healths = await ReadHealthsAsync(context, subscriptions, cancellationToken).ConfigureAwait(false);
        SubscriptionTableHelper.Write(context.Out, subscriptions.Select((s, i) => (s, healths[i])), allNamespaces, context.Now);
        return 0;
    }

    /// <summary>
    /// Reads the health of the specified subscriptions, tolerating the unavailability of the Cloud Streams aggregated API, which is reported once as a warning
    /// </summary>
    /// <param name="context">The context of the execution</param>
    /// <param name="subscriptions">The subscriptions whose health to read</param>
    /// <param name="cancellationToken">A <see cref="CancellationToken"/></param>
    /// <returns>The health of each subscription, or null if it could not be read</returns>
    internal static async Task<JsonNode?[]> ReadHealthsAsync(CommandContext context, IReadOnlyList<JsonNode> subscriptions, CancellationToken cancellationToken)
    {
        var healths = new JsonNode?[subscriptions.Count];
        if (subscriptions.Count == 0) return healths;
        if (!await context.AggregatedApi.IsInstalledAsync(cancellationToken).ConfigureAwait(false))
        {
            await context.Error.WriteLineAsync($"Warning: the lag of subscriptions is unknown: {AggregatedApiClient.NotInstalledMessage}").ConfigureAwait(false);
            return healths;
        }
        string? warning = null;
        using var semaphore = new SemaphoreSlim(MaxConcurrentHealthReads);
        await Task.WhenAll(subscriptions.Select(async (subscription, index) =>
        {
            await semaphore.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                healths[index] = await context.AggregatedApi.GetHealthAsync(SubscriptionHelper.GetNamespace(subscription) is { Length: > 0 } ns ? ns : context.Namespace, SubscriptionHelper.GetName(subscription), cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is KubernetesApiException or CommandException)
            {
                Interlocked.CompareExchange(ref warning, ex.Message, null);
            }
            finally
            {
                semaphore.Release();
            }
        })).ConfigureAwait(false);
        if (warning != null) await context.Error.WriteLineAsync($"Warning: the lag of some subscriptions is unknown: {warning}").ConfigureAwait(false);
        return healths;
    }

}
