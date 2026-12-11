// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.IO;

namespace PowerSharp.Packaging.Opc;

/// <summary>
/// The stream of <see cref="OpcPart.OpenWrite"/>: it buffers the new content of a part and, when it is disposed, stores it in the blob store of
/// the package and makes it the content of the part (FR-PKG-183, FR-PKG-187).
/// </summary>
/// <remarks>
/// The bytes are kept in pooled chunks of <see cref="ChunkLength"/> bytes while they fit in what the blob store's memory budget has left
/// (<see cref="OpcPackage.WriteMemoryAllowance"/>), and in a temporary file of the package once they do not, or the write fails with PS0511 when
/// temporary files are not allowed. On commit the blob store copies them (into memory or into a file of its own, by its policy), and the buffer
/// is released.
/// </remarks>
internal sealed class PartWriteStream : Stream
{
    /// <summary>The size of a memory chunk: 64 KiB.</summary>
    public const int ChunkLength = 64 * 1024;

    private readonly OpcPart _part;
    private readonly OpcPackage _package;
    private readonly List<byte[]> _chunks = [];
    private FileStream? _file;
    private long _length;
    private bool _disposed;
    private bool _faulted;

    public PartWriteStream(OpcPart part, OpcPackage package)
    {
        _part = part;
        _package = package;
    }

    /// <inheritdoc/>
    public override bool CanRead => false;

    /// <inheritdoc/>
    public override bool CanSeek => false;

    /// <inheritdoc/>
    public override bool CanWrite => !_disposed;

    /// <summary>Gets the number of bytes written so far.</summary>
    public override long Length => _length;

    /// <summary>Gets the position, which is the number of bytes written; setting it is not supported.</summary>
    public override long Position
    {
        get => _length;
        set => throw new NotSupportedException("The stream is forward-only.");
    }

    /// <summary>Gets a value indicating whether the buffered bytes went to a temporary file.</summary>
    internal bool IsInFile => _file is not null;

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
        if (_faulted)
        {
            throw new InvalidOperationException("An earlier write to the stream failed; the content will not be committed.");
        }

        if (buffer.IsEmpty)
        {
            return;
        }

        try
        {
            if (_file is null && buffer.Length > _package.WriteMemoryAllowance - _length)
            {
                MoveToFile(buffer.Length);
            }

            if (_file is not null)
            {
                _file.Write(buffer);
                _length += buffer.Length;
                return;
            }
        }
        catch
        {
            // A part with half of its content is worse than the old content: disposing the stream will discard the bytes.
            _faulted = true;
            throw;
        }

        while (!buffer.IsEmpty)
        {
            int used = (int)(_length % ChunkLength);
            if (used == 0 && _length / ChunkLength == _chunks.Count)
            {
                _chunks.Add(ArrayPool<byte>.Shared.Rent(ChunkLength));
            }

            Span<byte> room = _chunks[^1].AsSpan(used, ChunkLength - used);
            int count = Math.Min(room.Length, buffer.Length);
            buffer[..count].CopyTo(room);
            buffer = buffer[count..];
            _length += count;
        }
    }

    /// <inheritdoc/>
    public override void WriteByte(byte value)
    {
        Span<byte> one = [value];
        Write(one);
    }

    /// <inheritdoc/>
    public override void Flush()
    {
    }

    /// <inheritdoc/>
    public override int Read(byte[] buffer, int offset, int count)
    {
        throw new NotSupportedException("The stream is write-only.");
    }

    /// <inheritdoc/>
    public override long Seek(long offset, SeekOrigin origin)
    {
        throw new NotSupportedException("The stream is forward-only.");
    }

    /// <inheritdoc/>
    public override void SetLength(long value)
    {
        throw new NotSupportedException("The stream is forward-only.");
    }

    /// <summary>Commits the content: stores the buffered bytes in the blob store of the package and makes them the content of the part.</summary>
    /// <param name="disposing">Whether the call comes from <see cref="Stream.Dispose()"/>.</param>
    protected override void Dispose(bool disposing)
    {
        if (!disposing || _disposed)
        {
            base.Dispose(disposing);
            return;
        }

        _disposed = true;
        PartContent? content = null;
        try
        {
            if (!_faulted)
            {
                content = _file is not null ? Commit(_file) : Commit(new ChunkReadStream(_chunks, _length));
            }
        }
        finally
        {
            Release();
            _part.EndWrite(this, content);
            base.Dispose(disposing);
        }
    }

    private PartContent? Commit(Stream data)
    {
        data.Position = 0;
        return _package.StoreWrittenContent(data);
    }

    private void MoveToFile(int incoming)
    {
        long observed = _length > long.MaxValue - incoming ? long.MaxValue : _length + incoming;
        FileStream file = _package.CreateWriteSpillFile(_part.Name, observed);
        try
        {
            long remaining = _length;
            foreach (byte[] chunk in _chunks)
            {
                int count = (int)Math.Min(remaining, ChunkLength);
                file.Write(chunk, 0, count);
                remaining -= count;
            }
        }
        catch
        {
            _package.DiscardWriteSpillFile(file);
            throw;
        }

        _file = file;
        ReturnChunks();
    }

    private void Release()
    {
        ReturnChunks();
        if (_file is { } file)
        {
            _file = null;
            _package.DiscardWriteSpillFile(file);
        }
    }

    private void ReturnChunks()
    {
        foreach (byte[] chunk in _chunks)
        {
            ArrayPool<byte>.Shared.Return(chunk);
        }

        _chunks.Clear();
    }

    /// <summary>A read-only, seekable view of the chunks, so that the blob store knows the length and copies them into one array.</summary>
    private sealed class ChunkReadStream : Stream
    {
        private readonly List<byte[]> _chunks;
        private readonly long _length;
        private long _position;

        public ChunkReadStream(List<byte[]> chunks, long length)
        {
            _chunks = chunks;
            _length = length;
        }

        public override bool CanRead => true;

        public override bool CanSeek => true;

        public override bool CanWrite => false;

        public override long Length => _length;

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
            int total = 0;
            while (!buffer.IsEmpty && _position < _length)
            {
                int chunk = (int)(_position / ChunkLength);
                int start = (int)(_position % ChunkLength);
                int count = (int)Math.Min(Math.Min(ChunkLength - start, _length - _position), buffer.Length);
                _chunks[chunk].AsSpan(start, count).CopyTo(buffer);
                buffer = buffer[count..];
                _position += count;
                total += count;
            }

            return total;
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            long target = origin switch
            {
                SeekOrigin.Begin => offset,
                SeekOrigin.Current => _position + offset,
                SeekOrigin.End => _length + offset,
                _ => throw new ArgumentOutOfRangeException(nameof(origin)),
            };
            Position = target;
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
