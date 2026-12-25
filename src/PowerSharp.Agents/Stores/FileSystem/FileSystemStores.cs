// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using PowerSharp.Agents.Stores.FileSystem;

namespace PowerSharp.Agents;

/// <summary>
/// The stores of a host in a directory of the file system, the data root (spec 41 sections 5.7 and 6.8). One process at a time can use a data root: opening it a
/// second time fails (FR-AGT-031).
/// </summary>
/// <remarks>
/// <para>
/// Every file is written under another name, flushed to the disk and then renamed, so that a process that ends at any point leaves the last complete state. A path
/// is made only of IDs of the host and of SHA-256 digests, never of a title, the name of a file, the ID of a thread or the name of a person.
/// </para>
/// <para>
/// Directories and files are made for the owner of the process only. Their content is not encrypted: put the data root on an encrypted volume when that is needed.
/// </para>
/// <para>Dispose the host before the stores.</para>
/// </remarks>
/// <example>
/// <code>
/// using var stores = FileSystemStores.Open(dataRoot);
/// var options = new AgentHostOptions
/// {
///     ChatClientFactory = run => chatClient,
///     WorkspaceStore = stores.Workspaces,
///     ThreadStore = stores.Threads,
///     ArtifactStore = stores.Artifacts,
/// };
/// </code>
/// </example>
public sealed class FileSystemStores : IDisposable
{
    private readonly StoreAccess _access;
    private readonly DataRootLock _lock;

    private FileSystemStores(StoreAccess access, DataRootLock rootLock)
    {
        _access = access;
        _lock = rootLock;
        Workspaces = new FileSystemWorkspaceStore(access);
        Threads = new FileSystemThreadStore(access);
        Artifacts = new FileSystemArtifactStore(access);
    }

    /// <summary>Gets the store of the workspaces.</summary>
    public IWorkspaceStore Workspaces { get; }

    /// <summary>Gets the store of the threads. It keeps the threads of workspaces of <see cref="Workspaces"/> only.</summary>
    public IThreadStore Threads { get; }

    /// <summary>Gets the store of uploads and artifacts. It keeps the files of workspaces of <see cref="Workspaces"/> only.</summary>
    public IArtifactStore Artifacts { get; }

    /// <summary>Locks a data root, deletes what a process that ended in the middle of a write left behind, and opens the stores.</summary>
    /// <param name="dataRoot">The directory. It is created when it does not exist. It must come from the configuration of the server, never from a request.</param>
    /// <returns>The stores.</returns>
    /// <exception cref="ArgumentException"><paramref name="dataRoot"/> is empty.</exception>
    /// <exception cref="AgentHostException">Another host uses the data root, or it cannot be read and written (<c>PSA4114</c>).</exception>
    public static FileSystemStores Open(string dataRoot)
    {
        return Open(dataRoot, StoreFiles.Instance);
    }

    /// <summary>Ends the use of the stores and unlocks the data root.</summary>
    public void Dispose()
    {
        _access.Close();
        _lock.Dispose();
    }

    internal static FileSystemStores Open(string dataRoot, IStoreFiles files)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(dataRoot);
        var layout = new StoreLayout(Path.GetFullPath(dataRoot));
        DataRootLock? rootLock = null;
        try
        {
            files.CreateDirectory(Path.GetFullPath(dataRoot));
            rootLock = DataRootLock.Take(layout.Lock);
            files.CreateDirectory(layout.Principals);
            Clean(files, layout);
            return new FileSystemStores(new StoreAccess(layout, files), rootLock);
        }
        catch (Exception exception)
        {
            rootLock?.Dispose();
            if (exception is IOException or UnauthorizedAccessException)
            {
                throw HostErrors.Store(cause: exception);
            }

            throw;
        }
    }

    // Only names that a write or a deletion gives are touched. A workspace without its record is not one of them: it is reported when it is used, and never deleted.
    private static void Clean(IStoreFiles files, StoreLayout layout)
    {
        AtomicFile.Clean(files, layout.Principals);
        foreach (string principal in files.ListDirectories(layout.Principals))
        {
            string directory = Path.Combine(layout.Principals, principal);
            AtomicFile.Clean(files, directory);
            string workspaces = StoreLayout.WorkspacesOf(directory);
            AtomicFile.Clean(files, workspaces);
            foreach (string id in files.ListDirectories(workspaces))
            {
                if (EntityId.Is(id, EntityKind.Workspace))
                {
                    string workspace = Path.Combine(workspaces, id);
                    AtomicFile.Clean(files, workspace);
                    AtomicFile.Clean(files, StoreLayout.Threads(workspace));
                    AtomicFile.Clean(files, StoreLayout.Files(workspace, StoredFileKind.Upload));
                    AtomicFile.Clean(files, StoreLayout.Files(workspace, StoredFileKind.Artifact));
                    FileSystemWorkspaceStore.CleanSnapshots(files, workspace);
                }
            }
        }
    }
}
