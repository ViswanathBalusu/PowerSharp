// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace PowerSharp.Agents;

/// <summary>
/// The events of one run in their one order, the last of them for subscribers that come back, and the subscribers (FR-AGT-092, FR-AGT-104). Who adds an event never
/// waits for a subscriber.
/// </summary>
internal sealed class RunEventLog(string runId, AgentHostLimits limits, TimeProvider clock)
{
    private readonly Lock _lock = new();
    private readonly Queue<AgentEvent> _events = new();
    private readonly List<Subscription> _subscriptions = [];
    private AgentUiState? _state;
    private long _last;
    private long _bytes;
    private bool _isEnded;

    /// <summary>Gets the number of the last event.</summary>
    internal long Last
    {
        get
        {
            lock (_lock)
            {
                return _last;
            }
        }
    }

    /// <summary>Adds an event, which gets the next number. After the end of the run nothing is added.</summary>
    /// <param name="item">The event.</param>
    /// <param name="state">The state that a subscriber has after the event, when the event is about the state.</param>
    internal void Add(AgentEvent item, AgentUiState? state = null)
    {
        lock (_lock)
        {
            if (_isEnded)
            {
                return;
            }

            item = item with { Sequence = ++_last, RunId = runId, Time = clock.GetUtcNow() };
            _state = state ?? _state;
            _events.Enqueue(item);
            _bytes += item.Size;

            // The last one stays, however large it is: it can be the one that says how the run ended.
            while (_events.Count > 1 && (_events.Count > limits.MaxRetainedRunEvents || _bytes > limits.MaxRetainedRunBytes))
            {
                _bytes -= _events.Dequeue().Size;
            }

            foreach (Subscription subscription in _subscriptions.Where(subscription => !subscription.Queue.TryAdd(item)).ToArray())
            {
                _ = _subscriptions.Remove(subscription);
            }
        }
    }

    /// <summary>Adds the last event, lets nothing more in and ends every subscription after what it still has to read.</summary>
    internal void End(AgentEvent last)
    {
        lock (_lock)
        {
            Add(last);
            _isEnded = true;
            foreach (Subscription subscription in _subscriptions)
            {
                subscription.Queue.End();
            }

            _subscriptions.Clear();
        }
    }

    /// <summary>
    /// Begins to deliver events after a number. When some of them are gone, or the number was never reached, the stream begins with the state as it is, under the number
    /// of the last event that the subscriber does not need any more; the end of the run is always delivered.
    /// </summary>
    internal Subscription Subscribe(long afterSequence)
    {
        lock (_lock)
        {
            var subscription = new Subscription(this, limits);
            long first = _last - _events.Count;
            if (afterSequence >= first && afterSequence <= _last)
            {
                subscription.Queue.Replay(_events.Skip((int)(afterSequence - first)));
            }
            else
            {
                AgentEvent? end = _isEnded ? _events.Last() : null;
                if (_state is not null)
                {
                    long number = end is null ? _last : _last - 1;
                    subscription.Queue.Replay([new StateSnapshot(_state) { Sequence = number, RunId = runId, Time = clock.GetUtcNow() }]);
                }

                if (end is not null)
                {
                    subscription.Queue.Replay([end]);
                }
            }

            if (_isEnded)
            {
                subscription.Queue.End();
            }
            else
            {
                _subscriptions.Add(subscription);
            }

            return subscription;
        }
    }

    private void Remove(Subscription subscription)
    {
        lock (_lock)
        {
            _ = _subscriptions.Remove(subscription);
        }
    }

    /// <summary>One subscriber.</summary>
    internal sealed class Subscription(RunEventLog owner, AgentHostLimits limits) : IDisposable
    {
        internal BoundedSendQueue<AgentEvent> Queue { get; } = new(limits.MaxQueuedEvents, limits.MaxQueuedBytes, static item => item.Size);

        public void Dispose()
        {
            owner.Remove(this);
        }
    }
}
