// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using System.Threading.Tasks;

namespace PowerSharp.Agents;

/// <summary>Takes workspaces that nobody used for a time out of the memory, after they were saved (FR-AGT-028). They are loaded again on their next use.</summary>
internal sealed class IdleUnloader : IDisposable
{
    private static readonly TimeSpan s_longestPeriod = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan s_shortestPeriod = TimeSpan.FromSeconds(1);

    private readonly WorkspaceLoader _loader;
    private readonly TimeProvider _clock;
    private readonly TimeSpan _idle;
    private readonly ITimer? _timer;
    private int _isRunning;

    internal IdleUnloader(WorkspaceLoader loader, TimeProvider clock, TimeSpan idle, BackgroundTasks tasks)
    {
        _loader = loader;
        _clock = clock;
        _idle = idle;
        if (idle != Timeout.InfiniteTimeSpan)
        {
            var period = TimeSpan.FromTicks(Math.Clamp(idle.Ticks / 4, s_shortestPeriod.Ticks, s_longestPeriod.Ticks));
            _timer = clock.CreateTimer(_ => tasks.Start(RunAsync), null, period, period);
        }
    }

    public void Dispose()
    {
        _timer?.Dispose();
    }

    private async Task RunAsync()
    {
        if (Interlocked.Exchange(ref _isRunning, 1) != 0)
        {
            return;
        }

        try
        {
            foreach (Workspace workspace in _loader.GetAll())
            {
                // One that is in use, or that somebody waits for, is not idle.
                using WorkspaceLock.Holder? holder = IsIdle(workspace) ? workspace.Lock.TryEnterExclusive() : null;
                if (holder is not null && !workspace.IsRetired && IsIdle(workspace))
                {
                    _ = await _loader.TryUnloadAsync(workspace, CancellationToken.None).ConfigureAwait(false);
                }
            }
        }
        finally
        {
            Volatile.Write(ref _isRunning, 0);
        }
    }

    private bool IsIdle(Workspace workspace)
    {
        return workspace.State?.HasSubscribers != true && _clock.GetElapsedTime(workspace.LastUsed) >= _idle;
    }
}
