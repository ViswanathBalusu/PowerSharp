// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace PowerSharp.Agents.Stores.FileSystem;

/// <summary>The uploads and the artifacts of a data root, each in a directory with its content and what is known about it.</summary>
internal sealed class FileSystemArtifactStore(StoreAccess access) : IArtifactStore
{
    public ValueTask<IReadOnlyList<StoredFile>> ListAsync(Principal principal, string workspaceId, StoredFileKind kind, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(principal);
        ArgumentNullException.ThrowIfNull(workspaceId);
        return access.RunAsync<IReadOnlyList<StoredFile>>(
            async () =>
            {
                if (access.FindWorkspace(principal, workspaceId) is not { } directory)
                {
                    return [];
                }

                var files = new List<StoredFile>();
                foreach (string id in access.Files.ListDirectories(StoreLayout.Files(directory, kind)))
                {
                    if (EntityId.Is(id, StoreLayout.EntityOf(kind)) && await ReadAsync(directory, id, cancellationToken).ConfigureAwait(false) is { } file)
                    {
                        files.Add(file);
                    }
                }

                return files;
            },
            cancellationToken);
    }

    public ValueTask<StoredFile?> GetAsync(Principal principal, string workspaceId, string fileId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(principal);
        ArgumentNullException.ThrowIfNull(workspaceId);
        ArgumentNullException.ThrowIfNull(fileId);
        return access.RunAsync(
            () => StoreLayout.IsFileId(fileId) && access.FindWorkspace(principal, workspaceId) is { } directory
                ? ReadAsync(directory, fileId, cancellationToken)
                : ValueTask.FromResult<StoredFile?>(null),
            cancellationToken);
    }

    public ValueTask<Stream?> OpenAsync(Principal principal, string workspaceId, string fileId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(principal);
        ArgumentNullException.ThrowIfNull(workspaceId);
        ArgumentNullException.ThrowIfNull(fileId);
        return access.RunAsync(
            () => ValueTask.FromResult(
                StoreLayout.IsFileId(fileId) && access.FindWorkspace(principal, workspaceId) is { } directory
                    ? access.TryOpen(Path.Combine(StoreLayout.FileDirectory(directory, fileId), StoreLayout.ContentFile))
                    : null),
            cancellationToken);
    }

    public ValueTask<StoredFile> CreateAsync(
        Principal principal, string workspaceId, StoredFile file, Func<Stream, CancellationToken, ValueTask> write, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(principal);
        ArgumentNullException.ThrowIfNull(workspaceId);
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(write);
        if (!EntityId.Is(file.Id, StoreLayout.EntityOf(file.Kind)))
        {
            throw new ArgumentException("The ID of the file does not fit its kind.", nameof(file));
        }

        return access.RunAsync(
            async () =>
            {
                if (access.FindWorkspace(principal, workspaceId) is not { } workspace)
                {
                    throw HostErrors.NotFound();
                }

                StoredFile stored = file;
                access.Files.CreateDirectory(StoreLayout.Files(workspace, file.Kind));
                await AtomicFile.WriteDirectoryAsync(
                    access.Files,
                    StoreLayout.FileDirectory(workspace, file.Id),
                    async directory =>
                    {
                        await AtomicFile.WriteNewAsync(
                            access.Files,
                            Path.Combine(directory, StoreLayout.ContentFile),
                            async (stream, token) =>
                            {
                                var hashing = new HashingStream(stream);
                                await using (hashing.ConfigureAwait(false))
                                {
                                    await write(hashing, token).ConfigureAwait(false);
                                    stored = hashing.Complete(file);
                                }
                            },
                            cancellationToken).ConfigureAwait(false);
                        await AtomicFile.WriteNewAsync(
                            access.Files,
                            Path.Combine(directory, StoreLayout.MetaFile),
                            StoreAccess.Writer(new StoredFileFile(StoreAccess.SchemaVersion, stored), StoreJsonContext.Default.StoredFileFile),
                            cancellationToken).ConfigureAwait(false);
                    },
                    cancellationToken).ConfigureAwait(false);
                return stored;
            },
            cancellationToken);
    }

    public ValueTask<bool> DeleteAsync(Principal principal, string workspaceId, string fileId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(principal);
        ArgumentNullException.ThrowIfNull(workspaceId);
        ArgumentNullException.ThrowIfNull(fileId);
        return access.RunAsync(
            () =>
            {
                if (!StoreLayout.IsFileId(fileId)
                    || access.FindWorkspace(principal, workspaceId) is not { } workspace
                    || !access.Files.DirectoryExists(StoreLayout.FileDirectory(workspace, fileId)))
                {
                    return ValueTask.FromResult(false);
                }

                AtomicFile.DeleteDirectory(access.Files, StoreLayout.FileDirectory(workspace, fileId));
                return ValueTask.FromResult(true);
            },
            cancellationToken);
    }

    public async ValueTask DeleteArtifactsBeforeAsync(DateTimeOffset time, CancellationToken cancellationToken)
    {
        _ = await access.RunAsync(
            async () =>
            {
                foreach (string principal in access.Files.ListDirectories(access.Layout.Principals))
                {
                    string workspaces = StoreLayout.WorkspacesOf(Path.Combine(access.Layout.Principals, principal));
                    foreach (string workspace in access.Files.ListDirectories(workspaces).Where(static id => EntityId.Is(id, EntityKind.Workspace)))
                    {
                        await DeleteBeforeAsync(Path.Combine(workspaces, workspace), time, cancellationToken).ConfigureAwait(false);
                    }
                }

                return true;
            },
            cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask DeleteWorkspaceAsync(Principal principal, string workspaceId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(principal);
        ArgumentNullException.ThrowIfNull(workspaceId);
        _ = await access.RunAsync(
            () =>
            {
                if (access.FindWorkspace(principal, workspaceId) is { } workspace)
                {
                    foreach (StoredFileKind kind in Enum.GetValues<StoredFileKind>())
                    {
                        if (access.Files.DirectoryExists(StoreLayout.Files(workspace, kind)))
                        {
                            AtomicFile.DeleteDirectory(access.Files, StoreLayout.Files(workspace, kind));
                        }
                    }
                }

                return ValueTask.FromResult(true);
            },
            cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask DeleteBeforeAsync(string workspace, DateTimeOffset time, CancellationToken cancellationToken)
    {
        foreach (string id in access.Files.ListDirectories(StoreLayout.Files(workspace, StoredFileKind.Artifact)).Where(static id => EntityId.Is(id, EntityKind.Artifact)))
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                if (await ReadAsync(workspace, id, cancellationToken).ConfigureAwait(false) is { } file && file.CreatedAt < time)
                {
                    AtomicFile.DeleteDirectory(access.Files, StoreLayout.FileDirectory(workspace, id));
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException or AgentHostException)
            {
                // One damaged file, or one that goes away in this moment with its workspace, does not keep the others.
            }
        }
    }

    private async ValueTask<StoredFile?> ReadAsync(string workspace, string fileId, CancellationToken cancellationToken)
    {
        string directory = StoreLayout.FileDirectory(workspace, fileId);
        StoredFileFile? file = await access.ReadAsync(
            Path.Combine(directory, StoreLayout.MetaFile), StoreJsonContext.Default.StoredFileFile, cancellationToken).ConfigureAwait(false);
        return file is null || file.File.Id == fileId ? file?.File : throw StoreAccess.Damaged();
    }
}
