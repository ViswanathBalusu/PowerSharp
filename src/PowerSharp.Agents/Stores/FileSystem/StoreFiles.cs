// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using PowerSharp.Primitives.IO;

namespace PowerSharp.Agents.Stores.FileSystem;

/// <summary>The files of the platform. Directories and files are made for the owner only (decision D-143); on Windows they inherit the rules of the data root.</summary>
internal sealed class StoreFiles : IStoreFiles
{
    private const int BufferSize = 64 * 1024;

    internal static StoreFiles Instance { get; } = new();

    public bool FileExists(string path)
    {
        return File.Exists(path);
    }

    public bool DirectoryExists(string path)
    {
        return Directory.Exists(path);
    }

    public void CreateDirectory(string path)
    {
        TemporaryDirectoryDefaults.CreateOwnerDirectory(path);
    }

    public Stream CreateFile(string path)
    {
        return new FileStream(path, OwnerOnly(FileMode.CreateNew, FileAccess.Write));
    }

    public void FlushToDisk(Stream file)
    {
        ((FileStream)file).Flush(flushToDisk: true);
    }

    public Stream OpenRead(string path)
    {
        return new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, BufferSize, FileOptions.Asynchronous | FileOptions.SequentialScan);
    }

    public void MoveFile(string source, string target)
    {
        try
        {
            File.Move(source, target, overwrite: true);
        }
        catch (UnauthorizedAccessException) when (File.Exists(target))
        {
            // Windows moves no file over one that somebody still reads, but it replaces such a file. The reader keeps the old content.
            File.Replace(source, target, destinationBackupFileName: null, ignoreMetadataErrors: true);
        }
    }

    public void MoveDirectory(string source, string target)
    {
        Directory.Move(source, target);
    }

    public void DeleteFile(string path)
    {
        File.Delete(path);
    }

    public void DeleteDirectory(string path)
    {
        Directory.Delete(path, recursive: true);
    }

    public IReadOnlyList<string> ListDirectories(string path)
    {
        return Names(path, Directory.EnumerateDirectories);
    }

    public IReadOnlyList<string> ListFiles(string path)
    {
        return Names(path, Directory.EnumerateFiles);
    }

    /// <summary>The options of a file that nobody but the owner can read, and that nobody else opens at the same time.</summary>
    internal static FileStreamOptions OwnerOnly(FileMode mode, FileAccess access)
    {
        var options = new FileStreamOptions { Mode = mode, Access = access, Share = FileShare.None, BufferSize = BufferSize, Options = FileOptions.Asynchronous };
        TemporaryDirectoryDefaults.RestrictToOwner(options);
        return options;
    }

    private static List<string> Names(string path, Func<string, IEnumerable<string>> list)
    {
        var names = new List<string>();
        try
        {
            foreach (string item in list(path))
            {
                names.Add(Path.GetFileName(item));
            }
        }
        catch (DirectoryNotFoundException)
        {
            // Nothing was stored there yet, or it was deleted in the meantime.
        }

        names.Sort(StringComparer.Ordinal);
        return names;
    }
}
