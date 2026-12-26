// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using PowerSharp.Text.Fonts.OpenType;

namespace PowerSharp.Text.Embedding;

/// <summary>What is wrong with the points of a glyph.</summary>
internal enum TripletFault
{
    /// <summary>Nothing.</summary>
    None = 0,

    /// <summary>The data ends inside the coordinates.</summary>
    Truncated,

    /// <summary>A coordinate is outside the 16-bit range.</summary>
    OutOfRange,
}

/// <summary>
/// Turns the points of a simple glyph from the coordinate triplets of WOFF 2.0 ("Triplet encoding") and MicroType Express (section 5.11), which are the same, into the
/// flags and coordinates of a <c>glyf</c> table in the usual compact form: repeated flags, one-byte deltas where they fit and none for 0.
/// </summary>
/// <remarks>
/// A font has 100,000 points and more, whose encodings follow no pattern that a processor could predict. So a point takes no branch: a table has the bits of the 128
/// encodings, a coordinate is always written with two bytes and the position moves by those that count. The arrays are used again for the next glyph.
/// </remarks>
internal sealed class TripletPoints
{
    private const int OnCurvePoint = 0x01;
    private const int RepeatFlag = 0x08;
    private const int XIsSameOrPositive = 0x10;
    private const int YIsSameOrPositive = 0x20;
    private const int OverlapSimple = 0x40;

    private static readonly Encoding[] s_encodings = CreateEncodings();

    private byte[] _flags = [];
    private byte[] _xs = [];
    private byte[] _ys = [];
    private int _count;
    private int _xLength;
    private int _yLength;

    /// <summary>Gets the smallest x of the points, or <see cref="int.MaxValue"/> when there are none.</summary>
    internal int XMin { get; private set; }

    /// <summary>Gets the smallest y of the points, or <see cref="int.MaxValue"/> when there are none.</summary>
    internal int YMin { get; private set; }

    /// <summary>Gets the largest x of the points, or <see cref="int.MinValue"/> when there are none.</summary>
    internal int XMax { get; private set; }

    /// <summary>Gets the largest y of the points, or <see cref="int.MinValue"/> when there are none.</summary>
    internal int YMax { get; private set; }

    /// <summary>Reads the points of a glyph.</summary>
    /// <param name="flags">The flag byte of each point: its low seven bits select the encoding, the high one marks a point off the curve.</param>
    /// <param name="data">The triplets; afterwards the reader is behind them, unless there is a fault.</param>
    /// <param name="overlaps">Whether the first flag says that contours overlap.</param>
    /// <returns>What is wrong with them.</returns>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    internal TripletFault Read(scoped ReadOnlySpan<byte> flags, ref FontDataReader data, bool overlaps = false)
    {
        // Two bytes are written for each coordinate also when none counts.
        int count = flags.Length;
        if (_flags.Length < count)
        {
            int size = Math.Max(count, 256);
            (_flags, _xs, _ys) = (new byte[size], new byte[(2 * size) + 2], new byte[(2 * size) + 2]);
        }

        byte[] output = _flags;
        byte[] xs = _xs;
        byte[] ys = _ys;
        Encoding[] encodings = s_encodings;
        ReadOnlySpan<byte> rest = data.Data[data.Position..];
        int position = 0;
        int xPosition = 0;
        int yPosition = 0;
        int x = 0;
        int y = 0;
        int xMin = int.MaxValue;
        int yMin = int.MaxValue;
        int xMax = int.MinValue;
        int yMax = int.MinValue;
        for (int p = 0; p < flags.Length; p++)
        {
            int flag = flags[p];
            Encoding encoding = encodings[flag & 0x7F];
            uint word = rest.Length - position >= sizeof(uint) ? BinaryPrimitives.ReadUInt32BigEndian(rest[position..]) : ReadTail(rest[position..]);
            position += encoding.Bytes;
            if (position > rest.Length)
            {
                return TripletFault.Truncated;
            }

            int dx = ((((int)(word >> encoding.XShift) & encoding.XMask) + encoding.XBase) ^ encoding.XSign) - encoding.XSign;
            int dy = ((((int)(word >> encoding.YShift) & encoding.YMask) + encoding.YBase) ^ encoding.YSign) - encoding.YSign;
            x += dx;
            y += dy;
            if ((x - short.MinValue | y - short.MinValue) is < 0 or > ushort.MaxValue)
            {
                return TripletFault.OutOfRange;
            }

            xMin = Math.Min(xMin, x);
            yMin = Math.Min(yMin, y);
            xMax = Math.Max(xMax, x);
            yMax = Math.Max(yMax, y);
            int bits = Write(xs, ref xPosition, dx) | (Write(ys, ref yPosition, dy) << 1);
            output[p] = (byte)(bits | (OnCurvePoint ^ (flag >> 7)));
        }

        if (overlaps && count > 0)
        {
            output[0] |= OverlapSimple;
        }

        (_count, _xLength, _yLength) = (count, xPosition, yPosition);
        (XMin, YMin, XMax, YMax) = (xMin, yMin, xMax, yMax);
        data.Skip(position);
        return TripletFault.None;
    }

    /// <summary>Writes the flags and the coordinates.</summary>
    /// <param name="glyph">The glyph; from the position on it has room for five bytes a point.</param>
    /// <param name="position">Where the flags begin.</param>
    /// <returns>The position after the coordinates.</returns>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    internal int Write(Span<byte> glyph, int position)
    {
        // The last flag is written again with its count for each repetition. A flag that is not repeated has the next one, or a coordinate, in the place of the count.
        int last = -1;
        int repeat = 0;
        int length = 0;
        foreach (byte flag in _flags.AsSpan(0, _count))
        {
            if (flag == last && repeat < byte.MaxValue)
            {
                repeat++;
                glyph[position] = (byte)(flag | RepeatFlag);
                glyph[position + 1] = (byte)repeat;
                length = 2;
                continue;
            }

            position += length;
            glyph[position] = flag;
            last = flag;
            repeat = 0;
            length = 1;
        }

        position += length;
        _xs.AsSpan(0, _xLength).CopyTo(glyph[position..]);
        position += _xLength;
        _ys.AsSpan(0, _yLength).CopyTo(glyph[position..]);
        return position + _yLength;
    }

    // Writes a delta: nothing for 0, one byte for its size up to 255, else an int16. Returns the bits for x of the flag; those for y are one place higher.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int Write(byte[] output, ref int position, int delta)
    {
        int size = Math.Abs(delta);
        int isZero = (size - 1) >>> 31;
        int isShort = (size - 256) >>> 31;
        int isPositive = -delta >>> 31;
        int value = delta + (((size << 8) - delta) & -isShort);
        BinaryPrimitives.WriteUInt16BigEndian(output.AsSpan(position), unchecked((ushort)value));
        position += 2 - isShort - isZero;
        return ((isShort - isZero) << 1) | ((isZero | (isShort & isPositive)) << 4);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static uint ReadTail(ReadOnlySpan<byte> rest)
    {
        uint word = 0;
        for (int i = 0; i < rest.Length; i++)
        {
            word |= (uint)rest[i] << (24 - (8 * i));
        }

        return word;
    }

    private static Encoding[] CreateEncodings()
    {
        var encodings = new Encoding[128];
        for (int code = 0; code < encodings.Length; code++)
        {
            int xSign = (code & 1) - 1;
            int ySign = ((code >> 1) & 1) - 1;
            encodings[code] = code switch
            {
                < 10 => new Encoding(1, 0, 0, 0, 0, 24, 0xFF, (code & 14) << 7, xSign),
                < 20 => new Encoding(1, 24, 0xFF, ((code - 10) & 14) << 7, xSign, 0, 0, 0, 0),
                < 84 => new Encoding(1, 28, 0x0F, 1 + ((code - 20) & 0x30), xSign, 24, 0x0F, 1 + (((code - 20) & 0x0C) << 2), ySign),
                < 120 => new Encoding(2, 24, 0xFF, 1 + (((code - 84) / 12) << 8), xSign, 16, 0xFF, 1 + ((((code - 84) % 12) >> 2) << 8), ySign),
                < 124 => new Encoding(3, 20, 0xFFF, 0, xSign, 8, 0xFFF, 0, ySign),
                _ => new Encoding(4, 16, 0xFFFF, 0, xSign, 0, 0xFFFF, 0, ySign),
            };
        }

        return encodings;
    }

    // One of the 128 encodings: how many bytes it has and, for each coordinate, where its bits are in the first four bytes, what is added to them, and -1 for a negative one.
    private readonly struct Encoding(int bytes, int xShift, int xMask, int xBase, int xSign, int yShift, int yMask, int yBase, int ySign)
    {
        internal readonly ushort XMask = (ushort)xMask;
        internal readonly ushort YMask = (ushort)yMask;
        internal readonly ushort XBase = (ushort)xBase;
        internal readonly ushort YBase = (ushort)yBase;
        internal readonly byte Bytes = (byte)bytes;
        internal readonly byte XShift = (byte)xShift;
        internal readonly byte YShift = (byte)yShift;
        internal readonly sbyte XSign = (sbyte)xSign;
        internal readonly sbyte YSign = (sbyte)ySign;
    }
}
