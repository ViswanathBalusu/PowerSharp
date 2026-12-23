// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Buffers.Binary;

namespace PowerSharp.Formats.Ppt.Text;

/// <summary>
/// Reads the little-endian fields of the variable-length structures of the text atoms ([MS-PPT] section 2.9). A read past the end gives 0 and sets
/// <see cref="IsTruncated"/>, so that a reader checks once behind a structure rather than in front of every field.
/// </summary>
internal ref struct TextAtomCursor
{
    private readonly ReadOnlySpan<byte> _data;

    /// <summary>Initializes a cursor at the start of the data.</summary>
    /// <param name="data">The body of the atom.</param>
    internal TextAtomCursor(ReadOnlySpan<byte> data)
    {
        _data = data;
    }

    /// <summary>Gets the position.</summary>
    internal int Position { get; private set; }

    /// <summary>Gets a value indicating whether a read went past the end.</summary>
    internal bool IsTruncated { get; private set; }

    /// <summary>Gets the number of bytes behind the position.</summary>
    internal readonly int Remaining => _data.Length - Position;

    /// <summary>Gives the body of a record as one span; only a body that spans segments is copied.</summary>
    /// <param name="body">The body.</param>
    /// <returns>The bytes.</returns>
    internal static ReadOnlySpan<byte> ToSpan(in ReadOnlySequence<byte> body)
    {
        return body.IsSingleSegment ? body.FirstSpan : body.ToArray();
    }

    /// <summary>Reads one byte.</summary>
    /// <returns>The value.</returns>
    internal byte ReadByte()
    {
        ReadOnlySpan<byte> field = Take(1);
        return field.IsEmpty ? (byte)0 : field[0];
    }

    /// <summary>Reads an unsigned 16-bit field.</summary>
    /// <returns>The value.</returns>
    internal ushort ReadUInt16()
    {
        ReadOnlySpan<byte> field = Take(2);
        return field.IsEmpty ? (ushort)0 : BinaryPrimitives.ReadUInt16LittleEndian(field);
    }

    /// <summary>Reads a signed 16-bit field.</summary>
    /// <returns>The value.</returns>
    internal short ReadInt16()
    {
        return unchecked((short)ReadUInt16());
    }

    /// <summary>Reads an unsigned 32-bit field.</summary>
    /// <returns>The value.</returns>
    internal uint ReadUInt32()
    {
        ReadOnlySpan<byte> field = Take(4);
        return field.IsEmpty ? 0 : BinaryPrimitives.ReadUInt32LittleEndian(field);
    }

    /// <summary>Gives the bytes from a position up to the current one.</summary>
    /// <param name="start">The earlier position.</param>
    /// <returns>The bytes.</returns>
    internal readonly ReadOnlySpan<byte> Since(int start)
    {
        return _data[start..Position];
    }

    /// <summary>Moves over a number of bytes.</summary>
    /// <param name="count">The number.</param>
    internal void Skip(long count)
    {
        if (count > Remaining)
        {
            Position = _data.Length;
            IsTruncated = true;
            return;
        }

        Position += (int)count;
    }

    private ReadOnlySpan<byte> Take(int count)
    {
        if (count > Remaining)
        {
            Position = _data.Length;
            IsTruncated = true;
            return [];
        }

        ReadOnlySpan<byte> field = _data.Slice(Position, count);
        Position += count;
        return field;
    }
}
