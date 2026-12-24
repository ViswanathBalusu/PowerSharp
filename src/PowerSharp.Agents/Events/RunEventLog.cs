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
internal sealed class RunEventLog(string runId, AgentHostLimits limits, TimeProvider clock, Action? stop = null)
{
    private readonly UnattendedRunWatcher? _watcher = stop is null ? null : new UnattendedRunWatcher(limits.SubscriberTimeout, clock, stop);
    private readonly Lock _lock = new();
    private readonly Queue<AgentEvent> _events = new();
    private readonly List<Subscription> _subscriptions = [];
    private readonly List<Segment> _segments = [new(0)];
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

    /// <summary>Gets the number of the segment that begins next. The first segment has the number 0.</summary>
    internal int NextSegment
    {
        get
        {
            lock (_lock)
            {
                return _segments.Count;
            }
        }
    }

    /// <summary>Begins another segment: the run goes on after a person has answered.</summary>
    internal void BeginSegment()
    {
        lock (_lock)
        {
            _segments.Add(new Segment(_last));
            Watch();
        }
    }

    /// <summary>Adds the last event of a segment, and ends the subscriptions that are for the segment only. Those for the whole run go on.</summary>
    internal void EndSegment(AgentEvent last)
    {
        lock (_lock)
        {
            Add(last);
            Close();
        }
    }

    /// <summary>Delivers a segment from its beginning, up to its end.</summary>
    internal Subscription SubscribeToSegment(int number)
    {
        lock (_lock)
        {
            Segment segment = _segments[number];
            if (segment.End is not { } end)
            {
                Subscription live = Subscribe(segment.After);
                live.IsForSegment = true;
                return live;
            }

            var subscription = new Subscription(this, limits);
            long first = _last - _events.Count;
            if (segment.After >= first)
            {
                subscription.Queue.Replay(_events.Where(item => item.Sequence > segment.After && item.Sequence <= end.Sequence));
            }
            else
            {
                // A part of it is gone. How it ended is what the caller needs most.
                subscription.Queue.Replay([end]);
            }

            subscription.Queue.End();
            return subscription;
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
                subscription.Drop();
            }

            Watch();
        }
    }

    /// <summary>Adds the last event, lets nothing more in and ends every subscription after what it still has to read.</summary>
    internal void End(AgentEvent last)
    {
        lock (_lock)
        {
            if (_isEnded)
            {
                return;
            }

            Add(last);
            Close();
            _isEnded = true;
            foreach (Subscription subscription in _subscriptions)
            {
                subscription.Queue.End();
            }

            _subscriptions.Clear();
            Watch();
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
                Watch();
            }

            return subscription;
        }
    }

    // Ends the present segment with the event that was added last.
    private void Close()
    {
        _segments[^1].End ??= _events.Last();
        foreach (Subscription subscription in _subscriptions.Where(subscription => subscription.IsForSegment).ToArray())
        {
            subscription.Queue.End();
            _ = _subscriptions.Remove(subscription);
        }

        Watch();
    }

    private void Remove(Subscription subscription)
    {
        lock (_lock)
        {
            _ = _subscriptions.Remove(subscription);
            Watch();
        }
    }

    // Between two segments the run waits for a person, and at its end for nobody.
    private void Watch()
    {
        _watcher?.Update(!_isEnded && _segments[^1].End is null && _subscriptions.Count == 0);
    }

    /// <summary>A part of the run between two questions to a person.</summary>
    /// <param name="after">The number of the last event before it.</param>
    private sealed class Segment(long after)
    {
        internal long After { get; } = after;

        internal AgentEvent? End { get; set; }
    }

    /// <summary>One subscriber.</summary>
    internal sealed class Subscription(RunEventLog owner, AgentHostLimits limits) : IDisposable
    {
        private Action? _whenTooSlow;
        private bool _isTooSlow;

        internal BoundedSendQueue<AgentEvent> Queue { get; } = new(limits.MaxQueuedEvents, limits.MaxQueuedBytes, static item => item.Size);

        /// <summary>Gets or sets whether the subscription ends when the run begins to wait.</summary>
        internal bool IsForSegment { get; set; }

        /// <summary>
        /// Says what happens at the moment when the subscriber has fallen too far behind, or now when it has already. The subscriber itself may learn of it much later: it can be
        /// busy with an event that it cannot get rid of.
        /// </summary>
        /// <param name="action">Is called once, under the lock of the events, so it must not wait.</param>
        internal void WhenTooSlow(Action action)
        {
            lock (owner._lock)
            {
                _whenTooSlow = action;
                if (_isTooSlow)
                {
                    action();
                }
            }
        }

        /// <summary>Notes that the subscriber is too slow. The caller has the lock.</summary>
        internal void Drop()
        {
            _isTooSlow = true;
            _whenTooSlow?.Invoke();
        }

        public void Dispose()
        {
            owner.Remove(this);
        }
    }
}
