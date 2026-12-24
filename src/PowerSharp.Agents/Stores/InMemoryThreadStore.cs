// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace PowerSharp.Agents;

/// <summary>Keeps threads in memory. It is the default of <see cref="AgentHostOptions.ThreadStore"/>.</summary>
public sealed class InMemoryThreadStore : IThreadStore
{
    private readonly Lock _lock = new();
    private readonly Dictionary<(string Principal, string WorkspaceId, string Id), AgentThread> _threads = [];

    /// <inheritdoc/>
    public ValueTask<IReadOnlyList<ThreadInfo>> ListAsync(Principal principal, string workspaceId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(principal);
        ArgumentNullException.ThrowIfNull(workspaceId);
        cancellationToken.ThrowIfCancellationRequested();
        var threads = new List<ThreadInfo>();
        lock (_lock)
        {
            foreach (((string Principal, string WorkspaceId, string Id) key, AgentThread thread) in _threads)
            {
                if (key.Principal == principal.Id && key.WorkspaceId == workspaceId)
                {
                    threads.Add(thread.Info);
                }
            }
        }

        return ValueTask.FromResult<IReadOnlyList<ThreadInfo>>(threads);
    }

    /// <inheritdoc/>
    public ValueTask<string?> FindWorkspaceAsync(Principal principal, string threadId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(principal);
        ArgumentNullException.ThrowIfNull(threadId);
        cancellationToken.ThrowIfCancellationRequested();
        lock (_lock)
        {
            foreach ((string Principal, string WorkspaceId, string Id) key in _threads.Keys)
            {
                if (key.Principal == principal.Id && key.Id == threadId)
                {
                    return ValueTask.FromResult<string?>(key.WorkspaceId);
                }
            }
        }

        return ValueTask.FromResult<string?>(null);
    }

    /// <inheritdoc/>
    public ValueTask<AgentThread?> GetAsync(Principal principal, string workspaceId, string threadId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(principal);
        ArgumentNullException.ThrowIfNull(workspaceId);
        ArgumentNullException.ThrowIfNull(threadId);
        cancellationToken.ThrowIfCancellationRequested();
        lock (_lock)
        {
            return ValueTask.FromResult(_threads.GetValueOrDefault((principal.Id, workspaceId, threadId)));
        }
    }

    /// <inheritdoc/>
    public ValueTask SaveAsync(Principal principal, AgentThread thread, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(principal);
        ArgumentNullException.ThrowIfNull(thread);
        cancellationToken.ThrowIfCancellationRequested();

        // A copy: the caller could still hold the list.
        AgentThread kept = thread with { Messages = Array.AsReadOnly<ThreadMessage>([.. thread.Messages]) };
        lock (_lock)
        {
            _threads[(principal.Id, thread.Info.WorkspaceId, thread.Info.Id)] = kept;
        }

        return ValueTask.CompletedTask;
    }

    /// <inheritdoc/>
    public ValueTask<bool> DeleteAsync(Principal principal, string workspaceId, string threadId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(principal);
        ArgumentNullException.ThrowIfNull(workspaceId);
        ArgumentNullException.ThrowIfNull(threadId);
        cancellationToken.ThrowIfCancellationRequested();
        lock (_lock)
        {
            return ValueTask.FromResult(_threads.Remove((principal.Id, workspaceId, threadId)));
        }
    }

    /// <inheritdoc/>
    public ValueTask DeleteWorkspaceAsync(Principal principal, string workspaceId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(principal);
        ArgumentNullException.ThrowIfNull(workspaceId);
        cancellationToken.ThrowIfCancellationRequested();
        lock (_lock)
        {
            foreach ((string Principal, string WorkspaceId, string Id) key in new List<(string Principal, string WorkspaceId, string Id)>(_threads.Keys))
            {
                if (key.Principal == principal.Id && key.WorkspaceId == workspaceId)
                {
                    _ = _threads.Remove(key);
                }
            }
        }

        return ValueTask.CompletedTask;
    }
}
