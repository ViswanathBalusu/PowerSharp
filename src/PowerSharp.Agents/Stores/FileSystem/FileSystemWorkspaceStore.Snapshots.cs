// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace PowerSharp.Agents.Stores.FileSystem;

/// <content>
/// The snapshots (FR-AGT-030): the deck as <c>&lt;n&gt;.pptx</c> and what is known about it as <c>&lt;n&gt;.json</c>. The second file makes the snapshot: it is written after the
/// deck and deleted before it, so that a process that ends in between leaves no snapshot without its deck.
/// </content>
internal sealed partial class FileSystemWorkspaceStore
{
    public ValueTask<IReadOnlyList<WorkspaceSnapshot>> ListSnapshotsAsync(Principal principal, string workspaceId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(principal);
        ArgumentNullException.ThrowIfNull(workspaceId);
        return access.RunAsync(
            async () =>
            {
                if (access.FindWorkspace(principal, workspaceId) is not { } directory)
                {
                    return (IReadOnlyList<WorkspaceSnapshot>)[];
                }

                var snapshots = new List<WorkspaceSnapshot>();
                foreach (int number in access.Files.ListFiles(StoreLayout.Snapshots(directory))
                    .Select(static name => StoreLayout.SnapshotNumber(name, StoreLayout.SnapshotInfoEnd))
                    .OfType<int>()
                    .Order())
                {
                    SnapshotFile? file = await access.ReadAsync(
                        StoreLayout.SnapshotInfo(directory, number), StoreJsonContext.Default.SnapshotFile, cancellationToken).ConfigureAwait(false);
                    if (file is not null)
                    {
                        snapshots.Add(file.Snapshot.Number == number ? file.Snapshot : throw StoreAccess.Damaged());
                    }
                }

                return snapshots;
            },
            cancellationToken);
    }

    public ValueTask<Stream?> OpenSnapshotAsync(Principal principal, string workspaceId, int number, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(principal);
        ArgumentNullException.ThrowIfNull(workspaceId);
        return access.RunAsync(
            () => ValueTask.FromResult(
                number > 0 && access.FindWorkspace(principal, workspaceId) is { } directory && access.Files.FileExists(StoreLayout.SnapshotInfo(directory, number))
                    ? access.TryOpen(StoreLayout.SnapshotDeck(directory, number))
                    : null),
            cancellationToken);
    }

    public ValueTask<bool> WriteSnapshotAsync(
        Principal principal, string workspaceId, WorkspaceSnapshot snapshot, Func<Stream, CancellationToken, ValueTask> writeDeck, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(principal);
        ArgumentNullException.ThrowIfNull(workspaceId);
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(writeDeck);
        ArgumentOutOfRangeException.ThrowIfLessThan(snapshot.Number, 1, nameof(snapshot));
        return access.RunAsync(
            async () =>
            {
                if (access.FindWorkspace(principal, workspaceId) is not { } directory)
                {
                    return false;
                }

                // As for the deck: what a newer version wrote is left as it is.
                _ = await access.CheckVersionAsync(Path.Combine(directory, StoreLayout.WorkspaceFile), cancellationToken).ConfigureAwait(false);
                access.Files.CreateDirectory(StoreLayout.Snapshots(directory));
                await AtomicFile.WriteAsync(access.Files, StoreLayout.SnapshotDeck(directory, snapshot.Number), writeDeck, cancellationToken).ConfigureAwait(false);
                await AtomicFile.WriteAsync(
                    access.Files,
                    StoreLayout.SnapshotInfo(directory, snapshot.Number),
                    StoreAccess.Writer(new SnapshotFile(StoreAccess.SchemaVersion, snapshot), StoreJsonContext.Default.SnapshotFile),
                    cancellationToken).ConfigureAwait(false);
                return true;
            },
            cancellationToken);
    }

    public ValueTask<bool> DeleteSnapshotAsync(Principal principal, string workspaceId, int number, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(principal);
        ArgumentNullException.ThrowIfNull(workspaceId);
        return access.RunAsync(
            () =>
            {
                if (number < 1 || access.FindWorkspace(principal, workspaceId) is not { } directory || !access.Files.FileExists(StoreLayout.SnapshotInfo(directory, number)))
                {
                    return ValueTask.FromResult(false);
                }

                access.Files.DeleteFile(StoreLayout.SnapshotInfo(directory, number));
                access.Files.DeleteFile(StoreLayout.SnapshotDeck(directory, number));
                return ValueTask.FromResult(true);
            },
            cancellationToken);
    }

    /// <summary>Deletes what a process that ended in the middle of a write or of a deletion left behind.</summary>
    internal static void CleanSnapshots(IStoreFiles files, string workspaceDirectory)
    {
        string directory = StoreLayout.Snapshots(workspaceDirectory);
        AtomicFile.Clean(files, directory);
        IReadOnlyList<string> names = files.ListFiles(directory);
        foreach (int number in names.Select(static name => StoreLayout.SnapshotNumber(name, StoreLayout.SnapshotDeckEnd)).OfType<int>())
        {
            if (!files.FileExists(StoreLayout.SnapshotInfo(workspaceDirectory, number)))
            {
                files.DeleteFile(StoreLayout.SnapshotDeck(workspaceDirectory, number));
            }
        }
    }
}
