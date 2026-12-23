// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO;
using System.Threading;
using PowerSharp.Primitives.IO;

namespace PowerSharp.Primitives.Operations;

/// <summary>
/// The temporary files that one operation created and must delete when it ends (spec 05 section 6.7, FR-DIA-193): spooled sources,
/// blobs that were spilled during the operation, and the temporary file of an atomic save (section 6.8).
/// </summary>
/// <remarks>
/// <para>
/// The registry owns the files that are registered with it. <see cref="DeleteAll"/> deletes them, in the reverse order of their
/// registration, and never throws: a file that cannot be deleted is reported in the returned list, so the cleanup of an operation
/// that failed does not replace the failure with a secondary exception. A file that the operation hands on to its result, for
/// example the spill file of a blob store that outlives the operation, is released with <see cref="Detach"/> first, and is then no
/// longer the registry's business.
/// </para>
/// <para>
/// <see cref="Create"/> makes the files, with names that depend only on the given prefix and on a counter, never on a random
/// value or the clock (spec 05 section 6.8 step 1): <c>prefix.000001.tmp</c>, <c>prefix.000002.tmp</c> and so on. A name that is
/// taken in the directory, by another operation or process, is skipped, because the file is opened with
/// <see cref="FileMode.CreateNew"/> and so never overwrites or follows an existing file. On Unix the file is created readable and
/// writable by its owner only.
/// </para>
/// <para>
/// The registry is thread-safe. After <see cref="DeleteAll"/> it is closed: <see cref="Create"/> throws
/// <see cref="ObjectDisposedException"/>, and <see cref="Register"/> deletes the file at once, so a worker that races with the
/// cleanup leaves nothing behind. The library never starts a process or uses the network to manage these files, and it creates them
/// only where the operation's options allow temporary files (<c>AllowTemporaryFiles</c>, spec 01 section 6.5); that decision is
/// the caller's, not the registry's.
/// </para>
/// </remarks>
public sealed class TemporaryFileRegistry
{
    /// <summary>The name prefix that <see cref="Create"/> uses when no prefix is given.</summary>
    public const string DefaultNamePrefix = "powersharp";

    private const int MaxNameAttempts = 10_000;

    // How many names may be refused because Windows still deletes the file of that name, before the refusal counts as missing rights.
    private const int MaxPendingDeletes = 8;

    private static readonly StringComparison s_pathComparison = TemporaryDirectoryDefaults.PathComparison;

    private readonly Lock _gate = new();
    private readonly List<string> _paths = [];
    private readonly Action<string> _deleteFile;
    private long _counter;
    private bool _closed;

    /// <summary>Initializes an empty registry.</summary>
    /// <param name="directory">
    /// The directory in which <see cref="Create"/> makes files when it is not given one, or <see langword="null"/> for the temporary
    /// directory of the system (<see cref="Path.GetTempPath"/>), read now. The directory is not created.
    /// </param>
    /// <exception cref="ArgumentException"><paramref name="directory"/> is empty or contains only white space.</exception>
    public TemporaryFileRegistry(string? directory = null)
        : this(directory, DeleteFileIfPresent)
    {
    }

    /// <summary>Initializes an empty registry that deletes through a given action; tests use it to simulate files that cannot be deleted.</summary>
    internal TemporaryFileRegistry(string? directory, Action<string> deleteFile)
    {
        ArgumentNullException.ThrowIfNull(deleteFile);
        if (directory is not null)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        }

        Directory = Path.GetFullPath(directory ?? Path.GetTempPath());
        _deleteFile = deleteFile;
    }

    /// <summary>Gets the directory in which <see cref="Create"/> makes files by default, as a full path.</summary>
    public string Directory { get; }

    /// <summary>Gets the number of files that are registered.</summary>
    public int Count
    {
        get
        {
            lock (_gate)
            {
                return _paths.Count;
            }
        }
    }

    /// <summary>Gets a value indicating whether <see cref="DeleteAll"/> ran, after which the registry takes no more files.</summary>
    public bool IsClosed
    {
        get
        {
            lock (_gate)
            {
                return _closed;
            }
        }
    }

    /// <summary>
    /// Gets a hook for deletion failures that no caller can receive: a file registered after the registry was closed that could not
    /// be deleted at once. The operation scope sets it so that such a failure is recorded like the other cleanup failures.
    /// </summary>
    internal Action<Exception>? LateFailureHandler { get; set; }

    /// <summary>Lists the registered files in the order of their registration.</summary>
    /// <returns>A snapshot of the full paths.</returns>
    public IReadOnlyList<string> GetPaths()
    {
        lock (_gate)
        {
            return [.. _paths];
        }
    }

    /// <summary>Tells whether a file is registered.</summary>
    /// <param name="path">The path of the file; relative paths are resolved against the current directory.</param>
    /// <returns><see langword="true"/> when the registry owns the file.</returns>
    /// <exception cref="ArgumentException"><paramref name="path"/> is <see langword="null"/>, empty or not a valid path.</exception>
    public bool Contains(string path)
    {
        string full = ResolvePath(path);
        lock (_gate)
        {
            return IndexOf(full) >= 0;
        }
    }

    /// <summary>
    /// Takes ownership of a file: the registry deletes it with the others. The file need not exist yet, so a caller can register a
    /// name before it writes the file and leaves nothing behind if it fails in between. Registering a file twice has no further effect.
    /// </summary>
    /// <param name="path">The path of the file; relative paths are resolved against the current directory.</param>
    /// <returns>The full path under which the file is registered.</returns>
    /// <exception cref="ArgumentException"><paramref name="path"/> is <see langword="null"/>, empty or not a valid path.</exception>
    /// <remarks>On a closed registry the file is deleted at once, and a failure of that is passed to the operation scope's cleanup record.</remarks>
    public string Register(string path)
    {
        string full = ResolvePath(path);
        lock (_gate)
        {
            if (!_closed)
            {
                if (IndexOf(full) < 0)
                {
                    _paths.Add(full);
                }

                return full;
            }
        }

        DeleteLate(full);
        return full;
    }

    /// <summary>
    /// Creates a new, empty temporary file, opens it for reading and writing and registers it. The name is
    /// <c>namePrefix.NNNNNN.tmp</c> with the next free counter value, which makes it deterministic (spec 05 section 6.8).
    /// </summary>
    /// <param name="namePrefix">
    /// The start of the file name, for example the name of the file that is saved or <see cref="DefaultNamePrefix"/>. It must be a plain
    /// file name part: no directory separators and no characters that are invalid in file names.
    /// </param>
    /// <param name="directory">The directory of the file, or <see langword="null"/> for <see cref="Directory"/>. It must exist.</param>
    /// <param name="options">Further options of the stream, such as <see cref="FileOptions.Asynchronous"/>.</param>
    /// <returns>The open stream; its <see cref="FileStream.Name"/> is the full path. Closing the stream does not delete the file.</returns>
    /// <exception cref="ArgumentException"><paramref name="namePrefix"/> is not a plain name or <paramref name="directory"/> is empty.</exception>
    /// <exception cref="ObjectDisposedException">The registry was closed by <see cref="DeleteAll"/>; no file is created.</exception>
    /// <exception cref="IOException">The directory does not exist, the file cannot be created, or no free name was found.</exception>
    /// <exception cref="UnauthorizedAccessException">The directory does not allow the file to be created.</exception>
    public FileStream Create(string namePrefix = DefaultNamePrefix, string? directory = null, FileOptions options = FileOptions.None)
    {
        ValidateNamePrefix(namePrefix);
        if (directory is not null)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        }

        string targetDirectory = directory is null ? Directory : Path.GetFullPath(directory);
        int refused = 0;
        for (int attempt = 0; attempt < MaxNameAttempts; attempt++)
        {
            long number;
            lock (_gate)
            {
                ObjectDisposedException.ThrowIf(_closed, this);
                number = ++_counter;
            }

            string path = Path.Combine(
                targetDirectory,
                string.Create(CultureInfo.InvariantCulture, $"{namePrefix}.{number:D6}.tmp"));
            var streamOptions = new FileStreamOptions
            {
                Mode = FileMode.CreateNew,
                Access = FileAccess.ReadWrite,
                Share = FileShare.Read,
                Options = options,
            };
            TemporaryDirectoryDefaults.RestrictToOwner(streamOptions);

            FileStream stream;
            try
            {
                stream = new FileStream(path, streamOptions);
            }
            catch (IOException exception) when (IsNameTaken(exception) || File.Exists(path))
            {
                // The name is taken by a file that is not ours; the next counter value tries another. The error itself decides: its owner,
                // often another process, may have deleted the file by now.
                continue;
            }
            catch (UnauthorizedAccessException) when (++refused <= MaxPendingDeletes)
            {
                // The file of that name is being deleted: Windows refuses the name until its last handle is closed. Elsewhere, and for a
                // directory without the right to write, the next names are refused as well, and the exception leaves after a few of them.
                continue;
            }

            bool registered = false;
            try
            {
                lock (_gate)
                {
                    ObjectDisposedException.ThrowIf(_closed, this);
                    _paths.Add(path);
                    registered = true;
                }

                return stream;
            }
            finally
            {
                if (!registered)
                {
                    // The registry closed while the file was being created: nobody would delete it, so do it here.
                    stream.Dispose();
                    DeleteLate(path);
                }
            }
        }

        throw new IOException("No free temporary file name was found in the directory.");
    }

    // ERROR_FILE_EXISTS and ERROR_ALREADY_EXISTS of Windows, EEXIST of Unix, which .NET reports in HResult.
    private static bool IsNameTaken(IOException exception)
    {
        return exception.HResult is unchecked((int)0x80070050) or unchecked((int)0x800700B7) or 17;
    }

    /// <summary>
    /// Releases a file from the registry without deleting it: the caller, usually the result of the operation, owns it from now on.
    /// </summary>
    /// <param name="path">The path of the file; relative paths are resolved against the current directory.</param>
    /// <returns><see langword="true"/> when the file was registered; <see langword="false"/> when it was not, or was already deleted.</returns>
    /// <exception cref="ArgumentException"><paramref name="path"/> is <see langword="null"/>, empty or not a valid path.</exception>
    public bool Detach(string path)
    {
        string full = ResolvePath(path);
        lock (_gate)
        {
            int index = IndexOf(full);
            if (index < 0)
            {
                return false;
            }

            _paths.RemoveAt(index);
            return true;
        }
    }

    /// <summary>Releases every registered file without deleting it, as <see cref="Detach"/> does for one.</summary>
    /// <returns>The full paths that were registered, in the order of their registration.</returns>
    public IReadOnlyList<string> DetachAll()
    {
        lock (_gate)
        {
            string[] detached = [.. _paths];
            _paths.Clear();
            return detached;
        }
    }

    /// <summary>
    /// Deletes one registered file now and forgets it, for a file that the operation does not need any longer. A file that is not
    /// registered is left alone.
    /// </summary>
    /// <param name="path">The path of the file; relative paths are resolved against the current directory.</param>
    /// <returns><see langword="true"/> when the file was registered and is deleted (or was already gone).</returns>
    /// <exception cref="ArgumentException"><paramref name="path"/> is <see langword="null"/>, empty or not a valid path.</exception>
    /// <exception cref="IOException">The file could not be deleted, for example because another process holds it open; it stays registered.</exception>
    /// <exception cref="UnauthorizedAccessException">The file could not be deleted for lack of permission; it stays registered.</exception>
    public bool Delete(string path)
    {
        string full = ResolvePath(path);
        lock (_gate)
        {
            if (IndexOf(full) < 0)
            {
                return false;
            }
        }

        _deleteFile(full);
        lock (_gate)
        {
            int index = IndexOf(full);
            if (index >= 0)
            {
                _paths.RemoveAt(index);
            }
        }

        return true;
    }

    /// <summary>
    /// Deletes every registered file, newest first, and closes the registry. It never throws: the cleanup after a failed or
    /// cancelled operation must not hide the failure (spec 05 section 6.7). Calling it again does nothing.
    /// </summary>
    /// <returns>The exceptions of the files that could not be deleted, in the order of the attempts; empty when all were deleted.</returns>
    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Cleanup never throws; every failure is returned to the caller.")]
    public IReadOnlyList<Exception> DeleteAll()
    {
        string[] paths;
        lock (_gate)
        {
            _closed = true;
            paths = [.. _paths];
            _paths.Clear();
        }

        List<Exception>? failures = null;
        for (int i = paths.Length - 1; i >= 0; i--)
        {
            try
            {
                _deleteFile(paths[i]);
            }
            catch (Exception exception)
            {
                (failures ??= []).Add(exception);
            }
        }

        return failures ?? (IReadOnlyList<Exception>)[];
    }

    private static void DeleteFileIfPresent(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (DirectoryNotFoundException)
        {
            // The directory is gone, and so is the file.
        }
    }

    private static string ResolvePath(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        return Path.GetFullPath(path);
    }

    private static void ValidateNamePrefix(string namePrefix)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(namePrefix);
        if (namePrefix.AsSpan().IndexOfAny(Path.GetInvalidFileNameChars()) >= 0
            || namePrefix is "." or "..")
        {
            throw new ArgumentException("The prefix must be a plain file name part without directory separators.", nameof(namePrefix));
        }
    }

    private int IndexOf(string fullPath)
    {
        for (int i = 0; i < _paths.Count; i++)
        {
            if (string.Equals(_paths[i], fullPath, s_pathComparison))
            {
                return i;
            }
        }

        return -1;
    }

    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A late file cannot be reported to its registrant; the failure goes to the cleanup record.")]
    private void DeleteLate(string path)
    {
        try
        {
            _deleteFile(path);
        }
        catch (Exception exception)
        {
            LateFailureHandler?.Invoke(exception);
        }
    }
}
