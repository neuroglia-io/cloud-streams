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

using CloudStreams.Broker.Application.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Neuroglia.Data.Infrastructure.ResourceOriented.Configuration;
using System.Collections.Concurrent;

namespace CloudStreams.Broker.Application.Services;

/// <summary>
/// Represents a service used to manage <see cref="Subscription"/>s
/// </summary>
/// <remarks>
/// Initializes a new <see cref="SubscriptionManager"/>
/// </remarks>
/// <param name="serviceProvider">The current <see cref="IServiceProvider"/></param>
/// <param name="loggerFactory">The service used to create <see cref="ILogger"/>s</param>
/// <param name="controllerOptions">The service used to access the current <see cref="IOptions{TOptions}"/></param>
/// <param name="repository">The service used to manage <see cref="IResource"/>s</param>
/// <param name="brokerOptions">The service used to access the current <see cref="Configuration.BrokerOptions"/></param>
/// <param name="leases">The service used to manage the leases the broker holds on the subscriptions it handles</param>
/// <param name="metrics">The service used to report the metrics of the broker</param>
/// <remarks>
/// A broker only handles a subscription while it holds the lease on it, so that broker replicas never handle the same subscription, and a subscription handled by a
/// replica that dies is taken over by another one once its lease expires. Leases are renewed periodically: a replica that loses a lease, or fails to renew it in time,
/// stops handling the subscription before the lease can expire, and be acquired by another replica (see #154).
/// The replicas of a broker share its subscriptions: each handles at most its fair share of them, and hands the others over, so that a replica that is added, e.g. by
/// an autoscaler, takes over its share
/// </remarks>
public class SubscriptionManager(IServiceProvider serviceProvider, ILoggerFactory loggerFactory, IOptions<ResourceControllerOptions<Subscription>> controllerOptions, IResourceRepository repository, IOptions<BrokerOptions> brokerOptions,
    ISubscriptionLeaseManager leases, IBrokerMetrics metrics)
    : ResourceController<Subscription>(loggerFactory, controllerOptions, repository)
{

    readonly ConcurrentDictionary<string, byte> _lockedKeys = new();
    readonly ConcurrentDictionary<string, DateTimeOffset> _leaseRenewedAt = new();
    readonly ConcurrentDictionary<string, DateTimeOffset> _acquiredAt = new();
    readonly ConcurrentDictionary<string, Task> _handovers = new();
    readonly SemaphoreSlim _handoverLock = new(1, 1);
    IDisposable? _handledSubscriptionsRegistration;
    volatile int _replicas = 1;
    Task? _leaseRenewalTask;

    /// <summary>
    /// Gets the amount of replicas of the broker that are alive, the current one included, as last counted
    /// </summary>
    protected int Replicas => this._replicas;

    /// <summary>
    /// Gets the service used to manage the leases the broker holds on the subscriptions it handles
    /// </summary>
    protected ISubscriptionLeaseManager Leases { get; } = leases;

    /// <summary>
    /// Gets the current <see cref="IServiceProvider"/>
    /// </summary>
    protected IServiceProvider ServiceProvider { get; } = serviceProvider;

    /// <summary>
    /// Gets the running <see cref="Core.Resources.Broker"/>'s options
    /// </summary>
    protected BrokerOptions BrokerOptions { get; } = brokerOptions.Value;

    /// <summary>
    /// Gets a <see cref="ConcurrentDictionary{TKey, TValue}"/> containing the key/value mappings of handled <see cref="Subscription"/>s
    /// </summary>
    protected ConcurrentDictionary<string, SubscriptionHandler> Subscriptions { get; } = new();

    /// <summary>
    /// Gets the service used to monitor the current <see cref="Core.Resources.Broker"/>
    /// </summary>
    protected IResourceMonitor<Core.Resources.Broker>? Broker { get; private set; }

    /// <summary>
    /// Gets the <see cref="SubscriptionManager"/>'s <see cref="System.Threading.CancellationToken"/>
    /// </summary>
    protected CancellationToken CancellationToken => this.CancellationTokenSource.Token;

    /// <inheritdoc/>
    public override async Task StartAsync(CancellationToken cancellationToken)
    {
        Core.Resources.Broker? broker = null;
        using var activity = CloudStreamsDefaults.Telemetry.ActivitySource.StartActivity("SubscriptionManager.Start");
        try
        {
            broker = await this.Repository.GetAsync<Core.Resources.Broker>(this.BrokerOptions.GetName(), this.BrokerOptions.GetNamespace(), cancellationToken).ConfigureAwait(false);
        }
        catch (ProblemDetailsException ex) when (ex.Problem.Status == (int)HttpStatusCode.NotFound) { }
        finally
        {
            if (broker == null)
            {
                // a broker that creates its own resource is not deployed by the operator, which must therefore not deploy it again (see #279)
                var metadata = new ResourceMetadata(this.BrokerOptions.GetName(), this.BrokerOptions.GetNamespace())
                {
                    Annotations = new Dictionary<string, string>() { { CloudStreamsDefaults.Resources.WorkloadAnnotation, CloudStreamsDefaults.Resources.ExternalWorkload } }
                };
                broker = new Core.Resources.Broker(metadata, new BrokerSpec()
                {
                    Dispatch = new()
                    {
                        Sequencing = CloudEventSequencingConfiguration.Default
                    }
                });
                await this.Repository.EnsureNamespaceAsync(this.BrokerOptions.GetNamespace(), cancellationToken).ConfigureAwait(false);
                // another replica may have created the broker in the meantime
                try { broker = await this.Repository.AddAsync(broker, false, cancellationToken).ConfigureAwait(false); }
                catch (ProblemDetailsException ex) when (ex.Problem.IsConflict()) { }
            }
            this.Broker = await this.Repository.MonitorAsync<Core.Resources.Broker>(this.BrokerOptions.GetName(), this.BrokerOptions.GetNamespace(), false, cancellationToken).ConfigureAwait(false);
        }
        // a broker only runs the subscriptions of its own namespace (see #215)
        this.Options.ResourceNamespace = this.BrokerOptions.GetNamespace();
        await base.StartAsync(cancellationToken).ConfigureAwait(false);
        this._handledSubscriptionsRegistration = metrics.ObserveHandledSubscriptions(() => this.Subscriptions.Count);
        // the replica counts the others before acquiring anything, so as to only take its share of the subscriptions
        await this.RenewMembershipAsync(cancellationToken).ConfigureAwait(false);
        foreach (var subscription in this.Resources.Values.ToList())
        {
            await this.OnSubscriptionCreatedAsync(subscription).ConfigureAwait(false);
        }
        this.Where(e => e.Type == ResourceWatchEventType.Created).Select(e => e.Resource).SubscribeAsync(this.OnSubscriptionCreatedAsync, cancellationToken);
        // every update is evaluated: label changes have to be detected per subscription, and OnSubscriptionLabelChangedAsync returns early when nothing changes
        this.Where(e => e.Type == ResourceWatchEventType.Updated).Select(s => s.Resource).SubscribeAsync(this.OnSubscriptionLabelChangedAsync, cancellationToken);
        this.Where(e => e.Type == ResourceWatchEventType.Deleted).Select(e => e.Resource).SubscribeAsync(this.OnSubscriptionDeletedAsync, cancellationToken);
        this.Broker!.Select(b => b.Resource.Spec.Selector).SubscribeAsync(this.OnBrokerSelectorChangedAsync, cancellationToken: cancellationToken);
        await this.OnBrokerSelectorChangedAsync(this.Broker!.Resource.Spec.Selector).ConfigureAwait(false);
        if (this.BrokerOptions.Leases.Enabled) this.Logger.LogInformation("Broker replica '{owner}' handles the subscriptions it holds a lease on", this.Leases.OwnerId);
        else this.Logger.LogWarning("Subscription leases are disabled: running several replicas of broker '{broker}' would deliver every event more than once", this.BrokerOptions.GetName());
        this._leaseRenewalTask = Task.Run(() => this.RenewLeasesAsync(this.CancellationToken), CancellationToken.None);
    }

    /// <summary>
    /// Periodically renews the replica's membership and the leases on the handled subscriptions, stops handling the ones whose lease has been lost, hands over the ones
    /// past its fair share, and acquires the selected subscriptions that no replica handles, up to its fair share
    /// </summary>
    /// <param name="cancellationToken">A <see cref="CancellationToken"/></param>
    /// <returns>A new awaitable <see cref="Task"/></returns>
    protected virtual async Task RenewLeasesAsync(CancellationToken cancellationToken)
    {
        var options = this.BrokerOptions.Leases;
        if (!options.Enabled) return;
        var interval = options.GetRenewalInterval();
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(interval, cancellationToken).ConfigureAwait(false);
                await this.RenewMembershipAsync(cancellationToken).ConfigureAwait(false);
                foreach (var key in this.Subscriptions.Keys.ToList())
                {
                    bool? renewed;
                    try { renewed = await this.Leases.TryAcquireAsync(key, cancellationToken).ConfigureAwait(false); }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        this.Logger.LogWarning(ex, "Failed to renew the lease on subscription '{subscription}'", key);
                        renewed = null;
                    }
                    if (renewed == true)
                    {
                        this._leaseRenewedAt[key] = DateTimeOffset.UtcNow;
                        continue;
                    }
                    // the lease must be given up before it can expire, and be acquired by another replica: past that point, both replicas could deliver
                    var renewedAt = this._leaseRenewedAt.TryGetValue(key, out var value) ? value : DateTimeOffset.MinValue;
                    if (renewed == false || DateTimeOffset.UtcNow - renewedAt >= options.Duration - interval)
                    {
                        this.Logger.LogWarning("The lease on subscription '{subscription}' has been lost: the subscription is no longer handled by this broker replica", key);
                        if (this.Subscriptions.TryRemove(key, out var handler)) await handler.DisposeAsync().ConfigureAwait(false);
                        this._leaseRenewedAt.TryRemove(key, out _);
                        this._acquiredAt.TryRemove(key, out _);
                    }
                }
                await this.RenewHandoverLeasesAsync(cancellationToken).ConfigureAwait(false);
                this.HandOverSurplus();
                // subscriptions whose lease has expired, e.g. because the replica that handled them died or handed them over, are taken over
                foreach (var subscription in this.Resources.Values.ToList())
                {
                    var key = this.GetSubscriptionHandlerCacheKey(subscription.GetName(), subscription.GetNamespace());
                    if (this.Subscriptions.ContainsKey(key) || this._lockedKeys.ContainsKey(key)) continue;
                    await this.OnSubscriptionCreatedAsync(subscription).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                this.Logger.LogError(ex, "An error occurred while renewing the leases on subscriptions");
            }
        }
    }

    /// <summary>
    /// Releases the lease on the specified subscription
    /// </summary>
    /// <param name="key">The key of the subscription to release the lease on</param>
    /// <returns>A new awaitable <see cref="Task"/></returns>
    protected virtual async Task ReleaseLeaseAsync(string key)
    {
        this._leaseRenewedAt.TryRemove(key, out _);
        this._acquiredAt.TryRemove(key, out _);
        try { await this.Leases.ReleaseAsync(key, CancellationToken.None).ConfigureAwait(false); }
        catch (Exception ex) { this.Logger.LogWarning(ex, "Failed to release the lease on subscription '{subscription}': it will expire on its own", key); }
    }

    /// <summary>
    /// Registers the replica as a member of the broker, or renews its membership, and counts the replicas of the broker that are alive
    /// </summary>
    /// <param name="cancellationToken">A <see cref="CancellationToken"/></param>
    /// <returns>A new awaitable <see cref="Task"/></returns>
    /// <remarks>Should the count fail, the last one is kept: a replica neither gives up nor acquires subscriptions because Redis is momentarily unreachable</remarks>
    protected virtual async Task RenewMembershipAsync(CancellationToken cancellationToken)
    {
        var options = this.BrokerOptions.Leases;
        if (!options.Enabled || !options.Rebalance) return;
        try
        {
            var replicas = await this.Leases.RenewMembershipAsync(cancellationToken).ConfigureAwait(false);
            if (replicas != this._replicas) this.Logger.LogInformation("Broker '{broker}' has {replicas} replica(s) alive: this one handles at most {share} of its {subscriptions} subscription(s)", this.BrokerOptions.GetName(), replicas, GetFairShare(this.Resources.Count, replicas), this.Resources.Count);
            this._replicas = replicas;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            this.Logger.LogWarning(ex, "Failed to renew the membership of broker replica '{owner}'", this.Leases.OwnerId);
        }
    }

    /// <summary>
    /// Gets the fair share of the specified amount of subscriptions among the specified amount of replicas, which is to say the most subscriptions a replica handles
    /// </summary>
    /// <param name="subscriptions">The amount of subscriptions the broker selects</param>
    /// <param name="replicas">The amount of replicas of the broker that are alive</param>
    /// <returns>The amount of subscriptions divided by the amount of replicas, rounded up so that every subscription is handled, and at least one, so that a
    /// subscription that is not counted yet, e.g. because it has just been created, may be handled</returns>
    public static int GetFairShare(int subscriptions, int replicas) => Math.Max(1, replicas <= 1 ? subscriptions : (subscriptions + replicas - 1) / replicas);

    /// <summary>
    /// Gets the most subscriptions the replica handles
    /// </summary>
    /// <returns>The replica's fair share of the subscriptions the broker selects, or <see cref="int.MaxValue"/> if subscriptions are not rebalanced</returns>
    protected virtual int GetFairShare()
    {
        var options = this.BrokerOptions.Leases;
        if (!options.Enabled || !options.Rebalance) return int.MaxValue;
        return GetFairShare(this.Resources.Count, this._replicas);
    }

    /// <summary>
    /// Hands the subscriptions the replica handles past its fair share over to the other replicas, which acquire them once their lease is released
    /// </summary>
    /// <remarks>
    /// A subscription is handed over as when the replica stops: its handler is disposed of before its lease is released, so that two replicas never handle it at once.
    /// The subscriptions acquired last are handed over first, so that the replicas that hold a subscription the longest keep it. Handlers are disposed of in the
    /// background, which may take seconds, so that the renewal of the other leases is never delayed
    /// </remarks>
    protected virtual void HandOverSurplus()
    {
        var share = this.GetFairShare();
        var surplus = this.Subscriptions.Count - share;
        if (surplus <= 0) return;
        var keys = this.Subscriptions.Keys.OrderByDescending(k => this._acquiredAt.TryGetValue(k, out var at) ? at : DateTimeOffset.MinValue).ThenBy(k => k, StringComparer.Ordinal).Take(surplus).ToList();
        foreach (var key in keys)
        {
            // a subscription whose handler is being created or deleted is left alone
            if (!this._lockedKeys.TryAdd(key, 0)) continue;
            if (!this.Subscriptions.TryRemove(key, out var handler))
            {
                this._lockedKeys.TryRemove(key, out _);
                continue;
            }
            this.Logger.LogInformation("Handing subscription '{subscription}' over to another replica of broker '{broker}': this one handles at most {share} subscription(s) of the {subscriptions} it selects, among {replicas} replicas", key, this.BrokerOptions.GetName(), share, this.Resources.Count, this._replicas);
            this._handovers[key] = this.HandOverAsync(key, handler);
        }
    }

    /// <summary>
    /// Stops handling the specified subscription, then releases the lease on it
    /// </summary>
    /// <param name="key">The key of the subscription to hand over</param>
    /// <param name="handler">The handler of the subscription to hand over</param>
    /// <returns>A new awaitable <see cref="Task"/></returns>
    /// <remarks>The lease keeps being renewed until the handler is disposed of, so that it cannot expire while the handler still delivers</remarks>
    protected virtual async Task HandOverAsync(string key, SubscriptionHandler handler)
    {
        // the handover is registered before it runs, so that it is never unregistered before being registered
        await Task.Yield();
        try
        {
            await handler.DisposeAsync().ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            this.Logger.LogWarning(ex, "Failed to stop handling subscription '{subscription}' gracefully before handing it over", key);
        }
        finally
        {
            // the lease is released under the lock its renewals are made under, so that a renewal can't acquire it again once released
            await this._handoverLock.WaitAsync(CancellationToken.None).ConfigureAwait(false);
            try
            {
                this._handovers.TryRemove(key, out _);
                await this.ReleaseLeaseAsync(key).ConfigureAwait(false);
            }
            finally
            {
                this._handoverLock.Release();
                this._lockedKeys.TryRemove(key, out _);
            }
        }
    }

    /// <summary>
    /// Renews the leases on the subscriptions being handed over, until their handlers are disposed of
    /// </summary>
    /// <param name="cancellationToken">A <see cref="CancellationToken"/></param>
    /// <returns>A new awaitable <see cref="Task"/></returns>
    protected virtual async Task RenewHandoverLeasesAsync(CancellationToken cancellationToken)
    {
        if (this._handovers.IsEmpty) return;
        await this._handoverLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            foreach (var key in this._handovers.Keys.ToList())
            {
                try { await this.Leases.TryAcquireAsync(key, cancellationToken).ConfigureAwait(false); }
                catch (Exception ex) when (ex is not OperationCanceledException) { this.Logger.LogWarning(ex, "Failed to renew the lease on subscription '{subscription}', which is being handed over", key); }
            }
        }
        finally
        {
            this._handoverLock.Release();
        }
    }

    /// <inheritdoc/>
    protected override async Task ReconcileAsync(CancellationToken cancellationToken = default)
    {
        using var activity = CloudStreamsDefaults.Telemetry.ActivitySource.StartActivity("SubscriptionManager.Reconcile");
        this.Options.LabelSelectors = this.Broker?.Resource.Spec.Selector?.Select(s => new LabelSelector(s.Key, LabelSelectionOperator.Equals, s.Value)).ToList();
        await base.ReconcileAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Builds a new cache key for the specified resource
    /// </summary>
    /// <param name="name">The name of the resource to build a new cache key for</param>
    /// <param name="namespace">The namespace the resource to build a new cache key for belongs to</param>
    /// <returns>A new cache key</returns>
    protected virtual string GetSubscriptionHandlerCacheKey(string name, string? @namespace) => string.IsNullOrWhiteSpace(@namespace) ? name : $"{@namespace}.{name}";

    /// <summary>
    /// Handles changes to the current broker's subscription selector
    /// </summary>
    /// <param name="selector">A key/value mapping of the labels the subscriptions to select must define</param>
    /// <returns>A new awaitable <see cref="Task"/></returns>
    protected virtual async Task OnBrokerSelectorChangedAsync(IDictionary<string, string>? selector)
    {
        using var activity = CloudStreamsDefaults.Telemetry.ActivitySource.StartActivity("SubscriptionManager.OnBrokerSelectorChanged");
        await this.ReconcileAsync(this.CancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Handles changes to the specified subscription's labels
    /// </summary>
    /// <param name="subscription">The subscription to manage the changes of</param>
    /// <returns>A new awaitable <see cref="Task"/></returns>
    protected virtual async Task OnSubscriptionLabelChangedAsync(Subscription subscription)
    {
        using var activity = CloudStreamsDefaults.Telemetry.ActivitySource.StartActivity("SubscriptionManager.OnSubscriptionLabelChanged");
        activity?.SetTag("subscription.name", subscription.GetName());
        activity?.SetTag("subscription.namespace", subscription.GetNamespace());
        if (this.Broker == null) return;
        var key = this.GetSubscriptionHandlerCacheKey(subscription.GetName(), subscription.GetNamespace());
        // a change must not be ignored because the subscription's handler is being created: wait for it, then evaluate the change
        while (this._lockedKeys.ContainsKey(key)) await Task.Delay(50, this.CancellationToken).ConfigureAwait(false);
        if (this.Options.LabelSelectors == null || this.Options.LabelSelectors.All(s => s.Selects(subscription)) == true)
        {
            if (this.Subscriptions.TryGetValue(key, out _)) return;
            await this.OnSubscriptionCreatedAsync(subscription).ConfigureAwait(false);
        }
        else
        {
            if (!this.Subscriptions.TryGetValue(key, out _)) return;
            await this.OnResourceDeletedAsync(subscription).ConfigureAwait(false);
        }
    }

    /// <inheritdoc/>
    protected override async Task OnResourceDeletedAsync(Subscription subscription, CancellationToken cancellationToken = default)
    {
        await base.OnResourceDeletedAsync(subscription, cancellationToken).ConfigureAwait(false);
        var key = this.GetSubscriptionHandlerCacheKey(subscription.GetName(), subscription.GetNamespace());
        if (!this.Subscriptions.TryRemove(key, out var handler) || handler == null) return;
        await handler.DisposeAsync().ConfigureAwait(false);
        await this.ReleaseLeaseAsync(key).ConfigureAwait(false);
    }

    /// <summary>
    /// Handles the creation of a new <see cref="Subscription"/>
    /// </summary>
    /// <param name="subscription">The newly created <see cref="Subscription"/></param>
    protected virtual async Task OnSubscriptionCreatedAsync(Subscription subscription)
    {
        using var activity = CloudStreamsDefaults.Telemetry.ActivitySource.StartActivity("SubscriptionManager.OnSubscriptionCreated");
        activity?.SetTag("subscription.name", subscription.GetName());
        activity?.SetTag("subscription.namespace", subscription.GetNamespace());
        if (subscription.GetNamespace() != this.BrokerOptions.GetNamespace()) return;
        var key = this.GetSubscriptionHandlerCacheKey(subscription.GetName(), subscription.GetNamespace());
        while (true)
        {
            if (this.Subscriptions.TryGetValue(key, out _)) return;
            if (this._lockedKeys.TryAdd(key, 0)) break;
            await Task.Delay(50, this.CancellationToken).ConfigureAwait(false);
        }
        SubscriptionHandler? handler = null;
        var initialized = false;
        var leased = false;
        try
        {
            // the replica leaves the subscriptions past its fair share to the others
            if (this.Subscriptions.Count >= this.GetFairShare())
            {
                this.Logger.LogDebug("Subscription '{subscription}' is left to another broker replica: this one handles its fair share of {share} subscription(s)", subscription.GetQualifiedName(), this.GetFairShare());
                return;
            }
            leased = await this.Leases.TryAcquireAsync(key, this.CancellationToken).ConfigureAwait(false);
            if (!leased)
            {
                this.Logger.LogDebug("Subscription '{subscription}' is handled by another broker replica", subscription.GetQualifiedName());
                return;
            }
            this._leaseRenewedAt[key] = DateTimeOffset.UtcNow;
            this._acquiredAt[key] = DateTimeOffset.UtcNow;
            handler = ActivatorUtilities.CreateInstance<SubscriptionHandler>(this.ServiceProvider, subscription, this.Broker!);
            await handler.InitializeAsync(this.CancellationToken).ConfigureAwait(false);
            this.Subscriptions.AddOrUpdate(key, handler, (_, _) => handler);
            initialized = true;
        }
        catch (Exception ex) when (!this.CancellationToken.IsCancellationRequested)
        {
            this.Logger.LogError(ex, "Failed to initialize the handler of subscription '{subscription}'. Retrying in {delay}...", subscription.GetQualifiedName(), HandlerInitializationRetryDelay);
        }
        catch (OperationCanceledException) { }
        finally
        {
            this._lockedKeys.TryRemove(key, out _);
            if (!initialized && handler != null) await handler.DisposeAsync().ConfigureAwait(false);
            if (!initialized && leased) await this.ReleaseLeaseAsync(key).ConfigureAwait(false);
        }
        if (!initialized && leased && !this.CancellationToken.IsCancellationRequested) _ = this.RetrySubscriptionCreationAsync(subscription);
    }

    /// <summary>
    /// Gets the delay after which the initialization of a subscription's handler is retried, when it has failed
    /// </summary>
    protected static readonly TimeSpan HandlerInitializationRetryDelay = TimeSpan.FromSeconds(5);

    /// <summary>
    /// Retries to create the handler of the specified subscription, unless it has been deleted, deselected or handled in the meantime
    /// </summary>
    /// <param name="subscription">The subscription to retry creating the handler of</param>
    /// <returns>A new awaitable <see cref="Task"/></returns>
    protected virtual async Task RetrySubscriptionCreationAsync(Subscription subscription)
    {
        try
        {
            await Task.Delay(HandlerInitializationRetryDelay, this.CancellationToken).ConfigureAwait(false);
            var key = this.GetSubscriptionHandlerCacheKey(subscription.GetName(), subscription.GetNamespace());
            // the controller's cache only holds the subscriptions the broker selects, so a deleted or deselected subscription is not retried
            var current = this.Resources.Values.FirstOrDefault(s => s.GetName() == subscription.GetName() && s.GetNamespace() == subscription.GetNamespace());
            if (current == null || this.Subscriptions.ContainsKey(key)) return;
            await this.OnSubscriptionCreatedAsync(current).ConfigureAwait(false);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { this.Logger.LogError(ex, "Failed to retry initializing the handler of subscription '{subscription}'", subscription.GetQualifiedName()); }
    }

    /// <summary>
    /// Handles the deletion of a new <see cref="Subscription"/>
    /// </summary>
    /// <param name="subscription">The newly deleted <see cref="Subscription"/></param>
    protected virtual async Task OnSubscriptionDeletedAsync(Subscription subscription)
    {
        using var activity = CloudStreamsDefaults.Telemetry.ActivitySource.StartActivity("SubscriptionManager.OnSubscriptionDeleted");
        activity?.SetTag("subscription.name", subscription.GetName());
        activity?.SetTag("subscription.namespace", subscription.GetNamespace());
        var key = this.GetSubscriptionHandlerCacheKey(subscription.GetName(), subscription.GetNamespace());
        if (!this.Subscriptions.Remove(key, out var handler) || handler == null) return;
        await handler.DisposeAsync().ConfigureAwait(false);
        await this.ReleaseLeaseAsync(key).ConfigureAwait(false);
    }

    /// <summary>
    /// Disposes of the <see cref="SubscriptionHandler"/>
    /// </summary>
    /// <param name="disposing">A boolean indicating whether or not the <see cref="SubscriptionHandler"/> is being disposed of</param>
    protected override async ValueTask DisposeAsync(bool disposing)
    {
        if (!disposing) return;
        // handlers are disposed of first, while the manager's token source, to which they are linked, is still usable, and their leases are released so that other
        // replicas take over without waiting for them to expire
        foreach (var (key, handler) in this.Subscriptions.ToList())
        {
            await handler.DisposeAsync().ConfigureAwait(false);
            await this.ReleaseLeaseAsync(key).ConfigureAwait(false);
        }
        this.Subscriptions.Clear();
        // the handovers in progress release their leases once their handlers are disposed of
        await Task.WhenAll(this._handovers.Values.ToList()).ConfigureAwait(false);
        if (this.BrokerOptions.Leases.Enabled && this.BrokerOptions.Leases.Rebalance)
        {
            try { await this.Leases.LeaveAsync(CancellationToken.None).ConfigureAwait(false); }
            catch (Exception ex) { this.Logger.LogWarning(ex, "Failed to remove broker replica '{owner}' from the members of its broker: its membership will expire on its own", this.Leases.OwnerId); }
        }
        this._handledSubscriptionsRegistration?.Dispose();
        if (this.Broker != null) await this.Broker.DisposeAsync().ConfigureAwait(false);
        await base.DisposeAsync(disposing);
        this.CancellationTokenSource?.Dispose();
    }

}
