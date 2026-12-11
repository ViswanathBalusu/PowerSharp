// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Packaging.Zip;

/// <summary>
/// The temporary storage of one buffered entry between compressing it and writing it (FR-PKG-059; spec 06 section 6.3 step 2): pooled chunks
/// of the operation's budget while the entry fits in <see cref="BlobStoreOptions.MaxInMemoryBytes"/>, then a temporary file of the operation,
/// as the blob store does with content that does not fit in memory.
/// </summary>
/// <remarks>
/// <para>
/// The spool is a write-only stream: the Deflate encoder (or the stored copy) writes the entry's data into it, the writer then copies the data
/// to the archive with <see cref="CopyTo(Action{ReadOnlySpan{byte}})"/>, and <see cref="Reset"/> makes it ready for the next entry. Chunks
/// are rented from the operation's <see cref="BudgetedBufferPool"/>, so they count against <c>MemoryBudgetBytes</c>; the temporary file is
/// created through the operation's <see cref="TemporaryFileRegistry"/> with <see cref="FileOptions.DeleteOnClose"/>, kept for the following
/// entries and deleted by <see cref="Dispose(bool)"/> or, at the latest, by the end of the operation.
/// </para>
/// <para>
/// When the data does not fit in memory and <see cref="BlobStoreOptions.AllowTemporaryFiles"/> is <see langword="false"/>, the write fails
/// with <see cref="ResourceLimitExceededException"/> (PS0511, limit <c>MemoryBudgetBytes</c>, configured value
/// <see cref="BlobStoreOptions.MaxInMemoryBytes"/>) after the diagnostic was reported, as the blob store fails.
/// </para>
/// </remarks>
internal sealed class ZipEntrySpool : Stream
{
    /// <summary>The size of a memory chunk and of a copy step: 64 KiB.</summary>
    public const int ChunkLength = 64 * 1024;

    private const string TemporaryFileNamePrefix = "powersharp-zip";

    private readonly OperationScope _scope;
    private readonly BlobStoreOptions _storage;
    private readonly List<RentedBuffer<byte>> _chunks = [];
    private FileStream? _file;
    private bool _inFile;
    private long _length;
    private string? _itemName;
    private bool _disposed;

    /// <summary>Initializes an empty spool.</summary>
    /// <param name="scope">The operation: its buffer pool, temporary files and diagnostics.</param>
    /// <param name="storage">The memory and temporary-file policy.</param>
    public ZipEntrySpool(OperationScope scope, BlobStoreOptions storage)
    {
        _scope = scope;
        _storage = storage;
    }

    /// <inheritdoc/>
    public override bool CanRead => false;

    /// <inheritdoc/>
    public override bool CanSeek => false;

    /// <inheritdoc/>
    public override bool CanWrite => !_disposed;

    /// <summary>Gets the number of bytes in the spool.</summary>
    public override long Length => _length;

    /// <summary>Gets a value indicating whether the current entry went to the temporary file.</summary>
    public bool IsInFile => _inFile;

    /// <summary>Gets the position, which is the length; setting it is not supported.</summary>
    public override long Position
    {
        get => _length;
        set => throw new NotSupportedException();
    }

    /// <summary>Starts a new entry: forgets the data of the previous one and keeps the temporary file for reuse.</summary>
    /// <param name="itemName">The item name of the entry, for the location of a failure.</param>
    public void Reset(string itemName)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ReturnChunks();
        if (_inFile)
        {
            _file!.SetLength(0);
            _file.Position = 0;
            _inFile = false;
        }

        _length = 0;
        _itemName = itemName;
    }

    /// <summary>Hands the data of the current entry to a consumer in steps of at most <see cref="ChunkLength"/> bytes, in order.</summary>
    /// <param name="consume">The consumer, which writes the step to the archive.</param>
    public void CopyTo(Action<ReadOnlySpan<byte>> consume)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (!_inFile)
        {
            long remaining = _length;
            foreach (RentedBuffer<byte> chunk in _chunks)
            {
                int count = (int)Math.Min(remaining, chunk.Length);
                consume(chunk.Span[..count]);
                remaining -= count;
            }

            return;
        }

        using RentedBuffer<byte> buffer = _scope.Buffers.Rent<byte>(ChunkLength);
        FileStream file = _file!;
        file.Flush();
        long position = 0;
        while (position < _length)
        {
            int count = (int)Math.Min(_length - position, ChunkLength);
            Span<byte> step = buffer.Span[..count];
            RandomAccess.Read(file.SafeFileHandle, step, position);
            consume(step);
            position += count;
        }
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
        if (buffer.IsEmpty)
        {
            return;
        }

        if (!_inFile && buffer.Length > _storage.MaxInMemoryBytes - _length)
        {
            MoveToFile(buffer.Length);
        }

        if (_inFile)
        {
            _file!.Write(buffer);
            _length += buffer.Length;
            return;
        }

        while (!buffer.IsEmpty)
        {
            int used = (int)(_length % ChunkLength);
            if (used == 0 && _length / ChunkLength == _chunks.Count)
            {
                _chunks.Add(_scope.Buffers.Rent<byte>(ChunkLength));
            }

            Span<byte> room = _chunks[^1].Span[used..];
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
            ReturnChunks();
            if (_file is { } file)
            {
                _file = null;
                string path = file.Name;
                file.Dispose();
                try
                {
                    _ = _scope.TemporaryFiles.Delete(path);
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    // The file stays registered, and the end of the operation deletes it or records the failure.
                }
            }
        }

        base.Dispose(disposing);
    }

    private void MoveToFile(int incoming)
    {
        if (!_storage.AllowTemporaryFiles)
        {
            long observed = _length > long.MaxValue - incoming ? long.MaxValue : _length + incoming;
            var location = new DiagnosticLocation(PartName: _itemName is null ? null : MessageText.Sanitize(_itemName));
            _scope.Diagnostics.ThrowLimitExceeded(LimitIds.MemoryBudgetBytes, _storage.MaxInMemoryBytes, observed, location);
        }

        _file ??= _scope.TemporaryFiles.Create(TemporaryFileNamePrefix, _storage.TemporaryDirectory, FileOptions.DeleteOnClose);
        _file.SetLength(0);
        _file.Position = 0;
        long remaining = _length;
        foreach (RentedBuffer<byte> chunk in _chunks)
        {
            int count = (int)Math.Min(remaining, chunk.Length);
            _file.Write(chunk.Span[..count]);
            remaining -= count;
        }

        ReturnChunks();
        _inFile = true;
    }

    private void ReturnChunks()
    {
        foreach (RentedBuffer<byte> chunk in _chunks)
        {
            chunk.Dispose();
        }

        _chunks.Clear();
    }
}
