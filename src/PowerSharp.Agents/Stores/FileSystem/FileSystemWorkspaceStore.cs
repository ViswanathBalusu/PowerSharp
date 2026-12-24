// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace PowerSharp.Agents.Stores.FileSystem;

/// <summary>The workspaces of a data root. A directory is a workspace of a principal when it lies below the directory of that principal; its owner is not looked up anywhere else.</summary>
internal sealed partial class FileSystemWorkspaceStore(StoreAccess access) : IWorkspaceStore
{
    public ValueTask<IReadOnlyList<string>> ListAsync(Principal principal, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(principal);
        return access.RunAsync(
            () =>
            {
                var ids = new List<string>();
                foreach (string name in access.Files.ListDirectories(access.Layout.Workspaces(principal)))
                {
                    if (EntityId.Is(name, EntityKind.Workspace))
                    {
                        ids.Add(name);
                    }
                }

                return ValueTask.FromResult<IReadOnlyList<string>>(ids);
            },
            cancellationToken);
    }

    public ValueTask<WorkspaceRecord?> GetAsync(Principal principal, string workspaceId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(principal);
        ArgumentNullException.ThrowIfNull(workspaceId);
        return access.RunAsync<WorkspaceRecord?>(
            async () =>
            {
                if (access.FindWorkspace(principal, workspaceId) is not { } directory)
                {
                    return null;
                }

                WorkspaceFile? file = await access.ReadAsync(
                    Path.Combine(directory, StoreLayout.WorkspaceFile), StoreJsonContext.Default.WorkspaceFile, cancellationToken).ConfigureAwait(false);
                if (file is null && !access.Files.DirectoryExists(directory))
                {
                    // Deleted in the meantime.
                    return null;
                }

                return file is not null && file.Workspace.Id == workspaceId ? file.Workspace : throw StoreAccess.Damaged();
            },
            cancellationToken);
    }

    public ValueTask<Stream?> OpenDeckAsync(Principal principal, string workspaceId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(principal);
        ArgumentNullException.ThrowIfNull(workspaceId);
        return access.RunAsync(
            () =>
            {
                if (access.FindWorkspace(principal, workspaceId) is not { } directory)
                {
                    return ValueTask.FromResult<Stream?>(null);
                }

                Stream? deck = access.TryOpen(Path.Combine(directory, StoreLayout.DeckFile));
                return deck is not null || !access.Files.DirectoryExists(directory)
                    ? ValueTask.FromResult(deck)
                    : throw HostErrors.Store("The stored deck is missing.");
            },
            cancellationToken);
    }

    public async ValueTask CreateAsync(
        Principal principal, WorkspaceRecord workspace, Func<Stream, CancellationToken, ValueTask> writeDeck, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(principal);
        ArgumentNullException.ThrowIfNull(workspace);
        ArgumentNullException.ThrowIfNull(writeDeck);
        _ = await access.RunAsync(
            async () =>
            {
                await SavePrincipalAsync(principal, cancellationToken).ConfigureAwait(false);
                access.Files.CreateDirectory(access.Layout.Workspaces(principal));
                await AtomicFile.WriteDirectoryAsync(
                    access.Files,
                    access.Layout.Workspace(principal, workspace.Id),
                    async directory =>
                    {
                        await AtomicFile.WriteNewAsync(access.Files, Path.Combine(directory, StoreLayout.DeckFile), writeDeck, cancellationToken).ConfigureAwait(false);
                        await AtomicFile.WriteNewAsync(
                            access.Files, Path.Combine(directory, StoreLayout.WorkspaceFile), Writer(workspace), cancellationToken).ConfigureAwait(false);
                    },
                    cancellationToken).ConfigureAwait(false);
                return true;
            },
            cancellationToken).ConfigureAwait(false);
    }

    /// <remarks>
    /// The deck comes first. When the process ends between the two files, the deck is the new one and the record tells of the save before: both are complete, and
    /// nothing that a person did is lost.
    /// </remarks>
    public ValueTask<bool> UpdateAsync(
        Principal principal, WorkspaceRecord workspace, Func<Stream, CancellationToken, ValueTask>? writeDeck, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(principal);
        ArgumentNullException.ThrowIfNull(workspace);
        return access.RunAsync(
            async () =>
            {
                if (access.FindWorkspace(principal, workspace.Id) is not { } directory)
                {
                    return false;
                }

                // A newer version may keep its deck in another way as well: neither file is touched.
                string record = Path.Combine(directory, StoreLayout.WorkspaceFile);
                _ = await access.CheckVersionAsync(record, cancellationToken).ConfigureAwait(false);
                if (writeDeck is not null)
                {
                    await AtomicFile.WriteAsync(access.Files, Path.Combine(directory, StoreLayout.DeckFile), writeDeck, cancellationToken).ConfigureAwait(false);
                }

                await AtomicFile.WriteAsync(access.Files, record, Writer(workspace), cancellationToken).ConfigureAwait(false);
                return true;
            },
            cancellationToken);
    }

    public ValueTask<Stream?> OpenLogAsync(Principal principal, string workspaceId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(principal);
        ArgumentNullException.ThrowIfNull(workspaceId);
        return access.RunAsync(
            () => ValueTask.FromResult(
                access.FindWorkspace(principal, workspaceId) is { } directory ? access.TryOpen(Path.Combine(directory, StoreLayout.LogFile)) : null),
            cancellationToken);
    }

    public ValueTask<bool> WriteLogAsync(
        Principal principal, string workspaceId, Func<Stream, CancellationToken, ValueTask> writeLog, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(principal);
        ArgumentNullException.ThrowIfNull(workspaceId);
        ArgumentNullException.ThrowIfNull(writeLog);
        return access.RunAsync(
            async () =>
            {
                if (access.FindWorkspace(principal, workspaceId) is not { } directory)
                {
                    return false;
                }

                // As for the deck: what a newer version wrote is left as it is.
                _ = await access.CheckVersionAsync(Path.Combine(directory, StoreLayout.WorkspaceFile), cancellationToken).ConfigureAwait(false);
                await AtomicFile.WriteAsync(access.Files, Path.Combine(directory, StoreLayout.LogFile), writeLog, cancellationToken).ConfigureAwait(false);
                return true;
            },
            cancellationToken);
    }

    public ValueTask<bool> DeleteAsync(Principal principal, string workspaceId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(principal);
        ArgumentNullException.ThrowIfNull(workspaceId);
        return access.RunAsync(
            () =>
            {
                if (access.FindWorkspace(principal, workspaceId) is not { } directory)
                {
                    return ValueTask.FromResult(false);
                }

                AtomicFile.DeleteDirectory(access.Files, directory);
                return ValueTask.FromResult(true);
            },
            cancellationToken);
    }

    private static Func<Stream, CancellationToken, ValueTask> Writer(WorkspaceRecord workspace)
    {
        return StoreAccess.Writer(new WorkspaceFile(StoreAccess.SchemaVersion, workspace), StoreJsonContext.Default.WorkspaceFile);
    }

    // The file tells an operator whose directory it is. Who may use the directory is decided by its name alone; a file that names somebody else means that the data
    // root was tampered with, and nothing is added to it.
    private async ValueTask SavePrincipalAsync(Principal principal, CancellationToken cancellationToken)
    {
        string path = access.Layout.PrincipalFile(principal);
        PrincipalFile? present = await access.ReadAsync(path, StoreJsonContext.Default.PrincipalFile, cancellationToken).ConfigureAwait(false);
        if (present is not null && present.Id != principal.Id)
        {
            throw StoreAccess.Damaged();
        }

        if (present is null || present.DisplayName != principal.DisplayName)
        {
            access.Files.CreateDirectory(access.Layout.PrincipalDirectory(principal));
            await access.ReplaceAsync(
                path,
                new PrincipalFile(StoreAccess.SchemaVersion, principal.Id, principal.DisplayName),
                StoreJsonContext.Default.PrincipalFile,
                cancellationToken).ConfigureAwait(false);
        }
    }
}
