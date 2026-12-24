// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace PowerSharp.Agents;

/// <content>The snapshots (FR-AGT-030).</content>
public sealed partial class InMemoryWorkspaceStore
{
    /// <inheritdoc/>
    public ValueTask<IReadOnlyList<WorkspaceSnapshot>> ListSnapshotsAsync(Principal principal, string workspaceId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return ValueTask.FromResult<IReadOnlyList<WorkspaceSnapshot>>([.. (Find(principal, workspaceId)?.Snapshots ?? []).Select(static item => item.Snapshot)]);
    }

    /// <inheritdoc/>
    public ValueTask<Stream?> OpenSnapshotAsync(Principal principal, string workspaceId, int number, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return ValueTask.FromResult(Find(principal, workspaceId)?.Snapshots.FirstOrDefault(item => item.Snapshot.Number == number)?.Deck.OpenRead());
    }

    /// <inheritdoc/>
    public async ValueTask<bool> WriteSnapshotAsync(
        Principal principal, string workspaceId, WorkspaceSnapshot snapshot, Func<Stream, CancellationToken, ValueTask> writeDeck, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(writeDeck);
        cancellationToken.ThrowIfCancellationRequested();
        if (Find(principal, workspaceId) is null)
        {
            return false;
        }

        ChunkedContent deck = await ChunkedContent.CreateAsync(writeDeck, cancellationToken).ConfigureAwait(false);
        return Change(
            principal,
            workspaceId,
            present => [.. present.Where(item => item.Snapshot.Number != snapshot.Number).Append(new SnapshotEntry(snapshot, deck)).OrderBy(static item => item.Snapshot.Number)]);
    }

    /// <inheritdoc/>
    public ValueTask<bool> DeleteSnapshotAsync(Principal principal, string workspaceId, int number, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(principal);
        ArgumentNullException.ThrowIfNull(workspaceId);
        cancellationToken.ThrowIfCancellationRequested();
        bool isFound = false;
        _ = Change(
            principal,
            workspaceId,
            present =>
            {
                SnapshotEntry[] rest = [.. present.Where(item => item.Snapshot.Number != number)];
                isFound = rest.Length < present.Count;
                return rest;
            });
        return ValueTask.FromResult(isFound);
    }

    private bool Change(Principal principal, string workspaceId, Func<IReadOnlyList<SnapshotEntry>, IReadOnlyList<SnapshotEntry>> change)
    {
        lock (_lock)
        {
            if (!_workspaces.TryGetValue((principal.Id, workspaceId), out Entry? entry))
            {
                return false;
            }

            _workspaces[(principal.Id, workspaceId)] = entry with { Snapshots = change(entry.Snapshots) };
            return true;
        }
    }

    private sealed record SnapshotEntry(WorkspaceSnapshot Snapshot, ChunkedContent Deck);
}
