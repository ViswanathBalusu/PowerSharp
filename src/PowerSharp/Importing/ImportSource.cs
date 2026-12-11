// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Formats;

/// <summary>
/// The bytes of an import source, held in a blob store and identified by their SHA-256 (spec 31 FR-IMP-008, FR-IMP-009, FR-IMP-504): the
/// one form that the PDF, HTML and workbook importers read, whether the caller gave a stream, a block of memory or a path.
/// </summary>
/// <remarks>
/// <para>
/// Each factory copies the content into the blob store, so every source can be read again from the start by <see cref="OpenRead"/>, even
/// when the caller gave a stream that cannot seek. The store keeps small content in memory, spills large content to a temporary file
/// according to its <see cref="BlobStoreOptions"/>, and keeps one copy of equal content. The caller's stream stays open and is not
/// used after the factory returns; a path is opened for reading once, with <see cref="FileShare.Read"/>, and closed before the factory returns.
/// </para>
/// <para>
/// Nothing in the type remembers the path, the file name or any other name of the source, so a report or a tag that carries the
/// <see cref="Sha256"/> cannot leak one (FR-IMP-504). The type opens no connection and starts no process. It does not own the blob store: the
/// content lives as long as the store does, and <see cref="OpenRead"/> then fails with <see cref="ObjectDisposedException"/>.
/// </para>
/// <para>The reads of the content are thread-safe; each <see cref="OpenRead"/> call returns a stream with its own position.</para>
/// </remarks>
public sealed class ImportSource
{
    private readonly BlobStore _store;

    private ImportSource(BlobStore store, BlobId id)
    {
        _store = store;
        Id = id;
        Length = store.Get(id).Length;
    }

    /// <summary>Gets the id of the content in the blob store, which is its SHA-256.</summary>
    public BlobId Id { get; }

    /// <summary>Gets the SHA-256 of the content as 64 lower-case hexadecimal digits, the only name that the import tags and reports use for a source.</summary>
    public string Sha256 => Id.ToString();

    /// <summary>Gets the size of the content in bytes.</summary>
    public long Length { get; }

    /// <summary>Makes a source from a stream, from its current position to its end.</summary>
    /// <param name="stream">A readable stream; it may be unable to seek. It is not disposed and is not used after the call.</param>
    /// <param name="store">The blob store that holds the content; it is the store of the presentation that is imported into.</param>
    /// <param name="cancellationToken">A token that cancels the copy; nothing is kept then.</param>
    /// <returns>The source.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="stream"/> or <paramref name="store"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="stream"/> is not readable.</exception>
    /// <exception cref="ObjectDisposedException"><paramref name="store"/> was disposed.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    /// <exception cref="ResourceLimitExceededException">The content does not fit in memory and the store allows no temporary files.</exception>
    /// <exception cref="IOException">The stream or the temporary file failed.</exception>
    public static ImportSource FromStream(Stream stream, BlobStore store, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(store);
        return new ImportSource(store, store.Add(stream, cancellationToken));
    }

    /// <summary>Makes a source from a stream, from its current position to its end, without blocking the caller on the reads.</summary>
    /// <param name="stream">A readable stream; it may be unable to seek. It is not disposed and is not used after the call.</param>
    /// <param name="store">The blob store that holds the content; it is the store of the presentation that is imported into.</param>
    /// <param name="cancellationToken">A token that cancels the copy; nothing is kept then.</param>
    /// <returns>The source.</returns>
    /// <inheritdoc cref="FromStream(Stream, BlobStore, CancellationToken)" path="/exception"/>
    public static async ValueTask<ImportSource> FromStreamAsync(Stream stream, BlobStore store, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(store);
        BlobId id = await store.AddAsync(stream, cancellationToken).ConfigureAwait(false);
        return new ImportSource(store, id);
    }

    /// <summary>Makes a source from bytes that are already in memory.</summary>
    /// <param name="data">The content, which is copied; empty content is allowed.</param>
    /// <param name="store">The blob store that holds the content; it is the store of the presentation that is imported into.</param>
    /// <returns>The source.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="store"/> is <see langword="null"/>.</exception>
    /// <exception cref="ObjectDisposedException"><paramref name="store"/> was disposed.</exception>
    /// <exception cref="ResourceLimitExceededException">The content does not fit in memory and the store allows no temporary files.</exception>
    /// <exception cref="IOException">The temporary file could not be written.</exception>
    public static ImportSource FromMemory(ReadOnlyMemory<byte> data, BlobStore store)
    {
        ArgumentNullException.ThrowIfNull(store);
        return new ImportSource(store, store.Add(data.Span));
    }

    /// <summary>Makes a source from a file, which is read once and closed before the method returns.</summary>
    /// <param name="path">The path of the file.</param>
    /// <param name="store">The blob store that holds the content; it is the store of the presentation that is imported into.</param>
    /// <param name="cancellationToken">A token that cancels the copy; nothing is kept then.</param>
    /// <returns>The source. It does not remember <paramref name="path"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="store"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="path"/> is <see langword="null"/>, empty or white space.</exception>
    /// <exception cref="FileNotFoundException">The file does not exist.</exception>
    /// <exception cref="ObjectDisposedException"><paramref name="store"/> was disposed.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    /// <exception cref="ResourceLimitExceededException">The content does not fit in memory and the store allows no temporary files.</exception>
    /// <exception cref="IOException">The file or the temporary file cannot be read or written.</exception>
    public static ImportSource FromPath(string path, BlobStore store, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(store);
        using var file = new FileStream(path, new FileStreamOptions
        {
            Mode = FileMode.Open,
            Access = FileAccess.Read,
            Share = FileShare.Read,
            Options = FileOptions.SequentialScan,
        });
        return new ImportSource(store, store.Add(file, cancellationToken));
    }

    /// <summary>Opens a new stream over the content, positioned at its start.</summary>
    /// <returns>A readable, seekable stream that is not writable; the caller disposes it.</returns>
    /// <exception cref="ObjectDisposedException">The blob store was disposed.</exception>
    public Stream OpenRead()
    {
        return _store.Get(Id).OpenRead();
    }

    /// <summary>Gets the content as memory when the blob store keeps it in memory, without copying it.</summary>
    /// <param name="memory">The whole content, valid until the store is disposed; empty when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when the content is resident; otherwise read it with <see cref="OpenRead"/>.</returns>
    /// <exception cref="ObjectDisposedException">The blob store was disposed.</exception>
    public bool TryGetMemory(out ReadOnlyMemory<byte> memory)
    {
        return _store.Get(Id).TryGetMemory(out memory);
    }
}
