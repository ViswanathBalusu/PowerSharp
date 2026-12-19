// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;

namespace PowerSharp;

/// <summary>
/// The file or stream that a document is loaded from, as the format readers see it (spec 05 section 3.6, FR-DIA-290 to FR-DIA-292,
/// FR-DIA-294). <see cref="SourceOpener"/> makes one from a path or a stream and a <see cref="SourceAccess"/> mode.
/// </summary>
/// <remarks>
/// <para>
/// A reader reads the package through <see cref="OpenRead"/>, which returns a new seekable stream with its own position at every
/// call, and registers the media of the package with <see cref="AddRange(long, long)"/>, so that each of them is read from the source on demand
/// and takes no memory until it is used. Both work until <see cref="Dispose"/>, which the presentation calls when it is disposed
/// (or the loader calls when the load fails); after that they throw <see cref="ObjectDisposedException"/>.
/// </para>
/// <para>
/// What the source holds depends on <see cref="Access"/>, the mode in effect: <see cref="SourceAccess.KeepOpen"/> means the original
/// file (opened with <see cref="FileShare.Read"/>) or the caller's seekable stream is still in use; the other two modes mean the
/// content was copied (to a temporary file of the blob store, or into memory) and <see cref="IsOriginalReleased"/> is
/// <see langword="true"/>. A stream of the caller is never disposed, whatever the mode: <see cref="Dispose"/> only stops using it.
/// </para>
/// <para>
/// While the original is still in use (<see cref="SourceAccess.KeepOpen"/>) the source remembers its length and, for a file, its
/// last-write time, and checks them before it hands out a stream and before each lazy read of a registered range; a change fails the
/// read with <see cref="CorruptDocumentException"/> and PS0553 instead of mixing old and new content (FR-DIA-293, T05.05.03).
/// </para>
/// <para>
/// The source does not own the blob store; the presentation does, because the blobs outlive the load. Disposing the source deletes
/// the temporary copy of the original and gives back the memory it reserved in the store.
/// </para>
/// </remarks>
internal sealed class DocumentSource : IDisposable
{
    private readonly PackageSource _package;
    private readonly SourceGuard? _guard;

    /// <summary>Initializes a source around an opened package source.</summary>
    /// <param name="package">The opened source; this object takes ownership and disposes it.</param>
    /// <param name="store">The blob store that the source was opened with.</param>
    /// <param name="requestedAccess">The mode that the caller asked for.</param>
    /// <param name="fileName">The name of the file without its directory, or <see langword="null"/> for a stream.</param>
    /// <param name="guard">
    /// The guard that detects a change of an original that is still in use (FR-DIA-293), or <see langword="null"/> when the original
    /// was released and nothing can change under the source. The source calls it before every read.
    /// </param>
    internal DocumentSource(PackageSource package, BlobStore store, SourceAccess requestedAccess, string? fileName, SourceGuard? guard = null)
    {
        ArgumentNullException.ThrowIfNull(package);
        ArgumentNullException.ThrowIfNull(store);
        _package = package;
        _guard = guard;
        Blobs = store;
        RequestedAccess = requestedAccess;
        FileName = fileName;
    }

    /// <summary>
    /// Gets the mode in effect: <see cref="SourceAccess.KeepOpen"/> only while the original is still in use. A non-seekable stream that was
    /// requested with <see cref="SourceAccess.KeepOpen"/> reports <see cref="SourceAccess.CopyToTemp"/>, or
    /// <see cref="SourceAccess.LoadIntoMemory"/> when it was spooled into memory (PS0551).
    /// </summary>
    public SourceAccess Access => _package.Access;

    /// <summary>Gets the mode that the caller asked for, which differs from <see cref="Access"/> for a non-seekable stream.</summary>
    public SourceAccess RequestedAccess { get; }

    /// <summary>Gets the size of the document in bytes; for a stream, from its position at the time of the call to its end.</summary>
    public long Length => _package.Length;

    /// <summary>
    /// Gets the name of the file that was opened, without its directory (the directory can hold information that must not reach
    /// diagnostics), or <see langword="null"/> when the source is a stream.
    /// </summary>
    public string? FileName { get; }

    /// <summary>Gets a value that tells whether the source was opened from a file, as opposed to a stream.</summary>
    public bool IsFile => FileName is not null;

    /// <summary>
    /// Gets a value that tells whether the original file or stream has been released: the caller may delete the file or dispose the
    /// stream now. It is <see langword="true"/> unless <see cref="Access"/> is <see cref="SourceAccess.KeepOpen"/>.
    /// </summary>
    public bool IsOriginalReleased => Access != SourceAccess.KeepOpen;

    /// <summary>
    /// Gets a value that tells whether every read of the source first checks that the original has not changed (FR-DIA-293): it is
    /// <see langword="true"/> exactly while the original is still in use, that is while <see cref="Access"/> is
    /// <see cref="SourceAccess.KeepOpen"/>.
    /// </summary>
    internal bool IsGuarded => _guard is not null;

    /// <summary>Gets the blob store that the media of the document are registered in.</summary>
    public BlobStore Blobs { get; }

    /// <summary>Gets a value that tells whether <see cref="Dispose"/> was called.</summary>
    public bool IsDisposed => _package.IsDisposed;

    /// <summary>Opens a new stream over the whole document, with its own position at the start.</summary>
    /// <returns>A readable, seekable stream. Disposing it leaves the source open, so a reader can use <c>using</c> freely.</returns>
    /// <exception cref="ObjectDisposedException">The source was disposed.</exception>
    /// <exception cref="CorruptDocumentException">
    /// The original, which is still in use, changed since the source was opened (PS0553, FR-DIA-293).
    /// </exception>
    public Stream OpenRead()
    {
        ObjectDisposedException.ThrowIf(IsDisposed, this);
        _guard?.Verify();
        return _package.OpenRead();
    }

    /// <summary>
    /// Opens the document as a package whose parts can be read from several threads at once. The reads go to the source directly: the check that the original has not
    /// changed (FR-DIA-293) is made here, once, and by <see cref="Verify"/> when a caller wants it again before it reads parts much later.
    /// </summary>
    /// <param name="options">The options of the package layer.</param>
    /// <param name="scope">The operation that the streams of the package run in.</param>
    /// <returns>The package. It does not own the source.</returns>
    /// <exception cref="ObjectDisposedException">The source was disposed.</exception>
    /// <exception cref="CorruptDocumentException">The document is no package, or the original changed since the source was opened (PS0553).</exception>
    internal OpcPackage OpenPackage(PackageReadOptions options, OperationScope scope)
    {
        Verify();
        return OpcPackage.Open(_package, options, scope);
    }

    /// <summary>Checks that the original, when it is still in use, has not changed since the source was opened (FR-DIA-293).</summary>
    /// <exception cref="ObjectDisposedException">The source was disposed.</exception>
    /// <exception cref="CorruptDocumentException">The original changed (PS0553).</exception>
    internal void Verify()
    {
        ObjectDisposedException.ThrowIf(IsDisposed, this);
        _guard?.Verify();
    }

    /// <summary>
    /// Registers a range of the document as a blob that is read from the source on demand (FR-ARC-040), and returns its id; a range
    /// whose content the store already holds keeps the first backing.
    /// </summary>
    /// <param name="offset">The offset of the range from the start of the document.</param>
    /// <param name="length">The length of the range in bytes.</param>
    /// <returns>The id of the content of the range.</returns>
    /// <exception cref="ObjectDisposedException">The source or the blob store was disposed.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The range is not inside the document.</exception>
    public BlobId AddRange(long offset, long length)
    {
        CheckRange(offset, length);
        return Blobs.AddRange(OpenRead, offset, length);
    }

    /// <summary>
    /// Registers a range of the document as a blob under an id that the reader knows, for example from a package that stores hashes,
    /// without reading it (NFR-ARC-002). The store trusts the id.
    /// </summary>
    /// <param name="id">The SHA-256 id of the content of the range.</param>
    /// <param name="offset">The offset of the range from the start of the document.</param>
    /// <param name="length">The length of the range in bytes.</param>
    /// <returns><paramref name="id"/>.</returns>
    /// <exception cref="ObjectDisposedException">The source or the blob store was disposed.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The range is not inside the document.</exception>
    /// <exception cref="ArgumentException"><paramref name="id"/> is <c>default(BlobId)</c>.</exception>
    public BlobId AddRange(BlobId id, long offset, long length)
    {
        CheckRange(offset, length);
        return Blobs.AddRange(id, OpenRead, offset, length);
    }

    /// <summary>
    /// Releases what the source holds: the open file, the temporary copy (deleted) and the memory reservation. A stream of the caller
    /// is not disposed. Calling it again has no effect.
    /// </summary>
    public void Dispose()
    {
        _package.Dispose();
    }

    private void CheckRange(long offset, long length)
    {
        ObjectDisposedException.ThrowIf(IsDisposed, this);
        ArgumentOutOfRangeException.ThrowIfNegative(offset);
        ArgumentOutOfRangeException.ThrowIfNegative(length);
        if (offset > Length || length > Length - offset)
        {
            throw new ArgumentOutOfRangeException(
                nameof(length),
                length,
                FormattableString.Invariant($"The range of {length} bytes at offset {offset} is not inside the document of {Length} bytes."));
        }
    }
}
