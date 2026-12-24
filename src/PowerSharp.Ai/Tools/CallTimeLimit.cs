// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Ai;

/// <summary>
/// The time that one tool call may work: <see cref="ResourceLimits.MaxDuration"/> of the session (FR-DIA-132). The clock stands while a person is asked for approval, because that
/// time is not the work of the tool.
/// </summary>
internal sealed class CallTimeLimit : IDisposable
{
    private readonly Lock _lock = new();
    private readonly CancellationTokenSource _source;
    private readonly CancellationToken _caller;
    private readonly TimeProvider _clock;
    private readonly TimeSpan _limit;
    private readonly ITimer _timer;
    private TimeSpan _left;
    private long _started;
    private int _pauses;
    private bool _isOver;

    internal CallTimeLimit(TimeSpan limit, TimeProvider clock, CancellationToken caller)
    {
        _limit = limit;
        _left = limit;
        _clock = clock;
        _caller = caller;
        _source = CancellationTokenSource.CreateLinkedTokenSource(caller);
        _started = clock.GetTimestamp();
        _timer = clock.CreateTimer(static state => ((CallTimeLimit)state!).End(), this, limit, Timeout.InfiniteTimeSpan);
    }

    /// <summary>Gets the token of the call: it is cancelled by the caller, or when the time is over.</summary>
    internal CancellationToken Token => _source.Token;

    /// <summary>Gets a value indicating whether the time is over and the caller did not cancel.</summary>
    internal bool IsOver
    {
        get
        {
            lock (_lock)
            {
                return _isOver && !_caller.IsCancellationRequested;
            }
        }
    }

    /// <summary>Makes the clock stand until <see cref="Resume"/>.</summary>
    internal void Pause()
    {
        lock (_lock)
        {
            if (_pauses++ == 0)
            {
                _ = _timer.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
                TimeSpan left = _left - _clock.GetElapsedTime(_started);
                _left = left > TimeSpan.Zero ? left : TimeSpan.Zero;
            }
        }
    }

    /// <summary>Lets the clock go on.</summary>
    internal void Resume()
    {
        lock (_lock)
        {
            if (--_pauses == 0)
            {
                _started = _clock.GetTimestamp();
                _ = _timer.Change(_left, Timeout.InfiniteTimeSpan);
            }
        }
    }

    /// <summary>Returns the answer of a call whose time is over.</summary>
    internal ToolError ToError()
    {
        long configured = (long)_limit.TotalMilliseconds;
        OpError error = ResourceOperationErrors.OfLimit(LimitIds.MaxDuration, configured, configured, 0, null, null);
        return new ToolError(error.Code, error.Message) { Expected = error.Expected, Found = error.Found, Hint = error.Hint };
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        _timer.Dispose();
        lock (_lock)
        {
            _isOver = false;
            _source.Dispose();
        }
    }

    private void End()
    {
        lock (_lock)
        {
            // A timer that fires while the clock is stopped, or that comes late, ends nothing.
            if (_pauses > 0)
            {
                return;
            }

            _isOver = true;
        }

        try
        {
            _source.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // The call ended in the same moment.
        }
    }
}
