// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace PowerSharp.Agents.Stores.FileSystem;

/// <summary>The threads of a data root, each in a file of its workspace whose name is the digest of the ID.</summary>
internal sealed class FileSystemThreadStore(StoreAccess access) : IThreadStore
{
    private const string Extension = ".json";

    public ValueTask<IReadOnlyList<ThreadInfo>> ListAsync(Principal principal, string workspaceId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(principal);
        ArgumentNullException.ThrowIfNull(workspaceId);
        return access.RunAsync<IReadOnlyList<ThreadInfo>>(
            async () =>
            {
                if (access.FindWorkspace(principal, workspaceId) is not { } directory)
                {
                    return [];
                }

                var threads = new List<ThreadInfo>();
                string folder = StoreLayout.Threads(directory);
                foreach (string name in access.Files.ListFiles(folder))
                {
                    if (!name.EndsWith(Extension, StringComparison.Ordinal))
                    {
                        continue;
                    }

                    string path = Path.Combine(folder, name);
                    if (await access.ReadAsync(path, StoreJsonContext.Default.ThreadFileInfo, cancellationToken).ConfigureAwait(false) is { } file)
                    {
                        threads.Add(Check(file.Thread, directory, workspaceId, path));
                    }
                }

                return threads;
            },
            cancellationToken);
    }

    public ValueTask<string?> FindWorkspaceAsync(Principal principal, string threadId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(principal);
        ArgumentNullException.ThrowIfNull(threadId);
        return access.RunAsync(
            () =>
            {
                if (HostText.IsName(threadId))
                {
                    string workspaces = access.Layout.Workspaces(principal);
                    foreach (string id in access.Files.ListDirectories(workspaces))
                    {
                        if (EntityId.Is(id, EntityKind.Workspace) && access.Files.FileExists(StoreLayout.Thread(Path.Combine(workspaces, id), threadId)))
                        {
                            return ValueTask.FromResult<string?>(id);
                        }
                    }
                }

                return ValueTask.FromResult<string?>(null);
            },
            cancellationToken);
    }

    public ValueTask<AgentThread?> GetAsync(Principal principal, string workspaceId, string threadId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(principal);
        ArgumentNullException.ThrowIfNull(workspaceId);
        ArgumentNullException.ThrowIfNull(threadId);
        return access.RunAsync(
            async () =>
            {
                if (!HostText.IsName(threadId) || access.FindWorkspace(principal, workspaceId) is not { } directory)
                {
                    return null;
                }

                string path = StoreLayout.Thread(directory, threadId);
                ThreadFile? file = await access.ReadAsync(path, StoreJsonContext.Default.ThreadFile, cancellationToken).ConfigureAwait(false);
                return file is null ? null : new AgentThread(Check(file.Thread, directory, workspaceId, path), file.Messages);
            },
            cancellationToken);
    }

    public async ValueTask SaveAsync(Principal principal, AgentThread thread, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(principal);
        ArgumentNullException.ThrowIfNull(thread);
        if (!HostText.IsName(thread.Info.Id))
        {
            throw new ArgumentException("The ID of the thread is not valid.", nameof(thread));
        }

        _ = await access.RunAsync(
            async () =>
            {
                if (access.FindWorkspace(principal, thread.Info.WorkspaceId) is not { } directory)
                {
                    throw HostErrors.NotFound();
                }

                access.Files.CreateDirectory(StoreLayout.Threads(directory));
                await access.ReplaceAsync(
                    StoreLayout.Thread(directory, thread.Info.Id),
                    new ThreadFile(StoreAccess.SchemaVersion, thread.Info, thread.Messages),
                    StoreJsonContext.Default.ThreadFile,
                    cancellationToken).ConfigureAwait(false);
                return true;
            },
            cancellationToken).ConfigureAwait(false);
    }

    public ValueTask<bool> DeleteAsync(Principal principal, string workspaceId, string threadId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(principal);
        ArgumentNullException.ThrowIfNull(workspaceId);
        ArgumentNullException.ThrowIfNull(threadId);
        return access.RunAsync(
            () =>
            {
                if (!HostText.IsName(threadId) || access.FindWorkspace(principal, workspaceId) is not { } directory || !access.Files.FileExists(StoreLayout.Thread(directory, threadId)))
                {
                    return ValueTask.FromResult(false);
                }

                access.Files.DeleteFile(StoreLayout.Thread(directory, threadId));
                return ValueTask.FromResult(true);
            },
            cancellationToken);
    }

    public async ValueTask DeleteWorkspaceAsync(Principal principal, string workspaceId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(principal);
        ArgumentNullException.ThrowIfNull(workspaceId);
        _ = await access.RunAsync(
            () =>
            {
                if (access.FindWorkspace(principal, workspaceId) is { } directory && access.Files.DirectoryExists(StoreLayout.Threads(directory)))
                {
                    AtomicFile.DeleteDirectory(access.Files, StoreLayout.Threads(directory));
                }

                return ValueTask.FromResult(true);
            },
            cancellationToken).ConfigureAwait(false);
    }

    // A file that was copied to another name or another workspace is not taken for a thread of that name.
    private static ThreadInfo Check(ThreadInfo thread, string directory, string workspaceId, string path)
    {
        return thread.WorkspaceId == workspaceId && HostText.IsName(thread.Id) && StoreLayout.Thread(directory, thread.Id) == path ? thread : throw StoreAccess.Damaged();
    }
}
