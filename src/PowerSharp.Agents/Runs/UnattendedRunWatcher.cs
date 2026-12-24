// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;

namespace PowerSharp.Agents;

/// <summary>
/// Stops a run that nobody has listened to for a time (FR-AGT-104). A run through a door that allows it goes on when its reader is gone, so that the reader can come back; without
/// this, it would go on for somebody who never does.
/// </summary>
/// <param name="limit">How long a run goes on alone.</param>
/// <param name="clock">The clock.</param>
/// <param name="stop">Stops the run.</param>
/// <remarks>While the run waits for a person the time does not count: the question has a limit of its own.</remarks>
internal sealed class UnattendedRunWatcher(TimeSpan limit, TimeProvider clock, Action stop)
{
    private readonly Lock _lock = new();
    private ITimer? _timer;

    /// <summary>Notes whether somebody has to be there and is not.</summary>
    /// <param name="isAlone">Whether the run works and nobody listens. The time begins with the first call that says so.</param>
    internal void Update(bool isAlone)
    {
        lock (_lock)
        {
            if (!isAlone)
            {
                _timer?.Dispose();
                _timer = null;
            }
            else if (_timer is null)
            {
                // The timer is its own mark: one that fires while it is being replaced finds another one here.
                var mark = new Mark(this);
                mark.Timer = _timer = clock.CreateTimer(static state => ((Mark)state!).Fire(), mark, limit, Timeout.InfiniteTimeSpan);
            }
        }
    }

    private sealed class Mark(UnattendedRunWatcher owner)
    {
        internal ITimer? Timer { get; set; }

        internal void Fire()
        {
            lock (owner._lock)
            {
                if (Timer is null || !ReferenceEquals(Timer, owner._timer))
                {
                    return;
                }
            }

            owner.Stop();
        }
    }

    private void Stop()
    {
        stop();
    }
}
