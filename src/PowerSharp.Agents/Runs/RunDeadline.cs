// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;

namespace PowerSharp.Agents;

/// <summary>
/// Stops a run when the sign-in is over under which it works (decision D-149). Whoever comes with a later one can prolong it. While the run waits for a person nothing is done
/// under the sign-in, so it does not end then; the answer brings its own.
/// </summary>
/// <param name="until">When the sign-in ends, or <see langword="null"/> when it does not.</param>
/// <param name="clock">The clock.</param>
/// <param name="stop">Stops the run.</param>
internal sealed class RunDeadline(DateTimeOffset? until, TimeProvider clock, Action stop) : IDisposable
{
    // A timer takes no more than 49 days. One that comes too early looks at the clock and waits again.
    private static readonly TimeSpan s_longest = TimeSpan.FromDays(24);

    private readonly Lock _lock = new();
    private DateTimeOffset? _until = until;
    private ITimer? _timer;
    private bool _isWorking;

    /// <summary>Notes that the run works from now on.</summary>
    internal void Start()
    {
        Change(isWorking: true);
    }

    /// <summary>Notes that the run waits for a person, or has ended.</summary>
    internal void Pause()
    {
        Change(isWorking: false);
    }

    /// <summary>Lets the run work longer. An end before the present one changes nothing.</summary>
    /// <param name="until">The new end, or <see langword="null"/> for none.</param>
    internal void Extend(DateTimeOffset? until)
    {
        lock (_lock)
        {
            if (_until is { } present && (until is null || until > present))
            {
                _until = until;
                _ = IsOver();
            }
        }
    }

    public void Dispose()
    {
        Pause();
    }

    private void Change(bool isWorking)
    {
        bool isOver;
        lock (_lock)
        {
            _isWorking = isWorking;
            isOver = IsOver();
        }

        if (isOver)
        {
            stop();
        }
    }

    // A timer that fires while another takes its place finds that there is time left, or that the run does not work.
    private void Look()
    {
        bool isOver;
        lock (_lock)
        {
            isOver = IsOver();
        }

        if (isOver)
        {
            stop();
        }
    }

    // Looks at the clock, and sets the timer to the next look when there is one.
    private bool IsOver()
    {
        _timer?.Dispose();
        _timer = null;
        if (!_isWorking || _until is not { } end)
        {
            return false;
        }

        TimeSpan left = end - clock.GetUtcNow();
        if (left <= TimeSpan.Zero)
        {
            return true;
        }

        _timer = clock.CreateTimer(static state => ((RunDeadline)state!).Look(), this, left < s_longest ? left : s_longest, Timeout.InfiniteTimeSpan);
        return false;
    }
}
