// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Mcp.Auth;
using PowerSharp.Mcp.Hosting;

namespace PowerSharp.Mcp.Server;

/// <summary>
/// The tasks of the MCP Tasks extension (FR-AIS-117): a long call answers with a task at once, and the client asks for the result later. A task belongs to
/// the principal that started it, its ID cannot be guessed, and it is forgotten, with its result, when its time to live is over.
/// </summary>
internal sealed class TaskManager(TimeProvider clock, Action<Exception> unexpected) : IDisposable
{
    /// <summary>The number of tasks, running or done, that a principal can have. A further call runs the usual way.</summary>
    internal const int MaxTasks = 32;

    internal static readonly TimeSpan TimeToLive = TimeSpan.FromMinutes(30);

    private static readonly TimeSpan s_pollInterval = TimeSpan.FromSeconds(1);

    private readonly Lock _lock = new();
    private readonly Dictionary<string, Entry> _entries = new(StringComparer.Ordinal);
    private bool _disposed;

    /// <summary>Gets the number of tasks that are remembered.</summary>
    internal int Count
    {
        get
        {
            lock (_lock)
            {
                return _entries.Count;
            }
        }
    }

    public void Dispose()
    {
        Entry[] entries;
        lock (_lock)
        {
            _disposed = true;
            entries = [.. _entries.Values];
            _entries.Clear();
        }

        foreach (Entry entry in entries)
        {
            entry.Drop();
        }
    }

    /// <summary>Starts a task, unless the principal has too many.</summary>
    /// <param name="principal">The owner.</param>
    /// <param name="work">The call.</param>
    /// <param name="group">What the tool does, which decides who may stop it.</param>
    /// <returns>The task, which can be asked for from now on, or <see langword="null"/>.</returns>
    internal McpTask? TryStart(string principal, Func<CancellationToken, Task<McpToolResult>> work, ToolGroup group = ToolGroup.Write)
    {
        DateTimeOffset now = clock.GetUtcNow();
        var entry = new Entry(principal, group, new McpTask("task-" + RandomNumberGenerator.GetHexString(32, lowercase: true), McpTaskStatus.Working, now, now, TimeToLive, s_pollInterval));
        lock (_lock)
        {
            if (_disposed || _entries.Values.Count(item => item.Principal == principal) >= MaxTasks)
            {
                entry.Drop();
                return null;
            }

            _entries.Add(entry.Task.Id, entry);
        }

        McpTask started = entry.Task;
        entry.Timer = clock.CreateTimer(_ => Forget(started.Id), null, TimeToLive, Timeout.InfiniteTimeSpan);
        _ = RunAsync(entry, work);
        return started;
    }

    /// <summary>Finds a task of a principal. That of another one is as unknown as one that never was.</summary>
    /// <exception cref="McpFailureException">There is no such task.</exception>
    internal McpTask Get(string principal, string id)
    {
        lock (_lock)
        {
            return Find(principal, id).Task;
        }
    }

    /// <inheritdoc cref="Get"/>
    internal void Cancel(string principal, string id)
    {
        Entry entry;
        lock (_lock)
        {
            entry = Find(principal, id);
        }

        entry.Cancel();
    }

    /// <summary>Gets what the tool of a task does, or <see langword="null"/> when the principal has no such task.</summary>
    internal ToolGroup? GroupOf(string principal, string id)
    {
        lock (_lock)
        {
            return _entries.TryGetValue(id, out Entry? entry) && entry.Principal == principal ? entry.Group : null;
        }
    }

    private Entry Find(string principal, string id)
    {
        return _entries.TryGetValue(id, out Entry? entry) && entry.Principal == principal
            ? entry
            : throw new McpFailureException(McpFailureKind.InvalidParameters, "Unknown task.");
    }

    private async Task RunAsync(Entry entry, Func<CancellationToken, Task<McpToolResult>> work)
    {
        McpTask done;
        try
        {
            CancellationToken stop = entry.Stop;
            McpToolResult result = await Task.Run(() => work(stop), stop).ConfigureAwait(false);
            done = entry.Task with { Status = McpTaskStatus.Completed, Result = result };
        }
        catch (OperationCanceledException)
        {
            done = entry.Task with { Status = McpTaskStatus.Cancelled };
        }
        catch (McpFailureException failure)
        {
            done = entry.Task with { Status = McpTaskStatus.Failed, Failure = failure };
        }
        catch (Exception exception)
        {
            unexpected(exception);
            done = entry.Task with { Status = McpTaskStatus.Failed };
        }

        lock (_lock)
        {
            entry.Task = done with { UpdatedAt = clock.GetUtcNow() };
        }
    }

    private void Forget(string id)
    {
        Entry? entry;
        lock (_lock)
        {
            _ = _entries.Remove(id, out entry);
        }

        entry?.Drop();
    }

    [SuppressMessage("Reliability", "CA1001:Types that own disposable fields should be disposable", Justification = "The source has no timer and no wait handle, and the work may look at its token after the task is forgotten.")]
    private sealed class Entry(string principal, ToolGroup group, McpTask task)
    {
        private readonly CancellationTokenSource _stop = new();

        internal string Principal { get; } = principal;

        internal ToolGroup Group { get; } = group;

        /// <summary>Gets or sets the state, under the lock of the manager once the task is known.</summary>
        internal McpTask Task { get; set; } = task;

        internal ITimer? Timer { get; set; }

        internal CancellationToken Stop => _stop.Token;

        internal void Cancel()
        {
            _stop.Cancel();
        }

        internal void Drop()
        {
            // The source has no timer, so there is nothing to dispose, and the work may still look at its token.
            Timer?.Dispose();
            _stop.Cancel();
        }
    }
}
