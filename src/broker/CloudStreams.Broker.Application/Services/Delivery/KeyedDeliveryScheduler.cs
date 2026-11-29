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

namespace CloudStreams.Broker.Application.Services.Delivery;

/// <summary>
/// Represents the service used to deliver records in parallel, in order per key: the records of a key are delivered one at a time, in the order they have been
/// scheduled in, while the records of different keys are delivered concurrently, up to a maximum amount of keys at once
/// </summary>
/// <typeparam name="T">The type of records to deliver</typeparam>
/// <param name="maxConcurrency">The maximum amount of keys whose records are delivered concurrently</param>
/// <param name="offsetOf">A function that gets the offset of a record, which is unique</param>
/// <param name="deliver">A function that delivers a record, and returns a boolean indicating whether or not it has been handled. Records that have not been stop delivery</param>
/// <param name="onProgress">A function called whenever a record has been handled, or delivery has stopped</param>
/// <param name="timeProvider">The service used to tell the time records have been scheduled at</param>
/// <remarks>
/// <para>
/// Each key has its own lane, which only holds a slot while it has records to deliver: a key whose delivery is being retried therefore only holds back its own records,
/// and the slot it holds, while the other keys keep being delivered.
/// </para>
/// <para>
/// The <see cref="Watermark"/> is the offset of the oldest record that has not been handled yet, which is the offset a subscription can safely commit: every record before
/// it has been handled, whatever the order records have been handled in
/// </para>
/// </remarks>
public sealed class KeyedDeliveryScheduler<T>(int maxConcurrency, Func<T, ulong> offsetOf, Func<T, Task<bool>> deliver, Action? onProgress = null, TimeProvider? timeProvider = null)
    where T : class
{

    readonly object _lock = new();
    readonly SemaphoreSlim _slots = new(Math.Max(1, maxConcurrency));
    readonly Dictionary<string, Queue<T>> _lanes = [];
    readonly SortedDictionary<ulong, DateTimeOffset> _inFlight = [];
    readonly TaskCompletionSource _drained = new(TaskCreationOptions.RunContinuationsAsynchronously);
    readonly TimeProvider _timeProvider = timeProvider ?? TimeProvider.System;
    int _running;
    bool _stopped;

    /// <summary>
    /// Gets the amount of records that have been scheduled, and that have not been handled yet
    /// </summary>
    public int InFlight
    {
        get { lock (this._lock) return this._inFlight.Count; }
    }

    /// <summary>
    /// Gets the amount of keys that have records to deliver
    /// </summary>
    public int ActiveKeys
    {
        get { lock (this._lock) return this._lanes.Count; }
    }

    /// <summary>
    /// Gets the offset of the oldest record that has not been handled yet, if any
    /// </summary>
    public ulong? Watermark
    {
        get { lock (this._lock) return this._inFlight.Count > 0 ? this._inFlight.First().Key : null; }
    }

    /// <summary>
    /// Gets how long the oldest record that has not been handled yet has been scheduled for, if there is one
    /// </summary>
    public TimeSpan? OldestAge
    {
        get { lock (this._lock) return this._inFlight.Count > 0 ? this._timeProvider.GetUtcNow() - this._inFlight.First().Value : null; }
    }

    /// <summary>
    /// Gets a boolean indicating whether or not delivery has stopped, because a record could not be handled, or because <see cref="StopAsync"/> has been called
    /// </summary>
    public bool Stopped
    {
        get { lock (this._lock) return this._stopped; }
    }

    /// <summary>
    /// Gets a boolean indicating whether or not delivery has stopped because a record could not be handled
    /// </summary>
    public bool Failed { get; private set; }

    /// <summary>
    /// Gets the exception thrown by the delivery of a record, if any
    /// </summary>
    public Exception? Error { get; private set; }

    /// <summary>
    /// Schedules the delivery of the specified record, after the records of the same key that have been scheduled before it
    /// </summary>
    /// <param name="key">The key of the record</param>
    /// <param name="record">The record to deliver</param>
    /// <returns>A boolean indicating whether or not the record has been scheduled. False if delivery has stopped</returns>
    public bool Schedule(string key, T record)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(record);
        Queue<T>? lane;
        lock (this._lock)
        {
            if (this._stopped) return false;
            this._inFlight.TryAdd(offsetOf(record), this._timeProvider.GetUtcNow());
            if (this._lanes.TryGetValue(key, out var existing))
            {
                existing.Enqueue(record);
                return true;
            }
            lane = new Queue<T>();
            lane.Enqueue(record);
            this._lanes[key] = lane;
            this._running++;
        }
        _ = Task.Run(() => this.RunLaneAsync(key, lane));
        return true;
    }

    /// <summary>
    /// Stops delivery: lanes stop once the record they are delivering, if any, has been handled
    /// </summary>
    /// <returns>A new awaitable <see cref="Task"/> that completes once every lane has stopped</returns>
    public Task StopAsync()
    {
        lock (this._lock)
        {
            this._stopped = true;
            if (this._running == 0) this._drained.TrySetResult();
        }
        return this._drained.Task;
    }

    async Task RunLaneAsync(string key, Queue<T> lane)
    {
        var acquired = false;
        try
        {
            await this._slots.WaitAsync().ConfigureAwait(false);
            acquired = true;
            while (true)
            {
                T record;
                lock (this._lock)
                {
                    // the lane leaves under the lock that schedules records, so that a record is never scheduled on a lane that has stopped delivering
                    if (this._stopped || lane.Count == 0)
                    {
                        this._lanes.Remove(key);
                        break;
                    }
                    record = lane.Peek();
                }
                bool handled;
                try { handled = await deliver(record).ConfigureAwait(false); }
                catch (Exception ex)
                {
                    this.Error ??= ex;
                    handled = false;
                }
                lock (this._lock)
                {
                    if (handled)
                    {
                        lane.Dequeue();
                        this._inFlight.Remove(offsetOf(record));
                    }
                    else
                    {
                        this.Failed = true;
                        this._stopped = true;
                    }
                }
                onProgress?.Invoke();
            }
        }
        finally
        {
            if (acquired) this._slots.Release();
            lock (this._lock)
            {
                if (this._lanes.TryGetValue(key, out var current) && current == lane) this._lanes.Remove(key);
                this._running--;
                if (this._stopped && this._running == 0) this._drained.TrySetResult();
            }
            onProgress?.Invoke();
        }
    }

}
