// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;

namespace PowerSharp.Import.Pdf.Codecs.Jbig2;

/// <summary>Reads bits from JBIG2 data, the highest bit of a byte first. Past the end it returns zeros and <see cref="HasFailed"/> becomes true.</summary>
/// <param name="data">The data.</param>
internal sealed class Jbig2BitReader(ReadOnlyMemory<byte> data)
{
    private long _position;

    /// <summary>Gets a value that tells whether a bit past the end was read or a code was invalid; the values read since then mean nothing.</summary>
    public bool HasFailed { get; private set; }

    /// <summary>Gets the index of the byte that holds the next bit.</summary>
    public int BytePosition => (int)Math.Min(_position >> 3, data.Length);

    /// <summary>Gets the bytes from <see cref="BytePosition"/> on.</summary>
    public ReadOnlyMemory<byte> Rest => data[BytePosition..];

    /// <summary>Records that the data is invalid.</summary>
    public void Fail()
    {
        HasFailed = true;
    }

    /// <summary>Reads bits.</summary>
    /// <param name="count">The number of bits, at most 32.</param>
    /// <returns>The bits as an unsigned number.</returns>
    public uint Read(int count)
    {
        if (_position + count > (long)data.Length << 3)
        {
            HasFailed = true;
            _position = (long)data.Length << 3;
            return 0;
        }

        ReadOnlySpan<byte> bytes = data.Span;
        uint value = 0;
        for (int i = 0; i < count; i++, _position++)
        {
            value = (value << 1) | (uint)((bytes[(int)(_position >> 3)] >> (7 - (int)(_position & 7))) & 1);
        }

        return value;
    }

    /// <summary>Reads a signed number of 32 bits.</summary>
    /// <returns>The number.</returns>
    public int ReadSigned()
    {
        return (int)Read(32);
    }

    /// <summary>Moves to the next byte boundary.</summary>
    public void Align()
    {
        _position = (_position + 7) & ~7L;
    }

    /// <summary>Takes whole bytes from a byte boundary.</summary>
    /// <param name="count">The number of bytes.</param>
    /// <returns>The bytes; fewer when the data ends earlier.</returns>
    public ReadOnlyMemory<byte> Take(long count)
    {
        ReadOnlyMemory<byte> rest = Rest;
        if (count < 0 || count > rest.Length)
        {
            HasFailed = true;
            count = rest.Length;
        }

        _position += count << 3;
        return rest[..(int)count];
    }
}

/// <summary>What a line of a Huffman table stands for.</summary>
internal enum HuffmanLineKind : byte
{
    /// <summary>The lowest value of the line plus the bits that follow the prefix.</summary>
    Range = 0,

    /// <summary>The highest value of the line minus the bits that follow the prefix.</summary>
    LowerRange,

    /// <summary>The out-of-band value.</summary>
    OutOfBand,
}

/// <summary>A line of a Huffman table (ITU-T T.88 section B.2).</summary>
/// <param name="PrefixLength">The length of the prefix; 0 for a line that is not used.</param>
/// <param name="RangeLength">The number of bits after the prefix.</param>
/// <param name="Low">The value that the bits are added to or taken from.</param>
/// <param name="Kind">What the line stands for.</param>
internal readonly record struct HuffmanLine(int PrefixLength, int RangeLength, long Low, HuffmanLineKind Kind = HuffmanLineKind.Range);

/// <summary>A Huffman table: the lines with the prefix codes that section B.3 of ITU-T T.88 assigns to them.</summary>
internal sealed class HuffmanTable
{
    /// <summary>The longest prefix that is decoded. A longer one cannot be needed for the lines that a segment of the size limits can hold.</summary>
    public const int MaxPrefixLength = 32;

    private readonly HuffmanLine[] _lines;
    private readonly int[] _order;
    private readonly long[] _firstCode = new long[MaxPrefixLength + 1];
    private readonly int[] _count = new int[MaxPrefixLength + 1];
    private readonly int[] _offset = new int[MaxPrefixLength + 1];

    /// <summary>Initializes a table; the prefix lengths are at most <see cref="MaxPrefixLength"/>.</summary>
    /// <param name="lines">The lines in the order of the standard, which decides the codes.</param>
    public HuffmanTable(HuffmanLine[] lines)
    {
        _lines = lines;
        _order = new int[lines.Length];
        foreach (HuffmanLine line in lines)
        {
            _count[line.PrefixLength]++;
        }

        _count[0] = 0;
        for (int length = 1; length <= MaxPrefixLength; length++)
        {
            _firstCode[length] = (_firstCode[length - 1] + _count[length - 1]) << 1;
            _offset[length] = _offset[length - 1] + _count[length - 1];
        }

        int[] next = [.. _offset];
        for (int i = 0; i < lines.Length; i++)
        {
            if (lines[i].PrefixLength > 0)
            {
                _order[next[lines[i].PrefixLength]++] = i;
            }
        }
    }

    /// <summary>Gets the lines.</summary>
    public IReadOnlyList<HuffmanLine> Lines => _lines;

    /// <summary>Gets a value that tells whether the table can code the out-of-band value.</summary>
    public bool HasOutOfBand => Array.Exists(_lines, static line => line.Kind == HuffmanLineKind.OutOfBand);

    /// <summary>Reads the index of a line; the bits after the prefix are left.</summary>
    /// <param name="reader">The reader, which fails when no code matches.</param>
    /// <returns>The index, or -1.</returns>
    public int DecodeLine(Jbig2BitReader reader)
    {
        long code = 0;
        for (int length = 1; length <= MaxPrefixLength && !reader.HasFailed; length++)
        {
            code = (code << 1) | reader.Read(1);
            long index = code - _firstCode[length];
            if (index >= 0 && index < _count[length])
            {
                return reader.HasFailed ? -1 : _order[_offset[length] + (int)index];
            }
        }

        reader.Fail();
        return -1;
    }

    /// <summary>Reads a value (section B.4).</summary>
    /// <param name="reader">The reader, which fails when the data is invalid.</param>
    /// <returns>The value, or <see langword="null"/> for the out-of-band value and after a failure.</returns>
    public long? Decode(Jbig2BitReader reader)
    {
        int index = DecodeLine(reader);
        if (index < 0)
        {
            return null;
        }

        HuffmanLine line = _lines[index];
        long offset = reader.Read(line.RangeLength);
        return line.Kind switch
        {
            HuffmanLineKind.OutOfBand => null,
            HuffmanLineKind.LowerRange => line.Low - offset,
            _ => line.Low + offset,
        };
    }
}

/// <summary>The Huffman tables of ITU-T T.88 annex B: the standard tables B.1 to B.15, and those that a segment brings.</summary>
internal static class HuffmanTables
{
    private const HuffmanLineKind Lower = HuffmanLineKind.LowerRange;
    private const HuffmanLineKind Oob = HuffmanLineKind.OutOfBand;

    private static readonly HuffmanTable?[] s_standard = new HuffmanTable?[16];

    /// <summary>Gets a standard table.</summary>
    /// <param name="number">The number after "B.", 1 to 15.</param>
    /// <returns>The table.</returns>
    public static HuffmanTable Standard(int number)
    {
        return s_standard[number] ??= new HuffmanTable(StandardLines(number));
    }

    /// <summary>Reads the table of a tables segment (section B.2).</summary>
    /// <param name="data">The data of the segment.</param>
    /// <param name="work">Pays for the lines.</param>
    /// <returns>The table, or <see langword="null"/> when the data is invalid.</returns>
    public static HuffmanTable? Read(ReadOnlyMemory<byte> data, Jbig2Work work)
    {
        var reader = new Jbig2BitReader(data);
        uint flags = reader.Read(8);
        int prefixBits = (int)((flags >> 1) & 7) + 1;
        int rangeBits = (int)((flags >> 4) & 7) + 1;
        long low = reader.ReadSigned();
        long high = reader.ReadSigned();
        List<HuffmanLine> lines = [];
        long current = low;
        do
        {
            uint prefix = reader.Read(prefixBits);
            uint range = reader.Read(rangeBits);
            if (reader.HasFailed || range > 32 || prefix > HuffmanTable.MaxPrefixLength || !work.Pay(Jbig2Work.ObjectPrice))
            {
                return null;
            }

            lines.Add(new HuffmanLine((int)prefix, (int)range, current));
            current += 1L << (int)range;
        }
        while (current < high);

        lines.Add(new HuffmanLine((int)reader.Read(prefixBits), 32, low - 1, Lower));
        lines.Add(new HuffmanLine((int)reader.Read(prefixBits), 32, high));
        if ((flags & 1) != 0)
        {
            lines.Add(new HuffmanLine((int)reader.Read(prefixBits), 0, 0, Oob));
        }

        return reader.HasFailed || lines.Exists(static line => line.PrefixLength > HuffmanTable.MaxPrefixLength) ? null : new HuffmanTable([.. lines]);
    }

    /// <summary>Reads the codes of the symbol identifiers of a text region (section 7.4.3.1.7).</summary>
    /// <param name="reader">The reader, which ends at a byte boundary.</param>
    /// <param name="symbols">The number of symbols, which are paid for.</param>
    /// <returns>The table, whose line numbers are the identifiers, or <see langword="null"/> when the data is invalid.</returns>
    public static HuffmanTable? ReadSymbolIds(Jbig2BitReader reader, int symbols)
    {
        const int RunCodes = 35;
        var runs = new HuffmanLine[RunCodes];
        for (int i = 0; i < RunCodes; i++)
        {
            runs[i] = new HuffmanLine((int)reader.Read(4), 0, i);
        }

        var runTable = new HuffmanTable(runs);
        var lines = new HuffmanLine[symbols];
        int count = 0;
        while (count < symbols)
        {
            int run = runTable.DecodeLine(reader);
            (int length, int repeat) = run switch
            {
                32 => (count == 0 ? -1 : lines[count - 1].PrefixLength, (int)reader.Read(2) + 3),
                33 => (0, (int)reader.Read(3) + 3),
                34 => (0, (int)reader.Read(7) + 11),
                _ => (run, 1),
            };
            if (reader.HasFailed || length < 0 || repeat > symbols - count)
            {
                return null;
            }

            for (int i = 0; i < repeat; i++, count++)
            {
                lines[count] = new HuffmanLine(length, 0, count);
            }
        }

        reader.Align();
        return new HuffmanTable(lines);
    }

    /// <summary>Gets the number of bits that number that many things.</summary>
    /// <param name="count">The number of things.</param>
    /// <returns>The logarithm to the base 2, rounded up; 0 for one thing or none.</returns>
    public static int BitsFor(long count)
    {
        return count <= 1 ? 0 : 64 - BitOperations.LeadingZeroCount((ulong)(count - 1));
    }

    private static HuffmanLine[] StandardLines(int number)
    {
        return number switch
        {
            1 => [new(1, 4, 0), new(2, 8, 16), new(3, 16, 272), new(3, 32, 65808)],
            2 => [new(1, 0, 0), new(2, 0, 1), new(3, 0, 2), new(4, 3, 3), new(5, 6, 11), new(6, 32, 75), new(6, 0, 0, Oob)],
            3 =>
            [
                new(8, 8, -256), new(1, 0, 0), new(2, 0, 1), new(3, 0, 2), new(4, 3, 3), new(5, 6, 11), new(8, 32, -257, Lower), new(7, 32, 75), new(6, 0, 0, Oob),
            ],
            4 => [new(1, 0, 1), new(2, 0, 2), new(3, 0, 3), new(4, 3, 4), new(5, 6, 12), new(5, 32, 76)],
            5 => [new(7, 8, -255), new(1, 0, 1), new(2, 0, 2), new(3, 0, 3), new(4, 3, 4), new(5, 6, 12), new(7, 32, -256, Lower), new(6, 32, 76)],
            6 =>
            [
                new(5, 10, -2048), new(4, 9, -1024), new(4, 8, -512), new(4, 7, -256), new(5, 6, -128), new(5, 5, -64), new(4, 5, -32), new(2, 7, 0),
                new(3, 7, 128), new(3, 8, 256), new(4, 9, 512), new(4, 10, 1024), new(6, 32, -2049, Lower), new(6, 32, 2048),
            ],
            7 =>
            [
                new(4, 9, -1024), new(3, 8, -512), new(4, 7, -256), new(5, 6, -128), new(5, 5, -64), new(4, 5, -32), new(4, 5, 0), new(5, 5, 32), new(5, 6, 64),
                new(4, 7, 128), new(3, 8, 256), new(3, 9, 512), new(3, 10, 1024), new(5, 32, -1025, Lower), new(5, 32, 2048),
            ],
            8 =>
            [
                new(8, 3, -15), new(9, 1, -7), new(8, 1, -5), new(9, 0, -3), new(7, 0, -2), new(4, 0, -1), new(2, 1, 0), new(5, 0, 2), new(6, 0, 3), new(3, 4, 4),
                new(6, 1, 20), new(4, 4, 22), new(4, 5, 38), new(5, 6, 70), new(5, 7, 134), new(6, 7, 262), new(7, 8, 390), new(6, 10, 646),
                new(9, 32, -16, Lower), new(9, 32, 1670), new(2, 0, 0, Oob),
            ],
            9 =>
            [
                new(8, 4, -31), new(9, 2, -15), new(8, 2, -11), new(9, 1, -7), new(7, 1, -5), new(4, 1, -3), new(3, 1, -1), new(3, 1, 1), new(5, 1, 3),
                new(6, 1, 5), new(3, 5, 7), new(6, 2, 39), new(4, 5, 43), new(4, 6, 75), new(5, 7, 139), new(5, 8, 267), new(6, 8, 523), new(7, 9, 779),
                new(6, 11, 1291), new(9, 32, -32, Lower), new(9, 32, 3339), new(2, 0, 0, Oob),
            ],
            10 =>
            [
                new(7, 4, -21), new(8, 0, -5), new(7, 0, -4), new(5, 0, -3), new(2, 2, -2), new(5, 0, 2), new(6, 0, 3), new(7, 0, 4), new(8, 0, 5), new(2, 6, 6),
                new(5, 5, 70), new(6, 5, 102), new(6, 6, 134), new(6, 7, 198), new(6, 8, 326), new(6, 9, 582), new(6, 10, 1094), new(7, 11, 2118),
                new(8, 32, -22, Lower), new(8, 32, 4166), new(2, 0, 0, Oob),
            ],
            11 =>
            [
                new(1, 0, 1), new(2, 1, 2), new(4, 0, 4), new(4, 1, 5), new(5, 1, 7), new(5, 2, 9), new(6, 2, 13), new(7, 2, 17), new(7, 3, 21), new(7, 4, 29),
                new(7, 5, 45), new(7, 6, 77), new(7, 32, 141),
            ],
            12 =>
            [
                new(1, 0, 1), new(2, 0, 2), new(3, 1, 3), new(5, 0, 5), new(5, 1, 6), new(6, 1, 8), new(7, 0, 10), new(7, 1, 11), new(7, 2, 13), new(7, 3, 17),
                new(7, 4, 25), new(8, 5, 41), new(8, 32, 73),
            ],
            13 =>
            [
                new(1, 0, 1), new(3, 0, 2), new(4, 0, 3), new(5, 0, 4), new(4, 1, 5), new(3, 3, 7), new(6, 1, 15), new(6, 2, 17), new(6, 3, 21), new(6, 4, 29),
                new(6, 5, 45), new(7, 6, 77), new(7, 32, 141),
            ],
            14 => [new(3, 0, -2), new(3, 0, -1), new(1, 0, 0), new(3, 0, 1), new(3, 0, 2)],
            _ =>
            [
                new(7, 4, -24), new(6, 2, -8), new(5, 1, -4), new(4, 0, -2), new(3, 0, -1), new(1, 0, 0), new(3, 0, 1), new(4, 0, 2), new(5, 1, 3), new(6, 2, 5),
                new(7, 4, 9), new(7, 32, -25, Lower), new(7, 32, 25),
            ],
        };
    }
}
