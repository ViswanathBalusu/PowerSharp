// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace PowerSharp.Agents;

/// <summary>Keeps workspaces in memory, for tests and for hosts whose decks may end with the process. It is the default of <see cref="AgentHostOptions.WorkspaceStore"/>.</summary>
public sealed partial class InMemoryWorkspaceStore : IWorkspaceStore
{
    private readonly Lock _lock = new();
    private readonly Dictionary<(string Principal, string Id), Entry> _workspaces = [];

    /// <inheritdoc/>
    public ValueTask<IReadOnlyList<string>> ListAsync(Principal principal, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(principal);
        cancellationToken.ThrowIfCancellationRequested();
        var ids = new List<string>();
        lock (_lock)
        {
            foreach ((string owner, string id) in _workspaces.Keys)
            {
                if (owner == principal.Id)
                {
                    ids.Add(id);
                }
            }
        }

        return ValueTask.FromResult<IReadOnlyList<string>>(ids);
    }

    /// <inheritdoc/>
    public ValueTask<WorkspaceRecord?> GetAsync(Principal principal, string workspaceId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return ValueTask.FromResult(Find(principal, workspaceId)?.Workspace);
    }

    /// <inheritdoc/>
    public ValueTask<Stream?> OpenDeckAsync(Principal principal, string workspaceId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return ValueTask.FromResult(Find(principal, workspaceId)?.Deck.OpenRead());
    }

    /// <inheritdoc/>
    public async ValueTask CreateAsync(
        Principal principal, WorkspaceRecord workspace, Func<Stream, CancellationToken, ValueTask> writeDeck, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(principal);
        ArgumentNullException.ThrowIfNull(workspace);
        ArgumentNullException.ThrowIfNull(writeDeck);
        ChunkedContent deck = await ChunkedContent.CreateAsync(writeDeck, cancellationToken).ConfigureAwait(false);
        lock (_lock)
        {
            if (!_workspaces.TryAdd((principal.Id, workspace.Id), new Entry(workspace, deck, null)))
            {
                throw HostErrors.Store("The new ID is in use.");
            }
        }
    }

    /// <inheritdoc/>
    public async ValueTask<bool> UpdateAsync(
        Principal principal, WorkspaceRecord workspace, Func<Stream, CancellationToken, ValueTask>? writeDeck, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(workspace);
        cancellationToken.ThrowIfCancellationRequested();
        if (Find(principal, workspace.Id) is null)
        {
            return false;
        }

        ChunkedContent? deck = writeDeck is null ? null : await ChunkedContent.CreateAsync(writeDeck, cancellationToken).ConfigureAwait(false);
        lock (_lock)
        {
            if (!_workspaces.TryGetValue((principal.Id, workspace.Id), out Entry? entry))
            {
                return false;
            }

            _workspaces[(principal.Id, workspace.Id)] = entry with { Workspace = workspace, Deck = deck ?? entry.Deck };
            return true;
        }
    }

    /// <inheritdoc/>
    public ValueTask<Stream?> OpenLogAsync(Principal principal, string workspaceId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return ValueTask.FromResult(Find(principal, workspaceId)?.Log?.OpenRead());
    }

    /// <inheritdoc/>
    public async ValueTask<bool> WriteLogAsync(
        Principal principal, string workspaceId, Func<Stream, CancellationToken, ValueTask> writeLog, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(writeLog);
        cancellationToken.ThrowIfCancellationRequested();
        if (Find(principal, workspaceId) is null)
        {
            return false;
        }

        ChunkedContent log = await ChunkedContent.CreateAsync(writeLog, cancellationToken).ConfigureAwait(false);
        lock (_lock)
        {
            if (!_workspaces.TryGetValue((principal.Id, workspaceId), out Entry? entry))
            {
                return false;
            }

            _workspaces[(principal.Id, workspaceId)] = entry with { Log = log };
            return true;
        }
    }

    /// <inheritdoc/>
    public ValueTask<bool> DeleteAsync(Principal principal, string workspaceId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(principal);
        ArgumentNullException.ThrowIfNull(workspaceId);
        cancellationToken.ThrowIfCancellationRequested();
        lock (_lock)
        {
            return ValueTask.FromResult(_workspaces.Remove((principal.Id, workspaceId)));
        }
    }

    private Entry? Find(Principal principal, string workspaceId)
    {
        ArgumentNullException.ThrowIfNull(principal);
        ArgumentNullException.ThrowIfNull(workspaceId);
        lock (_lock)
        {
            return _workspaces.GetValueOrDefault((principal.Id, workspaceId));
        }
    }

    private sealed record Entry(WorkspaceRecord Workspace, ChunkedContent Deck, ChunkedContent? Log)
    {
        internal IReadOnlyList<SnapshotEntry> Snapshots { get; init; } = [];
    }
}
