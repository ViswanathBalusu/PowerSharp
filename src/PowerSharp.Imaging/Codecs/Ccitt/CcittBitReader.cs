// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;

namespace PowerSharp.Imaging.Codecs.Ccitt;

/// <summary>
/// A bounded bit reader over the bytes of a CCITT stream. The bits are taken from each byte most significant bit first (the order of PDF
/// <c>CCITTFaxDecode</c> and of TIFF FillOrder 1) or least significant bit first (TIFF FillOrder 2); in both orders the first bit read
/// is the first bit of the code, so a code value is the bits read with the first one as the most significant.
/// </summary>
/// <remarks>
/// <para>
/// The reader never reads outside the data. <see cref="Peek"/> returns zero bits for the positions past the end (and a caller that
/// needs to know compares with <see cref="BitsRemaining"/>); <see cref="TryRead"/>, <see cref="TrySkip"/> and <see cref="TrySeek"/>
/// refuse, without moving, whatever would pass the end. Nothing here throws for the content of the data; an argument that is out of
/// range is a programming error and raises <see cref="ArgumentOutOfRangeException"/>.
/// </para>
/// <para>This is a <c>ref struct</c> over a <see cref="ReadOnlySpan{T}"/>: pass it by <c>ref</c>, do not copy it to keep a position.</para>
/// </remarks>
internal ref struct CcittBitReader
{
    /// <summary>The most bits that <see cref="Peek"/> and <see cref="TryRead"/> deliver at once.</summary>
    internal const int MaxBitsAtOnce = 32;

    // A window of five bytes holds any 32 bits that start inside its first byte (7 + 32 = 39 <= 40).
    private const int WindowBytes = 5;

    private const int WindowBits = WindowBytes * 8;

    private static readonly byte[] s_reversed = BuildReversedBytes();

    private readonly ReadOnlySpan<byte> _data;

    private readonly bool _leastSignificantBitFirst;

    private readonly long _bitLength;

    private long _position;

    /// <summary>Starts a reader at the first bit of <paramref name="data"/>.</summary>
    /// <param name="data">The encoded bytes; they must stay unchanged while the reader is used.</param>
    /// <param name="leastSignificantBitFirst">True to read each byte from its least significant bit (TIFF FillOrder 2).</param>
    internal CcittBitReader(ReadOnlySpan<byte> data, bool leastSignificantBitFirst = false)
    {
        _data = data;
        _leastSignificantBitFirst = leastSignificantBitFirst;
        _bitLength = (long)data.Length * 8;
        _position = 0;
    }

    /// <summary>Gets the index of the next bit to read, counted from the first bit of the data.</summary>
    internal readonly long Position => _position;

    /// <summary>Gets the number of bits in the data.</summary>
    internal readonly long BitLength => _bitLength;

    /// <summary>Gets the number of bits that are left to read.</summary>
    internal readonly long BitsRemaining => _bitLength - _position;

    /// <summary>Gets a value that tells whether all bits have been read.</summary>
    internal readonly bool IsAtEnd => _position >= _bitLength;

    /// <summary>Gets a value that tells whether the next bit is the first bit of a byte (true also at the end).</summary>
    internal readonly bool IsByteAligned => (_position & 7) == 0;

    /// <summary>Gets a value that tells whether bytes are read from their least significant bit.</summary>
    internal readonly bool LeastSignificantBitFirst => _leastSignificantBitFirst;

    /// <summary>
    /// Returns the next bits without moving. The first bit read is the most significant of the result; bits past the end of the data are
    /// zero.
    /// </summary>
    /// <param name="count">The number of bits, 0 to <see cref="MaxBitsAtOnce"/>.</param>
    /// <returns>The bits, right aligned.</returns>
    internal readonly uint Peek(int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(count, MaxBitsAtOnce);
        if (count == 0)
        {
            return 0;
        }

        long byteIndex = _position >> 3;
        int bitOffset = (int)(_position & 7);
        ulong window = LoadWindow(byteIndex);
        int shift = WindowBits - bitOffset - count;
        return (uint)((window >> shift) & ((1UL << count) - 1));
    }

    /// <summary>Reads and consumes the next bits.</summary>
    /// <param name="count">The number of bits, 0 to <see cref="MaxBitsAtOnce"/>.</param>
    /// <param name="value">The bits, right aligned; 0 when there are fewer than <paramref name="count"/> bits left.</param>
    /// <returns>False, with the reader unmoved, when fewer than <paramref name="count"/> bits are left.</returns>
    internal bool TryRead(int count, out uint value)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(count, MaxBitsAtOnce);
        if (count > BitsRemaining)
        {
            value = 0;
            return false;
        }

        value = Peek(count);
        _position += count;
        return true;
    }

    /// <summary>Moves forward over bits.</summary>
    /// <param name="count">The number of bits, not negative.</param>
    /// <returns>False, with the reader unmoved, when fewer than <paramref name="count"/> bits are left.</returns>
    internal bool TrySkip(long count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        if (count > BitsRemaining)
        {
            return false;
        }

        _position += count;
        return true;
    }

    /// <summary>Moves to an absolute bit position, forwards or backwards (for example to resynchronize or to undo a failed read).</summary>
    /// <param name="bitPosition">The position, 0 to <see cref="BitLength"/>.</param>
    /// <returns>False, with the reader unmoved, when the position is outside the data.</returns>
    internal bool TrySeek(long bitPosition)
    {
        if (bitPosition < 0 || bitPosition > _bitLength)
        {
            return false;
        }

        _position = bitPosition;
        return true;
    }

    /// <summary>Moves to the start of the next byte unless the reader is on a byte boundary already.</summary>
    /// <returns>The number of bits skipped, 0 to 7.</returns>
    internal int AlignToByte()
    {
        int skipped = (int)(-_position & 7);
        _position += skipped;
        return skipped;
    }

    /// <summary>Consumes the zero bits that come next, up to the first one bit or the end of the data.</summary>
    /// <returns>The number of zero bits consumed; the reader stands on the one bit that ended them (or at the end).</returns>
    internal long SkipZeroBits()
    {
        long skipped = 0;
        while (!IsAtEnd)
        {
            int chunk = (int)Math.Min(MaxBitsAtOnce, BitsRemaining);
            uint bits = Peek(chunk);
            if (bits == 0)
            {
                skipped += chunk;
                _position += chunk;
                continue;
            }

            int zeros = BitOperations.LeadingZeroCount(bits) - (32 - chunk);
            skipped += zeros;
            _position += zeros;
            break;
        }

        return skipped;
    }

    private static byte[] BuildReversedBytes()
    {
        byte[] table = new byte[256];
        for (int value = 0; value < table.Length; value++)
        {
            int reversed = 0;
            for (int bit = 0; bit < 8; bit++)
            {
                reversed |= ((value >> bit) & 1) << (7 - bit);
            }

            table[value] = (byte)reversed;
        }

        return table;
    }

    private readonly ulong LoadWindow(long byteIndex)
    {
        ReadOnlySpan<byte> data = _data;
        ulong window = 0;
        for (int i = 0; i < WindowBytes; i++)
        {
            long at = byteIndex + i;
            byte value = 0;
            if (at < data.Length)
            {
                value = _leastSignificantBitFirst ? s_reversed[data[(int)at]] : data[(int)at];
            }

            window = (window << 8) | value;
        }

        return window;
    }
}
