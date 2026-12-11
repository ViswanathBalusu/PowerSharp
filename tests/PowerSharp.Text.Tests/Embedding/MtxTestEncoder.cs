// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using PowerSharp.Text.Tests.Fonts.OpenType;

namespace PowerSharp.Text.Tests.Embedding;

/// <summary>Choices of <see cref="MtxTestEncoder"/>.</summary>
internal sealed record MtxTestOptions
{
    /// <summary>Gets the MTX version byte; version 1 blocks have no run-length flag.</summary>
    public byte Version { get; init; } = 3;

    /// <summary>Gets a value indicating whether each block is run-length coded before LZCOMP (versions 2 and 3 only).</summary>
    public bool RunLength { get; init; }

    /// <summary>Gets a value indicating whether LZCOMP uses copy commands; otherwise only literals and DUP symbols.</summary>
    public bool Copies { get; init; } = true;

    /// <summary>Gets a value indicating whether LZCOMP uses the DUP2, DUP4 and DUP6 symbols.</summary>
    public bool Duplicates { get; init; } = true;

    /// <summary>Gets a value indicating whether an empty glyph is followed by a push count and a code size of 0 (section 5.8 read literally).</summary>
    public bool EmptyGlyphCounts { get; init; }

    /// <summary>Gets a value indicating whether every simple glyph stores its bounding box behind 0x7FFF.</summary>
    public bool ExplicitBoxes { get; init; }

    /// <summary>Gets a value indicating whether push values use the Hop3 and Hop4 codes.</summary>
    public bool HopCodes { get; init; } = true;

    /// <summary>Gets a value indicating whether the device metrics table is stored unchanged with the version 0xFFFF minus the real one.</summary>
    public bool StoreHdmx { get; init; }

    /// <summary>Gets a value indicating whether the vertical device metrics table is stored unchanged.</summary>
    public bool StoreVdmx { get; init; }

    /// <summary>Gets a value indicating whether the compact head table claims the short loca format whatever the original says.</summary>
    public bool ShortLocaFormat { get; init; }
}

/// <summary>
/// A MicroType Express encoder for the tests, written from the W3C Member Submission (2008) independently of the decoder: the Compact
/// Table Format (sections 4 to 7), LZCOMP with its three adaptive Huffman trees and the run-length pre-pass (section 3 and appendix C),
/// and the 10-byte header.
/// </summary>
internal static class MtxTestEncoder
{
    private const int PreloadSize = 7168;

    /// <summary>Encodes a TrueType font to MicroType Express.</summary>
    public static byte[] Encode(byte[] sfnt, MtxTestOptions? options = null)
    {
        options ??= new MtxTestOptions();
        (byte[] font, byte[] push, byte[] code) = ToCompactTables(sfnt, options);
        return Assemble(options.Version, Compress(font, options), Compress(push, options), Compress(code, options));
    }

    /// <summary>Joins three compressed blocks behind the header: version, copy limit and the offsets of blocks 2 and 3, 24-bit big-endian.</summary>
    public static byte[] Assemble(byte version, byte[] block1, byte[] block2, byte[] block3)
    {
        var output = new List<byte> { version };
        U24(output, 0x7FFFFF);
        U24(output, 10 + block1.Length);
        U24(output, 10 + block1.Length + block2.Length);
        output.AddRange(block1);
        output.AddRange(block2);
        output.AddRange(block3);
        return [.. output];
    }

    /// <summary>Builds the three uncompressed blocks: the font in the Compact Table Format, the push data and the glyph programs.</summary>
    public static (byte[] Font, byte[] Push, byte[] Code) ToCompactTables(byte[] sfnt, MtxTestOptions options)
    {
        uint version = BinaryPrimitives.ReadUInt32BigEndian(sfnt);
        List<(string Tag, byte[] Data)> tables = Woff2TestEncoder.ReadTables(sfnt);
        byte[]? Find(string tag)
        {
            return tables.FirstOrDefault(t => t.Tag == tag).Data;
        }

        var push = new List<byte>();
        var code = new List<byte>();
        var compact = new List<(string Tag, byte[] Data)>();
        foreach ((string tag, byte[] data) in tables)
        {
            byte[] stored;
            switch (tag)
            {
                case "glyf":
                    byte[] head = Find("head")!;
                    int glyphCount = BinaryPrimitives.ReadUInt16BigEndian(Find("maxp")!.AsSpan(4));
                    stored = CompactGlyf(data, Find("loca")!, BinaryPrimitives.ReadInt16BigEndian(head.AsSpan(50)), glyphCount, options, push, code);
                    break;
                case "loca":
                    stored = [];
                    break;
                case "head" when options.ShortLocaFormat:
                    stored = (byte[])data.Clone();
                    stored[50] = 0;
                    stored[51] = 0;
                    break;
                case "cvt ":
                    stored = CompactCvt(data);
                    break;
                case "hdmx":
                    stored = options.StoreHdmx ? Stored(data) : CompactHdmx(data, tables);
                    break;
                case "VDMX":
                    stored = options.StoreVdmx ? Stored(data) : CompactVdmx(data);
                    break;
                default:
                    stored = data;
                    break;
            }

            compact.Add((tag, stored));
        }

        byte[] font = SfntTestFonts.Font(version, compact);

        // The compact loca table has offset 0 and length 0 (section 5.1).
        int count = BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(4));
        for (int i = 0; i < count; i++)
        {
            int record = 12 + (16 * i);
            if (BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(record)) == SfntTestFonts.Tag("loca"))
            {
                BinaryPrimitives.WriteUInt32BigEndian(font.AsSpan(record + 8), 0);
            }
        }

        return (font, [.. push], [.. code]);
    }

    // ------------------------------------------------------------------ glyf (sections 5.6 to 5.11, 6)

    /// <summary>Writes the compact glyph data; the push values and the code bytes of the glyph programs go to their own streams.</summary>
    public static byte[] CompactGlyf(byte[] glyf, byte[] loca, int indexFormat, int glyphCount, MtxTestOptions options, List<byte> push, List<byte> code)
    {
        var output = new List<byte>();
        for (int g = 0; g < glyphCount; g++)
        {
            int start = indexFormat == 0 ? 2 * BinaryPrimitives.ReadUInt16BigEndian(loca.AsSpan(2 * g)) : (int)BinaryPrimitives.ReadUInt32BigEndian(loca.AsSpan(4 * g));
            int end = indexFormat == 0 ? 2 * BinaryPrimitives.ReadUInt16BigEndian(loca.AsSpan(2 * (g + 1))) : (int)BinaryPrimitives.ReadUInt32BigEndian(loca.AsSpan(4 * (g + 1)));
            ReadOnlySpan<byte> data = glyf.AsSpan(start, end - start);
            short contours = data.Length == 0 ? (short)0 : BinaryPrimitives.ReadInt16BigEndian(data);
            if (contours == 0)
            {
                I16(output, 0);
                if (options.EmptyGlyphCounts)
                {
                    byte[] instructions = data.Length >= 12 ? data.Slice(12, BinaryPrimitives.ReadUInt16BigEndian(data[10..])).ToArray() : [];
                    WriteProgram(instructions, output, push, code, options);
                }

                continue;
            }

            var glyph = TestGlyph.Parse(data);
            if (contours < 0)
            {
                I16(output, contours);
                I16(output, glyph.XMin);
                I16(output, glyph.YMin);
                I16(output, glyph.XMax);
                I16(output, glyph.YMax);
                output.AddRange(glyph.Components);
                if (glyph.HasInstructions)
                {
                    WriteProgram(glyph.Instructions, output, push, code, options);
                }

                continue;
            }

            (short xMin, short yMin, short xMax, short yMax) = glyph.PointBox();
            if (options.ExplicitBoxes || xMin != glyph.XMin || yMin != glyph.YMin || xMax != glyph.XMax || yMax != glyph.YMax)
            {
                I16(output, 0x7FFF);
                I16(output, contours);
                I16(output, glyph.XMin);
                I16(output, glyph.YMin);
                I16(output, glyph.XMax);
                I16(output, glyph.YMax);
            }
            else
            {
                I16(output, contours);
            }

            for (int c = 0; c < contours; c++)
            {
                Woff2TestEncoder.Write255UInt16(output, c == 0 ? glyph.EndPoints[0] : glyph.EndPoints[c] - glyph.EndPoints[c - 1]);
            }

            var flags = new List<byte>();
            var triplets = new List<byte>();
            int x = 0;
            int y = 0;
            foreach ((int px, int py, bool on) in glyph.Points)
            {
                Woff2TestEncoder.EncodeTriplet(px - x, py - y, on, flags, triplets);
                x = px;
                y = py;
            }

            output.AddRange(flags);
            output.AddRange(triplets);
            WriteProgram(glyph.Instructions, output, push, code, options);
        }

        return [.. output];
    }

    /// <summary>Splits a glyph program into the values of its leading PUSHB, PUSHW, NPUSHB and NPUSHW instructions and the rest.</summary>
    public static (List<int> Values, byte[] Code) SplitPushes(byte[] instructions)
    {
        var values = new List<int>();
        int p = 0;
        while (p < instructions.Length)
        {
            byte op = instructions[p];
            int count;
            bool words;
            int header = 1;
            if (op is >= 0xB0 and <= 0xB7)
            {
                count = op - 0xAF;
                words = false;
            }
            else if (op is >= 0xB8 and <= 0xBF)
            {
                count = op - 0xB7;
                words = true;
            }
            else if (op is 0x40 or 0x41 && p + 1 < instructions.Length)
            {
                count = instructions[p + 1];
                words = op == 0x41;
                header = 2;
            }
            else
            {
                break;
            }

            int size = header + (count * (words ? 2 : 1));
            if (p + size > instructions.Length)
            {
                break;
            }

            for (int i = 0; i < count; i++)
            {
                values.Add(words ? BinaryPrimitives.ReadInt16BigEndian(instructions.AsSpan(p + header + (2 * i))) : instructions[p + header + i]);
            }

            p += size;
        }

        return (values, instructions[p..]);
    }

    /// <summary>Writes push values in the 255Short form with the Hop3 (251) and Hop4 (252) codes (section 6.2).</summary>
    public static void WritePushValues(List<byte> output, IReadOnlyList<int> values, bool hopCodes)
    {
        int i = 0;
        while (i < values.Count)
        {
            if (hopCodes && i >= 2)
            {
                int a = values[i - 2];
                if (i + 4 < values.Count && values[i] == a && values[i + 2] == a && values[i + 4] == a)
                {
                    output.Add(252);
                    Write255Short(output, values[i + 1]);
                    Write255Short(output, values[i + 3]);
                    i += 5;
                    continue;
                }

                if (i + 2 < values.Count && values[i] == a && values[i + 2] == a)
                {
                    output.Add(251);
                    Write255Short(output, values[i + 1]);
                    i += 3;
                    continue;
                }
            }

            Write255Short(output, values[i]);
            i++;
        }
    }

    /// <summary>Writes a 255Short in the fewest bytes (section 6.1.2).</summary>
    public static void Write255Short(List<byte> output, int value)
    {
        int magnitude = Math.Abs(value);
        if (magnitude > 755)
        {
            output.Add(253);
            I16(output, (short)value);
            return;
        }

        if (value < 0)
        {
            output.Add(250);
        }

        if (magnitude < 250)
        {
            output.Add((byte)magnitude);
        }
        else if (magnitude < 506)
        {
            output.Add(255);
            output.Add((byte)(magnitude - 250));
        }
        else
        {
            output.Add(254);
            output.Add((byte)(magnitude - 500));
        }
    }

    private static void WriteProgram(byte[] instructions, List<byte> output, List<byte> push, List<byte> code, MtxTestOptions options)
    {
        (List<int> values, byte[] rest) = SplitPushes(instructions);
        Woff2TestEncoder.Write255UInt16(output, values.Count);
        Woff2TestEncoder.Write255UInt16(output, rest.Length);
        WritePushValues(push, values, options.HopCodes);
        code.AddRange(rest);
    }

    // ------------------------------------------------------------------ cvt (section 5.2)

    /// <summary>Writes the compact cvt table: the count, then each value as the difference to the one before, modulo 2^16.</summary>
    public static byte[] CompactCvt(byte[] cvt)
    {
        int count = cvt.Length / 2;
        var output = new List<byte>();
        U16(output, (ushort)count);
        short previous = 0;
        for (int i = 0; i < count; i++)
        {
            short value = BinaryPrimitives.ReadInt16BigEndian(cvt.AsSpan(2 * i));
            short delta = unchecked((short)(value - previous));
            previous = value;
            int magnitude = Math.Abs((int)delta);
            if (delta is >= 0 and < 238)
            {
                output.Add((byte)delta);
            }
            else if (delta > 0 && delta <= 2159)
            {
                // 248 to 255: 238 x (code - 247) + the next byte, which may reach 255.
                int step = Math.Min(delta / 238, 8);
                output.Add((byte)(247 + step));
                output.Add((byte)(delta - (238 * step)));
            }
            else if (delta < 0 && magnitude <= 2159)
            {
                // 239 to 247: -(238 x (code - 239) + the next byte).
                int step = Math.Min(magnitude / 238, 8);
                output.Add((byte)(239 + step));
                output.Add((byte)(magnitude - (238 * step)));
            }
            else
            {
                output.Add(238);
                I16(output, delta);
            }
        }

        return [.. output];
    }

    // ------------------------------------------------------------------ hdmx and VDMX (sections 5.3 to 5.5)

    /// <summary>Writes the compact device metrics table: the header, the ppem and maximum width of each record, then the width surprises as one bit stream.</summary>
    public static byte[] CompactHdmx(byte[] hdmx, List<(string Tag, byte[] Data)> tables)
    {
        byte[] head = tables.Single(t => t.Tag == "head").Data;
        byte[] hhea = tables.Single(t => t.Tag == "hhea").Data;
        byte[] hmtx = tables.Single(t => t.Tag == "hmtx").Data;
        int glyphCount = BinaryPrimitives.ReadUInt16BigEndian(tables.Single(t => t.Tag == "maxp").Data.AsSpan(4));
        long unitsPerEm = BinaryPrimitives.ReadUInt16BigEndian(head.AsSpan(18));
        int metricCount = BinaryPrimitives.ReadUInt16BigEndian(hhea.AsSpan(34));
        int records = BinaryPrimitives.ReadInt16BigEndian(hdmx.AsSpan(2));
        int recordSize = BinaryPrimitives.ReadInt32BigEndian(hdmx.AsSpan(4));
        var output = new List<byte>(hdmx.AsSpan(0, 8).ToArray());
        for (int r = 0; r < records; r++)
        {
            output.Add(hdmx[8 + (r * recordSize)]);
            output.Add(hdmx[9 + (r * recordSize)]);
        }

        var bits = new MagnitudeWriter();
        for (int r = 0; r < records; r++)
        {
            long ppem = hdmx[8 + (r * recordSize)];
            for (int g = 0; g < glyphCount; g++)
            {
                long advance = BinaryPrimitives.ReadUInt16BigEndian(hmtx.AsSpan(4 * Math.Min(g, metricCount - 1)));
                long rounded = ((((64 * ppem * advance) + (unitsPerEm / 2)) / unitsPerEm) + 32) / 64;
                bits.Write((short)(hdmx[8 + (r * recordSize) + 2 + g] - rounded));
            }
        }

        output.AddRange(bits.ToArray());
        return [.. output];
    }

    /// <summary>Writes the compact vertical device metrics table as the sample compressor of section 5.5 does, one group after the other from the first offset.</summary>
    public static byte[] CompactVdmx(byte[] vdmx)
    {
        int groupCount = BinaryPrimitives.ReadUInt16BigEndian(vdmx.AsSpan(2));
        int ratioCount = BinaryPrimitives.ReadUInt16BigEndian(vdmx.AsSpan(4));
        int position = BinaryPrimitives.ReadUInt16BigEndian(vdmx.AsSpan(6 + (4 * ratioCount)));
        var output = new List<byte>(vdmx.AsSpan(0, position).ToArray());
        for (int i = 0; i < groupCount; i++)
        {
            int recs = BinaryPrimitives.ReadUInt16BigEndian(vdmx.AsSpan(position));
            int entries = position + 4;
            long yMaxRatio = 0;
            long yMinRatio = 0;
            for (int k = 0; k < recs; k++)
            {
                long ppem = BinaryPrimitives.ReadUInt16BigEndian(vdmx.AsSpan(entries + (6 * k)));
                long yMax = BinaryPrimitives.ReadInt16BigEndian(vdmx.AsSpan(entries + (6 * k) + 2));
                long yMin = BinaryPrimitives.ReadInt16BigEndian(vdmx.AsSpan(entries + (6 * k) + 4));
                yMaxRatio += ((yMax * 65536) + (ppem / 2)) / ppem;
                yMinRatio += ((yMin * 65536) - (ppem / 2)) / ppem;
            }

            yMaxRatio = recs == 0 ? 0 : (yMaxRatio + (recs / 2)) / recs;
            yMinRatio = recs == 0 ? 0 : (yMinRatio - (recs / 2)) / recs;
            long yMaxMultiplier = (yMaxRatio + 16) >> 5;
            long yMinMultiplier = (-yMinRatio + 16) >> 5;
            U16(output, (ushort)recs);
            I16(output, (short)yMaxMultiplier);
            I16(output, (short)yMinMultiplier);
            var bits = new MagnitudeWriter();
            long predictedPpem = 8;
            for (int k = 0; k < recs; k++)
            {
                long ppem = BinaryPrimitives.ReadUInt16BigEndian(vdmx.AsSpan(entries + (6 * k)));
                long yMax = BinaryPrimitives.ReadInt16BigEndian(vdmx.AsSpan(entries + (6 * k) + 2));
                long yMin = BinaryPrimitives.ReadInt16BigEndian(vdmx.AsSpan(entries + (6 * k) + 4));
                long predictedYMax = (short)(((ppem * yMaxMultiplier) + 1024) / 2048);
                long predictedYMin = -(short)(((ppem * yMinMultiplier) + 1024) / 2048);
                bits.Write((short)(ppem - predictedPpem));
                bits.Write((short)(yMax - predictedYMax));
                bits.Write((short)(yMin - predictedYMin));
                predictedPpem = ppem + 1;
            }

            output.AddRange(bits.ToArray());
            position = entries + (6 * recs);
        }

        return [.. output];
    }

    private static byte[] Stored(byte[] table)
    {
        byte[] copy = (byte[])table.Clone();
        BinaryPrimitives.WriteUInt16BigEndian(copy, (ushort)(0xFFFF - BinaryPrimitives.ReadUInt16BigEndian(table)));
        return copy;
    }

    // ------------------------------------------------------------------ LZCOMP (section 3, appendix C)

    /// <summary>Compresses one block: the optional run-length pre-pass, then LZCOMP with greedy matching over the preloaded history.</summary>
    public static byte[] Compress(byte[] data, MtxTestOptions options)
    {
        bool runLength = options.RunLength && options.Version != 1;
        byte[] input = runLength ? RunLengthEncode(data) : data;
        var bits = new BitWriter();
        if (options.Version != 1)
        {
            bits.Write(runLength ? 1 : 0, 1);
        }

        var distances = new TestHuffmanTree(8);
        var lengths = new TestHuffmanTree(8);
        bits.Write(input.Length, 24);
        int ranges = 1;
        while ((1L << (3 * ranges)) < input.Length)
        {
            ranges++;
        }

        int dup2 = 256 + (8 * ranges);
        var symbols = new TestHuffmanTree(dup2 + 3);
        long maxDistance = 1L << (3 * ranges);
        byte[] window = [.. Preload(), .. input];
        int[] heads = new int[65536];
        Array.Fill(heads, -1);
        int[] previous = new int[window.Length];
        void Insert(int p)
        {
            if (p + 1 < window.Length)
            {
                int key = (window[p] << 8) | window[p + 1];
                previous[p] = heads[key];
                heads[key] = p;
            }
        }

        for (int p = 0; p < PreloadSize; p++)
        {
            Insert(p);
        }

        int position = PreloadSize;
        while (position < window.Length)
        {
            int bestLength = 0;
            long bestDistance = 0;
            if (options.Copies && position + 1 < window.Length)
            {
                int candidate = heads[(window[position] << 8) | window[position + 1]];
                for (int tries = 0; candidate >= 0 && tries < 64; tries++)
                {
                    // The copied string must end before the current position: distance = position - (candidate + length - 1).
                    int limit = Math.Min(position - candidate, window.Length - position);
                    int length = 0;
                    while (length < limit && window[candidate + length] == window[position + length])
                    {
                        length++;
                    }

                    long distance = position - candidate - length + 1;
                    if (length >= 2 && length > bestLength && distance <= maxDistance && (distance < 512 || length >= 3))
                    {
                        bestLength = length;
                        bestDistance = distance;
                    }

                    candidate = previous[candidate];
                }
            }

            int duplicate = -1;
            if (options.Duplicates)
            {
                for (int d = 0; d < 3; d++)
                {
                    if (window[position] == window[position - (2 * (d + 1))])
                    {
                        duplicate = d;
                        break;
                    }
                }
            }

            int consumed;
            if (bestLength >= 3 || (bestLength == 2 && duplicate < 0))
            {
                WriteCopy(bits, symbols, lengths, distances, bestLength, bestDistance);
                consumed = bestLength;
            }
            else if (duplicate >= 0)
            {
                symbols.Write(bits, dup2 + duplicate);
                consumed = 1;
            }
            else
            {
                symbols.Write(bits, window[position]);
                consumed = 1;
            }

            for (int i = 0; i < consumed; i++)
            {
                Insert(position + i);
            }

            position += consumed;
        }

        return bits.ToArray();
    }

    /// <summary>The preload of the history (InitializeModel): the pairs (k, j) for k below 32 and j below 96, then every byte value four times.</summary>
    public static byte[] Preload()
    {
        var output = new List<byte>(PreloadSize);
        for (int k = 0; k < 32; k++)
        {
            for (int j = 0; j < 96; j++)
            {
                output.Add((byte)k);
                output.Add((byte)j);
            }
        }

        for (int j = 0; j < 256; j++)
        {
            output.AddRange([(byte)j, (byte)j, (byte)j, (byte)j]);
        }

        return [.. output];
    }

    /// <summary>The run-length pre-pass: the least frequent byte is the escape; runs of more than three bytes become escape, count, byte.</summary>
    public static byte[] RunLengthEncode(byte[] data)
    {
        int[] counts = new int[256];
        foreach (byte value in data)
        {
            counts[value]++;
        }

        byte escape = 0;
        for (int b = 1; b < 256; b++)
        {
            if (counts[b] < counts[escape])
            {
                escape = (byte)b;
            }
        }

        var output = new List<byte> { escape };
        int i = 0;
        while (i < data.Length)
        {
            byte value = data[i];
            int run = 1;
            while (i + run < data.Length && data[i + run] == value && run < 255)
            {
                run++;
            }

            if (run > 3)
            {
                output.AddRange([escape, (byte)run, value]);
                i += run;
            }
            else
            {
                output.Add(value);
                if (value == escape)
                {
                    output.Add(0);
                }

                i++;
            }
        }

        return [.. output];
    }

    private static void WriteCopy(BitWriter bits, TestHuffmanTree symbols, TestHuffmanTree lengths, TestHuffmanTree distances, int length, long distance)
    {
        long code = distance - 1;
        int distanceChunks = 1;
        while ((code >> (3 * distanceChunks)) != 0)
        {
            distanceChunks++;
        }

        int value = distance >= 512 ? length - 3 : length - 2;
        int lengthChunks = 1;
        while ((value >> (2 * lengthChunks)) != 0)
        {
            lengthChunks++;
        }

        int first = (value >> (2 * (lengthChunks - 1))) & 3;
        symbols.Write(bits, 256 + ((distanceChunks - 1) * 8) + (lengthChunks > 1 ? 4 : 0) + first);
        for (int i = lengthChunks - 2; i >= 0; i--)
        {
            lengths.Write(bits, ((value >> (2 * i)) & 3) | (i > 0 ? 4 : 0));
        }

        for (int i = distanceChunks - 1; i >= 0; i--)
        {
            distances.Write(bits, (int)((code >> (3 * i)) & 7));
        }
    }

    private static void U24(List<byte> output, int value)
    {
        output.Add((byte)(value >> 16));
        output.Add((byte)(value >> 8));
        output.Add((byte)value);
    }

    private static void I16(List<byte> output, short value)
    {
        U16(output, unchecked((ushort)value));
    }

    private static void U16(List<byte> output, ushort value)
    {
        output.Add((byte)(value >> 8));
        output.Add((byte)value);
    }

    /// <summary>Writes bits most significant first.</summary>
    internal sealed class BitWriter
    {
        private readonly List<byte> _bytes = [];
        private int _buffer;
        private int _count;

        public void Write(long value, int count)
        {
            for (int i = count - 1; i >= 0; i--)
            {
                _buffer = (_buffer << 1) | (int)((value >> i) & 1);
                if (++_count == 8)
                {
                    _bytes.Add((byte)_buffer);
                    _buffer = 0;
                    _count = 0;
                }
            }
        }

        public byte[] ToArray()
        {
            var bytes = new List<byte>(_bytes);
            if (_count > 0)
            {
                bytes.Add((byte)(_buffer << (8 - _count)));
            }

            return [.. bytes];
        }
    }

    /// <summary>Writes values in the magnitude-dependent code of section 5.3: the magnitude in 1 bits, a 0 bit, then a sign bit, least significant bit of each byte first.</summary>
    internal sealed class MagnitudeWriter
    {
        private readonly List<byte> _bytes = [];
        private int _bit;

        public void Write(int value)
        {
            int magnitude = Math.Abs(value);
            for (int i = 0; i < magnitude; i++)
            {
                Bit(true);
            }

            Bit(false);
            if (magnitude > 0)
            {
                Bit(value < 0);
            }
        }

        public byte[] ToArray()
        {
            return [.. _bytes];
        }

        private void Bit(bool set)
        {
            if ((_bit & 7) == 0)
            {
                _bytes.Add(0);
            }

            if (set)
            {
                _bytes[^1] |= (byte)(1 << (_bit & 7));
            }

            _bit++;
        }
    }

    /// <summary>
    /// The adaptive Huffman tree of appendix C (AHUFF), for writing: node 1 is the root, the leaves start at the number of symbols, and
    /// after each symbol the weights from its leaf to the root grow by one, a node first swapping with the lowest-numbered node of its weight.
    /// </summary>
    internal sealed class TestHuffmanTree
    {
        private readonly int[] _parent;
        private readonly int[] _left;
        private readonly int[] _right;
        private readonly int[] _symbol;
        private readonly int[] _weight;
        private readonly int[] _leaf;

        public TestHuffmanTree(int range)
        {
            int size = 2 * range;
            _parent = new int[size];
            _left = new int[size];
            _right = new int[size];
            _symbol = new int[size];
            _weight = new int[size];
            _leaf = new int[range];
            Array.Fill(_symbol, -1);
            for (int node = 2; node < size; node++)
            {
                _parent[node] = node / 2;
                _weight[node] = 1;
            }

            for (int node = 1; node < range; node++)
            {
                _left[node] = 2 * node;
                _right[node] = (2 * node) + 1;
            }

            for (int s = 0; s < range; s++)
            {
                _symbol[range + s] = s;
                _leaf[s] = range + s;
            }

            for (int node = range - 1; node >= 1; node--)
            {
                _weight[node] = _weight[2 * node] + _weight[(2 * node) + 1];
            }

            if (range > 256 && range < 512)
            {
                Increment(256);
                Increment(257);
                for (int i = 0; i < 12; i++)
                {
                    Increment(range - 3);
                }

                for (int i = 0; i < 6; i++)
                {
                    Increment(range - 2);
                }
            }
            else
            {
                for (int pass = 0; pass < 2; pass++)
                {
                    for (int s = 0; s < range; s++)
                    {
                        Increment(s);
                    }
                }
            }
        }

        public void Write(BitWriter bits, int symbol)
        {
            var path = new Stack<int>();
            for (int node = _leaf[symbol]; node != 1; node = _parent[node])
            {
                path.Push(_right[_parent[node]] == node ? 1 : 0);
            }

            while (path.Count > 0)
            {
                bits.Write(path.Pop(), 1);
            }

            Increment(symbol);
        }

        private void Increment(int symbol)
        {
            int node = _leaf[symbol];
            while (node != 1)
            {
                int weight = _weight[node];
                int first = node;
                while (_weight[first - 1] == weight)
                {
                    first--;
                }

                if (first != node && first > 1)
                {
                    Exchange(node, first);
                    node = first;
                }

                _weight[node] = weight + 1;
                node = _parent[node];
            }

            _weight[1]++;
        }

        private void Exchange(int a, int b)
        {
            (_left[a], _left[b]) = (_left[b], _left[a]);
            (_right[a], _right[b]) = (_right[b], _right[a]);
            (_symbol[a], _symbol[b]) = (_symbol[b], _symbol[a]);
            (_weight[a], _weight[b]) = (_weight[b], _weight[a]);
            foreach (int node in new[] { a, b })
            {
                if (_symbol[node] < 0)
                {
                    _parent[_left[node]] = node;
                    _parent[_right[node]] = node;
                }
                else
                {
                    _leaf[_symbol[node]] = node;
                }
            }
        }
    }
}
