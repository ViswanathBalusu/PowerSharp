// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.IO.Compression;
using PowerSharp.Text.Tests.Fonts.OpenType;

namespace PowerSharp.Text.Tests.Embedding;

/// <summary>One table of a WOFF 2.0 table directory as the test encoder writes it: the stored bytes go into the Brotli stream as they are.</summary>
/// <param name="Tag">The tag.</param>
/// <param name="OriginalLength">The <c>origLength</c> field.</param>
/// <param name="TransformVersion">The transform version of the flags byte (0 to 3).</param>
/// <param name="Stored">The bytes in the decompressed stream; their length is the <c>transformLength</c> when the table is transformed.</param>
/// <param name="ArbitraryTag">Write the tag after the flags (index 63) even when it is a known tag.</param>
internal sealed record Woff2Entry(string Tag, uint OriginalLength, int TransformVersion, byte[] Stored, bool ArbitraryTag = false)
{
    /// <summary>Gets a value indicating whether the entry has a <c>transformLength</c>: glyf and loca unless version 3, other tables unless version 0.</summary>
    public bool Transformed => Tag is "glyf" or "loca" ? TransformVersion != 3 : TransformVersion != 0;
}

/// <summary>The choices of the test encoder.</summary>
internal sealed record Woff2TestOptions
{
    public bool TransformGlyf { get; init; } = true;

    public bool TransformHmtx { get; init; } = true;

    /// <summary>Gets a value indicating whether every simple glyph gets an explicit bounding box, not only those whose box is not the box of their points.</summary>
    public bool ExplicitBoxes { get; init; }

    public bool ArbitraryTags { get; init; }

    public int Quality { get; init; } = 5;

    public byte[]? Metadata { get; init; }

    public byte[]? PrivateData { get; init; }
}

/// <summary>
/// An encoder of WOFF 2.0 for the tests, written from the W3C WOFF 2.0 specification independently of the library decoder: the table
/// directory, the collection directory, Brotli compression with <see cref="BrotliEncoder"/>, the <c>glyf</c>/<c>loca</c> transform with
/// the smallest triplet encoding of each point, and the <c>hmtx</c> transform when the side bearings equal the glyph <c>xMin</c>.
/// </summary>
internal static class Woff2TestEncoder
{
    /// <summary>The known tags of WOFF 2.0, indices 0 to 62.</summary>
    public static readonly string[] KnownTags =
    [
        "cmap", "head", "hhea", "hmtx", "maxp", "name", "OS/2", "post", "cvt ", "fpgm", "glyf", "loca", "prep", "CFF ", "VORG", "EBDT",
        "EBLC", "gasp", "hdmx", "kern", "LTSH", "PCLT", "VDMX", "vhea", "vmtx", "BASE", "GDEF", "GPOS", "GSUB", "EBSC", "JSTF", "MATH",
        "CBDT", "CBLC", "COLR", "CPAL", "SVG ", "sbix", "acnt", "avar", "bdat", "bloc", "bsln", "cvar", "fdsc", "feat", "fmtx", "fvar",
        "gvar", "hsty", "just", "lcar", "mort", "morx", "opbd", "prop", "trak", "Zapf", "Silf", "Glat", "Gloc", "Feat", "Sill",
    ];

    /// <summary>Reads the tables of a single sfnt font in the order of its directory.</summary>
    public static List<(string Tag, byte[] Data)> ReadTables(byte[] sfnt)
    {
        return ReadTables(sfnt, 0);
    }

    /// <summary>Reads the tables of the font whose offset table is at <paramref name="directoryOffset"/>.</summary>
    public static List<(string Tag, byte[] Data)> ReadTables(byte[] file, int directoryOffset)
    {
        int count = BinaryPrimitives.ReadUInt16BigEndian(file.AsSpan(directoryOffset + 4));
        var tables = new List<(string, byte[])>();
        for (int i = 0; i < count; i++)
        {
            int record = directoryOffset + 12 + (16 * i);
            string tag = System.Text.Encoding.ASCII.GetString(file, record, 4);
            int offset = (int)BinaryPrimitives.ReadUInt32BigEndian(file.AsSpan(record + 8));
            int length = (int)BinaryPrimitives.ReadUInt32BigEndian(file.AsSpan(record + 12));
            tables.Add((tag, file.AsSpan(offset, length).ToArray()));
        }

        return tables;
    }

    /// <summary>Encodes a single sfnt font.</summary>
    public static byte[] Encode(byte[] sfnt, Woff2TestOptions? options = null)
    {
        return Encode(sfnt, options, out _);
    }

    /// <summary>Encodes a single sfnt font and says whether the hmtx transform was used.</summary>
    public static byte[] Encode(byte[] sfnt, Woff2TestOptions? options, out bool hmtxTransformed)
    {
        options ??= new Woff2TestOptions();
        uint flavor = BinaryPrimitives.ReadUInt32BigEndian(sfnt);
        List<Woff2Entry> entries = BuildEntries([ReadTables(sfnt)], options, out _, out hmtxTransformed);
        return Assemble(flavor, entries, null, options);
    }

    /// <summary>
    /// Encodes a collection. Tables of different faces that are the same array instance are stored once and shared, as in a real
    /// collection.
    /// </summary>
    public static byte[] EncodeCollection(IReadOnlyList<IReadOnlyList<(string Tag, byte[] Data)>> faces, Woff2TestOptions? options = null, uint version = 0x00010000)
    {
        options ??= new Woff2TestOptions();
        List<Woff2Entry> entries = BuildEntries(faces, options, out List<int[]> indices, out _);
        var directory = new List<byte>();
        U32(directory, version);
        Write255UInt16(directory, faces.Count);
        for (int f = 0; f < faces.Count; f++)
        {
            Write255UInt16(directory, indices[f].Length);
            U32(directory, 0x00010000);
            foreach (int index in indices[f])
            {
                Write255UInt16(directory, index);
            }
        }

        return Assemble(SfntTestFonts.Tag("ttcf"), entries, [.. directory], options);
    }

    /// <summary>Writes the header, the table directory, the optional collection directory, the Brotli stream and the optional blocks.</summary>
    public static byte[] Assemble(uint flavor, IReadOnlyList<Woff2Entry> entries, byte[]? collectionDirectory, Woff2TestOptions? options = null, byte[]? compressedOverride = null)
    {
        options ??= new Woff2TestOptions();
        var directory = new List<byte>();
        var stream = new List<byte>();
        long sfntSize = 12 + (16L * entries.Count);
        foreach (Woff2Entry entry in entries)
        {
            int index = Array.IndexOf(KnownTags, entry.Tag);
            bool arbitrary = index < 0 || entry.ArbitraryTag || options.ArbitraryTags;
            directory.Add((byte)((entry.TransformVersion << 6) | (arbitrary ? 63 : index)));
            if (arbitrary)
            {
                U32(directory, SfntTestFonts.Tag(entry.Tag));
            }

            WriteUIntBase128(directory, entry.OriginalLength);
            if (entry.Transformed)
            {
                WriteUIntBase128(directory, (uint)entry.Stored.Length);
            }

            stream.AddRange(entry.Stored);
            sfntSize += (entry.OriginalLength + 3L) & ~3L;
        }

        if (collectionDirectory is not null)
        {
            directory.AddRange(collectionDirectory);
        }

        byte[] compressed = compressedOverride ?? Compress([.. stream], options.Quality);
        int compressedOffset = 48 + directory.Count;
        int end = compressedOffset + compressed.Length;
        int metaOffset = 0;
        int privateOffset = 0;
        if (options.Metadata is { } metadata)
        {
            end = Align4(end);
            metaOffset = end;
            end += metadata.Length;
        }

        if (options.PrivateData is { } privateData)
        {
            end = Align4(end);
            privateOffset = end;
            end += privateData.Length;
        }

        byte[] output = new byte[end];
        Span<byte> span = output;
        BinaryPrimitives.WriteUInt32BigEndian(span, 0x774F4632);
        BinaryPrimitives.WriteUInt32BigEndian(span.Slice(4), flavor);
        BinaryPrimitives.WriteUInt32BigEndian(span.Slice(8), (uint)end);
        BinaryPrimitives.WriteUInt16BigEndian(span.Slice(12), (ushort)entries.Count);
        BinaryPrimitives.WriteUInt32BigEndian(span.Slice(16), (uint)Math.Min(sfntSize, uint.MaxValue));
        BinaryPrimitives.WriteUInt32BigEndian(span.Slice(20), (uint)compressed.Length);
        BinaryPrimitives.WriteUInt16BigEndian(span.Slice(24), 1);
        BinaryPrimitives.WriteUInt32BigEndian(span.Slice(28), (uint)metaOffset);
        BinaryPrimitives.WriteUInt32BigEndian(span.Slice(32), (uint)(options.Metadata?.Length ?? 0));
        BinaryPrimitives.WriteUInt32BigEndian(span.Slice(36), (uint)(options.Metadata?.Length ?? 0));
        BinaryPrimitives.WriteUInt32BigEndian(span.Slice(40), (uint)privateOffset);
        BinaryPrimitives.WriteUInt32BigEndian(span.Slice(44), (uint)(options.PrivateData?.Length ?? 0));
        directory.ToArray().CopyTo(output, 48);
        compressed.CopyTo(output, compressedOffset);
        options.Metadata?.CopyTo(output, metaOffset);
        options.PrivateData?.CopyTo(output, privateOffset);
        return output;
    }

    /// <summary>Compresses with Brotli at a quality, window 22.</summary>
    public static byte[] Compress(byte[] data, int quality)
    {
        byte[] buffer = new byte[BrotliEncoder.GetMaxCompressedLength(data.Length)];
        Assert.IsTrue(BrotliEncoder.TryCompress(data, buffer, out int written, quality, 22));
        return buffer.AsSpan(0, written).ToArray();
    }

    /// <summary>Writes a <c>UIntBase128</c> in the fewest bytes.</summary>
    public static void WriteUIntBase128(List<byte> output, uint value)
    {
        int size = 1;
        while (size < 5 && (value >> (7 * size)) != 0)
        {
            size++;
        }

        for (int i = size - 1; i >= 0; i--)
        {
            byte part = (byte)((value >> (7 * i)) & 0x7F);
            output.Add(i > 0 ? (byte)(part | 0x80) : part);
        }
    }

    /// <summary>Writes a <c>255UInt16</c> in the fewest bytes.</summary>
    public static void Write255UInt16(List<byte> output, int value)
    {
        if (value < 253)
        {
            output.Add((byte)value);
        }
        else if (value < 506)
        {
            output.Add(255);
            output.Add((byte)(value - 253));
        }
        else if (value < 762)
        {
            output.Add(254);
            output.Add((byte)(value - 506));
        }
        else
        {
            output.Add(253);
            output.Add((byte)(value >> 8));
            output.Add((byte)value);
        }
    }

    /// <summary>
    /// Transforms <c>glyf</c> and <c>loca</c> (WOFF 2.0 section 5.1) and returns the <c>xMin</c> of every glyph (0 for empty glyphs).
    /// </summary>
    public static byte[] TransformGlyf(byte[] glyf, byte[] loca, int indexFormat, int glyphCount, bool explicitBoxes, out short[] xMins)
    {
        var contours = new List<byte>();
        var points = new List<byte>();
        var flags = new List<byte>();
        var glyphs = new List<byte>();
        var composites = new List<byte>();
        var boxValues = new List<byte>();
        var instructions = new List<byte>();
        byte[] boxBitmap = new byte[((glyphCount + 31) >> 5) << 2];
        byte[] overlapBitmap = new byte[(glyphCount + 7) >> 3];
        bool anyOverlap = false;
        xMins = new short[glyphCount];
        for (int g = 0; g < glyphCount; g++)
        {
            int start = indexFormat == 0 ? 2 * BinaryPrimitives.ReadUInt16BigEndian(loca.AsSpan(2 * g)) : (int)BinaryPrimitives.ReadUInt32BigEndian(loca.AsSpan(4 * g));
            int end = indexFormat == 0 ? 2 * BinaryPrimitives.ReadUInt16BigEndian(loca.AsSpan(2 * (g + 1))) : (int)BinaryPrimitives.ReadUInt32BigEndian(loca.AsSpan(4 * (g + 1)));
            var glyph = TestGlyph.Parse(glyf.AsSpan(start, end - start));
            I16(contours, (short)glyph.Contours);
            if (glyph.IsEmpty)
            {
                continue;
            }

            xMins[g] = glyph.XMin;
            if (glyph.Contours > 0)
            {
                int previousEnd = -1;
                foreach (ushort endPoint in glyph.EndPoints)
                {
                    Write255UInt16(points, endPoint - previousEnd);
                    previousEnd = endPoint;
                }

                int x = 0;
                int y = 0;
                foreach ((int px, int py, bool on) in glyph.Points)
                {
                    EncodeTriplet(px - x, py - y, on, flags, glyphs);
                    x = px;
                    y = py;
                }

                Write255UInt16(glyphs, glyph.Instructions.Length);
                instructions.AddRange(glyph.Instructions);
                if (glyph.Overlap)
                {
                    overlapBitmap[g >> 3] |= (byte)(0x80 >> (g & 7));
                    anyOverlap = true;
                }

                (short xMin, short yMin, short xMax, short yMax) = glyph.PointBox();
                if (!explicitBoxes && xMin == glyph.XMin && yMin == glyph.YMin && xMax == glyph.XMax && yMax == glyph.YMax)
                {
                    continue;
                }
            }
            else
            {
                composites.AddRange(glyph.Components);
                if (glyph.HasInstructions)
                {
                    Write255UInt16(glyphs, glyph.Instructions.Length);
                    instructions.AddRange(glyph.Instructions);
                }
            }

            boxBitmap[g >> 3] |= (byte)(0x80 >> (g & 7));
            I16(boxValues, glyph.XMin);
            I16(boxValues, glyph.YMin);
            I16(boxValues, glyph.XMax);
            I16(boxValues, glyph.YMax);
        }

        var output = new List<byte>();
        U16(output, 0);
        U16(output, (ushort)(anyOverlap ? 1 : 0));
        U16(output, (ushort)glyphCount);
        U16(output, (ushort)indexFormat);
        byte[][] streams = [[.. contours], [.. points], [.. flags], [.. glyphs], [.. composites], [.. boxBitmap, .. boxValues], [.. instructions]];
        foreach (byte[] stream in streams)
        {
            U32(output, (uint)stream.Length);
        }

        foreach (byte[] stream in streams)
        {
            output.AddRange(stream);
        }

        if (anyOverlap)
        {
            output.AddRange(overlapBitmap);
        }

        return [.. output];
    }

    /// <summary>Writes the flag byte and the data bytes of the smallest triplet encoding of a point (WOFF 2.0, "Triplet encoding").</summary>
    public static void EncodeTriplet(int dx, int dy, bool onCurve, List<byte> flags, List<byte> data)
    {
        int ax = Math.Abs(dx);
        int ay = Math.Abs(dy);
        int xPositive = dx >= 0 ? 1 : 0;
        int yPositive = dy >= 0 ? 1 : 0;
        int offCurve = onCurve ? 0 : 0x80;
        if (dx == 0 && ay < 1280)
        {
            flags.Add((byte)(offCurve | ((ay >> 8) << 1) | yPositive));
            data.Add((byte)ay);
        }
        else if (dy == 0 && ax < 1280)
        {
            flags.Add((byte)(offCurve | (10 + ((ax >> 8) << 1) + xPositive)));
            data.Add((byte)ax);
        }
        else if (ax is >= 1 and <= 64 && ay is >= 1 and <= 64)
        {
            int high = ((ax - 1) & 0x30) | (((ay - 1) & 0x30) >> 2) | (yPositive << 1) | xPositive;
            flags.Add((byte)(offCurve | (20 + high)));
            data.Add((byte)((((ax - 1) & 0x0F) << 4) | ((ay - 1) & 0x0F)));
        }
        else if (ax is >= 1 and <= 768 && ay is >= 1 and <= 768)
        {
            int high = (12 * ((ax - 1) >> 8)) + (4 * ((ay - 1) >> 8)) + (yPositive << 1) + xPositive;
            flags.Add((byte)(offCurve | (84 + high)));
            data.Add((byte)(ax - 1));
            data.Add((byte)(ay - 1));
        }
        else if (ax < 4096 && ay < 4096)
        {
            flags.Add((byte)(offCurve | (120 + (yPositive << 1) + xPositive)));
            data.Add((byte)(ax >> 4));
            data.Add((byte)(((ax & 0x0F) << 4) | (ay >> 8)));
            data.Add((byte)ay);
        }
        else
        {
            flags.Add((byte)(offCurve | (124 + (yPositive << 1) + xPositive)));
            data.Add((byte)(ax >> 8));
            data.Add((byte)ax);
            data.Add((byte)(ay >> 8));
            data.Add((byte)ay);
        }
    }

    /// <summary>Transforms <c>hmtx</c> (WOFF 2.0 section 5.4) when at least one side bearing array equals the glyph <c>xMin</c> values.</summary>
    public static byte[]? TransformHmtx(byte[] hmtx, int metricCount, short[] xMins)
    {
        int glyphCount = xMins.Length;
        bool proportionalMatch = true;
        bool monospacedMatch = true;
        for (int i = 0; i < glyphCount; i++)
        {
            short lsb = i < metricCount
                ? BinaryPrimitives.ReadInt16BigEndian(hmtx.AsSpan((4 * i) + 2))
                : BinaryPrimitives.ReadInt16BigEndian(hmtx.AsSpan((4 * metricCount) + (2 * (i - metricCount))));
            if (lsb != xMins[i])
            {
                proportionalMatch &= i >= metricCount;
                monospacedMatch &= i < metricCount;
            }
        }

        if (!proportionalMatch && !monospacedMatch)
        {
            return null;
        }

        var output = new List<byte> { (byte)((proportionalMatch ? 1 : 0) | (monospacedMatch ? 2 : 0)) };
        for (int i = 0; i < metricCount; i++)
        {
            output.AddRange(hmtx.AsSpan(4 * i, 2).ToArray());
        }

        if (!proportionalMatch)
        {
            for (int i = 0; i < metricCount; i++)
            {
                output.AddRange(hmtx.AsSpan((4 * i) + 2, 2).ToArray());
            }
        }

        if (!monospacedMatch)
        {
            output.AddRange(hmtx.AsSpan(4 * metricCount, 2 * (glyphCount - metricCount)).ToArray());
        }

        return [.. output];
    }

    private static List<Woff2Entry> BuildEntries(IReadOnlyList<IReadOnlyList<(string Tag, byte[] Data)>> faces, Woff2TestOptions options, out List<int[]> indices, out bool hmtxTransformed)
    {
        var entries = new List<Woff2Entry>();
        var entryOf = new Dictionary<byte[], int>(ReferenceEqualityComparer.Instance);
        var xMinsOf = new Dictionary<byte[], short[]>(ReferenceEqualityComparer.Instance);
        indices = [];
        hmtxTransformed = false;
        foreach (IReadOnlyList<(string Tag, byte[] Data)> face in faces)
        {
            byte[]? Find(string tag)
            {
                return face.FirstOrDefault(t => t.Tag == tag).Data;
            }

            byte[]? glyf = Find("glyf");
            byte[]? loca = Find("loca");
            byte[]? head = Find("head");
            byte[]? maxp = Find("maxp");
            bool transformGlyf = options.TransformGlyf && glyf is not null && loca is not null && head is not null && maxp is not null;
            var faceIndices = new List<int>();
            foreach ((string tag, byte[] data) in face.OrderBy(static t => t.Tag, StringComparer.Ordinal))
            {
                if (entryOf.TryGetValue(data, out int existing))
                {
                    faceIndices.Add(existing);
                    continue;
                }

                Woff2Entry entry;
                if (tag == "glyf" && transformGlyf)
                {
                    int indexFormat = BinaryPrimitives.ReadInt16BigEndian(head!.AsSpan(50));
                    int glyphCount = BinaryPrimitives.ReadUInt16BigEndian(maxp!.AsSpan(4));
                    byte[] transformed = TransformGlyf(data, loca!, indexFormat, glyphCount, options.ExplicitBoxes, out short[] xMins);
                    xMinsOf[data] = xMins;
                    entry = new Woff2Entry(tag, (uint)data.Length, 0, transformed);
                }
                else if (tag == "loca" && transformGlyf)
                {
                    entry = new Woff2Entry(tag, (uint)data.Length, 0, []);
                }
                else if (tag == "hmtx" && transformGlyf && options.TransformHmtx && Find("hhea") is { } hhea
                    && TransformHmtx(data, BinaryPrimitives.ReadUInt16BigEndian(hhea.AsSpan(34)), xMinsOf[glyf!]) is { } transformedHmtx)
                {
                    entry = new Woff2Entry(tag, (uint)data.Length, 1, transformedHmtx);
                    hmtxTransformed = true;
                }
                else
                {
                    entry = new Woff2Entry(tag, (uint)data.Length, tag is "glyf" or "loca" ? 3 : 0, data);
                }

                entryOf[data] = entries.Count;
                faceIndices.Add(entries.Count);
                entries.Add(entry);
            }

            indices.Add([.. faceIndices]);
        }

        return entries;
    }

    private static int Align4(int value)
    {
        return (value + 3) & ~3;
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

    private static void U32(List<byte> output, uint value)
    {
        output.Add((byte)(value >> 24));
        output.Add((byte)(value >> 16));
        output.Add((byte)(value >> 8));
        output.Add((byte)value);
    }
}

/// <summary>A glyph of a <c>glyf</c> table parsed for the tests, with the points made absolute; equal glyphs have equal <see cref="Describe"/> text.</summary>
internal sealed class TestGlyph
{
    private TestGlyph()
    {
    }

    public bool IsEmpty { get; private init; }

    public int Contours { get; private init; }

    public short XMin { get; private init; }

    public short YMin { get; private init; }

    public short XMax { get; private init; }

    public short YMax { get; private init; }

    public ushort[] EndPoints { get; private init; } = [];

    public byte[] Instructions { get; private init; } = [];

    public (int X, int Y, bool OnCurve)[] Points { get; private init; } = [];

    public bool Overlap { get; private init; }

    public byte[] Components { get; private init; } = [];

    public bool HasInstructions { get; private init; }

    /// <summary>Parses the bytes of one glyph (empty data or zero contours give an empty glyph).</summary>
    public static TestGlyph Parse(ReadOnlySpan<byte> data)
    {
        if (data.Length == 0 || BinaryPrimitives.ReadInt16BigEndian(data) == 0)
        {
            return new TestGlyph { IsEmpty = true };
        }

        int contours = BinaryPrimitives.ReadInt16BigEndian(data);
        short xMin = BinaryPrimitives.ReadInt16BigEndian(data.Slice(2));
        short yMin = BinaryPrimitives.ReadInt16BigEndian(data.Slice(4));
        short xMax = BinaryPrimitives.ReadInt16BigEndian(data.Slice(6));
        short yMax = BinaryPrimitives.ReadInt16BigEndian(data.Slice(8));
        int position = 10;
        if (contours < 0)
        {
            bool hasInstructions = false;
            ushort flags;
            do
            {
                flags = BinaryPrimitives.ReadUInt16BigEndian(data.Slice(position));
                position += 4 + ((flags & 1) != 0 ? 4 : 2) + ((flags & 8) != 0 ? 2 : (flags & 0x40) != 0 ? 4 : (flags & 0x80) != 0 ? 8 : 0);
                hasInstructions |= (flags & 0x100) != 0;
            }
            while ((flags & 0x20) != 0);

            byte[] components = data.Slice(10, position - 10).ToArray();
            byte[] code = [];
            if (hasInstructions)
            {
                int length = BinaryPrimitives.ReadUInt16BigEndian(data.Slice(position));
                code = data.Slice(position + 2, length).ToArray();
            }

            return new TestGlyph { Contours = -1, XMin = xMin, YMin = yMin, XMax = xMax, YMax = yMax, Components = components, HasInstructions = hasInstructions, Instructions = code };
        }

        ushort[] ends = new ushort[contours];
        for (int c = 0; c < contours; c++)
        {
            ends[c] = BinaryPrimitives.ReadUInt16BigEndian(data.Slice(position));
            position += 2;
        }

        int instructionLength = BinaryPrimitives.ReadUInt16BigEndian(data.Slice(position));
        byte[] instructions = data.Slice(position + 2, instructionLength).ToArray();
        position += 2 + instructionLength;
        int pointCount = ends[^1] + 1;
        byte[] flagBytes = new byte[pointCount];
        for (int p = 0; p < pointCount;)
        {
            byte flag = data[position++];
            flagBytes[p++] = flag;
            if ((flag & 8) != 0)
            {
                int repeat = data[position++];
                for (int r = 0; r < repeat; r++)
                {
                    flagBytes[p++] = flag;
                }
            }
        }

        int[] xs = new int[pointCount];
        int[] ys = new int[pointCount];
        int value = 0;
        for (int p = 0; p < pointCount; p++)
        {
            value += Delta(data, ref position, flagBytes[p], 0x02, 0x10);
            xs[p] = value;
        }

        value = 0;
        for (int p = 0; p < pointCount; p++)
        {
            value += Delta(data, ref position, flagBytes[p], 0x04, 0x20);
            ys[p] = value;
        }

        return new TestGlyph
        {
            Contours = contours,
            XMin = xMin,
            YMin = yMin,
            XMax = xMax,
            YMax = yMax,
            EndPoints = ends,
            Instructions = instructions,
            Points = [.. Enumerable.Range(0, pointCount).Select(p => (xs[p], ys[p], (flagBytes[p] & 1) != 0))],
            Overlap = (flagBytes[0] & 0x40) != 0,
        };
    }

    /// <summary>Gets the box of the points.</summary>
    public (short XMin, short YMin, short XMax, short YMax) PointBox()
    {
        return ((short)Points.Min(static p => p.X), (short)Points.Min(static p => p.Y), (short)Points.Max(static p => p.X), (short)Points.Max(static p => p.Y));
    }

    /// <summary>Describes everything about the glyph as text.</summary>
    public string Describe()
    {
        if (IsEmpty)
        {
            return "empty";
        }

        return string.Join(
            "|",
            Contours,
            $"{XMin},{YMin},{XMax},{YMax}",
            string.Join(",", EndPoints),
            Convert.ToHexString(Instructions),
            string.Join(" ", Points.Select(static p => $"{p.X},{p.Y}{(p.OnCurve ? "" : "'")}")),
            Overlap,
            Convert.ToHexString(Components),
            HasInstructions);
    }

    private static int Delta(ReadOnlySpan<byte> data, ref int position, byte flag, byte shortBit, byte sameBit)
    {
        if ((flag & shortBit) != 0)
        {
            int magnitude = data[position++];
            return (flag & sameBit) != 0 ? magnitude : -magnitude;
        }

        if ((flag & sameBit) != 0)
        {
            return 0;
        }

        int delta = BinaryPrimitives.ReadInt16BigEndian(data.Slice(position));
        position += 2;
        return delta;
    }
}
