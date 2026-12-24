// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using PowerSharp.Primitives.Blobs;

namespace PowerSharp.Formats.Pptx.Writer;

/// <summary>
/// A finished package on its way to a stage that reads it: the signer, the encryption or the flat form (T21.14.02, FR-PPTX-008). It is written once as a stream and read afterwards as a blob, as
/// often as it is needed.
/// </summary>
/// <remarks>
/// The package of a deck with a password is plain text, so it follows the policy of the blob store of the presentation (FR-SEC-009): a small one
/// stays in memory, a larger one goes to a file that only the owner can read and that is deleted with the spool. When the policy allows no files, the package stays in memory up to
/// <see cref="BlobStoreOptions.MaxInMemoryBytes"/>, and a larger one fails the save with PS0511.
/// </remarks>
internal sealed class PackageSpool : Stream, IBlobSource
{
    private const int ChunkLength = 64 * 1024;

    // What a save may hold beside the model when files are allowed; a package with large media goes to a file.
    private const long MaxInMemoryBesideFiles = 4 * 1024 * 1024;

    private readonly BlobStore _store;
    private readonly long _maxInMemory;
    private readonly List<byte[]> _chunks = [];
    private SecureTempFile? _file;
    private long _length;
    private bool _disposed;

    /// <summary>Initializes an empty spool.</summary>
    /// <param name="store">The store whose policy holds; it also deletes the file if the spool is not disposed.</param>
    /// <exception cref="ArgumentNullException"><paramref name="store"/> is <see langword="null"/>.</exception>
    internal PackageSpool(BlobStore store)
    {
        ArgumentNullException.ThrowIfNull(store);
        _store = store;
        BlobStoreOptions policy = store.Options;
        _maxInMemory = policy.AllowTemporaryFiles ? Math.Min(policy.MaxInMemoryBytes, MaxInMemoryBesideFiles) : policy.MaxInMemoryBytes;
    }

    /// <inheritdoc/>
    public override bool CanRead => false;

    /// <inheritdoc/>
    public override bool CanSeek => false;

    /// <inheritdoc/>
    public override bool CanWrite => !_disposed;

    /// <inheritdoc cref="Stream.Length"/>
    public override long Length => _length;

    /// <inheritdoc/>
    public override long Position
    {
        get => _length;
        set => throw new NotSupportedException();
    }

    /// <summary>Gets a value indicating whether the package is in a file.</summary>
    internal bool IsInFile => _file is not null;

    /// <summary>Opens the package from its start. The spool must not be written any more.</summary>
    /// <returns>A readable and seekable stream; the caller disposes it before the spool.</returns>
    public Stream OpenRead()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        return new Reader(this);
    }

    /// <inheritdoc/>
    public override void Write(byte[] buffer, int offset, int count)
    {
        ValidateBufferArguments(buffer, offset, count);
        Write(buffer.AsSpan(offset, count));
    }

    /// <inheritdoc/>
    public override void Write(ReadOnlySpan<byte> buffer)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_file is null && buffer.Length > _maxInMemory - _length)
        {
            MoveToFile(_length + buffer.Length);
        }

        if (_file is not null)
        {
            _file.Stream.Write(buffer);
            _length += buffer.Length;
            return;
        }

        while (!buffer.IsEmpty)
        {
            int used = (int)(_length % ChunkLength);
            if (used == 0)
            {
                _chunks.Add(new byte[ChunkLength]);
            }

            int count = Math.Min(buffer.Length, ChunkLength - used);
            buffer[..count].CopyTo(_chunks[^1].AsSpan(used));
            buffer = buffer[count..];
            _length += count;
        }
    }

    /// <inheritdoc/>
    public override void Flush()
    {
    }

    /// <inheritdoc/>
    public override int Read(byte[] buffer, int offset, int count)
    {
        throw new NotSupportedException();
    }

    /// <inheritdoc/>
    public override long Seek(long offset, SeekOrigin origin)
    {
        throw new NotSupportedException();
    }

    /// <inheritdoc/>
    public override void SetLength(long value)
    {
        throw new NotSupportedException();
    }

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        if (disposing && !_disposed)
        {
            _disposed = true;
            _chunks.Clear();
            _file?.Dispose();
        }

        base.Dispose(disposing);
    }

    private void MoveToFile(long expected)
    {
        var file = SecureTempFile.Create(_store, expected);
        try
        {
            long left = _length;
            foreach (byte[] chunk in _chunks)
            {
                file.Stream.Write(chunk, 0, (int)Math.Min(left, ChunkLength));
                left -= ChunkLength;
            }
        }
        catch
        {
            file.Dispose();
            throw;
        }

        _file = file;
        _chunks.Clear();
    }

    private int ReadAt(long position, Span<byte> buffer)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (position >= _length || buffer.IsEmpty)
        {
            return 0;
        }

        if (_file is { } file)
        {
            file.Stream.Flush();
            return RandomAccess.Read(file.Stream.SafeFileHandle, buffer, position);
        }

        int start = (int)(position % ChunkLength);
        int count = (int)Math.Min(Math.Min(buffer.Length, ChunkLength - start), _length - position);
        _chunks[(int)(position / ChunkLength)].AsSpan(start, count).CopyTo(buffer);
        return count;
    }

    private sealed class Reader(PackageSpool spool) : Stream
    {
        private long _position;

        public override bool CanRead => true;

        public override bool CanSeek => true;

        public override bool CanWrite => false;

        public override long Length => spool._length;

        public override long Position
        {
            get => _position;
            set
            {
                ArgumentOutOfRangeException.ThrowIfNegative(value);
                _position = value;
            }
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            ValidateBufferArguments(buffer, offset, count);
            return Read(buffer.AsSpan(offset, count));
        }

        public override int Read(Span<byte> buffer)
        {
            int read = spool.ReadAt(_position, buffer);
            _position += read;
            return read;
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            long target = offset + origin switch
            {
                SeekOrigin.Begin => 0,
                SeekOrigin.Current => _position,
                SeekOrigin.End => Length,
                _ => throw new ArgumentOutOfRangeException(nameof(origin)),
            };
            if (target < 0)
            {
                throw new IOException("The position is before the start of the package.");
            }

            _position = target;
            return target;
        }

        public override void Flush()
        {
        }

        public override void SetLength(long value)
        {
            throw new NotSupportedException();
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
            throw new NotSupportedException();
        }
    }
}
