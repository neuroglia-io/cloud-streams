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

using CloudStreams.Core.Api.Configuration;
using CloudStreams.Core.Application.Services;
using k8s;
using k8s.Autorest;
using k8s.Models;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Channels;

namespace CloudStreams.Core.Api.Services;

/// <summary>
/// Represents the <see cref="IResourceEventRecorder"/> that records events as <c>events.k8s.io/v1</c> Kubernetes events, which <c>kubectl describe</c> and
/// <c>kubectl events</c> list, in Kubernetes mode
/// </summary>
/// <remarks>
/// <para>Events are written in the background, in the order they're recorded. An event that can't be written is logged and dropped: events are a diagnostic, never a
/// reason for the process to fail.</para>
/// <para>The repeats of an event within <see cref="SeriesWindow"/> are aggregated into the series of the first one, as Kubernetes' own controllers do, and its count is
/// written at most every <see cref="SeriesUpdateInterval"/>. The new events of an object are rate-limited by a bucket of <see cref="Burst"/> tokens, refilled every
/// <see cref="RefillInterval"/>, so that an object that keeps failing in new ways doesn't flood the API server</para>
/// </remarks>
public class KubernetesEventRecorder
    : IResourceEventRecorder, IAsyncDisposable, IDisposable
{

    /// <summary>
    /// Gets the name of the operator, as the controller that reports its events
    /// </summary>
    public const string OperatorController = "cloud-streams.io/operator";

    /// <summary>
    /// Gets the name of the brokers, as the controller that reports their events
    /// </summary>
    public const string BrokerController = "cloud-streams.io/broker";

    /// <summary>
    /// Gets the maximum length, in bytes, of the note of an event
    /// </summary>
    public const int MaxNoteLength = 1024;

    /// <summary>
    /// Gets the maximum amount of events of an object recorded at once, before they're rate-limited
    /// </summary>
    public const int Burst = 25;

    /// <summary>
    /// Gets the maximum amount of events kept in memory, to aggregate their repeats
    /// </summary>
    public const int MaxTrackedEvents = 4096;

    /// <summary>
    /// Gets the maximum amount of events waiting to be written, past which new ones are dropped
    /// </summary>
    public const int QueueCapacity = 1024;

    /// <summary>
    /// Gets the duration within which a repeat of an event is aggregated into it, rather than recorded as a new event
    /// </summary>
    public static readonly TimeSpan SeriesWindow = TimeSpan.FromMinutes(6);

    /// <summary>
    /// Gets the minimum duration between two writes of the series of an event
    /// </summary>
    public static readonly TimeSpan SeriesUpdateInterval = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Gets the duration after which an object may record one more event, once it has used its <see cref="Burst"/>
    /// </summary>
    public static readonly TimeSpan RefillInterval = TimeSpan.FromMinutes(5);

    /// <summary>
    /// Gets the duration for which the unique identifier of an object is cached
    /// </summary>
    public static readonly TimeSpan UidCacheDuration = TimeSpan.FromMinutes(5);

    readonly Channel<KubernetesEventOccurrence> _queue = Channel.CreateBounded<KubernetesEventOccurrence>(new BoundedChannelOptions(QueueCapacity) { FullMode = BoundedChannelFullMode.DropWrite, SingleReader = true });
    readonly SemaphoreSlim _lock = new(1, 1);
    readonly Dictionary<string, RecordedEvent> _events = [];
    readonly Dictionary<string, (double Tokens, DateTimeOffset UpdatedAt)> _buckets = [];
    readonly Dictionary<string, (string Uid, DateTimeOffset ResolvedAt)> _uids = [];
    readonly CancellationTokenSource _cancellation = new();
    Task? _writer;
    Task? _flusher;
    int _disposed;
    int _sequence;

    /// <summary>
    /// Initializes a new <see cref="KubernetesEventRecorder"/>
    /// </summary>
    /// <param name="logger">The service used to perform logging</param>
    /// <param name="kubernetes">The service used to interact with the Kubernetes API</param>
    /// <param name="store">The options of the Kubernetes store of resources, which map the namespaces of Cloud Streams to Kubernetes namespaces</param>
    /// <param name="reportingController">The name of the component that reports the events, a qualified name, e.g. 'cloud-streams.io/broker'</param>
    /// <param name="timeProvider">The service used to get the current time</param>
    /// <param name="reportingInstance">The name of the instance of the component that reports the events. Defaults to the name of the pod</param>
    public KubernetesEventRecorder(ILogger<KubernetesEventRecorder> logger, IKubernetes kubernetes, KubernetesResourceStoreOptions store, string reportingController, TimeProvider? timeProvider = null, string? reportingInstance = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reportingController);
        this.Logger = logger;
        this.Kubernetes = kubernetes;
        this.Store = store;
        this.ReportingController = reportingController;
        this.TimeProvider = timeProvider ?? TimeProvider.System;
        var instance = reportingInstance ?? Environment.GetEnvironmentVariable("POD_NAME") ?? Environment.MachineName;
        this.ReportingInstance = instance.Length > 128 ? instance[..128] : instance;
    }

    /// <summary>
    /// Gets the service used to perform logging
    /// </summary>
    protected ILogger Logger { get; }

    /// <summary>
    /// Gets the service used to interact with the Kubernetes API
    /// </summary>
    protected IKubernetes Kubernetes { get; }

    /// <summary>
    /// Gets the options of the Kubernetes store of resources
    /// </summary>
    protected KubernetesResourceStoreOptions Store { get; }

    /// <summary>
    /// Gets the service used to get the current time
    /// </summary>
    protected TimeProvider TimeProvider { get; }

    /// <summary>
    /// Gets the name of the component that reports the events
    /// </summary>
    public string ReportingController { get; }

    /// <summary>
    /// Gets the name of the instance of the component that reports the events
    /// </summary>
    public string ReportingInstance { get; }

    /// <inheritdoc/>
    public virtual void Record(IResource resource, string type, string reason, string action, string note)
    {
        ArgumentNullException.ThrowIfNull(resource);
        var regarding = new V1ObjectReference()
        {
            ApiVersion = resource.ApiVersion,
            Kind = resource.Kind,
            Name = resource.GetName(),
            NamespaceProperty = this.Store.GetKubernetesNamespace(resource.GetNamespace())
        };
        this.Record(new(regarding, resource.Definition.Plural, type, reason, action, note));
    }

    /// <summary>
    /// Records an event of the specified Kubernetes object, in the background
    /// </summary>
    /// <param name="occurrence">The event to record</param>
    public virtual void Record(KubernetesEventOccurrence occurrence)
    {
        ArgumentNullException.ThrowIfNull(occurrence);
        if (Volatile.Read(ref this._disposed) == 1) return;
        this.EnsureStarted();
        if (!this._queue.Writer.TryWrite(occurrence)) this.Logger.LogDebug("Dropped the event '{reason}' of the {kind} '{name}': too many events are waiting to be written", occurrence.Reason, occurrence.Regarding.Kind, occurrence.Regarding.Name);
    }

    /// <summary>
    /// Records an event of the specified Kubernetes object, and waits until it's written, aggregated into a previous one, or dropped
    /// </summary>
    /// <param name="occurrence">The event to record</param>
    /// <param name="cancellationToken">A <see cref="CancellationToken"/></param>
    /// <returns>A new awaitable <see cref="Task"/></returns>
    public virtual async Task RecordAsync(KubernetesEventOccurrence occurrence, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(occurrence);
        if (occurrence.Type is not (ResourceEventType.Normal or ResourceEventType.Warning)) throw new ArgumentException($"The type of an event must be '{ResourceEventType.Normal}' or '{ResourceEventType.Warning}'", nameof(occurrence));
        var regarding = occurrence.Regarding;
        if (string.IsNullOrWhiteSpace(regarding.Name) || string.IsNullOrWhiteSpace(regarding.NamespaceProperty)) throw new ArgumentException("Only the events of namespaced objects are recorded", nameof(occurrence));
        var note = Truncate(occurrence.Note, MaxNoteLength);
        var key = string.Join('\n', regarding.ApiVersion, regarding.Kind, regarding.NamespaceProperty, regarding.Name, occurrence.Type, occurrence.Reason, occurrence.Action, note);
        await this._lock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var now = this.TimeProvider.GetUtcNow();
            if (this._events.TryGetValue(key, out var recorded) && now - recorded.LastObservedAt < SeriesWindow)
            {
                recorded.Count++;
                recorded.LastObservedAt = now;
                if (now - recorded.WrittenAt >= SeriesUpdateInterval) await this.WriteSeriesAsync(recorded, cancellationToken).ConfigureAwait(false);
                return;
            }
            this.PruneEvents(now);
            var objectKey = string.Join('\n', regarding.ApiVersion, regarding.Kind, regarding.NamespaceProperty, regarding.Name);
            if (!this.TryTakeToken(objectKey, now))
            {
                this.Logger.LogDebug("Dropped the event '{reason}' of the {kind} '{name}' of the namespace '{namespace}': it records too many events", occurrence.Reason, regarding.Kind, regarding.Name, regarding.NamespaceProperty);
                return;
            }
            var uid = regarding.Uid ?? await this.ResolveUidAsync(occurrence, objectKey, now, cancellationToken).ConfigureAwait(false);
            if (uid == null) return;
            var @event = new Eventsv1Event()
            {
                ApiVersion = "events.k8s.io/v1",
                Kind = "Event",
                Metadata = new()
                {
                    Name = this.NewEventName(regarding.Name!, now),
                    NamespaceProperty = regarding.NamespaceProperty
                },
                EventTime = now.UtcDateTime,
                Type = occurrence.Type,
                Reason = Truncate(occurrence.Reason, 128),
                Action = Truncate(occurrence.Action, 128),
                Note = note,
                Regarding = new() { ApiVersion = regarding.ApiVersion, Kind = regarding.Kind, Name = regarding.Name, NamespaceProperty = regarding.NamespaceProperty, Uid = uid },
                ReportingController = this.ReportingController,
                ReportingInstance = this.ReportingInstance
            };
            Eventsv1Event created;
            try { created = await this.Kubernetes.EventsV1.CreateNamespacedEventAsync(@event, regarding.NamespaceProperty, cancellationToken: cancellationToken).ConfigureAwait(false); }
            catch (HttpOperationException ex) when (ex.Response.StatusCode == HttpStatusCode.Conflict)
            {
                // another replica named an event of the same object alike, at the same time
                @event.Metadata.Name = this.NewEventName(regarding.Name!, now);
                created = await this.Kubernetes.EventsV1.CreateNamespacedEventAsync(@event, regarding.NamespaceProperty, cancellationToken: cancellationToken).ConfigureAwait(false);
            }
            this._events[key] = new(created.Metadata.Name, regarding.NamespaceProperty!, now);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            this.Logger.LogWarning("Failed to record the event '{reason}' of the {kind} '{name}' of the namespace '{namespace}': {error}", occurrence.Reason, regarding.Kind, regarding.Name, regarding.NamespaceProperty, ex is HttpOperationException http ? $"{http.Message}: {http.Response?.Content}" : ex.Message);
        }
        finally
        {
            this._lock.Release();
        }
    }

    /// <summary>
    /// Writes the series of the events whose repeats haven't been written yet
    /// </summary>
    /// <param name="cancellationToken">A <see cref="CancellationToken"/></param>
    /// <returns>A new awaitable <see cref="Task"/></returns>
    public virtual async Task FlushAsync(CancellationToken cancellationToken = default)
    {
        await this._lock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            foreach (var recorded in this._events.Values.Where(e => e.Count > e.WrittenCount).ToList())
            {
                try { await this.WriteSeriesAsync(recorded, cancellationToken).ConfigureAwait(false); }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
                catch (Exception ex) { this.Logger.LogWarning("Failed to update the count of the event '{name}' of the namespace '{namespace}': {error}", recorded.Name, recorded.Namespace, ex.Message); }
            }
        }
        finally
        {
            this._lock.Release();
        }
    }

    /// <summary>
    /// Writes the count of the repeats of the specified event
    /// </summary>
    /// <param name="recorded">The event whose series to write</param>
    /// <param name="cancellationToken">A <see cref="CancellationToken"/></param>
    /// <returns>A new awaitable <see cref="Task"/></returns>
    protected virtual async Task WriteSeriesAsync(RecordedEvent recorded, CancellationToken cancellationToken)
    {
        if (recorded.Count < 2 || recorded.Count == recorded.WrittenCount) return;
        var patch = new JsonObject()
        {
            ["series"] = new JsonObject()
            {
                ["count"] = recorded.Count,
                ["lastObservedTime"] = recorded.LastObservedAt.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.ffffff'Z'")
            }
        };
        try { await this.Kubernetes.EventsV1.PatchNamespacedEventAsync(new V1Patch(patch.ToJsonString(), V1Patch.PatchType.MergePatch), recorded.Name, recorded.Namespace, cancellationToken: cancellationToken).ConfigureAwait(false); }
        catch (HttpOperationException ex) when (ex.Response.StatusCode == HttpStatusCode.NotFound)
        {
            // the event has expired, which Kubernetes does after an hour by default: its next repeat is recorded as a new event
            this._events.Remove(this._events.First(e => ReferenceEquals(e.Value, recorded)).Key);
            return;
        }
        recorded.WrittenCount = recorded.Count;
        recorded.WrittenAt = this.TimeProvider.GetUtcNow();
    }

    /// <summary>
    /// Gets a new name for an event of the specified object: the name of the object, suffixed with a unique hexadecimal number, as Kubernetes' own controllers name theirs
    /// </summary>
    /// <param name="objectName">The name of the object</param>
    /// <param name="now">The current date and time</param>
    /// <returns>A new name, unique within the process, and unlikely to be used by another process</returns>
    protected virtual string NewEventName(string objectName, DateTimeOffset now)
    {
        var sequence = (uint)Interlocked.Increment(ref this._sequence);
        return $"{Truncate(objectName, 200)}.{now.UtcTicks:x}{sequence & 0xffff:x4}{Random.Shared.Next(0x10000):x4}";
    }

    /// <summary>
    /// Takes a token from the bucket of the specified object, which rate-limits its new events
    /// </summary>
    /// <param name="objectKey">The key of the object</param>
    /// <param name="now">The current date and time</param>
    /// <returns>A boolean indicating whether the object may record a new event</returns>
    protected virtual bool TryTakeToken(string objectKey, DateTimeOffset now)
    {
        var (tokens, updatedAt) = this._buckets.TryGetValue(objectKey, out var bucket) ? bucket : (Burst, now);
        tokens = Math.Min(Burst, tokens + (now - updatedAt) / RefillInterval);
        if (this._buckets.Count >= MaxTrackedEvents)
        {
            // a full bucket is the same as no bucket: forgetting them bounds the memory used, without letting any object record more
            foreach (var full in this._buckets.Where(b => b.Value.Tokens + (now - b.Value.UpdatedAt) / RefillInterval >= Burst).Select(b => b.Key).ToList()) this._buckets.Remove(full);
        }
        if (tokens < 1)
        {
            this._buckets[objectKey] = (tokens, now);
            return false;
        }
        this._buckets[objectKey] = (tokens - 1, now);
        return true;
    }

    /// <summary>
    /// Resolves the unique identifier of the object of the specified event, which Kubernetes lists the events of an object by
    /// </summary>
    /// <param name="occurrence">The event whose object to resolve</param>
    /// <param name="objectKey">The key of the object</param>
    /// <param name="now">The current date and time</param>
    /// <param name="cancellationToken">A <see cref="CancellationToken"/></param>
    /// <returns>The unique identifier of the object, or null if it doesn't exist</returns>
    protected virtual async Task<string?> ResolveUidAsync(KubernetesEventOccurrence occurrence, string objectKey, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (this._uids.TryGetValue(objectKey, out var cached) && now - cached.ResolvedAt < UidCacheDuration) return cached.Uid;
        var regarding = occurrence.Regarding;
        if (string.IsNullOrWhiteSpace(occurrence.Plural) || regarding.ApiVersion?.Split('/') is not [var group, var version]) throw new ArgumentException("The event of an object without a unique identifier must specify the group, the version and the plural of its kind", nameof(occurrence));
        object customObject;
        try { customObject = await this.Kubernetes.CustomObjects.GetNamespacedCustomObjectAsync(group, version, regarding.NamespaceProperty, occurrence.Plural, regarding.Name, cancellationToken).ConfigureAwait(false); }
        catch (HttpOperationException ex) when (ex.Response.StatusCode == HttpStatusCode.NotFound) { return null; }
        var node = customObject switch
        {
            JsonElement element => JsonNode.Parse(element.GetRawText()),
            JsonNode json => json,
            _ => JsonNode.Parse(KubernetesJson.Serialize(customObject))
        };
        var uid = node?["metadata"]?["uid"]?.GetValue<string>();
        if (uid == null) return null;
        if (this._uids.Count >= MaxTrackedEvents) this._uids.Clear();
        this._uids[objectKey] = (uid, now);
        return uid;
    }

    /// <summary>
    /// Forgets the events whose repeats can no longer be aggregated into them
    /// </summary>
    /// <param name="now">The current date and time</param>
    protected virtual void PruneEvents(DateTimeOffset now)
    {
        if (this._events.Count < MaxTrackedEvents) return;
        foreach (var expired in this._events.Where(e => now - e.Value.LastObservedAt >= SeriesWindow).Select(e => e.Key).ToList()) this._events.Remove(expired);
        if (this._events.Count < MaxTrackedEvents) return;
        foreach (var oldest in this._events.OrderBy(e => e.Value.LastObservedAt).Take(this._events.Count - MaxTrackedEvents + 1).Select(e => e.Key).ToList()) this._events.Remove(oldest);
    }

    /// <summary>
    /// Starts writing the recorded events, and their series, in the background, unless it already has
    /// </summary>
    protected virtual void EnsureStarted()
    {
        if (this._writer != null) return;
        lock (this._queue)
        {
            if (this._writer != null) return;
            this._flusher = Task.Run(() => this.FlushPeriodicallyAsync(this._cancellation.Token));
            this._writer = Task.Run(() => this.WriteQueuedEventsAsync(this._cancellation.Token));
        }
    }

    async Task WriteQueuedEventsAsync(CancellationToken cancellationToken)
    {
        try
        {
            await foreach (var occurrence in this._queue.Reader.ReadAllAsync(cancellationToken).ConfigureAwait(false))
            {
                try { await this.RecordAsync(occurrence, cancellationToken).ConfigureAwait(false); }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { return; }
                catch (Exception ex) { this.Logger.LogWarning("Failed to record the event '{reason}' of the {kind} '{name}': {error}", occurrence.Reason, occurrence.Regarding.Kind, occurrence.Regarding.Name, ex.Message); }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { }
    }

    async Task FlushPeriodicallyAsync(CancellationToken cancellationToken)
    {
        using var timer = new PeriodicTimer(SeriesUpdateInterval, this.TimeProvider);
        try
        {
            while (await timer.WaitForNextTickAsync(cancellationToken).ConfigureAwait(false)) await this.FlushAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { }
    }

    static string Truncate(string value, int maxBytes)
    {
        if (Encoding.UTF8.GetByteCount(value) <= maxBytes) return value;
        var length = Math.Min(value.Length, maxBytes);
        while (length > 0 && Encoding.UTF8.GetByteCount(value.AsSpan(0, length)) > maxBytes - 3) length--;
        if (length > 0 && char.IsHighSurrogate(value[length - 1])) length--;
        return value[..length] + "...";
    }

    /// <inheritdoc/>
    public void Dispose() => this.DisposeAsync().AsTask().GetAwaiter().GetResult();

    /// <inheritdoc/>
    public virtual async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref this._disposed, 1) == 1) return;
        this._queue.Writer.TryComplete();
        // the events already recorded are written, and the counts of their repeats, before the process stops
        if (this._writer != null)
        {
            try { await this._writer.WaitAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(false); }
            catch (TimeoutException) { }
        }
        using (var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5)))
        {
            try { await this.FlushAsync(timeout.Token).ConfigureAwait(false); }
            catch (OperationCanceledException) { }
        }
        await this._cancellation.CancelAsync().ConfigureAwait(false);
        if (this._flusher != null) await this._flusher.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        this._cancellation.Dispose();
        GC.SuppressFinalize(this);
    }

    /// <summary>
    /// Represents an event that has been written, whose repeats are aggregated into its series
    /// </summary>
    /// <param name="name">The name of the event</param>
    /// <param name="namespace">The namespace of the event</param>
    /// <param name="observedAt">The date and time at which the event has been observed first</param>
    protected class RecordedEvent(string name, string @namespace, DateTimeOffset observedAt)
    {

        /// <summary>
        /// Gets the name of the event
        /// </summary>
        public string Name { get; } = name;

        /// <summary>
        /// Gets the namespace of the event
        /// </summary>
        public string Namespace { get; } = @namespace;

        /// <summary>
        /// Gets/sets the amount of times the event has been observed
        /// </summary>
        public int Count { get; set; } = 1;

        /// <summary>
        /// Gets/sets the amount of times the event has been observed, as last written
        /// </summary>
        public int WrittenCount { get; set; } = 1;

        /// <summary>
        /// Gets/sets the date and time at which the event has last been observed
        /// </summary>
        public DateTimeOffset LastObservedAt { get; set; } = observedAt;

        /// <summary>
        /// Gets/sets the date and time at which the event, or its series, has last been written
        /// </summary>
        public DateTimeOffset WrittenAt { get; set; } = observedAt;

    }

}
