// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Text.Fonts.OpenType;
using PowerSharp.Text.Fonts.OpenType.Tables;

namespace PowerSharp.Text.Tests.Fonts.OpenType;

/// <summary>Writes the bytes of a font table field by field, big-endian, so that tests can break any field.</summary>
internal sealed class FontTableWriter
{
    private readonly List<byte> _bytes = [];

    public int Length => _bytes.Count;

    public FontTableWriter U8(int value)
    {
        _bytes.Add(unchecked((byte)value));
        return this;
    }

    public FontTableWriter U16(int value)
    {
        _bytes.Add(unchecked((byte)(value >> 8)));
        _bytes.Add(unchecked((byte)value));
        return this;
    }

    public FontTableWriter S16(int value)
    {
        return U16(value & 0xFFFF);
    }

    public FontTableWriter U24(uint value)
    {
        _bytes.Add((byte)(value >> 16));
        _bytes.Add((byte)(value >> 8));
        _bytes.Add((byte)value);
        return this;
    }

    public FontTableWriter U32(uint value)
    {
        Span<byte> buffer = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(buffer, value);
        _bytes.AddRange(buffer.ToArray());
        return this;
    }

    public FontTableWriter S32(int value)
    {
        return U32(unchecked((uint)value));
    }

    public FontTableWriter S64(long value)
    {
        Span<byte> buffer = stackalloc byte[8];
        BinaryPrimitives.WriteInt64BigEndian(buffer, value);
        _bytes.AddRange(buffer.ToArray());
        return this;
    }

    public FontTableWriter Tag(string tag)
    {
        return U32(SfntTestFonts.Tag(tag));
    }

    public FontTableWriter Bytes(params byte[] bytes)
    {
        _bytes.AddRange(bytes);
        return this;
    }

    public FontTableWriter Zeros(int count)
    {
        _bytes.AddRange(new byte[count]);
        return this;
    }

    public FontTableWriter Utf16(string text)
    {
        foreach (char c in text)
        {
            U16(c);
        }

        return this;
    }

    public byte[] ToArray()
    {
        return [.. _bytes];
    }
}

/// <summary>Builders for the font tables that T12.01.02 and T12.01.03 parse, and the diagnostics context of a table.</summary>
internal static class TableBytes
{
    public const string FileName = "test.ttf";

    /// <summary>Makes the diagnostics of a table at file offset 1000, with a sink that keeps everything.</summary>
    public static (TableDiagnostics Diagnostics, CollectingDiagnosticsSink Sink) Context(string tag)
    {
        (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = SfntTestFonts.NewReporter();
        return (new TableDiagnostics(reporter, FileName, 0, SfntTestFonts.Tag(tag), 1000), sink);
    }

    /// <summary>Counts PS1202 diagnostics.</summary>
    public static int Faults(CollectingDiagnosticsSink sink)
    {
        return SfntTestFonts.Of(sink, "PS1202").Count;
    }

    /// <summary>A <c>head</c> table; every parameter can be broken.</summary>
    public static byte[] Head(int unitsPerEm = 2048, uint magic = 0x5F0F3CF5, ushort macStyle = 0, short indexToLocFormat = 1, short xMin = -100, short yMin = -200, short xMax = 1500, short yMax = 1900, ushort flags = 0x000B)
    {
        return new FontTableWriter()
            .U32(0x00010000).S32(0x00020000 + 0x4000).U32(0xDEADBEEF).U32(magic).U16(flags).U16(unitsPerEm)
            .S64(3_000_000_000L).S64(3_100_000_000L)
            .S16(xMin).S16(yMin).S16(xMax).S16(yMax)
            .U16(macStyle).U16(8).S16(2).S16(indexToLocFormat).S16(0)
            .ToArray();
    }

    /// <summary>An <c>hhea</c> or <c>vhea</c> table.</summary>
    public static byte[] Hhea(short ascender = 1900, short descender = -500, short lineGap = 90, int numberOfMetrics = 3, uint version = 0x00010000)
    {
        return new FontTableWriter()
            .U32(version).S16(ascender).S16(descender).S16(lineGap)
            .U16(2500).S16(-50).S16(-60).S16(1700).S16(1).S16(0).S16(12)
            .Zeros(8).S16(0).U16(numberOfMetrics)
            .ToArray();
    }

    /// <summary>A <c>maxp</c> table of version 1.0 with the fields 100, 101 and so on.</summary>
    public static byte[] Maxp10(int glyphCount)
    {
        FontTableWriter writer = new FontTableWriter().U32(0x00010000).U16(glyphCount);
        for (int i = 0; i < 13; i++)
        {
            writer.U16(100 + i);
        }

        return writer.ToArray();
    }

    /// <summary>A <c>maxp</c> table of version 0.5.</summary>
    public static byte[] Maxp05(int glyphCount)
    {
        return new FontTableWriter().U32(0x00005000).U16(glyphCount).ToArray();
    }

    /// <summary>An <c>OS/2</c> table of a version, with recognizable values; <paramref name="length"/> overrides the length.</summary>
    public static byte[] Os2(int version, int length = -1, int weight = 700, int width = 3, ushort selection = 0x00A1)
    {
        FontTableWriter writer = new FontTableWriter()
            .U16(version).S16(555).U16(weight).U16(width).U16(0x0104)
            .S16(650).S16(600).S16(1).S16(-140)
            .S16(651).S16(601).S16(2).S16(480)
            .S16(50).S16(520)
            .S16(0x0305)
            .Bytes(2, 11, 6, 4, 2, 3, 5, 4, 2, 4)
            .U32(0x80000001).U32(0x00000002).U32(0x00000004).U32(0x80000008)
            .Tag("TEST")
            .U16(selection).U16(0x0020).U16(0xFFFD);
        if (length is < 0 or >= 78)
        {
            writer.S16(1800).S16(-400).S16(80).U16(1900).U16(450);
        }

        if (version >= 1 && (length < 0 || length >= 86))
        {
            writer.U32(0x00000001).U32(0x80000000);
        }

        if (version >= 2 && (length < 0 || length >= 96))
        {
            writer.S16(1000).S16(1400).U16(0).U16(0x20).U16(7);
        }

        if (version >= 5 && (length < 0 || length >= 100))
        {
            writer.U16(120).U16(1440);
        }

        byte[] bytes = writer.ToArray();
        return length is >= 0 && length < bytes.Length ? bytes[..length] : bytes;
    }

    /// <summary>The header of a <c>post</c> table.</summary>
    public static FontTableWriter PostHeader(uint version, int italicAngle = -0x000A0000 - 0x8000, short underlinePosition = -150, short underlineThickness = 75, uint fixedPitch = 0)
    {
        return new FontTableWriter().U32(version).S32(italicAngle).S16(underlinePosition).S16(underlineThickness).U32(fixedPitch).Zeros(16);
    }

    /// <summary>A Pascal string.</summary>
    public static byte[] Pascal(string text)
    {
        return [(byte)text.Length, .. System.Text.Encoding.ASCII.GetBytes(text)];
    }

    /// <summary>The records of a <c>cmap</c> table with their subtables behind the header, in order.</summary>
    public static byte[] Cmap(params (int Platform, int Encoding, byte[] Subtable)[] subtables)
    {
        FontTableWriter writer = new FontTableWriter().U16(0).U16(subtables.Length);
        int offset = 4 + (8 * subtables.Length);
        foreach ((int platform, int encoding, byte[] subtable) in subtables)
        {
            writer.U16(platform).U16(encoding).U32((uint)offset);
            offset += subtable.Length;
        }

        foreach ((int _, int _, byte[] subtable) in subtables)
        {
            writer.Bytes(subtable);
        }

        return writer.ToArray();
    }

    /// <summary>A format 0 subtable.</summary>
    public static byte[] CmapFormat0(IReadOnlyDictionary<int, int> map)
    {
        FontTableWriter writer = new FontTableWriter().U16(0).U16(262).U16(0);
        for (int i = 0; i < 256; i++)
        {
            writer.U8(map.TryGetValue(i, out int glyph) ? glyph : 0);
        }

        return writer.ToArray();
    }

    /// <summary>One segment of a format 4 subtable: either a delta or a glyph array.</summary>
    public readonly record struct Segment(int Start, int End, int Delta, int[]? Glyphs = null);

    /// <summary>A format 4 subtable, written the way fonts do: the arrays, then the glyph array that segments with glyphs point into.</summary>
    public static byte[] CmapFormat4(IReadOnlyList<Segment> segments, int declaredLength = -1, int segCountX2Override = -1)
    {
        int count = segments.Count;
        var glyphArray = new List<int>();
        var rangeOffsets = new List<int>();
        for (int i = 0; i < count; i++)
        {
            Segment segment = segments[i];
            if (segment.Glyphs is null)
            {
                rangeOffsets.Add(0);
            }
            else
            {
                // From the idRangeOffset entry of this segment to the first glyph: the entries after it plus the glyphs written so far.
                rangeOffsets.Add(((count - i) * 2) + (glyphArray.Count * 2));
                glyphArray.AddRange(segment.Glyphs);
            }
        }

        int length = 16 + (8 * count) + (2 * glyphArray.Count);
        FontTableWriter writer = new FontTableWriter().U16(4).U16(declaredLength >= 0 ? declaredLength : length).U16(0)
            .U16(segCountX2Override >= 0 ? segCountX2Override : count * 2).U16(0).U16(0).U16(0);
        foreach (Segment segment in segments)
        {
            writer.U16(segment.End);
        }

        writer.U16(0);
        foreach (Segment segment in segments)
        {
            writer.U16(segment.Start);
        }

        foreach (Segment segment in segments)
        {
            writer.S16(segment.Delta);
        }

        foreach (int offset in rangeOffsets)
        {
            writer.U16(offset);
        }

        foreach (int glyph in glyphArray)
        {
            writer.U16(glyph);
        }

        return writer.ToArray();
    }

    /// <summary>A format 6 subtable.</summary>
    public static byte[] CmapFormat6(int firstCode, params int[] glyphs)
    {
        FontTableWriter writer = new FontTableWriter().U16(6).U16(10 + (2 * glyphs.Length)).U16(0).U16(firstCode).U16(glyphs.Length);
        foreach (int glyph in glyphs)
        {
            writer.U16(glyph);
        }

        return writer.ToArray();
    }

    /// <summary>A format 10 subtable.</summary>
    public static byte[] CmapFormat10(uint firstCode, params int[] glyphs)
    {
        FontTableWriter writer = new FontTableWriter().U16(10).U16(0).U32((uint)(20 + (2 * glyphs.Length))).U32(0).U32(firstCode).U32((uint)glyphs.Length);
        foreach (int glyph in glyphs)
        {
            writer.U16(glyph);
        }

        return writer.ToArray();
    }

    /// <summary>A format 12 or 13 subtable; the group count field can be overridden.</summary>
    public static byte[] CmapFormat12(int format, IReadOnlyList<(uint Start, uint End, uint Glyph)> groups, int groupCountOverride = -1)
    {
        FontTableWriter writer = new FontTableWriter().U16(format).U16(0).U32((uint)(16 + (12 * groups.Count))).U32(0).U32((uint)(groupCountOverride >= 0 ? groupCountOverride : groups.Count));
        foreach ((uint start, uint end, uint glyph) in groups)
        {
            writer.U32(start).U32(end).U32(glyph);
        }

        return writer.ToArray();
    }

    /// <summary>A format 14 subtable. Each selector has default ranges (start, additional count) and non-default mappings (code point, glyph).</summary>
    public static byte[] CmapFormat14(IReadOnlyList<(uint Selector, (uint Start, int Additional)[] Defaults, (uint CodePoint, int Glyph)[] NonDefaults)> selectors)
    {
        int recordsEnd = 10 + (11 * selectors.Count);
        var lists = new FontTableWriter();
        var records = new FontTableWriter();
        foreach ((uint selector, (uint Start, int Additional)[] defaults, (uint CodePoint, int Glyph)[] nonDefaults) in selectors)
        {
            uint defaultOffset = 0;
            if (defaults.Length > 0)
            {
                defaultOffset = (uint)(recordsEnd + lists.Length);
                lists.U32((uint)defaults.Length);
                foreach ((uint start, int additional) in defaults)
                {
                    lists.U24(start).U8(additional);
                }
            }

            uint nonDefaultOffset = 0;
            if (nonDefaults.Length > 0)
            {
                nonDefaultOffset = (uint)(recordsEnd + lists.Length);
                lists.U32((uint)nonDefaults.Length);
                foreach ((uint codePoint, int glyph) in nonDefaults)
                {
                    lists.U24(codePoint).U16(glyph);
                }
            }

            records.U24(selector).U32(defaultOffset).U32(nonDefaultOffset);
        }

        byte[] body = records.ToArray();
        byte[] tail = lists.ToArray();
        return new FontTableWriter().U16(14).U32((uint)(10 + body.Length + tail.Length)).U32((uint)selectors.Count).Bytes(body).Bytes(tail).ToArray();
    }
}
