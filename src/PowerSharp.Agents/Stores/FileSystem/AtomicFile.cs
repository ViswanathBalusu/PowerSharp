// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace PowerSharp.Agents.Stores.FileSystem;

/// <summary>
/// Writes files that are complete or not there (FR-AGT-026): the content goes to a temporary file in the directory of the target, is flushed to the disk, and the
/// temporary file takes the name of the target. What a process leaves behind when it ends in between is found by its name and deleted at the next start.
/// </summary>
internal static class AtomicFile
{
    /// <summary>The end of the names of files that are being written.</summary>
    internal const string TemporaryFile = ".tmp";

    /// <summary>The end of the names of directories that are being filled.</summary>
    internal const string NewDirectory = ".new";

    /// <summary>The end of the names of directories that are being deleted.</summary>
    internal const string DeletedDirectory = ".deleted";

    private static long s_counter;

    internal static async ValueTask WriteAsync(IStoreFiles files, string path, Func<Stream, CancellationToken, ValueTask> write, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        string temporary = Aside(path, TemporaryFile);
        try
        {
            await WriteNewAsync(files, temporary, write, cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            files.MoveFile(temporary, path);
        }
        catch
        {
            DeleteQuietly(files, temporary);
            throw;
        }
    }

    /// <summary>Writes a file into a directory that nobody sees yet.</summary>
    internal static async ValueTask WriteNewAsync(IStoreFiles files, string path, Func<Stream, CancellationToken, ValueTask> write, CancellationToken cancellationToken)
    {
        Stream file = files.CreateFile(path);
        await using (file.ConfigureAwait(false))
        {
            await write(file, cancellationToken).ConfigureAwait(false);
            files.FlushToDisk(file);
        }
    }

    /// <summary>Fills a directory under another name and then gives it its own.</summary>
    internal static async ValueTask WriteDirectoryAsync(IStoreFiles files, string path, Func<string, ValueTask> fill, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        string temporary = Aside(path, NewDirectory);
        try
        {
            files.CreateDirectory(temporary);
            await fill(temporary).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            files.MoveDirectory(temporary, path);
        }
        catch
        {
            DeleteDirectoryQuietly(files, temporary);
            throw;
        }
    }

    /// <summary>Makes a directory disappear in one step, and then deletes it.</summary>
    internal static void DeleteDirectory(IStoreFiles files, string path)
    {
        string aside = Aside(path, DeletedDirectory);
        files.MoveDirectory(path, aside);
        DeleteDirectoryQuietly(files, aside);
    }

    /// <summary>As <see cref="DeleteDirectory"/>, for a caller who has to know that nothing is left.</summary>
    internal static void DeleteDirectoryOrFail(IStoreFiles files, string path)
    {
        string aside = Aside(path, DeletedDirectory);
        files.MoveDirectory(path, aside);
        files.DeleteDirectory(aside);
    }

    /// <summary>Deletes what an earlier process left behind in a directory.</summary>
    internal static void Clean(IStoreFiles files, string directory)
    {
        foreach (string name in files.ListFiles(directory))
        {
            if (name.EndsWith(TemporaryFile, StringComparison.Ordinal))
            {
                files.DeleteFile(Path.Combine(directory, name));
            }
        }

        foreach (string name in files.ListDirectories(directory))
        {
            if (name.EndsWith(NewDirectory, StringComparison.Ordinal) || name.EndsWith(DeletedDirectory, StringComparison.Ordinal))
            {
                files.DeleteDirectory(Path.Combine(directory, name));
            }
        }
    }

    // The counter is enough: one process works on a data root, and it starts by deleting what is left over.
    private static string Aside(string path, string end)
    {
        return path + "." + Interlocked.Increment(ref s_counter).ToString(CultureInfo.InvariantCulture) + end;
    }

    private static void DeleteQuietly(IStoreFiles files, string path)
    {
        try
        {
            files.DeleteFile(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The next start deletes it. What the caller has to hear of is the failure before this one.
        }
    }

    private static void DeleteDirectoryQuietly(IStoreFiles files, string path)
    {
        try
        {
            if (files.DirectoryExists(path))
            {
                files.DeleteDirectory(path);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // As above.
        }
    }
}
