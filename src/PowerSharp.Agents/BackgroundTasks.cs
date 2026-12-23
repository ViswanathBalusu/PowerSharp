// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace PowerSharp.Agents;

/// <summary>The work that timers start. Nobody waits for it but the end of the host, which must not come before the end of a save.</summary>
internal sealed class BackgroundTasks
{
    private readonly Lock _lock = new();
    private readonly HashSet<Task> _tasks = [];
    private bool _closed;

    /// <summary>Starts work that reports its failures itself. After <see cref="CloseAsync"/> it does nothing.</summary>
    internal void Start(Func<Task> work)
    {
        lock (_lock)
        {
            if (_closed)
            {
                return;
            }

            var task = Task.Run(work);
            _ = _tasks.Add(task);
            _ = task.ContinueWith(Remove, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
        }
    }

    internal Task CloseAsync()
    {
        lock (_lock)
        {
            _closed = true;
        }

        return WhenIdleAsync();
    }

    /// <summary>Waits until no work is left.</summary>
    internal async Task WhenIdleAsync()
    {
        while (true)
        {
            Task[] tasks;
            lock (_lock)
            {
                if (_tasks.Count == 0)
                {
                    return;
                }

                tasks = [.. _tasks];
            }

            await Task.WhenAll(tasks).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }
    }

    private void Remove(Task task)
    {
        lock (_lock)
        {
            _ = _tasks.Remove(task);
        }
    }
}
