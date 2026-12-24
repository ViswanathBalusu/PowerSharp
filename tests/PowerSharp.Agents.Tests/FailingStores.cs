// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Agents.Tests;

/// <summary>A store of files that keeps nothing.</summary>
internal sealed class FailingArtifactStore : IArtifactStore
{
    private readonly InMemoryArtifactStore _inner = new();

    public ValueTask<StoredFile> CreateAsync(
        Principal principal, string workspaceId, StoredFile file, Func<Stream, CancellationToken, ValueTask> write, CancellationToken cancellationToken)
    {
        throw new InvalidOperationException("The disk /srv/data is full.");
    }

    public ValueTask<bool> DeleteAsync(Principal principal, string workspaceId, string fileId, CancellationToken cancellationToken)
    {
        return _inner.DeleteAsync(principal, workspaceId, fileId, cancellationToken);
    }

    public ValueTask DeleteWorkspaceAsync(Principal principal, string workspaceId, CancellationToken cancellationToken)
    {
        return _inner.DeleteWorkspaceAsync(principal, workspaceId, cancellationToken);
    }

    public ValueTask DeleteArtifactsBeforeAsync(DateTimeOffset time, CancellationToken cancellationToken)
    {
        return _inner.DeleteArtifactsBeforeAsync(time, cancellationToken);
    }

    public ValueTask<StoredFile?> GetAsync(Principal principal, string workspaceId, string fileId, CancellationToken cancellationToken)
    {
        return _inner.GetAsync(principal, workspaceId, fileId, cancellationToken);
    }

    public ValueTask<IReadOnlyList<StoredFile>> ListAsync(Principal principal, string workspaceId, StoredFileKind kind, CancellationToken cancellationToken)
    {
        return _inner.ListAsync(principal, workspaceId, kind, cancellationToken);
    }

    public ValueTask<Stream?> OpenAsync(Principal principal, string workspaceId, string fileId, CancellationToken cancellationToken)
    {
        return _inner.OpenAsync(principal, workspaceId, fileId, cancellationToken);
    }
}

/// <summary>A store of workspaces that can be told to refuse updates or to give a deck that is none.</summary>
internal sealed class SwitchableWorkspaceStore : IWorkspaceStore
{
    private readonly InMemoryWorkspaceStore _inner = new();
    private int _updates;

    internal bool RefusesUpdates { get; set; }

    /// <summary>Gets or sets whether the log of the changes cannot be written.</summary>
    internal bool RefusesLog { get; set; }

    internal byte[]? Deck { get; set; }

    internal int DeckReads { get; private set; }

    /// <summary>Gets the number of updates that were asked for.</summary>
    internal int Updates => Volatile.Read(ref _updates);

    public ValueTask CreateAsync(
        Principal principal, WorkspaceRecord workspace, Func<Stream, CancellationToken, ValueTask> writeDeck, CancellationToken cancellationToken)
    {
        return _inner.CreateAsync(principal, workspace, writeDeck, cancellationToken);
    }

    public ValueTask<bool> DeleteAsync(Principal principal, string workspaceId, CancellationToken cancellationToken)
    {
        return _inner.DeleteAsync(principal, workspaceId, cancellationToken);
    }

    public ValueTask<WorkspaceRecord?> GetAsync(Principal principal, string workspaceId, CancellationToken cancellationToken)
    {
        return _inner.GetAsync(principal, workspaceId, cancellationToken);
    }

    public ValueTask<IReadOnlyList<string>> ListAsync(Principal principal, CancellationToken cancellationToken)
    {
        return _inner.ListAsync(principal, cancellationToken);
    }

    public ValueTask<Stream?> OpenDeckAsync(Principal principal, string workspaceId, CancellationToken cancellationToken)
    {
        DeckReads++;
        return Deck is null ? _inner.OpenDeckAsync(principal, workspaceId, cancellationToken) : ValueTask.FromResult<Stream?>(new MemoryStream(Deck));
    }

    public ValueTask<Stream?> OpenLogAsync(Principal principal, string workspaceId, CancellationToken cancellationToken)
    {
        return _inner.OpenLogAsync(principal, workspaceId, cancellationToken);
    }

    public ValueTask<bool> WriteLogAsync(
        Principal principal, string workspaceId, Func<Stream, CancellationToken, ValueTask> writeLog, CancellationToken cancellationToken)
    {
        return RefusesLog ? throw new IOException("The disk /srv/data is full.") : _inner.WriteLogAsync(principal, workspaceId, writeLog, cancellationToken);
    }

    /// <summary>Gets or sets whether snapshots cannot be written.</summary>
    internal bool RefusesSnapshots { get; set; }

    public ValueTask<IReadOnlyList<WorkspaceSnapshot>> ListSnapshotsAsync(Principal principal, string workspaceId, CancellationToken cancellationToken)
    {
        return _inner.ListSnapshotsAsync(principal, workspaceId, cancellationToken);
    }

    public ValueTask<Stream?> OpenSnapshotAsync(Principal principal, string workspaceId, int number, CancellationToken cancellationToken)
    {
        return _inner.OpenSnapshotAsync(principal, workspaceId, number, cancellationToken);
    }

    public ValueTask<bool> WriteSnapshotAsync(
        Principal principal, string workspaceId, WorkspaceSnapshot snapshot, Func<Stream, CancellationToken, ValueTask> writeDeck, CancellationToken cancellationToken)
    {
        return RefusesSnapshots
            ? throw new IOException("The disk /srv/data is full.")
            : _inner.WriteSnapshotAsync(principal, workspaceId, snapshot, writeDeck, cancellationToken);
    }

    public ValueTask<bool> DeleteSnapshotAsync(Principal principal, string workspaceId, int number, CancellationToken cancellationToken)
    {
        return _inner.DeleteSnapshotAsync(principal, workspaceId, number, cancellationToken);
    }

    public ValueTask<bool> UpdateAsync(
        Principal principal, WorkspaceRecord workspace, Func<Stream, CancellationToken, ValueTask>? writeDeck, CancellationToken cancellationToken)
    {
        _ = Interlocked.Increment(ref _updates);
        return RefusesUpdates
            ? throw new IOException("The disk /srv/data is full.")
            : _inner.UpdateAsync(principal, workspace, writeDeck, cancellationToken);
    }
}
