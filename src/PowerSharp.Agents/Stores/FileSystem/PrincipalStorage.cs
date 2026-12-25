// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using PowerSharp.Agents.Stores.FileSystem;

namespace PowerSharp.Agents;

/// <summary>A file that the stores keep for a principal.</summary>
/// <param name="Path">The path in the data root, with <c>/</c> between its parts.</param>
/// <param name="Bytes">The size, or 0 for a link.</param>
/// <param name="IsLink">Whether it is a link that somebody put there. The stores make none, and nobody looks at where it leads.</param>
public sealed record PrincipalStorageFile(string Path, long Bytes, bool IsLink);

/// <summary>
/// All that <see cref="FileSystemStores"/> keep for one principal, for an operator who has to show or remove it (FR-AGT-369): the workspaces with their decks, logs, snapshots, threads,
/// uploads and exported files, and the file with the ID and the name of the principal. It holds the lock of the data root, so no host works on it meanwhile.
/// </summary>
/// <remarks>
/// It works on the directory of the principal and on nothing else, whatever the files in it say. A link in it is a file of its own: it is listed and deleted, and what it leads to is neither.
/// Copies elsewhere, such as backups and logs, are not known here.
/// </remarks>
public sealed class PrincipalStorage : IDisposable
{
    private readonly IStoreFiles _files;
    private readonly DataRootLock _lock;
    private readonly string _root;
    private readonly string _directory;
    private bool _isClosed;

    private PrincipalStorage(IStoreFiles files, DataRootLock rootLock, string root, string directory)
    {
        _files = files;
        _lock = rootLock;
        _root = root;
        _directory = directory;
    }

    /// <summary>Locks a data root and finds what it has for a principal.</summary>
    /// <param name="dataRoot">The directory that a host uses with <see cref="FileSystemStores.Open(string)"/>. It is not created.</param>
    /// <param name="principal">The principal, of whom only the ID counts.</param>
    /// <returns>The storage, which may be empty.</returns>
    /// <exception cref="ArgumentException"><paramref name="dataRoot"/> is empty.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="principal"/> is <see langword="null"/>.</exception>
    /// <exception cref="AgentHostException">
    /// A host uses the data root, there is none at this place, it cannot be read and written, or a file or link in the place of the principal belongs to somebody else (<c>PSA4114</c>).
    /// </exception>
    public static PrincipalStorage Open(string dataRoot, Principal principal)
    {
        return Open(dataRoot, principal, StoreFiles.Instance);
    }

    /// <summary>Lists every file of the principal, in the order of the paths.</summary>
    /// <returns>The files; none when the principal has nothing here.</returns>
    /// <exception cref="ObjectDisposedException">The storage is closed.</exception>
    /// <exception cref="AgentHostException">A directory cannot be read (<c>PSA4114</c>).</exception>
    public IReadOnlyList<PrincipalStorageFile> ListFiles()
    {
        ObjectDisposedException.ThrowIf(_isClosed, this);
        var found = new List<PrincipalStorageFile>();
        Try(() =>
        {
            if (_files.DirectoryExists(_directory))
            {
                Add(new DirectoryInfo(_directory), found);
            }
        });
        found.Sort(static (a, b) => string.CompareOrdinal(a.Path, b.Path));
        return found.AsReadOnly();
    }

    /// <summary>
    /// Deletes everything that <see cref="ListFiles"/> lists, and the directories. It cannot be undone. The principal is gone from the data root in one step; when a file cannot be deleted after
    /// that, the call fails, and opening the storage or the data root again deletes the rest.
    /// </summary>
    /// <exception cref="ObjectDisposedException">The storage is closed.</exception>
    /// <exception cref="AgentHostException">Something could not be deleted (<c>PSA4114</c>).</exception>
    public void Delete()
    {
        ObjectDisposedException.ThrowIf(_isClosed, this);
        Try(() =>
        {
            if (_files.DirectoryExists(_directory))
            {
                AtomicFile.DeleteDirectoryOrFail(_files, _directory);
            }
        });
    }

    /// <summary>Unlocks the data root.</summary>
    public void Dispose()
    {
        _isClosed = true;
        _lock.Dispose();
    }

    internal static PrincipalStorage Open(string dataRoot, Principal principal, IStoreFiles files)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(dataRoot);
        ArgumentNullException.ThrowIfNull(principal);
        string root = Path.GetFullPath(dataRoot);
        var layout = new StoreLayout(root);
        string directory = layout.PrincipalDirectory(principal);

        // A mistake in the path must not make a data root there.
        if (!files.DirectoryExists(layout.Principals) || IsLink(new DirectoryInfo(layout.Principals)))
        {
            throw HostErrors.Store("There is no data root at this place.");
        }

        var rootLock = DataRootLock.Take(layout.Lock);
        try
        {
            Try(() =>
            {
                AtomicFile.Clean(files, layout.Principals);
                if (files.DirectoryExists(directory) && IsLink(new DirectoryInfo(directory)))
                {
                    throw StoreAccess.Damaged();
                }

                CheckOwner(files, layout.PrincipalFile(principal), principal);
            });
            return new PrincipalStorage(files, rootLock, root, directory);
        }
        catch
        {
            rootLock.Dispose();
            throw;
        }
    }

    // The name of the directory decides whose it is. A file that names somebody else means that the data root was tampered with, and then nothing of it is shown or deleted. One that cannot be read
    // is no reason to keep what is there.
    private static void CheckOwner(IStoreFiles files, string path, Principal principal)
    {
        if (!files.FileExists(path) || IsLink(new FileInfo(path)))
        {
            return;
        }

        PrincipalFile? owner = null;
        try
        {
            using Stream stream = files.OpenRead(path);
            owner = JsonSerializer.Deserialize(stream, StoreJsonContext.Default.PrincipalFile);
        }
        catch (JsonException)
        {
        }

        if (owner is not null && owner.Id != principal.Id)
        {
            throw HostErrors.Store("The directory of this principal names another one. Nothing was changed.");
        }
    }

    private void Add(DirectoryInfo directory, List<PrincipalStorageFile> found)
    {
        foreach (FileSystemInfo item in directory.EnumerateFileSystemInfos("*", new EnumerationOptions { AttributesToSkip = FileAttributes.None, IgnoreInaccessible = false }))
        {
            bool isLink = IsLink(item);
            if (item is DirectoryInfo inner && !isLink)
            {
                Add(inner, found);
                continue;
            }

            found.Add(new PrincipalStorageFile(Path.GetRelativePath(_root, item.FullName).Replace(Path.DirectorySeparatorChar, '/'), isLink ? 0 : ((FileInfo)item).Length, isLink));
        }
    }

    private static bool IsLink(FileSystemInfo item)
    {
        return item.Attributes.HasFlag(FileAttributes.ReparsePoint) || item.LinkTarget is not null;
    }

    private static void Try(Action work)
    {
        try
        {
            work();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw HostErrors.Store(cause: exception);
        }
    }
}
