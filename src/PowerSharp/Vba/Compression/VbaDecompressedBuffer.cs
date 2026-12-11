// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;

namespace PowerSharp.Vba.Compression;

/// <summary>
/// The result of <see cref="VbaDecompressor.Decompress"/>: the decompressed bytes in a buffer rented from
/// <see cref="ArrayPool{T}.Shared"/>. The owner disposes it to give the buffer back (FR-VBA-014).
/// </summary>
internal sealed class VbaDecompressedBuffer : IDisposable
{
    private byte[]? _array;

    internal VbaDecompressedBuffer(byte[] array, int length)
    {
        _array = array;
        Length = length;
    }

    /// <summary>Gets the number of decompressed bytes.</summary>
    internal int Length { get; }

    /// <summary>Gets the decompressed bytes. Valid until the buffer is disposed.</summary>
    internal ReadOnlySpan<byte> Span
    {
        get
        {
            ObjectDisposedException.ThrowIf(_array is null, this);
            return new ReadOnlySpan<byte>(_array, 0, Length);
        }
    }

    /// <summary>Gets the decompressed bytes as memory. Valid until the buffer is disposed.</summary>
    internal ReadOnlyMemory<byte> Memory
    {
        get
        {
            ObjectDisposedException.ThrowIf(_array is null, this);
            return new ReadOnlyMemory<byte>(_array, 0, Length);
        }
    }

    /// <summary>Returns the rented buffer to the pool. Further reads throw <see cref="ObjectDisposedException"/>.</summary>
    public void Dispose()
    {
        byte[]? array = _array;
        _array = null;
        if (array is not null)
        {
            ArrayPool<byte>.Shared.Return(array);
        }
    }
}
