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

using CloudStreams.Core.Api.Client.Services;
using CloudStreams.Dashboard.Components;
using System.Net;

namespace CloudStreams.Dashboard.Pages.CloudEvents.Trace;

/// <summary>
/// Represents the <see cref="ComponentStore{TState}"/> of the view that traces a cloud event through the subscriptions of its namespace
/// </summary>
/// <param name="api">The service used to interact with the Cloud Streams API</param>
/// <param name="namespaceContext">The service that holds the namespace to trace the cloud event in</param>
public class CloudEventTraceStore(ICloudStreamsCoreApiClient api, NamespaceContext namespaceContext)
    : ComponentStore<CloudEventTraceState>(new())
{

    /// <summary>
    /// Gets an <see cref="IObservable{T}"/> used to observe <see cref="CloudEventTraceState.Id"/> changes
    /// </summary>
    public IObservable<string?> Id => this.Select(state => state.Id).DistinctUntilChanged();

    /// <summary>
    /// Gets an <see cref="IObservable{T}"/> used to observe <see cref="CloudEventTraceState.Source"/> changes
    /// </summary>
    public IObservable<string?> Source => this.Select(state => state.Source).DistinctUntilChanged();

    /// <summary>
    /// Gets an <see cref="IObservable{T}"/> used to observe <see cref="CloudEventTraceState.Tracing"/> changes
    /// </summary>
    public IObservable<bool> Tracing => this.Select(state => state.Tracing).DistinctUntilChanged();

    /// <summary>
    /// Gets an <see cref="IObservable{T}"/> used to observe <see cref="CloudEventTraceState.Trace"/> changes
    /// </summary>
    public IObservable<CloudEventTrace?> Trace => this.Select(state => state.Trace).DistinctUntilChanged();

    /// <summary>
    /// Gets an <see cref="IObservable{T}"/> used to observe <see cref="CloudEventTraceState.Namespace"/> changes
    /// </summary>
    public IObservable<string?> Namespace => this.Select(state => state.Namespace).DistinctUntilChanged();

    /// <summary>
    /// Gets an <see cref="IObservable{T}"/> used to observe <see cref="CloudEventTraceState.Error"/> changes
    /// </summary>
    public IObservable<string?> Error => this.Select(state => state.Error).DistinctUntilChanged();

    /// <summary>
    /// Gets an <see cref="IObservable{T}"/> used to observe <see cref="CloudEventTraceState.NotFound"/> changes
    /// </summary>
    public IObservable<bool> NotFound => this.Select(state => state.NotFound).DistinctUntilChanged();

    /// <summary>
    /// Gets an <see cref="IObservable{T}"/> used to observe <see cref="CloudEventTraceState.ShowNotConcerned"/> changes
    /// </summary>
    public IObservable<bool> ShowNotConcerned => this.Select(state => state.ShowNotConcerned).DistinctUntilChanged();

    /// <summary>
    /// Gets the namespace cloud events are traced in: the selected one or, when every namespace is shown, the default one, as the API does
    /// </summary>
    public string EffectiveNamespace => namespaceContext.Current ?? Neuroglia.Data.Infrastructure.ResourceOriented.Namespace.DefaultNamespaceName;

    /// <summary>
    /// Sets the id of the cloud event to trace
    /// </summary>
    /// <param name="id">The id of the cloud event to trace</param>
    public void SetId(string? id) => this.Reduce(state => state with { Id = id });

    /// <summary>
    /// Sets the source of the cloud event to trace
    /// </summary>
    /// <param name="source">The source of the cloud event to trace, if any</param>
    public void SetSource(string? source) => this.Reduce(state => state with { Source = source });

    /// <summary>
    /// Fills the form with the specified id and source, as a link to the view does
    /// </summary>
    /// <param name="id">The id of the cloud event to trace</param>
    /// <param name="source">The source of the cloud event to trace, if any</param>
    public void Prefill(string? id, string? source) => this.Reduce(state => state with { Id = id, Source = source });

    /// <summary>
    /// Shows or hides the subscriptions the cloud event doesn't concern
    /// </summary>
    public void ToggleNotConcerned() => this.Reduce(state => state with { ShowNotConcerned = !state.ShowNotConcerned });

    /// <summary>
    /// Traces the cloud event with the id and source of the form, in the selected namespace
    /// </summary>
    /// <returns>A new awaitable <see cref="Task"/></returns>
    public async Task TraceAsync()
    {
        var id = this.Get(state => state.Id)?.Trim();
        var source = this.Get(state => state.Source)?.Trim();
        if (string.IsNullOrWhiteSpace(id))
        {
            this.Reduce(state => state with { Error = "The id of the cloud event to trace is required.", NotFound = false, Trace = null });
            return;
        }
        var @namespace = this.EffectiveNamespace;
        this.Reduce(state => state with { Tracing = true, Error = null, NotFound = false });
        try
        {
            var trace = await api.CloudEvents.TraceAsync(id, string.IsNullOrWhiteSpace(source) ? null : source, namespaceContext.Current, this.CancellationTokenSource.Token).ConfigureAwait(false);
            this.Reduce(state => state with { Tracing = false, Trace = trace, Namespace = @namespace, ShowNotConcerned = false });
        }
        catch (OperationCanceledException) when (this.CancellationTokenSource.IsCancellationRequested)
        {
            // the view is gone
        }
        catch (Exception ex)
        {
            var notFound = ex is ProblemDetailsException { Problem.Status: (int)HttpStatusCode.NotFound } || ex is HttpRequestException { StatusCode: HttpStatusCode.NotFound };
            var error = ex is ProblemDetailsException problem ? problem.Problem.Detail ?? problem.Problem.Title ?? ex.Message : ex.Message;
            if (notFound && ex is not ProblemDetailsException) error = $"No cloud event with the id '{id}' is among the most recent of the namespace '{@namespace}'.";
            this.Reduce(state => state with { Tracing = false, Trace = null, Error = error, NotFound = notFound });
        }
    }

    /// <summary>
    /// Counts the subscriptions of the specified trace per outcome, in the order of <see cref="DeliveryOutcomeBadge.Order"/>
    /// </summary>
    /// <param name="trace">The trace to summarize</param>
    /// <returns>The amount of subscriptions per outcome, leaving out the outcomes no subscription had</returns>
    public static IReadOnlyList<(CloudEventDeliveryOutcome Outcome, int Count)> Summarize(CloudEventTrace trace)
    {
        ArgumentNullException.ThrowIfNull(trace);
        var counts = trace.Subscriptions.GroupBy(s => s.Outcome).ToDictionary(g => g.Key, g => g.Count());
        return [.. DeliveryOutcomeBadge.Order.Where(counts.ContainsKey).Select(o => (o, counts[o]))];
    }

    /// <summary>
    /// Describes the amount of subscriptions per outcome of the specified trace, e.g. <c>3 delivered · 1 pending · 2 not selected</c>
    /// </summary>
    /// <param name="trace">The trace to describe</param>
    /// <returns>A sentence that describes the amount of subscriptions per outcome</returns>
    public static string Describe(CloudEventTrace trace) => string.Join(" · ", Summarize(trace).Select(c => $"{c.Count} {DeliveryOutcomeBadge.Label(c.Outcome)}"));

}
