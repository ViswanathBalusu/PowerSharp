// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Testing;

/// <summary>
/// A <see cref="TimeProvider"/> whose time only moves when the test says so (FR-TST-005, FR-TST-021). Code under
/// test receives it as its <see cref="TimeProvider"/>; the test calls <see cref="Advance"/> or
/// <see cref="SetUtcNow"/>, and every timer that falls due fires on the calling thread before the call returns.
/// </summary>
/// <remarks>
/// <para>
/// Timers fire in due-time order; timers with the same due time fire in the order in which they were armed
/// (created or changed). While a callback runs, <see cref="GetUtcNow"/> and <see cref="GetTimestamp"/> report the
/// due time of that timer, so a callback sees the time at which it was scheduled to run. A periodic timer is
/// re-armed for the next period before its callback runs, so it fires once per period inside one
/// <see cref="Advance"/> call, and a timer that a callback creates or changes fires in the same call when its due
/// time lies within the advanced span.
/// </para>
/// <para>
/// A timer whose due time is not in the future (for example a due time of zero) does not fire when it is
/// created or changed, but at the next <see cref="Advance"/> (also <c>Advance(TimeSpan.Zero)</c>). The clock
/// moves forward only. <see cref="Task.Delay(TimeSpan, TimeProvider, CancellationToken)"/>,
/// <see cref="PeriodicTimer"/> and <see cref="CancellationTokenSource"/> with a <see cref="TimeProvider"/> work
/// with it. <see cref="GetTimestamp"/> counts 100 ns ticks from the creation of the clock. The local time zone is
/// UTC unless the test sets another one, so no result depends on the machine.
/// </para>
/// <para>
/// Advancing is serialized: <see cref="Advance"/> and <see cref="SetUtcNow"/> from another thread wait until the
/// running call returns, and calling them from inside a timer callback throws <see cref="InvalidOperationException"/>.
/// An exception thrown by a callback propagates out of the advancing call; the clock then stands at the due time
/// of that timer, and the timers that are still due fire on the next call.
/// </para>
/// </remarks>
public sealed class TestClock : TimeProvider
{
    /// <summary>The time that a clock reports when no start time is given: 2026-01-01T00:00:00Z.</summary>
    public static readonly DateTimeOffset DefaultStart = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private const long MaxMilliseconds = uint.MaxValue - 1;

    private readonly object _gate = new();
    private readonly object _advanceGate = new();
    private readonly List<ClockTimer> _timers = [];
    private readonly long _startTicks;
    private long _nowTicks;
    private long _nextSequence;
    private int _advanceDepth;
    private int _advancingThreadId;
    private TimeZoneInfo _localTimeZone = TimeZoneInfo.Utc;

    /// <summary>Initializes a clock that starts at <see cref="DefaultStart"/>.</summary>
    public TestClock()
        : this(DefaultStart)
    {
    }

    /// <summary>Initializes a clock that starts at the given time.</summary>
    /// <param name="start">The initial UTC time; its offset is ignored (the instant is kept).</param>
    public TestClock(DateTimeOffset start)
    {
        _startTicks = start.UtcTicks;
        _nowTicks = _startTicks;
    }

    /// <summary>Gets the ticks per second of <see cref="GetTimestamp"/>: 10,000,000 (100 ns).</summary>
    public override long TimestampFrequency => TimeSpan.TicksPerSecond;

    /// <inheritdoc />
    public override TimeZoneInfo LocalTimeZone
    {
        get
        {
            lock (_gate)
            {
                return _localTimeZone;
            }
        }
    }

    /// <summary>Gets the number of timers that are armed: created, not disposed, and not an expired one-shot.</summary>
    public int ActiveTimerCount
    {
        get
        {
            lock (_gate)
            {
                return _timers.Count;
            }
        }
    }

    /// <summary>Sets the time zone that <see cref="LocalTimeZone"/> reports (UTC by default).</summary>
    /// <param name="timeZone">The new local time zone.</param>
    public void SetLocalTimeZone(TimeZoneInfo timeZone)
    {
        ArgumentNullException.ThrowIfNull(timeZone);
        lock (_gate)
        {
            _localTimeZone = timeZone;
        }
    }

    /// <inheritdoc />
    public override DateTimeOffset GetUtcNow()
    {
        lock (_gate)
        {
            return new DateTimeOffset(_nowTicks, TimeSpan.Zero);
        }
    }

    /// <inheritdoc />
    public override long GetTimestamp()
    {
        lock (_gate)
        {
            return _nowTicks - _startTicks;
        }
    }

    /// <summary>Moves the clock forward and fires every timer that falls due, in due-time order.</summary>
    /// <param name="delta">The span to advance by; zero fires the timers that are already due.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="delta"/> is negative or moves the clock past the maximum time.</exception>
    /// <exception cref="InvalidOperationException">Called from inside a timer callback of this clock.</exception>
    public void Advance(TimeSpan delta)
    {
        if (delta < TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(delta), delta, "A test clock only moves forward.");
        }

        long target;
        lock (_gate)
        {
            target = AddSaturated(_nowTicks, delta.Ticks);
            if (target - _nowTicks != delta.Ticks)
            {
                throw new ArgumentOutOfRangeException(nameof(delta), delta, "The advanced time would pass the maximum DateTimeOffset.");
            }
        }

        MoveTo(target, nameof(delta));
    }

    /// <summary>Moves the clock to a later time and fires every timer that falls due on the way.</summary>
    /// <param name="value">The new UTC time; it must not be earlier than the current time.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is earlier than the current time.</exception>
    /// <exception cref="InvalidOperationException">Called from inside a timer callback of this clock.</exception>
    public void SetUtcNow(DateTimeOffset value)
    {
        MoveTo(value.UtcTicks, nameof(value));
    }

    /// <inheritdoc />
    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        ArgumentNullException.ThrowIfNull(callback);
        long dueMs = ToMilliseconds(dueTime, nameof(dueTime));
        long periodMs = ToMilliseconds(period, nameof(period));

        var timer = new ClockTimer(this, callback, state);
        lock (_gate)
        {
            timer.Arm(dueTime, dueMs, period, periodMs);
        }

        return timer;
    }

    private static long ToMilliseconds(TimeSpan value, string name)
    {
        // The validation of System.Threading.Timer: -1 ms is "infinite", otherwise 0 to 4,294,967,294 ms.
        long ms = (long)value.TotalMilliseconds;
        if (ms < -1 || ms > MaxMilliseconds)
        {
            throw new ArgumentOutOfRangeException(name, value, "The value must be Timeout.InfiniteTimeSpan or between zero and 4294967294 milliseconds.");
        }

        return ms;
    }

    private static long AddSaturated(long ticks, long delta)
    {
        long max = DateTimeOffset.MaxValue.UtcTicks;
        return delta > max - ticks ? max : ticks + delta;
    }

    private void MoveTo(long target, string parameterName)
    {
        lock (_gate)
        {
            if (_advanceDepth > 0 && _advancingThreadId == Environment.CurrentManagedThreadId)
            {
                throw new InvalidOperationException("A timer callback must not advance the clock that fires it.");
            }
        }

        // One advancing call at a time; the callbacks run outside _gate so they can create and change timers.
        lock (_advanceGate)
        {
            lock (_gate)
            {
                if (target < _nowTicks)
                {
                    throw new ArgumentOutOfRangeException(parameterName, "A test clock only moves forward.");
                }

                _advanceDepth = 1;
                _advancingThreadId = Environment.CurrentManagedThreadId;
            }

            try
            {
                while (true)
                {
                    ClockTimer? due;
                    lock (_gate)
                    {
                        due = TakeNextDue(target);
                        if (due is null)
                        {
                            _nowTicks = target;
                            return;
                        }
                    }

                    due.Fire();
                }
            }
            finally
            {
                lock (_gate)
                {
                    _advanceDepth = 0;
                }
            }
        }
    }

    /// <summary>Picks the earliest timer due at or before <paramref name="target"/>, moves the clock to its due time and re-arms or removes it.</summary>
    private ClockTimer? TakeNextDue(long target)
    {
        ClockTimer? best = null;
        foreach (ClockTimer timer in _timers)
        {
            if (timer.DueTicks > target)
            {
                continue;
            }

            if (best is null || timer.DueTicks < best.DueTicks || (timer.DueTicks == best.DueTicks && timer.Sequence < best.Sequence))
            {
                best = timer;
            }
        }

        if (best is null)
        {
            return null;
        }

        if (best.DueTicks > _nowTicks)
        {
            _nowTicks = best.DueTicks;
        }

        best.Reschedule();
        return best;
    }

    private sealed class ClockTimer : ITimer
    {
        private readonly TestClock _clock;
        private readonly TimerCallback _callback;
        private readonly object? _state;
        private long _periodTicks;
        private bool _disposed;

        public ClockTimer(TestClock clock, TimerCallback callback, object? state)
        {
            _clock = clock;
            _callback = callback;
            _state = state;
        }

        public long DueTicks { get; private set; }

        public long Sequence { get; private set; }

        public bool Change(TimeSpan dueTime, TimeSpan period)
        {
            long dueMs = ToMilliseconds(dueTime, nameof(dueTime));
            long periodMs = ToMilliseconds(period, nameof(period));
            lock (_clock._gate)
            {
                if (_disposed)
                {
                    return false;
                }

                Arm(dueTime, dueMs, period, periodMs);
                return true;
            }
        }

        public void Dispose()
        {
            lock (_clock._gate)
            {
                _disposed = true;
                _clock._timers.Remove(this);
            }
        }

        public ValueTask DisposeAsync()
        {
            Dispose();
            return ValueTask.CompletedTask;
        }

        /// <summary>Arms the timer; the caller holds the clock gate.</summary>
        public void Arm(TimeSpan dueTime, long dueMs, TimeSpan period, long periodMs)
        {
            _clock._timers.Remove(this);
            if (dueMs < 0)
            {
                // Infinite due time: disabled until the next Change.
                return;
            }

            // A period of zero or infinite means a one-shot timer.
            _periodTicks = periodMs > 0 ? period.Ticks : 0;
            DueTicks = AddSaturated(_clock._nowTicks, dueTime.Ticks);
            Sequence = _clock._nextSequence++;
            _clock._timers.Add(this);
        }

        /// <summary>Re-arms a periodic timer for its next period or removes a one-shot; the caller holds the clock gate.</summary>
        public void Reschedule()
        {
            if (_periodTicks > 0)
            {
                DueTicks = AddSaturated(DueTicks, _periodTicks);
                Sequence = _clock._nextSequence++;
            }
            else
            {
                _clock._timers.Remove(this);
            }
        }

        public void Fire()
        {
            _callback(_state);
        }
    }
}
