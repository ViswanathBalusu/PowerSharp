// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;

namespace PowerSharp.Import.Pdf.Codecs.Jpx;

/// <summary>Reads big-endian numbers. Past the end it returns zeros and <see cref="HasFailed"/> becomes true.</summary>
/// <param name="data">The data.</param>
internal sealed class JpxReader(ReadOnlyMemory<byte> data)
{
    /// <summary>Gets a value that tells whether a byte past the end was read; the values read since then mean nothing.</summary>
    public bool HasFailed { get; private set; }

    /// <summary>Gets the index of the next byte.</summary>
    public int Position { get; private set; }

    /// <summary>Gets the number of bytes that are left.</summary>
    public int Remaining => data.Length - Position;

    /// <summary>Reads a number of one byte.</summary>
    /// <returns>The number.</returns>
    public int Byte()
    {
        ReadOnlySpan<byte> bytes = Take(1).Span;
        return bytes.IsEmpty ? 0 : bytes[0];
    }

    /// <summary>Reads a number of two bytes.</summary>
    /// <returns>The number.</returns>
    public int Word()
    {
        ReadOnlySpan<byte> bytes = Take(2).Span;
        return bytes.IsEmpty ? 0 : BinaryPrimitives.ReadUInt16BigEndian(bytes);
    }

    /// <summary>Reads a number of four bytes.</summary>
    /// <returns>The number.</returns>
    public long Long()
    {
        ReadOnlySpan<byte> bytes = Take(4).Span;
        return bytes.IsEmpty ? 0 : BinaryPrimitives.ReadUInt32BigEndian(bytes);
    }

    /// <summary>Takes bytes.</summary>
    /// <param name="count">The number of bytes.</param>
    /// <returns>The bytes, or nothing when there are fewer.</returns>
    public ReadOnlyMemory<byte> Take(long count)
    {
        if (count < 0 || count > Remaining)
        {
            HasFailed = true;
            Position = data.Length;
            return default;
        }

        ReadOnlyMemory<byte> bytes = data.Slice(Position, (int)count);
        Position += (int)count;
        return bytes;
    }

    /// <summary>Goes back to a byte that was read before.</summary>
    /// <param name="position">The index of the byte.</param>
    public void Seek(int position)
    {
        Position = position;
    }
}
