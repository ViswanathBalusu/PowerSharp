// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Threading;
using PowerSharp.Primitives.Blobs;

namespace PowerSharp.Packaging.Cfb;

/// <summary>
/// A stream of a compound file: a named sequence of bytes (spec 06 section 3.5, FR-PKG-337, FR-PKG-340, FR-PKG-364 and FR-PKG-366).
/// </summary>
/// <remarks>
/// <para>
/// The content of a stream of an opened file is not read until it is asked for: <see cref="OpenRead"/> and <see cref="Length"/> find
/// the sector chain of the stream, which reads no stream data, and the streams that <see cref="OpenRead"/> returns read sectors of the
/// file as they are read (FR-PKG-340). That is why the source stream of <see cref="CompoundFile.Open"/> and the operation scope must stay
/// usable for as long as such a stream is read. A stream whose chain is not valid fails when it is first asked for, with
/// <c>CorruptDocumentException</c> and PS0671, not when the file is opened; one that is larger than <c>MaxCfbStreamBytes</c> fails with
/// PS0511.
/// </para>
/// <para>
/// <see cref="SetContent(ReadOnlyMemory{byte})"/> and its two siblings replace the content. The previous content is released from the
/// entry, but a stream opened earlier keeps reading it. Content that comes from a blob source or a blob store is not copied: the entry
/// reads it from there, so the store must outlive every use of the file (FR-PKG-366).
/// </para>
/// </remarks>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public sealed class CfbStreamEntry : CfbEntry
{
    private static readonly MemoryContent s_empty = new([]);

    private readonly Lock _gate = new();
    private IBlobSource? _content;
    private CfbDirectoryEntry? _loaded;

    // A stream that was added: empty.
    internal CfbStreamEntry(CompoundFile owner, string name)
        : base(owner, name)
    {
        _content = s_empty;
    }

    // A stream that was read from a file: its content is found when it is first needed.
    internal CfbStreamEntry(CompoundFile owner, CfbDirectoryEntry loaded)
        : base(owner, loaded.Name)
    {
        _loaded = loaded;
        CopyMetadata(loaded);
    }

    /// <summary>Gets the length of the content in bytes.</summary>
    /// <exception cref="ObjectDisposedException">The file was disposed.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.CorruptDocumentException">The sector chain of the stream of an opened file is not valid (PS0671).</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The stream is larger than <c>MaxCfbStreamBytes</c> (PS0511).</exception>
    public long Length
    {
        get
        {
            Owner.ThrowIfDisposed();
            return GetContent().Length;
        }
    }

    /// <summary>Opens the content for reading.</summary>
    /// <returns>A new, read-only, seekable stream over the content, at position 0. The caller disposes it.</returns>
    /// <exception cref="ObjectDisposedException">The file was disposed.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.CorruptDocumentException">The sector chain of the stream of an opened file is not valid (PS0671).</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The stream is larger than <c>MaxCfbStreamBytes</c> (PS0511).</exception>
    public Stream OpenRead()
    {
        Owner.ThrowIfDisposed();
        return GetContent().OpenRead();
    }

    /// <summary>Replaces the content with bytes; they are copied.</summary>
    /// <param name="content">The new content.</param>
    /// <exception cref="ObjectDisposedException">The file was disposed.</exception>
    public void SetContent(ReadOnlyMemory<byte> content)
    {
        Owner.ThrowIfDisposed();
        Replace(content.IsEmpty ? s_empty : new MemoryContent(content.ToArray()));
    }

    /// <summary>Replaces the content with a blob of a blob store; the bytes are not copied, the entry reads them from the store.</summary>
    /// <param name="blob">The identifier of the blob.</param>
    /// <param name="store">The store that holds the blob. It must stay alive as long as the file is used.</param>
    /// <exception cref="ArgumentNullException"><paramref name="store"/> is <see langword="null"/>.</exception>
    /// <exception cref="KeyNotFoundException">The store has no blob with this identifier.</exception>
    /// <exception cref="ObjectDisposedException">The file or the store was disposed.</exception>
    public void SetContent(BlobId blob, BlobStore store)
    {
        ArgumentNullException.ThrowIfNull(store);
        SetContent(store.Get(blob));
    }

    /// <summary>Replaces the content with a blob source; the bytes are not copied, the entry reads them from the source.</summary>
    /// <param name="source">The source. It must stay readable as long as the file is used.</param>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> is <see langword="null"/>.</exception>
    /// <exception cref="ObjectDisposedException">The file was disposed.</exception>
    public void SetContent(IBlobSource source)
    {
        ArgumentNullException.ThrowIfNull(source);
        Owner.ThrowIfDisposed();
        Replace(source);
    }

    /// <summary>Gets the content as a blob source, for the writer; the source of an opened file's stream reads from the file.</summary>
    /// <returns>The source.</returns>
    internal IBlobSource GetContent()
    {
        lock (_gate)
        {
            if (_content is null)
            {
                CfbDirectoryEntry loaded = _loaded ?? throw new InvalidOperationException("A stream has either content or a directory entry.");
                _content = Owner.OpenFileStream(loaded);
                _loaded = null;
            }

            return _content;
        }
    }

    private void Replace(IBlobSource source)
    {
        lock (_gate)
        {
            _content = source;
            _loaded = null;
        }
    }

    /// <summary>Content that is in memory: the bytes of <see cref="SetContent(ReadOnlyMemory{byte})"/>.</summary>
    private sealed class MemoryContent : IBlobSource
    {
        private readonly byte[] _bytes;

        public MemoryContent(byte[] bytes)
        {
            _bytes = bytes;
        }

        public long Length => _bytes.Length;

        public Stream OpenRead()
        {
            return new MemoryStream(_bytes, writable: false);
        }

        public bool TryGetMemory(out ReadOnlyMemory<byte> memory)
        {
            memory = _bytes;
            return true;
        }
    }
}
