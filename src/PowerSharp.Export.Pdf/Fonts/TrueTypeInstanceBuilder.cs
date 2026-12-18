// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using PowerSharp.Graphics.Paths;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Export.Pdf.Fonts;

/// <summary>
/// Builds a static TrueType font program for an instance of a variable face (spec 27 FR-PDF-211): the outlines and advances of the glyphs are
/// those of the face at the given coordinates, which the public API of <see cref="FontFace"/> gives with the <c>gvar</c> and <c>HVAR</c>
/// deltas applied, and the variation tables are left out.
/// </summary>
/// <remarks>
/// <para>
/// This is the fallback for the static instancer of chapter 12 (FR-LYT-364, T12.15.06), which <see cref="PdfFontRegistry"/> uses first: it
/// runs only for a font whose face stayed variable because the instancer failed. The subsetter of <c>PowerSharp.Text</c> drops the variation tables
/// and so keeps only the default instance. The program has the tables a PDF viewer needs
/// for a CIDFontType2 font (<c>head</c>, <c>hhea</c>, <c>maxp</c>, <c>hmtx</c>, <c>loca</c>, <c>glyf</c>) and <c>cmap</c> (empty), <c>post</c>
/// (format 3), <c>OS/2</c> and <c>name</c> of the face, so that it reads back as a face. Glyph IDs are kept: glyphs that are not asked for are
/// empty placeholders. Composite glyphs come out flattened, which is how <see cref="FontFace.GetOutline"/> gives them, so their components are
/// not needed. Hinting is dropped, as the outlines move and the instructions would no longer fit them.
/// </para>
/// <para>The output is deterministic: the same face, coordinates and glyphs give the same bytes.</para>
/// </remarks>
internal static class TrueTypeInstanceBuilder
{
    // The largest font program that is built, the maximum of Font.MaxFileSize of chapter 12.
    internal const long MaxProgramBytes = 512L * 1024 * 1024;

    private const int HeadLength = 54;
    private const int HheaLength = 36;
    private const int PostHeaderLength = 32;
    private const uint ChecksumMagic = 0xB1B0AFBA;

    private static readonly EncodedGlyph s_none = new([], 0, 0, 0, 0, 0, 0);

    private const byte OnCurve = 0x01;
    private const byte XShort = 0x02;
    private const byte YShort = 0x04;
    private const byte Repeat = 0x08;
    private const byte XSameOrPositive = 0x10;
    private const byte YSameOrPositive = 0x20;

    /// <summary>Builds the static font of an instance.</summary>
    /// <param name="face">The face, with TrueType outlines.</param>
    /// <param name="coordinates">The instance.</param>
    /// <param name="glyphs">The glyph IDs to keep, in any order; IDs at or above the glyph count of the face are ignored. Glyph 0 is always kept.</param>
    /// <returns>The font program.</returns>
    /// <exception cref="InvalidOperationException">The face lacks a table that the program copies, an outline has cubic curves or a coordinate beyond 16 bits, the program would exceed <see cref="MaxProgramBytes"/>, or the result cannot be read back as a face.</exception>
    public static byte[] Build(FontFace face, in VariationCoordinates coordinates, ReadOnlySpan<ushort> glyphs)
    {
        ArgumentNullException.ThrowIfNull(face);
        int glyphCount = 1;
        foreach (ushort glyph in glyphs)
        {
            if (glyph < face.GlyphCount)
            {
                glyphCount = Math.Max(glyphCount, glyph + 1);
            }
        }

        bool[] keep = new bool[glyphCount];
        keep[0] = true;
        foreach (ushort glyph in glyphs)
        {
            if (glyph < glyphCount)
            {
                keep[glyph] = true;
            }
        }

        byte[][] data = new byte[glyphCount][];
        int[] advances = new int[glyphCount];
        int[] bearings = new int[glyphCount];
        int xMin = int.MaxValue;
        int yMin = int.MaxValue;
        int xMax = int.MinValue;
        int yMax = int.MinValue;
        int maxPoints = 0;
        int maxContours = 0;
        long glyfLength = 0;
        for (int glyph = 0; glyph < glyphCount; glyph++)
        {
            if (!keep[glyph])
            {
                data[glyph] = [];
                continue;
            }

            GlyphMetrics metrics = face.GetGlyphMetrics((ushort)glyph, coordinates);
            advances[glyph] = Math.Clamp(metrics.Advance, 0, ushort.MaxValue);
            EncodedGlyph encoded = Encode(face.GetOutline((ushort)glyph, coordinates).Path);
            data[glyph] = encoded.Data;
            glyfLength += encoded.Data.Length;
            if (glyfLength > MaxProgramBytes)
            {
                throw new InvalidOperationException("The static instance would be larger than the limit for a font program.");
            }

            if (encoded.Data.Length > 0)
            {
                bearings[glyph] = encoded.XMin;
                xMin = Math.Min(xMin, encoded.XMin);
                yMin = Math.Min(yMin, encoded.YMin);
                xMax = Math.Max(xMax, encoded.XMax);
                yMax = Math.Max(yMax, encoded.YMax);
                maxPoints = Math.Max(maxPoints, encoded.PointCount);
                maxContours = Math.Max(maxContours, encoded.ContourCount);
            }
        }

        if (xMin > xMax)
        {
            xMin = yMin = xMax = yMax = 0;
        }

        // loca: short offsets (the glyph offset divided by 2) while the glyf table is at most 128 KiB, else long. Each glyph is padded to a
        // multiple of 4 bytes, which is even in both formats.
        bool longLoca = glyfLength + (4L * glyphCount) > 2L * ushort.MaxValue;
        byte[] loca = new byte[(glyphCount + 1) * (longLoca ? 4 : 2)];
        GlyfBuilder glyf = new((int)Math.Min(glyfLength + (4L * glyphCount), int.MaxValue));
        for (int glyph = 0; glyph < glyphCount; glyph++)
        {
            WriteLoca(loca, glyph, glyf.Length, longLoca);
            glyf.Append(data[glyph]);
        }

        WriteLoca(loca, glyphCount, glyf.Length, longLoca);

        byte[] hmtx = new byte[glyphCount * 4];
        int advanceMax = 0;
        int minBearing = int.MaxValue;
        int minRightBearing = int.MaxValue;
        int extentMax = int.MinValue;
        for (int glyph = 0; glyph < glyphCount; glyph++)
        {
            BinaryPrimitives.WriteUInt16BigEndian(hmtx.AsSpan(glyph * 4), (ushort)advances[glyph]);
            BinaryPrimitives.WriteInt16BigEndian(hmtx.AsSpan((glyph * 4) + 2), (short)bearings[glyph]);
            if (data[glyph].Length > 0)
            {
                int width = BinaryPrimitives.ReadInt16BigEndian(data[glyph].AsSpan(6)) - BinaryPrimitives.ReadInt16BigEndian(data[glyph].AsSpan(2));
                advanceMax = Math.Max(advanceMax, advances[glyph]);
                minBearing = Math.Min(minBearing, bearings[glyph]);
                minRightBearing = Math.Min(minRightBearing, advances[glyph] - bearings[glyph] - width);
                extentMax = Math.Max(extentMax, bearings[glyph] + width);
            }
        }

        if (minBearing == int.MaxValue)
        {
            minBearing = minRightBearing = extentMax = 0;
        }

        List<KeyValuePair<uint, byte[]>> tables =
        [
            new(Tag("head"), Head(face, xMin, yMin, xMax, yMax, longLoca)),
            new(Tag("hhea"), Hhea(face, glyphCount, advanceMax, minBearing, minRightBearing, extentMax)),
            new(Tag("maxp"), Maxp(glyphCount, maxPoints, maxContours)),
            new(Tag("hmtx"), hmtx),
            new(Tag("cmap"), EmptyCmap()),
            new(Tag("loca"), loca),
            new(Tag("glyf"), glyf.ToArray()),
            new(Tag("post"), Post(face)),
        ];
        AddCopy(tables, face, "OS/2");
        AddCopy(tables, face, "name");

        byte[] program = Assemble(tables);
        IReadOnlyList<FontFace> readBack = FontFace.Load(program);
        if (readBack.Count != 1 || readBack[0].GlyphCount != glyphCount)
        {
            throw new InvalidOperationException("The static instance could not be read back as a font.");
        }

        return program;
    }

    private static uint Tag(string text)
    {
        return OpenTypeTag.Create(text).Value;
    }

    private static void WriteLoca(byte[] loca, int index, int offset, bool longLoca)
    {
        if (longLoca)
        {
            BinaryPrimitives.WriteUInt32BigEndian(loca.AsSpan(index * 4), (uint)offset);
        }
        else
        {
            BinaryPrimitives.WriteUInt16BigEndian(loca.AsSpan(index * 2), (ushort)(offset / 2));
        }
    }

    private static void AddCopy(List<KeyValuePair<uint, byte[]>> tables, FontFace face, string tag)
    {
        ReadOnlyMemory<byte> table = face.GetTable(OpenTypeTag.Create(tag));
        if (!table.IsEmpty)
        {
            tables.Add(new(Tag(tag), table.ToArray()));
        }
    }

    // head: the table of the face with the box of the instance, the loca format and no checksum adjustment yet.
    private static byte[] Head(FontFace face, int xMin, int yMin, int xMax, int yMax, bool longLoca)
    {
        ReadOnlyMemory<byte> source = face.GetTable(OpenTypeTag.Create("head"));
        if (source.Length < HeadLength)
        {
            throw new InvalidOperationException("The face has no usable head table.");
        }

        byte[] head = source[..HeadLength].ToArray();
        BinaryPrimitives.WriteUInt32BigEndian(head.AsSpan(8), 0);
        BinaryPrimitives.WriteInt16BigEndian(head.AsSpan(36), (short)xMin);
        BinaryPrimitives.WriteInt16BigEndian(head.AsSpan(38), (short)yMin);
        BinaryPrimitives.WriteInt16BigEndian(head.AsSpan(40), (short)xMax);
        BinaryPrimitives.WriteInt16BigEndian(head.AsSpan(42), (short)yMax);
        BinaryPrimitives.WriteInt16BigEndian(head.AsSpan(50), (short)(longLoca ? 1 : 0));
        BinaryPrimitives.WriteInt16BigEndian(head.AsSpan(52), 0);
        return head;
    }

    private static byte[] Hhea(FontFace face, int glyphCount, int advanceMax, int minBearing, int minRightBearing, int extentMax)
    {
        byte[] hhea = new byte[HheaLength];
        ReadOnlyMemory<byte> source = face.GetTable(OpenTypeTag.Create("hhea"));
        if (source.Length >= HheaLength)
        {
            source[..HheaLength].CopyTo(hhea);
        }
        else
        {
            // No hhea in the face: the line metrics come from the face, the version is 1.0.
            BinaryPrimitives.WriteUInt32BigEndian(hhea, 0x00010000);
            FontMetrics metrics = face.Metrics;
            BinaryPrimitives.WriteInt16BigEndian(hhea.AsSpan(4), (short)Math.Clamp(metrics.Ascender, short.MinValue, short.MaxValue));
            BinaryPrimitives.WriteInt16BigEndian(hhea.AsSpan(6), (short)Math.Clamp(metrics.Descender, short.MinValue, short.MaxValue));
            BinaryPrimitives.WriteInt16BigEndian(hhea.AsSpan(8), (short)Math.Clamp(metrics.LineGap, short.MinValue, short.MaxValue));
            BinaryPrimitives.WriteInt16BigEndian(hhea.AsSpan(18), 1);
        }

        BinaryPrimitives.WriteUInt16BigEndian(hhea.AsSpan(10), (ushort)advanceMax);
        BinaryPrimitives.WriteInt16BigEndian(hhea.AsSpan(12), (short)minBearing);
        BinaryPrimitives.WriteInt16BigEndian(hhea.AsSpan(14), (short)minRightBearing);
        BinaryPrimitives.WriteInt16BigEndian(hhea.AsSpan(16), (short)extentMax);
        BinaryPrimitives.WriteUInt16BigEndian(hhea.AsSpan(34), (ushort)glyphCount);
        return hhea;
    }

    // maxp version 1.0 for a font without instructions.
    private static byte[] Maxp(int glyphCount, int maxPoints, int maxContours)
    {
        byte[] maxp = new byte[32];
        BinaryPrimitives.WriteUInt32BigEndian(maxp, 0x00010000);
        BinaryPrimitives.WriteUInt16BigEndian(maxp.AsSpan(4), (ushort)glyphCount);
        BinaryPrimitives.WriteUInt16BigEndian(maxp.AsSpan(6), (ushort)maxPoints);
        BinaryPrimitives.WriteUInt16BigEndian(maxp.AsSpan(8), (ushort)maxContours);
        BinaryPrimitives.WriteUInt16BigEndian(maxp.AsSpan(14), 2);
        return maxp;
    }

    // A cmap with one format 4 subtable for platform 3, encoding 1 that maps nothing: only the closing segment.
    private static byte[] EmptyCmap()
    {
        byte[] cmap = new byte[12 + 24];
        BinaryPrimitives.WriteUInt16BigEndian(cmap.AsSpan(2), 1);
        BinaryPrimitives.WriteUInt16BigEndian(cmap.AsSpan(4), 3);
        BinaryPrimitives.WriteUInt16BigEndian(cmap.AsSpan(6), 1);
        BinaryPrimitives.WriteUInt32BigEndian(cmap.AsSpan(8), 12);
        Span<byte> subtable = cmap.AsSpan(12);
        BinaryPrimitives.WriteUInt16BigEndian(subtable, 4);
        BinaryPrimitives.WriteUInt16BigEndian(subtable[2..], 24);
        BinaryPrimitives.WriteUInt16BigEndian(subtable[6..], 2);
        BinaryPrimitives.WriteUInt16BigEndian(subtable[8..], 2);
        BinaryPrimitives.WriteUInt16BigEndian(subtable[14..], 0xFFFF);
        BinaryPrimitives.WriteUInt16BigEndian(subtable[18..], 0xFFFF);
        BinaryPrimitives.WriteUInt16BigEndian(subtable[20..], 1);
        return cmap;
    }

    // post format 3.0 (no glyph names) with the italic angle and the underline values of the face.
    private static byte[] Post(FontFace face)
    {
        byte[] post = new byte[PostHeaderLength];
        ReadOnlyMemory<byte> source = face.GetTable(OpenTypeTag.Create("post"));
        if (source.Length >= PostHeaderLength)
        {
            source[..PostHeaderLength].CopyTo(post);
        }

        BinaryPrimitives.WriteUInt32BigEndian(post, 0x00030000);
        return post;
    }

    private static byte[] Assemble(List<KeyValuePair<uint, byte[]>> tables)
    {
        tables.Sort(static (a, b) => a.Key.CompareTo(b.Key));
        int count = tables.Count;
        int entrySelector = BitOperations.Log2((uint)count);
        int searchRange = (1 << entrySelector) * 16;
        long length = 12 + (16L * count);
        foreach (KeyValuePair<uint, byte[]> table in tables)
        {
            length += (table.Value.Length + 3L) & ~3L;
        }

        if (length > MaxProgramBytes)
        {
            throw new InvalidOperationException("The static instance would be larger than the limit for a font program.");
        }

        byte[] font = new byte[length];
        BinaryPrimitives.WriteUInt32BigEndian(font, 0x00010000);
        BinaryPrimitives.WriteUInt16BigEndian(font.AsSpan(4), (ushort)count);
        BinaryPrimitives.WriteUInt16BigEndian(font.AsSpan(6), (ushort)searchRange);
        BinaryPrimitives.WriteUInt16BigEndian(font.AsSpan(8), (ushort)entrySelector);
        BinaryPrimitives.WriteUInt16BigEndian(font.AsSpan(10), (ushort)((count * 16) - searchRange));
        int offset = 12 + (16 * count);
        int headOffset = -1;
        for (int i = 0; i < count; i++)
        {
            byte[] data = tables[i].Value;
            Span<byte> entry = font.AsSpan(12 + (16 * i), 16);
            BinaryPrimitives.WriteUInt32BigEndian(entry, tables[i].Key);
            BinaryPrimitives.WriteUInt32BigEndian(entry[4..], Checksum(data));
            BinaryPrimitives.WriteUInt32BigEndian(entry[8..], (uint)offset);
            BinaryPrimitives.WriteUInt32BigEndian(entry[12..], (uint)data.Length);
            data.CopyTo(font.AsSpan(offset));
            if (tables[i].Key == Tag("head"))
            {
                headOffset = offset;
            }

            offset += (data.Length + 3) & ~3;
        }

        // The adjustment makes the checksum of the whole file 0xB1B0AFBA, with the field itself zero while summing.
        if (headOffset >= 0)
        {
            BinaryPrimitives.WriteUInt32BigEndian(font.AsSpan(headOffset + 8), ChecksumMagic - Checksum(font));
        }

        return font;
    }

    private static uint Checksum(ReadOnlySpan<byte> data)
    {
        uint sum = 0;
        int whole = data.Length & ~3;
        for (int i = 0; i < whole; i += 4)
        {
            sum += BinaryPrimitives.ReadUInt32BigEndian(data[i..]);
        }

        int rest = data.Length - whole;
        if (rest > 0)
        {
            uint last = 0;
            for (int i = 0; i < rest; i++)
            {
                last |= (uint)data[whole + i] << (24 - (8 * i));
            }

            sum += last;
        }

        return sum;
    }

    // One simple glyph in the glyf format: the contours are written point by point with the flags run-length packed.
    private static EncodedGlyph Encode(Path outline)
    {
        if (outline.IsEmpty)
        {
            return s_none;
        }

        List<(int X, int Y, bool On)> points = [];
        List<int> ends = [];
        ReadOnlySpan<PathVerb> verbs = outline.Verbs;
        ReadOnlySpan<Vector2> source = outline.Points;
        int next = 0;
        int start = 0;
        foreach (PathVerb verb in verbs)
        {
            switch (verb)
            {
                case PathVerb.MoveTo:
                    Finish(points, ends, start);
                    start = points.Count;
                    points.Add(Point(source[next++], on: true));
                    break;
                case PathVerb.LineTo:
                    points.Add(Point(source[next++], on: true));
                    break;
                case PathVerb.QuadTo:
                    points.Add(Point(source[next], on: false));
                    points.Add(Point(source[next + 1], on: true));
                    next += 2;
                    break;
                case PathVerb.CubicTo:
                    throw new InvalidOperationException("A TrueType outline has no cubic curves.");
                default:
                    Finish(points, ends, start);
                    start = points.Count;
                    break;
            }
        }

        Finish(points, ends, start);
        if (ends.Count == 0)
        {
            return s_none;
        }

        if (points.Count > ushort.MaxValue)
        {
            throw new InvalidOperationException("A glyph has more than 65,535 points.");
        }

        int xMin = int.MaxValue;
        int yMin = int.MaxValue;
        int xMax = int.MinValue;
        int yMax = int.MinValue;
        foreach ((int x, int y, bool _) in points)
        {
            xMin = Math.Min(xMin, x);
            yMin = Math.Min(yMin, y);
            xMax = Math.Max(xMax, x);
            yMax = Math.Max(yMax, y);
        }

        List<byte> flags = [];
        List<byte> xs = [];
        List<byte> ys = [];
        int previousX = 0;
        int previousY = 0;
        int lastFlag = -1;
        int repeats = 0;
        foreach ((int x, int y, bool on) in points)
        {
            byte flag = on ? OnCurve : (byte)0;
            Delta(x - previousX, XShort, XSameOrPositive, ref flag, xs);
            Delta(y - previousY, YShort, YSameOrPositive, ref flag, ys);
            previousX = x;
            previousY = y;
            if (flag == lastFlag && repeats < byte.MaxValue)
            {
                repeats++;
                continue;
            }

            FlushFlag(flags, lastFlag, repeats);
            lastFlag = flag;
            repeats = 0;
        }

        FlushFlag(flags, lastFlag, repeats);

        int length = 10 + (2 * ends.Count) + 2 + flags.Count + xs.Count + ys.Count;
        int padded = (length + 3) & ~3;
        byte[] data = new byte[padded];
        BinaryPrimitives.WriteInt16BigEndian(data, (short)ends.Count);
        BinaryPrimitives.WriteInt16BigEndian(data.AsSpan(2), (short)xMin);
        BinaryPrimitives.WriteInt16BigEndian(data.AsSpan(4), (short)yMin);
        BinaryPrimitives.WriteInt16BigEndian(data.AsSpan(6), (short)xMax);
        BinaryPrimitives.WriteInt16BigEndian(data.AsSpan(8), (short)yMax);
        int position = 10;
        foreach (int end in ends)
        {
            BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(position), (ushort)end);
            position += 2;
        }

        position += 2;
        flags.CopyTo(data, position);
        position += flags.Count;
        xs.CopyTo(data, position);
        position += xs.Count;
        ys.CopyTo(data, position);
        return new EncodedGlyph(data, xMin, yMin, xMax, yMax, points.Count, ends.Count);
    }

    // Ends the contour that started at <start>: a closing point that repeats the first one is dropped (the contour closes by itself), and
    // a contour of fewer than two points draws nothing and is left out.
    private static void Finish(List<(int X, int Y, bool On)> points, List<int> ends, int start)
    {
        int count = points.Count - start;
        if (count > 1 && points[^1].On && points[^1].X == points[start].X && points[^1].Y == points[start].Y)
        {
            points.RemoveAt(points.Count - 1);
            count--;
        }

        if (count < 2)
        {
            points.RemoveRange(start, count);
            return;
        }

        ends.Add(points.Count - 1);
    }

    private static (int X, int Y, bool On) Point(Vector2 point, bool on)
    {
        return (Round(point.X), Round(point.Y), on);
    }

    private static int Round(float value)
    {
        double rounded = Math.Round(value, MidpointRounding.AwayFromZero);
        if (!(rounded >= short.MinValue && rounded <= short.MaxValue))
        {
            throw new InvalidOperationException("A coordinate " + rounded.ToString(CultureInfo.InvariantCulture) + " does not fit 16 bits.");
        }

        return (int)rounded;
    }

    private static void Delta(int delta, byte shortFlag, byte sameFlag, ref byte flag, List<byte> destination)
    {
        if (delta == 0)
        {
            flag |= sameFlag;
        }
        else if (delta is >= -255 and <= 255)
        {
            flag |= shortFlag;
            if (delta > 0)
            {
                flag |= sameFlag;
            }

            destination.Add((byte)Math.Abs(delta));
        }
        else
        {
            destination.Add((byte)(delta >> 8));
            destination.Add((byte)delta);
        }
    }

    private static void FlushFlag(List<byte> flags, int flag, int repeats)
    {
        if (flag < 0)
        {
            return;
        }

        if (repeats == 0)
        {
            flags.Add((byte)flag);
            return;
        }

        flags.Add((byte)(flag | Repeat));
        flags.Add((byte)repeats);
    }

    private readonly record struct EncodedGlyph(byte[] Data, int XMin, int YMin, int XMax, int YMax, int PointCount, int ContourCount);

    // The glyf table under construction.
    private sealed class GlyfBuilder(int capacity)
    {
        private byte[] _buffer = new byte[Math.Max(capacity, 16)];

        public int Length { get; private set; }

        public void Append(byte[] data)
        {
            if (Length + data.Length > _buffer.Length)
            {
                Array.Resize(ref _buffer, Math.Max(_buffer.Length * 2, Length + data.Length));
            }

            data.CopyTo(_buffer, Length);
            Length += data.Length;
        }

        public byte[] ToArray()
        {
            return _buffer.AsSpan(0, Length).ToArray();
        }
    }
}
