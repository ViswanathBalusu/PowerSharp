// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;

namespace PowerSharp.Export.Pdf.Writer;

/// <summary>
/// An <see cref="IBufferWriter{T}"/> of bytes that grows in buffers rented from <see cref="ArrayPool{T}.Shared"/>, so building a content
/// stream or an object body does not allocate a fresh array per object (spec 27 section 4.3, T27.01.01). The written bytes are
/// <see cref="WrittenSpan"/>; <see cref="Dispose"/> returns the buffer.
/// </summary>
/// <remarks>The buffer is cleared before it goes back to the pool: PDF content can hold text of the user's deck.</remarks>
internal sealed class PooledBufferWriter : IBufferWriter<byte>, IDisposable
{
    private const int DefaultInitialCapacity = 256;

    private byte[]? _buffer;
    private int _written;

    /// <summary>Creates a writer.</summary>
    /// <param name="initialCapacity">The size of the first buffer in bytes, 1 or more.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="initialCapacity"/> is below 1.</exception>
    public PooledBufferWriter(int initialCapacity = DefaultInitialCapacity)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(initialCapacity, 1);
        _buffer = ArrayPool<byte>.Shared.Rent(initialCapacity);
    }

    /// <summary>Gets the number of bytes written so far.</summary>
    public int WrittenCount => _written;

    /// <summary>Gets the bytes written so far; the span is invalidated by the next write and by <see cref="Dispose"/>.</summary>
    /// <exception cref="ObjectDisposedException">The writer is disposed.</exception>
    public ReadOnlySpan<byte> WrittenSpan => GetBuffer().AsSpan(0, _written);

    /// <summary>Forgets the written bytes and keeps the buffer.</summary>
    /// <exception cref="ObjectDisposedException">The writer is disposed.</exception>
    public void Reset()
    {
        _ = GetBuffer();
        _written = 0;
    }

    /// <inheritdoc />
    public void Advance(int count)
    {
        byte[] buffer = GetBuffer();
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        if (count > buffer.Length - _written)
        {
            throw new ArgumentOutOfRangeException(nameof(count), count, "The count is beyond the buffer that was handed out.");
        }

        _written += count;
    }

    /// <inheritdoc />
    public Memory<byte> GetMemory(int sizeHint = 0)
    {
        return Ensure(sizeHint).AsMemory(_written);
    }

    /// <inheritdoc />
    public Span<byte> GetSpan(int sizeHint = 0)
    {
        return Ensure(sizeHint).AsSpan(_written);
    }

    /// <summary>Returns the buffer to the pool; the writer is unusable afterwards. Disposing twice is allowed.</summary>
    public void Dispose()
    {
        byte[]? buffer = _buffer;
        if (buffer is null)
        {
            return;
        }

        _buffer = null;
        _written = 0;
        ArrayPool<byte>.Shared.Return(buffer, clearArray: true);
    }

    private byte[] GetBuffer()
    {
        return _buffer ?? throw new ObjectDisposedException(nameof(PooledBufferWriter));
    }

    private byte[] Ensure(int sizeHint)
    {
        byte[] buffer = GetBuffer();
        ArgumentOutOfRangeException.ThrowIfNegative(sizeHint);
        int needed = Math.Max(sizeHint, 1);
        if (buffer.Length - _written >= needed)
        {
            return buffer;
        }

        long wanted = Math.Max((long)_written + needed, (long)buffer.Length * 2);
        if (wanted > Array.MaxLength)
        {
            wanted = (long)_written + needed;
            if (wanted > Array.MaxLength)
            {
                throw new InvalidOperationException("A PDF buffer cannot grow beyond the maximum array length.");
            }
        }

        byte[] larger = ArrayPool<byte>.Shared.Rent((int)wanted);
        buffer.AsSpan(0, _written).CopyTo(larger);
        ArrayPool<byte>.Shared.Return(buffer, clearArray: true);
        _buffer = larger;
        return larger;
    }
}
