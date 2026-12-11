// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;

namespace PowerSharp.Text.Fonts.OpenType;

/// <summary>
/// A forward reader over the bytes of one font table or of a whole font, with every offset and count checked against the data
/// (chapter 12 section 6.1.1, FR-LYT-001, FR-LYT-430). It reads the big-endian types of OpenType (OpenType 1.9.1, "Data types").
/// </summary>
/// <remarks>
/// <para>
/// The reader never reads outside its span and never throws for bad data. The first read, seek, skip or slice that would leave the
/// data sets <see cref="IsFaulted"/>; from then on every read returns zero or an empty span and consumes nothing, so a table parser
/// can read a whole structure and test <see cref="IsFaulted"/> once, then report PS1202 and ignore only that table. All arithmetic
/// on offsets, lengths and counts is done in 64 bits and compared against the remaining bytes, so a 32-bit offset plus a 32-bit
/// length, or a count times an element size, cannot wrap around.
/// </para>
/// <para>
/// A table count is never trusted: call <see cref="CheckCount"/> before allocating an array or looping over the elements, so that
/// the allocation is bounded by the data length. The reader is a <see langword="ref struct"/> over the caller's memory and does not
/// allocate.
/// </para>
/// </remarks>
internal ref struct FontDataReader
{
    private readonly ReadOnlySpan<byte> _data;
    private int _position;
    private bool _faulted;

    /// <summary>Initializes a reader at the start of the data.</summary>
    /// <param name="data">The bytes to read. The reader does not copy them.</param>
    public FontDataReader(ReadOnlySpan<byte> data)
    {
        _data = data;
        _position = 0;
        _faulted = false;
    }

    private FontDataReader(bool faulted)
    {
        _data = default;
        _position = 0;
        _faulted = faulted;
    }

    /// <summary>Gets the bytes the reader works on.</summary>
    public readonly ReadOnlySpan<byte> Data => _data;

    /// <summary>Gets the number of bytes of the data.</summary>
    public readonly int Length => _data.Length;

    /// <summary>Gets the offset of the next byte to read, from the start of the data.</summary>
    public readonly int Position => _position;

    /// <summary>Gets the number of bytes after <see cref="Position"/>.</summary>
    public readonly int Remaining => _data.Length - _position;

    /// <summary>Gets a value indicating whether a read, seek, skip or slice went outside the data; the state is permanent.</summary>
    public readonly bool IsFaulted => _faulted;

    /// <summary>Gets a value indicating whether no byte is left to read.</summary>
    public readonly bool IsAtEnd => _position >= _data.Length;

    /// <summary>Tells whether a range lies inside data of a given length, without any overflow.</summary>
    /// <param name="dataLength">The length of the data; not negative.</param>
    /// <param name="offset">The offset of the range.</param>
    /// <param name="length">The length of the range.</param>
    /// <returns><see langword="true"/> when <paramref name="offset"/> and <paramref name="length"/> are not negative and <c>offset + length</c> is at most <paramref name="dataLength"/>.</returns>
    public static bool IsRangeValid(long dataLength, long offset, long length)
    {
        return dataLength >= 0 && offset >= 0 && length >= 0 && offset <= dataLength && length <= dataLength - offset;
    }

    /// <summary>Tells whether the next bytes can be read, without consuming them or faulting.</summary>
    /// <param name="byteCount">The number of bytes.</param>
    /// <returns><see langword="true"/> when the reader is not faulted, <paramref name="byteCount"/> is not negative and that many bytes remain.</returns>
    public readonly bool CanRead(long byteCount)
    {
        return !_faulted && byteCount >= 0 && byteCount <= Remaining;
    }

    /// <summary>
    /// Checks that a table count is possible: <paramref name="count"/> elements of <paramref name="elementSize"/> bytes must fit
    /// in the remaining data. Nothing is consumed. A failed check faults the reader.
    /// </summary>
    /// <param name="count">The count read from the font; it may be negative or huge.</param>
    /// <param name="elementSize">The size of one element in bytes; at least 0.</param>
    /// <returns><see langword="true"/> when the elements fit; <see langword="false"/> when the reader is now faulted.</returns>
    public bool CheckCount(long count, int elementSize)
    {
        if (_faulted || count < 0 || elementSize < 0 || (elementSize > 0 && count > Remaining / elementSize))
        {
            _faulted = true;
            return false;
        }

        return true;
    }

    /// <summary>Moves to an offset from the start of the data. The end of the data is a valid position.</summary>
    /// <param name="position">The new position.</param>
    /// <returns><see langword="true"/> on success; <see langword="false"/> when the position is outside the data, which faults the reader.</returns>
    public bool Seek(long position)
    {
        if (_faulted || position < 0 || position > _data.Length)
        {
            _faulted = true;
            return false;
        }

        _position = (int)position;
        return true;
    }

    /// <summary>Skips bytes.</summary>
    /// <param name="count">The number of bytes; it must not be negative.</param>
    /// <returns><see langword="true"/> on success; <see langword="false"/> when fewer bytes remain, which faults the reader.</returns>
    public bool Skip(long count)
    {
        if (!CanRead(count))
        {
            _faulted = true;
            return false;
        }

        _position += (int)count;
        return true;
    }

    /// <summary>Reads one unsigned byte (<c>uint8</c>).</summary>
    /// <returns>The value, or 0 when the reader is or becomes faulted.</returns>
    public byte ReadByte()
    {
        if (!Take(1))
        {
            return 0;
        }

        byte value = _data[_position];
        _position++;
        return value;
    }

    /// <summary>Reads one signed byte (<c>int8</c>).</summary>
    /// <returns>The value, or 0 when the reader is or becomes faulted.</returns>
    public sbyte ReadSByte()
    {
        return unchecked((sbyte)ReadByte());
    }

    /// <summary>Reads a big-endian <c>uint16</c>.</summary>
    /// <returns>The value, or 0 when the reader is or becomes faulted.</returns>
    public ushort ReadUInt16()
    {
        if (!Take(2))
        {
            return 0;
        }

        ushort value = BinaryPrimitives.ReadUInt16BigEndian(_data.Slice(_position));
        _position += 2;
        return value;
    }

    /// <summary>Reads a big-endian <c>int16</c> (also <c>FWORD</c> and <c>F2DOT14</c> in raw form).</summary>
    /// <returns>The value, or 0 when the reader is or becomes faulted.</returns>
    public short ReadInt16()
    {
        return unchecked((short)ReadUInt16());
    }

    /// <summary>Reads a big-endian <c>uint24</c>.</summary>
    /// <returns>The value, or 0 when the reader is or becomes faulted.</returns>
    public uint ReadUInt24()
    {
        if (!Take(3))
        {
            return 0;
        }

        uint value = ((uint)_data[_position] << 16) | ((uint)_data[_position + 1] << 8) | _data[_position + 2];
        _position += 3;
        return value;
    }

    /// <summary>Reads a big-endian <c>uint32</c> (also <c>Offset32</c> and <c>Tag</c>).</summary>
    /// <returns>The value, or 0 when the reader is or becomes faulted.</returns>
    public uint ReadUInt32()
    {
        if (!Take(4))
        {
            return 0;
        }

        uint value = BinaryPrimitives.ReadUInt32BigEndian(_data.Slice(_position));
        _position += 4;
        return value;
    }

    /// <summary>Reads a big-endian <c>int32</c> (also <c>Fixed</c> in raw 16.16 form).</summary>
    /// <returns>The value, or 0 when the reader is or becomes faulted.</returns>
    public int ReadInt32()
    {
        return unchecked((int)ReadUInt32());
    }

    /// <summary>Reads a big-endian <c>int64</c> (<c>LONGDATETIME</c>).</summary>
    /// <returns>The value, or 0 when the reader is or becomes faulted.</returns>
    public long ReadInt64()
    {
        if (!Take(8))
        {
            return 0;
        }

        long value = BinaryPrimitives.ReadInt64BigEndian(_data.Slice(_position));
        _position += 8;
        return value;
    }

    /// <summary>Reads a four-byte tag as a big-endian <c>uint32</c>; see <see cref="SfntTag"/>.</summary>
    /// <returns>The tag, or 0 when the reader is or becomes faulted.</returns>
    public uint ReadTag()
    {
        return ReadUInt32();
    }

    /// <summary>Reads a number of bytes without copying them.</summary>
    /// <param name="count">The number of bytes; it must not be negative.</param>
    /// <returns>The bytes, or an empty span when fewer remain or the reader is faulted (which faults the reader).</returns>
    public ReadOnlySpan<byte> ReadBytes(long count)
    {
        if (!CanRead(count))
        {
            _faulted = true;
            return default;
        }

        ReadOnlySpan<byte> bytes = _data.Slice(_position, (int)count);
        _position += (int)count;
        return bytes;
    }

    /// <summary>Reads a <c>uint16</c> without moving.</summary>
    /// <returns>The value, or 0 when the reader is or becomes faulted.</returns>
    public ushort PeekUInt16()
    {
        if (!Take(2))
        {
            return 0;
        }

        return BinaryPrimitives.ReadUInt16BigEndian(_data.Slice(_position));
    }

    /// <summary>Reads a <c>uint16</c> at an offset from the start of the data, without moving.</summary>
    /// <param name="offset">The offset.</param>
    /// <returns>The value, or 0 when the offset is outside the data (which faults the reader).</returns>
    public ushort ReadUInt16At(long offset)
    {
        if (_faulted || !IsRangeValid(_data.Length, offset, 2))
        {
            _faulted = true;
            return 0;
        }

        return BinaryPrimitives.ReadUInt16BigEndian(_data.Slice((int)offset));
    }

    /// <summary>Reads a <c>uint32</c> at an offset from the start of the data, without moving.</summary>
    /// <param name="offset">The offset.</param>
    /// <returns>The value, or 0 when the offset is outside the data (which faults the reader).</returns>
    public uint ReadUInt32At(long offset)
    {
        if (_faulted || !IsRangeValid(_data.Length, offset, 4))
        {
            _faulted = true;
            return 0;
        }

        return BinaryPrimitives.ReadUInt32BigEndian(_data.Slice((int)offset));
    }

    /// <summary>
    /// Makes a reader over a range of the data, for a subtable that an offset field points to. Offsets inside the subtable are
    /// relative to its start, as in OpenType.
    /// </summary>
    /// <param name="offset">The offset of the range from the start of this reader's data.</param>
    /// <param name="length">The length of the range.</param>
    /// <returns>The new reader at position 0, or a faulted empty reader when the range is outside the data (which faults this reader too).</returns>
    public FontDataReader Slice(long offset, long length)
    {
        if (_faulted || !IsRangeValid(_data.Length, offset, length))
        {
            _faulted = true;
            return new FontDataReader(faulted: true);
        }

        return new FontDataReader(_data.Slice((int)offset, (int)length));
    }

    /// <summary>Makes a reader from an offset to the end of the data; see <see cref="Slice(long, long)"/>.</summary>
    /// <param name="offset">The offset of the range from the start of this reader's data.</param>
    /// <returns>The new reader, or a faulted empty reader when the offset is outside the data (which faults this reader too).</returns>
    public FontDataReader SliceFrom(long offset)
    {
        return Slice(offset, _data.Length - offset);
    }

    private bool Take(int size)
    {
        if (_faulted || size > _data.Length - _position)
        {
            _faulted = true;
            return false;
        }

        return true;
    }
}
