// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Threading;
using PowerSharp.Primitives.IO;

namespace PowerSharp.Primitives.Blobs;

/// <summary>
/// A temporary file that holds decrypted content (spec 32 section 4.1, FR-SEC-009): it is created only when the policy of a
/// <see cref="BlobStore"/> allows temporary files, it is readable and writable by its owner only where the platform supports that, and
/// it is deleted when it is disposed.
/// </summary>
/// <remarks>
/// <para>
/// The file is created through the registry of the blob store, so it follows the same rules as a spilled blob: it lies in
/// <see cref="BlobStoreOptions.TemporaryDirectory"/> (or the temporary directory of the system), its name is
/// <c>powersharp-secure.NNNNNN.tmp</c> and never depends on the clock or a random value, it never replaces or follows an existing
/// file, it is opened with <see cref="FileOptions.DeleteOnClose"/>, and the store deletes it explicitly when the store is disposed
/// first. On Unix the file is created with the mode 0600; if the process <c>umask</c> or the file system left any other permission bit
/// on it, the mode is set to 0600 again before the file is handed out. On Windows the access rules of the file are replaced, before
/// any content is written, by one rule that allows the current user full control; the file no longer inherits the rules of its
/// directory.
/// </para>
/// <para>
/// The content is not overwritten before the file is deleted: a rewrite gives no guarantee on journaling and flash file systems, so
/// the protections are the access rules, the short life of the file, and a temporary directory that the caller can put on an encrypted
/// or memory-backed volume. Disposing is idempotent and does not throw; a file that cannot be deleted at once stays registered with
/// the store, which deletes it and lists the failure in <see cref="BlobStore.CleanupFailures"/> when it is disposed.
/// </para>
/// <para>
/// Dispose the file before the store. If the store is disposed first, Unix deletes the file at once, but Windows cannot delete a file
/// that is still open: the store lists the failure, and the file is deleted when the file is disposed.
/// </para>
/// </remarks>
public sealed class SecureTempFile : IDisposable
{
    private const string NamePrefix = "powersharp-secure";

    private readonly BlobStore _store;
    private readonly Lock _gate = new();
    private FileStream? _file;

    private SecureTempFile(BlobStore store, FileStream file)
    {
        _store = store;
        _file = file;
        Path = file.Name;
    }

    /// <summary>Gets the full path of the file. It stays readable after the file is disposed and deleted.</summary>
    public string Path { get; }

    /// <summary>Gets a value that tells whether <see cref="Dispose"/> was called, after which the file no longer exists.</summary>
    public bool IsDisposed
    {
        get
        {
            lock (_gate)
            {
                return _file is null;
            }
        }
    }

    /// <summary>
    /// Gets the open stream of the file, which is readable, writable and seekable and starts empty. The file owns it: closing it
    /// deletes the file, and so does <see cref="Dispose"/>.
    /// </summary>
    /// <exception cref="ObjectDisposedException">The file was disposed.</exception>
    public FileStream Stream
    {
        get
        {
            lock (_gate)
            {
                ObjectDisposedException.ThrowIf(_file is null, this);
                return _file;
            }
        }
    }

    /// <summary>
    /// Creates an empty temporary file for decrypted content, if the blob store policy allows temporary files.
    /// </summary>
    /// <param name="store">
    /// The store whose policy decides whether a file may be created (<see cref="BlobStoreOptions.AllowTemporaryFiles"/>), whose
    /// <see cref="BlobStoreOptions.TemporaryDirectory"/> holds the file, and which deletes the file when it is disposed first.
    /// </param>
    /// <param name="expectedBytes">
    /// The size of the content that will be written, used only for the failure that is reported when temporary files are not allowed;
    /// zero when it is not known.
    /// </param>
    /// <returns>The file, open for reading and writing. The caller disposes it.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="store"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="expectedBytes"/> is negative.</exception>
    /// <exception cref="ObjectDisposedException">The store was disposed.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">
    /// The policy of the store does not allow temporary files (PS0511). No file is created.
    /// </exception>
    /// <exception cref="IOException">The file could not be created.</exception>
    /// <exception cref="UnauthorizedAccessException">The directory does not allow the file to be created.</exception>
    public static SecureTempFile Create(BlobStore store, long expectedBytes = 0)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentOutOfRangeException.ThrowIfNegative(expectedBytes);

        store.RequireSpillAllowed(expectedBytes);
        FileStream file = store.CreateTemporaryFile(NamePrefix);
        try
        {
            TemporaryDirectoryDefaults.EnsureOwnerOnly(file);
        }
        catch
        {
            store.DiscardTemporaryFile(file);
            throw;
        }

        return new SecureTempFile(store, file);
    }

    /// <summary>Closes and deletes the file. It does not throw and may be called more than once.</summary>
    public void Dispose()
    {
        FileStream? file;
        lock (_gate)
        {
            file = _file;
            _file = null;
        }

        if (file is not null)
        {
            _store.DiscardTemporaryFile(file);
        }
    }
}
