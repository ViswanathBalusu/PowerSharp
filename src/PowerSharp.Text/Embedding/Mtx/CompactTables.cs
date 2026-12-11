// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.Text.Fonts.OpenType;

namespace PowerSharp.Text.Embedding;

/// <summary>
/// Rebuilds a standard sfnt font from the three decompressed blocks of a MicroType Express font: the font tables in the Compact Table
/// Format (CTF), the push data and the glyph programs (W3C Member Submission "MicroType Express (MTX) Font Format", chapters 4 to 7;
/// chapter 12 section 6.18.2, FR-LYT-355).
/// </summary>
/// <remarks>
/// <para>
/// The first block is an sfnt with its table directory; every table is stored as it is except five. <c>loca</c> is empty and is
/// rebuilt from the glyphs. <c>glyf</c> holds the glyphs one after the other: a contour count (0x7FFF announces a stored bounding box
/// and the real count, a negative count a composite glyph with its box), then for a simple glyph the 255UShort point counts, one flag
/// byte per point and the coordinate triplets, and the 255UShort counts of push values and code bytes, whose data come from the second
/// and third block. The push values (255Short with the Hop3 and Hop4 codes) become PUSHB, PUSHW, NPUSHB and NPUSHW at the start of the
/// rebuilt glyph program. <c>cvt </c> stores each value as a delta to the one before in one to three bytes. <c>hdmx</c> stores for every
/// device record and glyph the difference to the width scaled from <c>hmtx</c>, and <c>VDMX</c> the differences to predicted sizes,
/// both in the magnitude-dependent bit code; a version of 0xFFFF minus the real version marks a table stored unchanged.
/// </para>
/// <para>
/// The submission does not say how an empty glyph is stored. The decoder first reads a contour count of 0 as an empty glyph with no
/// further data; when the three streams are not then used up exactly it decodes again reading the two 255UShort counts after it, as the
/// table of section 5.8 would have it, and keeps the reading that uses the streams up (PS1202 when neither does).
/// </para>
/// <para>
/// Simple glyphs are written with the usual compact encoding (repeated flags, one-byte deltas where they fit), glyphs are padded to
/// 2 bytes for the short <c>loca</c> format and 4 for the long one, and the short format becomes the long one when the glyphs need it.
/// <c>maxp.maxSizeOfInstructions</c> is raised when a rebuilt glyph program is longer. A <c>DSIG</c> table is left out (its signature
/// covers the original file), and a damaged <c>hdmx</c> or <c>VDMX</c> table is left out with PS1202. Everything else that is malformed
/// makes the font unusable (PS1201).
/// </para>
/// </remarks>
internal static class CompactTables
{
    // The three tags of the compact tables that are not in SfntTag, as numbers: cvt, hdmx and VDMX.
    private const uint CvtTag = 0x63767420;
    private const uint HdmxTag = 0x68646D78;
    private const uint VdmxTag = 0x56444D58;

    private const int BoxFlag = 0x7FFF;
    private const int Hop3Code = 251;
    private const int Hop4Code = 252;
    private const int MaxCodeLength = ushort.MaxValue;

    private const ushort ArgumentsAreWords = 0x0001;
    private const ushort HaveScale = 0x0008;
    private const ushort MoreComponents = 0x0020;
    private const ushort HaveXAndYScale = 0x0040;
    private const ushort HaveTwoByTwo = 0x0080;
    private const ushort HaveCode = 0x0100;

    private const byte OnCurvePoint = 0x01;
    private const byte XShortVector = 0x02;
    private const byte YShortVector = 0x04;
    private const byte RepeatFlag = 0x08;
    private const byte XIsSameOrPositive = 0x10;
    private const byte YIsSameOrPositive = 0x20;

    private const byte PushBytes = 0xB0;
    private const byte PushWords = 0xB8;
    private const byte PushManyBytes = 0x40;
    private const byte PushManyWords = 0x41;

    /// <summary>Rebuilds the sfnt font.</summary>
    /// <param name="font">The first block: the font tables in the Compact Table Format.</param>
    /// <param name="push">The second block: the push data of the glyph programs.</param>
    /// <param name="code">The third block: the glyph programs without their initial pushes.</param>
    /// <param name="context">The budget and the diagnostics.</param>
    /// <returns>The bytes of the sfnt font.</returns>
    public static byte[] Rebuild(ReadOnlyMemory<byte> font, ReadOnlySpan<byte> push, ReadOnlySpan<byte> code, MtxContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        ReadOnlySpan<byte> data = font.Span;
        TableRecord[] records = ReadDirectory(data, context, out uint sfntVersion);
        ReadOnlySpan<byte> head = Table(data, records, SfntTag.Head);
        ReadOnlySpan<byte> maxp = Table(data, records, SfntTag.Maxp);
        int glyphCount = maxp.Length >= 6 ? BinaryPrimitives.ReadUInt16BigEndian(maxp[4..]) : 0;

        GlyphTables? glyphs = null;
        byte[]? newHead = null;
        byte[]? newMaxp = null;
        if (Find(records, SfntTag.Glyf) >= 0)
        {
            if (head.Length < 54 || maxp.Length < 6)
            {
                context.Fail(null, "The compact glyf table of the MicroType Express font needs a head and a maxp table.");
            }

            int indexFormat = BinaryPrimitives.ReadInt16BigEndian(head[50..]);
            if (indexFormat is not (0 or 1))
            {
                context.Repair(null, "MTX/head", "The indexToLocFormat is neither 0 nor 1; the long loca format is used.");
                indexFormat = 1;
            }

            glyphs = RebuildGlyphs(Table(data, records, SfntTag.Glyf), push, code, glyphCount, indexFormat, context);
            newHead = head.ToArray();
            BinaryPrimitives.WriteInt16BigEndian(newHead.AsSpan(50), (short)glyphs.IndexFormat);
            if (maxp.Length >= 32 && BinaryPrimitives.ReadUInt32BigEndian(maxp) == 0x00010000 && glyphs.MaxCodeLength > BinaryPrimitives.ReadUInt16BigEndian(maxp[26..]))
            {
                newMaxp = maxp.ToArray();
                BinaryPrimitives.WriteUInt16BigEndian(newMaxp.AsSpan(26), (ushort)glyphs.MaxCodeLength);
            }
        }

        var tables = new List<KeyValuePair<uint, ReadOnlyMemory<byte>>>(records.Length + 1);
        foreach (TableRecord record in records)
        {
            ReadOnlyMemory<byte> table = font.Slice(record.Offset, record.Length);
            ReadOnlyMemory<byte> rebuilt;
            switch (record.Tag)
            {
                case SfntTag.Dsig:
                case SfntTag.Loca when glyphs is not null:
                    continue;
                case SfntTag.Glyf:
                    rebuilt = glyphs!.Glyf;
                    break;
                case SfntTag.Head:
                    rebuilt = newHead ?? table;
                    break;
                case SfntTag.Maxp:
                    rebuilt = newMaxp ?? table;
                    break;
                case CvtTag:
                    rebuilt = DecodeCvt(table.Span, context);
                    break;
                case HdmxTag:
                    string? hdmxError = TryDecodeHdmx(table.Span, data, records, glyphCount, context.MaxOutput, out byte[]? hdmx);
                    if (hdmx is null)
                    {
                        context.Repair(null, "MTX/hdmx", "The compact hdmx table cannot be rebuilt (" + hdmxError + "); it is left out.");
                        continue;
                    }

                    rebuilt = hdmx;
                    break;
                case VdmxTag:
                    string? vdmxError = TryDecodeVdmx(table.Span, context.MaxOutput, out byte[]? vdmx, out bool remapped);
                    if (vdmx is null)
                    {
                        context.Repair(null, "MTX/VDMX", "The compact VDMX table cannot be rebuilt (" + vdmxError + "); it is left out.");
                        continue;
                    }

                    if (remapped)
                    {
                        context.Repair(null, "MTX/VDMX", "A ratio of the compact VDMX table points at no group; it is given the group of its position.");
                    }

                    rebuilt = vdmx;
                    break;
                default:
                    rebuilt = table;
                    break;
            }

            tables.Add(new KeyValuePair<uint, ReadOnlyMemory<byte>>(record.Tag, rebuilt));
        }

        if (glyphs is not null)
        {
            tables.Add(new KeyValuePair<uint, ReadOnlyMemory<byte>>(SfntTag.Loca, glyphs.Loca));
        }

        // The signature is dropped and a compact loca table is added, so a directory of one signature has no table left and a
        // directory of 512 tables with a glyf table and no loca table has one too many (found by the fuzz target mtx-blocks, T12.21.04).
        if (tables.Count is 0 or > SfntDirectory.MaxTables)
        {
            context.Fail(null, "The rebuilt MicroType Express font has no tables or more than Font.MaxTables (512).");
        }

        long length = SfntDirectory.OffsetTableLength + ((long)tables.Count * SfntDirectory.TableRecordLength);
        foreach (KeyValuePair<uint, ReadOnlyMemory<byte>> table in tables)
        {
            length += (table.Value.Length + 3L) & ~3L;
        }

        context.RequireOutput(length);
        return FontProgramBuilder.Build(sfntVersion, tables);
    }

    /// <summary>Reads a 255Short (MTX section 6.1.2) whose first byte was read: 253 is followed by an <c>int16</c>; 250 negates what follows; 255 adds 250 and 254 adds 500 to the next byte.</summary>
    /// <param name="code">The first byte.</param>
    /// <param name="reader">The reader, after the first byte; faulted when the data ends.</param>
    /// <returns>The value.</returns>
    internal static int Read255Short(int code, ref FontDataReader reader)
    {
        if (code == 253)
        {
            return reader.ReadInt16();
        }

        int sign = 1;
        if (code == 250)
        {
            sign = -1;
            code = reader.ReadByte();
        }

        int value = code switch
        {
            255 => 250 + reader.ReadByte(),
            254 => 500 + reader.ReadByte(),
            _ => code,
        };
        return value * sign;
    }

    /// <summary>Reads push values with the Hop3 and Hop4 codes (MTX section 6.2.4).</summary>
    /// <param name="reader">The push stream.</param>
    /// <param name="values">Receives the values; as long as the count to read.</param>
    /// <returns><see langword="null"/> on success, otherwise what is wrong.</returns>
    internal static string? ReadPushValues(ref FontDataReader reader, Span<int> values)
    {
        int i = 0;
        while (i < values.Length)
        {
            int code = reader.ReadByte();
            if (code is Hop3Code or Hop4Code)
            {
                int count = code == Hop3Code ? 3 : 5;
                if (i < 2 || values.Length - i < count)
                {
                    return "a Hop code has no value two places back or produces more values than the push count.";
                }

                int a = values[i - 2];
                values[i] = a;
                values[i + 1] = Read255Short(reader.ReadByte(), ref reader);
                values[i + 2] = a;
                if (count == 5)
                {
                    values[i + 3] = Read255Short(reader.ReadByte(), ref reader);
                    values[i + 4] = a;
                }

                i += count;
            }
            else
            {
                values[i++] = Read255Short(code, ref reader);
            }

            if (reader.IsFaulted)
            {
                return "the push data ends inside the values of a glyph.";
            }
        }

        return null;
    }

    /// <summary>Gets the length of the push instructions that <see cref="WritePushes"/> writes.</summary>
    /// <param name="values">The values, each from -32768 to 32767.</param>
    /// <returns>The length in bytes.</returns>
    internal static int PushLength(ReadOnlySpan<int> values)
    {
        int length = 0;
        int i = 0;
        while (i < values.Length)
        {
            int count = RunLength(values, i, out bool words);
            length += (count <= 8 ? 1 : 2) + (count * (words ? 2 : 1));
            i += count;
        }

        return length;
    }

    /// <summary>
    /// Writes push instructions for values: runs of values from 0 to 255 as PUSHB (up to 8) or NPUSHB (up to 255), other runs as PUSHW
    /// or NPUSHW, so that the values end on the stack in the given order.
    /// </summary>
    /// <param name="values">The values, each from -32768 to 32767.</param>
    /// <param name="output">The output; at least <see cref="PushLength"/> bytes.</param>
    /// <returns>The number of bytes written.</returns>
    internal static int WritePushes(ReadOnlySpan<int> values, Span<byte> output)
    {
        int position = 0;
        int i = 0;
        while (i < values.Length)
        {
            int count = RunLength(values, i, out bool words);
            if (count <= 8)
            {
                output[position++] = (byte)((words ? PushWords : PushBytes) + count - 1);
            }
            else
            {
                output[position++] = words ? PushManyWords : PushManyBytes;
                output[position++] = (byte)count;
            }

            for (int j = i; j < i + count; j++)
            {
                if (words)
                {
                    BinaryPrimitives.WriteInt16BigEndian(output[position..], (short)values[j]);
                    position += 2;
                }
                else
                {
                    output[position++] = (byte)values[j];
                }
            }

            i += count;
        }

        return position;
    }

    private static int RunLength(ReadOnlySpan<int> values, int start, out bool words)
    {
        words = !IsByte(values[start]);
        int end = start + 1;
        while (end < values.Length && end - start < byte.MaxValue && IsByte(values[end]) != words)
        {
            end++;
        }

        return end - start;
    }

    private static bool IsByte(int value)
    {
        return value is >= 0 and <= byte.MaxValue;
    }

    private static TableRecord[] ReadDirectory(ReadOnlySpan<byte> data, MtxContext context, out uint sfntVersion)
    {
        var reader = new FontDataReader(data);
        sfntVersion = reader.ReadUInt32();
        int count = reader.ReadUInt16();
        reader.Skip(6);
        if (reader.IsFaulted)
        {
            context.Fail(null, "The font block of the MicroType Express data is shorter than an sfnt offset table.");
        }

        if (sfntVersion == SfntTag.TrueTypeCollection)
        {
            context.Unsupported("The MicroType Express data holds a font collection, which the format does not define.");
        }

        if (sfntVersion is not (SfntDirectory.TrueTypeVersion or SfntDirectory.AppleTrueTypeVersion or SfntDirectory.OpenTypeCffVersion))
        {
            context.Fail(null, "The font block of the MicroType Express data is not an sfnt font.");
        }

        if (count is 0 or > SfntDirectory.MaxTables || !reader.CheckCount(count, SfntDirectory.TableRecordLength))
        {
            context.Fail(null, "The table directory of the MicroType Express font block has no tables, more than Font.MaxTables (512) or more than the block holds.");
        }

        var records = new TableRecord[count];
        for (int i = 0; i < count; i++)
        {
            uint tag = reader.ReadUInt32();
            reader.Skip(4); // checksum: computed anew
            uint offset = reader.ReadUInt32();
            uint length = reader.ReadUInt32();
            if (length == 0)
            {
                // The compact loca table has offset and length 0; any empty table is empty wherever it points.
                offset = 0;
            }
            else if (!FontDataReader.IsRangeValid(data.Length, offset, length))
            {
                context.Fail(null, "The table '" + SfntTag.ToText(tag) + "' lies outside the font block of the MicroType Express data.");
            }

            for (int j = 0; j < i; j++)
            {
                if (records[j].Tag == tag)
                {
                    context.Fail(null, "The table '" + SfntTag.ToText(tag) + "' is listed twice in the MicroType Express font block.");
                }
            }

            records[i] = new TableRecord(tag, (int)offset, (int)length);
        }

        return records;
    }

    private static int Find(TableRecord[] records, uint tag)
    {
        for (int i = 0; i < records.Length; i++)
        {
            if (records[i].Tag == tag)
            {
                return i;
            }
        }

        return -1;
    }

    private static ReadOnlySpan<byte> Table(ReadOnlySpan<byte> data, TableRecord[] records, uint tag)
    {
        int index = Find(records, tag);
        return index < 0 ? default : data.Slice(records[index].Offset, records[index].Length);
    }

    // ------------------------------------------------------------------ glyf and loca (MTX sections 5.1 and 5.6 to 5.11, 6, 7)

    private static GlyphTables RebuildGlyphs(ReadOnlySpan<byte> glyf, ReadOnlySpan<byte> push, ReadOnlySpan<byte> code, int glyphCount, int indexFormat, MtxContext context)
    {
        GlyphPass first = DecodeGlyphs(glyf, push, code, glyphCount, indexFormat, emptyGlyphHasCounts: false, context.MaxOutput);
        if (first.Tables is not null && first.UsedUp)
        {
            return first.Tables;
        }

        GlyphPass second = DecodeGlyphs(glyf, push, code, glyphCount, indexFormat, emptyGlyphHasCounts: true, context.MaxOutput);
        if (second.Tables is not null && second.UsedUp)
        {
            return second.Tables;
        }

        GlyphTables? tables = first.Tables ?? second.Tables;
        if (tables is null)
        {
            context.Fail(null, "The compact glyf table cannot be rebuilt: " + first.Error);
        }

        context.Repair(null, "MTX/glyf", "The compact glyph data, push data or glyph programs are not used up by the glyphs; the rest is ignored.");
        return tables;
    }

    private static GlyphPass DecodeGlyphs(ReadOnlySpan<byte> glyf, ReadOnlySpan<byte> push, ReadOnlySpan<byte> code, int glyphCount, int indexFormat, bool emptyGlyphHasCounts, long maxOutput)
    {
        var glyphs = new FontDataReader(glyf);
        var pushes = new FontDataReader(push);
        var codes = new FontDataReader(code);
        var output = new GlyphBuffer(glyphCount, indexFormat == 0 ? 2 : 4, maxOutput);
        var scratch = new Scratch();
        for (int glyph = 0; glyph < glyphCount; glyph++)
        {
            output.StartGlyph(glyph);
            int contours = glyphs.ReadInt16();
            string? fault;
            if (glyphs.IsFaulted)
            {
                fault = "the glyph data ends before the glyph.";
            }
            else if (contours < 0)
            {
                fault = ReadCompositeGlyph(contours, ref glyphs, ref pushes, ref codes, scratch, output);
            }
            else if (contours == 0 && !emptyGlyphHasCounts)
            {
                fault = null;
            }
            else
            {
                fault = ReadSimpleGlyph(contours, ref glyphs, ref pushes, ref codes, scratch, output);
            }

            if (fault is null && output.Overflowed)
            {
                fault = "the rebuilt glyphs would exceed Font.MaxDecompressedSize.";
            }

            if (fault is not null)
            {
                return new GlyphPass(null, false, string.Create(CultureInfo.InvariantCulture, $"glyph {glyph}: {fault}"));
            }
        }

        GlyphTables tables = output.Finish(indexFormat);
        bool usedUp = IsUsedUp(glyphs.Data[glyphs.Position..]) && pushes.IsAtEnd && codes.IsAtEnd;
        return new GlyphPass(tables, usedUp, null);
    }

    // The glyph data is used up when nothing but up to three bytes of zero padding follow the last glyph.
    private static bool IsUsedUp(ReadOnlySpan<byte> rest)
    {
        return rest.Length < 4 && !rest.ContainsAnyExcept((byte)0);
    }

    private static string? ReadSimpleGlyph(int contours, ref FontDataReader glyphs, ref FontDataReader pushes, ref FontDataReader codes, Scratch scratch, GlyphBuffer output)
    {
        bool hasBox = contours == BoxFlag;
        int xMin = 0;
        int yMin = 0;
        int xMax = 0;
        int yMax = 0;
        if (hasBox)
        {
            contours = glyphs.ReadInt16();
            xMin = glyphs.ReadInt16();
            yMin = glyphs.ReadInt16();
            xMax = glyphs.ReadInt16();
            yMax = glyphs.ReadInt16();
            if (glyphs.IsFaulted || contours < 0)
            {
                return "the stored contour count and bounding box are truncated or the count is negative.";
            }
        }

        // Each contour takes at least one byte of glyph data, which bounds the end point array by the data.
        if (!glyphs.CanRead(contours))
        {
            return "the point counts are truncated.";
        }

        ushort[] ends = scratch.Ends(contours);
        int pointCount = 0;
        for (int c = 0; c < contours; c++)
        {
            // The first value is the end point of the first contour, every later one the number of points of its contour.
            int value = Woff2Decoder.Read255UInt16(ref glyphs);
            pointCount = c == 0 ? value + 1 : pointCount + value;
            if (pointCount > ushort.MaxValue + 1)
            {
                return "the glyph has more than 65,536 points.";
            }

            ends[c] = (ushort)(pointCount - 1);
        }

        // Every point takes one flag byte, which bounds the point arrays by the data.
        if (glyphs.IsFaulted || !glyphs.CanRead(pointCount))
        {
            return "the point counts or the flags are truncated.";
        }

        ReadOnlySpan<byte> flags = glyphs.ReadBytes(pointCount);
        Span<int> xs = scratch.Xs(pointCount);
        Span<int> ys = scratch.Ys(pointCount);
        int x = 0;
        int y = 0;
        int boxXMin = int.MaxValue;
        int boxYMin = int.MaxValue;
        int boxXMax = int.MinValue;
        int boxYMax = int.MinValue;
        for (int p = 0; p < pointCount; p++)
        {
            ReadOnlySpan<byte> triplet = glyphs.ReadBytes(Woff2GlyfTransform.TripletByteCount(flags[p]));
            if (glyphs.IsFaulted)
            {
                return "the glyph data ends inside the coordinates.";
            }

            Woff2GlyfTransform.DecodeTriplet(flags[p], triplet, out int dx, out int dy);
            x += dx;
            y += dy;
            if (x is < short.MinValue or > short.MaxValue || y is < short.MinValue or > short.MaxValue)
            {
                return "a coordinate is outside the 16-bit range.";
            }

            xs[p] = x;
            ys[p] = y;
            boxXMin = Math.Min(boxXMin, x);
            boxYMin = Math.Min(boxYMin, y);
            boxXMax = Math.Max(boxXMax, x);
            boxYMax = Math.Max(boxYMax, y);
        }

        if (!hasBox && pointCount > 0)
        {
            xMin = boxXMin;
            yMin = boxYMin;
            xMax = boxXMax;
            yMax = boxYMax;
        }

        string? fault = ReadProgram(ref glyphs, ref pushes, ref codes, scratch, out int pushCount, out int codeStart, out int codeSize, out int programLength);
        if (fault is not null)
        {
            return fault;
        }

        ReadOnlySpan<int> values = scratch.Values(pushCount);
        ReadOnlySpan<byte> code = codes.Data.Slice(codeStart, codeSize);

        if (contours == 0 && programLength == 0 && !hasBox)
        {
            // A glyph without contours and without a program is empty.
            return null;
        }

        long bound = 10 + (2L * contours) + 2 + programLength + (5L * pointCount);
        Span<byte> glyph = output.Reserve(bound);
        if (glyph.IsEmpty)
        {
            return null;
        }

        BinaryPrimitives.WriteInt16BigEndian(glyph, (short)contours);
        WriteBox(glyph[2..], xMin, yMin, xMax, yMax);
        int position = 10;
        for (int c = 0; c < contours; c++)
        {
            BinaryPrimitives.WriteUInt16BigEndian(glyph[position..], ends[c]);
            position += 2;
        }

        position = WriteProgram(glyph, position, values, code, programLength);
        position = WritePoints(glyph, position, xs, ys, flags);
        output.Commit(position, programLength);
        return null;
    }

    private static string? ReadCompositeGlyph(int contours, ref FontDataReader glyphs, ref FontDataReader pushes, ref FontDataReader codes, Scratch scratch, GlyphBuffer output)
    {
        short xMin = glyphs.ReadInt16();
        short yMin = glyphs.ReadInt16();
        short xMax = glyphs.ReadInt16();
        short yMax = glyphs.ReadInt16();
        int start = glyphs.Position;
        ushort flags;
        do
        {
            flags = glyphs.ReadUInt16();
            glyphs.Skip(2); // glyphIndex
            int arguments = (flags & ArgumentsAreWords) != 0 ? 4 : 2;
            int transform = (flags & HaveScale) != 0 ? 2 : (flags & HaveXAndYScale) != 0 ? 4 : (flags & HaveTwoByTwo) != 0 ? 8 : 0;
            glyphs.Skip(arguments + transform);
        }
        while ((flags & MoreComponents) != 0 && !glyphs.IsFaulted);

        if (glyphs.IsFaulted)
        {
            return "the bounding box or the components of a composite glyph are truncated.";
        }

        ReadOnlySpan<byte> components = glyphs.Data[start..glyphs.Position];
        int pushCount = 0;
        int codeStart = 0;
        int codeSize = 0;
        int programLength = 0;
        bool hasProgram = (flags & HaveCode) != 0;
        if (hasProgram)
        {
            string? fault = ReadProgram(ref glyphs, ref pushes, ref codes, scratch, out pushCount, out codeStart, out codeSize, out programLength);
            if (fault is not null)
            {
                return fault;
            }
        }

        ReadOnlySpan<int> values = scratch.Values(pushCount);
        ReadOnlySpan<byte> code = codes.Data.Slice(codeStart, codeSize);

        long size = 10 + components.Length + (hasProgram ? 2 + programLength : 0);
        Span<byte> glyph = output.Reserve(size);
        if (glyph.IsEmpty)
        {
            return null;
        }

        BinaryPrimitives.WriteInt16BigEndian(glyph, (short)contours);
        WriteBox(glyph[2..], xMin, yMin, xMax, yMax);
        components.CopyTo(glyph[10..]);
        int position = 10 + components.Length;
        if (hasProgram)
        {
            position = WriteProgram(glyph, position, values, code, programLength);
        }

        output.Commit(position, programLength);
        return null;
    }

    // Reads pushCount and codeSize from the glyph data, then the push values and the code bytes from their streams.
    // The push values are left in Scratch.Values(pushCount), the code is at codeStart in the code stream.
    private static string? ReadProgram(ref FontDataReader glyphs, ref FontDataReader pushes, ref FontDataReader codes, Scratch scratch, out int pushCount, out int codeStart, out int codeSize, out int programLength)
    {
        codeStart = codes.Position;
        programLength = 0;
        pushCount = Woff2Decoder.Read255UInt16(ref glyphs);
        codeSize = Woff2Decoder.Read255UInt16(ref glyphs);
        if (glyphs.IsFaulted)
        {
            return "the push count or the code size is truncated.";
        }

        // A Hop4 code yields five values from three bytes, which bounds the values by the push data.
        if (pushCount > 2L * pushes.Remaining)
        {
            return "the push data ends before the values of the glyph.";
        }

        Span<int> pushed = scratch.Values(pushCount);
        string? fault = ReadPushValues(ref pushes, pushed);
        if (fault is not null)
        {
            return fault;
        }

        if (!codes.Skip(codeSize))
        {
            return "the glyph programs end before the code of the glyph.";
        }

        long length = PushLength(pushed) + (long)codeSize;
        if (length > MaxCodeLength)
        {
            return "the rebuilt glyph program is longer than 65,535 bytes.";
        }

        programLength = (int)length;
        return null;
    }

    private static int WriteProgram(Span<byte> glyph, int position, ReadOnlySpan<int> values, ReadOnlySpan<byte> code, int programLength)
    {
        BinaryPrimitives.WriteUInt16BigEndian(glyph[position..], (ushort)programLength);
        position += 2;
        position += WritePushes(values, glyph[position..]);
        code.CopyTo(glyph[position..]);
        return position + code.Length;
    }

    private static int WritePoints(Span<byte> glyph, int position, ReadOnlySpan<int> xs, ReadOnlySpan<int> ys, ReadOnlySpan<byte> compactFlags)
    {
        // Flags, with a repeat count for runs of equal flags.
        int previousX = 0;
        int previousY = 0;
        int lastFlagPosition = -1;
        int repeat = 0;
        for (int p = 0; p < xs.Length; p++)
        {
            int dx = xs[p] - previousX;
            int dy = ys[p] - previousY;
            previousX = xs[p];
            previousY = ys[p];
            byte flag = (compactFlags[p] & 0x80) == 0 ? OnCurvePoint : (byte)0;
            flag |= dx == 0 ? XIsSameOrPositive : dx is >= -255 and <= 255 ? (byte)(XShortVector | (dx > 0 ? XIsSameOrPositive : 0)) : (byte)0;
            flag |= dy == 0 ? YIsSameOrPositive : dy is >= -255 and <= 255 ? (byte)(YShortVector | (dy > 0 ? YIsSameOrPositive : 0)) : (byte)0;
            if (lastFlagPosition >= 0 && (glyph[lastFlagPosition] & ~RepeatFlag) == flag && repeat < 255)
            {
                repeat++;
                glyph[lastFlagPosition] |= RepeatFlag;
                glyph[lastFlagPosition + 1] = (byte)repeat;
                continue;
            }

            if (repeat > 0)
            {
                position++;
            }

            lastFlagPosition = position;
            glyph[position] = flag;
            position++;
            repeat = 0;
        }

        if (repeat > 0)
        {
            position++;
        }

        position = WriteCoordinates(glyph, position, xs);
        return WriteCoordinates(glyph, position, ys);
    }

    private static int WriteCoordinates(Span<byte> glyph, int position, ReadOnlySpan<int> values)
    {
        int previous = 0;
        foreach (int value in values)
        {
            int delta = value - previous;
            previous = value;
            if (delta == 0)
            {
                continue;
            }

            if (delta is >= -255 and <= 255)
            {
                glyph[position++] = (byte)Math.Abs(delta);
            }
            else
            {
                BinaryPrimitives.WriteInt16BigEndian(glyph[position..], (short)delta);
                position += 2;
            }
        }

        return position;
    }

    private static void WriteBox(Span<byte> span, int xMin, int yMin, int xMax, int yMax)
    {
        BinaryPrimitives.WriteInt16BigEndian(span, (short)xMin);
        BinaryPrimitives.WriteInt16BigEndian(span[2..], (short)yMin);
        BinaryPrimitives.WriteInt16BigEndian(span[4..], (short)xMax);
        BinaryPrimitives.WriteInt16BigEndian(span[6..], (short)yMax);
    }

    // ------------------------------------------------------------------ cvt (MTX section 5.2)

    private static byte[] DecodeCvt(ReadOnlySpan<byte> data, MtxContext context)
    {
        var reader = new FontDataReader(data);
        int count = reader.ReadUInt16();
        if (!reader.CheckCount(count, 1))
        {
            context.Fail(null, "The compact cvt table holds fewer values than its count.");
        }

        byte[] output = new byte[2 * count];
        int value = 0;
        for (int i = 0; i < count; i++)
        {
            value += ReadCvtValue(ref reader);
            BinaryPrimitives.WriteInt16BigEndian(output.AsSpan(2 * i), unchecked((short)value));
        }

        if (reader.IsFaulted)
        {
            context.Fail(null, "The compact cvt table ends inside its values.");
        }

        return output;
    }

    /// <summary>Reads one value of the compact cvt table: 0 to 237 as it is, 248 to 255 and 239 to 247 with a second byte, 238 with an <c>int16</c>.</summary>
    /// <param name="reader">The reader.</param>
    /// <returns>The value: the difference to the previous entry.</returns>
    internal static int ReadCvtValue(ref FontDataReader reader)
    {
        const int LowestCode = 238;
        int code = reader.ReadByte();
        if (code < LowestCode)
        {
            return code;
        }

        if (code >= 248)
        {
            return reader.ReadByte() + ((code - 247) * LowestCode);
        }

        if (code >= 239)
        {
            return -(reader.ReadByte() + ((code - 239) * LowestCode));
        }

        return reader.ReadInt16();
    }

    // ------------------------------------------------------------------ hdmx (MTX sections 5.3 and 5.4)

    private static string? TryDecodeHdmx(ReadOnlySpan<byte> data, ReadOnlySpan<byte> font, TableRecord[] records, int glyphCount, long maxOutput, out byte[]? table)
    {
        table = null;
        var reader = new FontDataReader(data);
        int version = reader.ReadUInt16();
        if (reader.IsFaulted)
        {
            return "it is shorter than its version";
        }

        if (version > 0x7FFF)
        {
            table = Unchanged(data, version);
            return null;
        }

        int recordCount = reader.ReadUInt16();
        uint storedSize = reader.ReadUInt32();
        if (reader.IsFaulted || !reader.CheckCount(recordCount, 2))
        {
            return "its header or device record headers are truncated";
        }

        ReadOnlySpan<byte> sizes = reader.ReadBytes(2L * recordCount);
        ReadOnlySpan<byte> bits = reader.Data[reader.Position..];
        if ((long)recordCount * glyphCount > 8L * bits.Length)
        {
            return "it holds fewer width differences than device records times glyphs";
        }

        string? error = ReadAdvances(font, records, glyphCount, out ushort[]? advances, out int unitsPerEm);
        if (error is not null)
        {
            return error;
        }

        long minimum = 2L + glyphCount;
        long aligned = (minimum + 3) & ~3L;
        long recordSize = storedSize >= minimum && storedSize <= aligned ? storedSize : aligned;
        long length = 8 + (recordCount * recordSize);
        if (length > maxOutput)
        {
            return "it would exceed Font.MaxDecompressedSize";
        }

        byte[] output = new byte[length];
        BinaryPrimitives.WriteUInt16BigEndian(output, (ushort)version);
        BinaryPrimitives.WriteUInt16BigEndian(output.AsSpan(2), (ushort)recordCount);
        BinaryPrimitives.WriteUInt32BigEndian(output.AsSpan(4), (uint)recordSize);
        var magnitudes = new MagnitudeBits(bits);
        for (int r = 0; r < recordCount; r++)
        {
            int start = (int)(8 + (r * recordSize));
            int ppem = sizes[2 * r];
            output[start] = (byte)ppem;
            output[start + 1] = sizes[(2 * r) + 1];
            for (int g = 0; g < glyphCount; g++)
            {
                long scaled = (((64L * ppem * advances![g]) + (unitsPerEm / 2)) / unitsPerEm) + 32;
                long predicted = scaled / 64;
                int surprise = magnitudes.ReadValue();
                if (magnitudes.IsFaulted)
                {
                    return "its width differences are truncated";
                }

                output[start + 2 + g] = unchecked((byte)(predicted + surprise));
            }
        }

        table = output;
        return null;
    }

    private static string? ReadAdvances(ReadOnlySpan<byte> font, TableRecord[] records, int glyphCount, out ushort[]? advances, out int unitsPerEm)
    {
        advances = null;
        ReadOnlySpan<byte> head = Table(font, records, SfntTag.Head);
        ReadOnlySpan<byte> hhea = Table(font, records, SfntTag.Hhea);
        ReadOnlySpan<byte> hmtx = Table(font, records, SfntTag.Hmtx);
        unitsPerEm = head.Length >= 20 ? BinaryPrimitives.ReadUInt16BigEndian(head[18..]) : 0;
        if (unitsPerEm == 0 || hhea.Length < 36)
        {
            return "the head or hhea table is missing or unitsPerEm is 0";
        }

        int metricCount = BinaryPrimitives.ReadUInt16BigEndian(hhea[34..]);
        if ((metricCount == 0 && glyphCount > 0) || hmtx.Length < 4L * metricCount)
        {
            return "the hmtx table does not hold numberOfHMetrics advance widths";
        }

        advances = new ushort[glyphCount];
        for (int g = 0; g < glyphCount; g++)
        {
            int index = Math.Min(g, metricCount - 1);
            advances[g] = BinaryPrimitives.ReadUInt16BigEndian(hmtx[(4 * index)..]);
        }

        return null;
    }

    // A table that the compressor could not make smaller: stored as it was, with the version 0xFFFF minus the real one.
    private static byte[] Unchanged(ReadOnlySpan<byte> data, int version)
    {
        byte[] output = data.ToArray();
        BinaryPrimitives.WriteUInt16BigEndian(output, (ushort)(0xFFFF - version));
        return output;
    }

    // ------------------------------------------------------------------ VDMX (MTX sections 5.3 and 5.5)

    private static string? TryDecodeVdmx(ReadOnlySpan<byte> data, long maxOutput, out byte[]? table, out bool remapped)
    {
        table = null;
        remapped = false;
        var reader = new FontDataReader(data);
        int version = reader.ReadUInt16();
        if (reader.IsFaulted)
        {
            return "it is shorter than its version";
        }

        if (version > 0x7FFF)
        {
            table = Unchanged(data, version);
            return null;
        }

        int groupCount = reader.ReadUInt16();
        int ratioCount = reader.ReadUInt16();
        if (reader.IsFaulted || !reader.CheckCount(ratioCount, 6))
        {
            return "its header or ratio records are truncated";
        }

        int headerLength = 6 + (6 * ratioCount);
        int[] storedOffsets = new int[ratioCount];
        for (int i = 0; i < ratioCount; i++)
        {
            storedOffsets[i] = BinaryPrimitives.ReadUInt16BigEndian(data[(6 + (4 * ratioCount) + (2 * i))..]);
        }

        int groupStart = ratioCount > 0 ? storedOffsets[0] : headerLength;
        if (groupStart < headerLength || groupStart > data.Length)
        {
            return "its first group offset points into the header or past the table";
        }

        // Each group takes at least six bytes, which bounds the groups by the data.
        if (groupCount > (data.Length - groupStart) / 6)
        {
            return "it holds fewer groups than its count";
        }

        var groups = new VdmxGroup[groupCount];
        int position = groupStart;
        long outputLength = groupStart;
        for (int i = 0; i < groupCount; i++)
        {
            if (data.Length - position < 6)
            {
                return "a group header is truncated";
            }

            int entryCount = BinaryPrimitives.ReadUInt16BigEndian(data[position..]);
            int yMaxMultiplier = BinaryPrimitives.ReadInt16BigEndian(data[(position + 2)..]);
            int yMinMultiplier = BinaryPrimitives.ReadInt16BigEndian(data[(position + 4)..]);
            var magnitudes = new MagnitudeBits(data[(position + 6)..]);
            if (3L * entryCount > 8L * (data.Length - position - 6))
            {
                return "a group holds fewer differences than its entries need";
            }

            short[] entries = new short[3 * entryCount];
            int predictedPpem = 8;
            for (int j = 0; j < entryCount; j++)
            {
                int ppem = magnitudes.ReadValue() + predictedPpem;
                int yMaxError = magnitudes.ReadValue();
                int yMinError = magnitudes.ReadValue();
                int predictedYMax = ((ppem * yMaxMultiplier) + 1024) / 2048;
                int predictedYMin = -(((ppem * yMinMultiplier) + 1024) / 2048);
                entries[3 * j] = unchecked((short)ppem);
                entries[(3 * j) + 1] = unchecked((short)(predictedYMax + yMaxError));
                entries[(3 * j) + 2] = unchecked((short)(predictedYMin + yMinError));
                predictedPpem = ppem + 1;
            }

            if (magnitudes.IsFaulted)
            {
                return "the differences of a group are truncated";
            }

            groups[i] = new VdmxGroup(outputLength, entries);
            outputLength += 4 + (2L * entries.Length);
            position += 6 + magnitudes.BytesUsed;
        }

        if (outputLength > maxOutput)
        {
            return "it would exceed Font.MaxDecompressedSize";
        }

        byte[] output = new byte[outputLength];
        data[..groupStart].CopyTo(output);
        BinaryPrimitives.WriteUInt16BigEndian(output, (ushort)version);
        for (int i = 0; i < ratioCount; i++)
        {
            // The stored offsets are those of the original table, whose groups lay one after the other from the first offset.
            int target = Array.FindIndex(groups, group => group.Start == storedOffsets[i]);
            if (target < 0 && groupCount > 0)
            {
                remapped = true;
                target = Math.Min(i, groupCount - 1);
            }

            long offset = target < 0 ? storedOffsets[i] : groups[target].Start;
            if (offset > ushort.MaxValue)
            {
                return "a group would start beyond the 16-bit offsets";
            }

            BinaryPrimitives.WriteUInt16BigEndian(output.AsSpan(6 + (4 * ratioCount) + (2 * i)), (ushort)offset);
        }

        foreach (VdmxGroup group in groups)
        {
            Span<byte> span = output.AsSpan((int)group.Start);
            int entryCount = group.Entries.Length / 3;
            BinaryPrimitives.WriteUInt16BigEndian(span, (ushort)entryCount);
            span[2] = entryCount > 0 ? unchecked((byte)group.Entries[0]) : (byte)0;
            span[3] = entryCount > 0 ? unchecked((byte)group.Entries[^3]) : (byte)0;
            for (int j = 0; j < group.Entries.Length; j++)
            {
                BinaryPrimitives.WriteInt16BigEndian(span[(4 + (2 * j))..], group.Entries[j]);
            }
        }

        table = output;
        return null;
    }

    /// <summary>One entry of the table directory of the font block.</summary>
    private readonly record struct TableRecord(uint Tag, int Offset, int Length);

    /// <summary>A rebuilt VDMX group: where it starts in the rebuilt table and its entries (yPelHeight, yMax, yMin).</summary>
    private readonly record struct VdmxGroup(long Start, short[] Entries);

    /// <summary>The result of one reading of the glyph data: the tables, or what is wrong.</summary>
    private readonly record struct GlyphPass(GlyphTables? Tables, bool UsedUp, string? Error);

    /// <summary>The rebuilt glyph tables.</summary>
    /// <param name="Glyf">The <c>glyf</c> table.</param>
    /// <param name="Loca">The <c>loca</c> table.</param>
    /// <param name="IndexFormat">0 for the short <c>loca</c> format, 1 for the long one.</param>
    /// <param name="MaxCodeLength">The longest glyph program.</param>
    private sealed record GlyphTables(byte[] Glyf, byte[] Loca, int IndexFormat, int MaxCodeLength);

    /// <summary>
    /// Reads values in the magnitude-dependent code (MTX section 5.3), bits from the least significant of each byte: as many 1 bits
    /// as the magnitude, a 0 bit, then for a magnitude above 0 a sign bit (1 for negative).
    /// </summary>
    internal ref struct MagnitudeBits
    {
        private const int MaxMagnitude = 0x10000;

        private readonly ReadOnlySpan<byte> _data;
        private long _bit;

        public MagnitudeBits(ReadOnlySpan<byte> data)
        {
            _data = data;
            _bit = 0;
            IsFaulted = false;
        }

        /// <summary>Gets a value indicating whether a value ran past the data or was larger than 65,536.</summary>
        public bool IsFaulted { get; private set; }

        /// <summary>Gets the number of bytes that the values read so far touch, the last one counted whole.</summary>
        public readonly int BytesUsed => (int)((_bit + 7) >> 3);

        /// <summary>Reads one value.</summary>
        /// <returns>The value, or 0 when the reader is or becomes faulted.</returns>
        public int ReadValue()
        {
            int magnitude = 0;
            while (ReadBit())
            {
                if (++magnitude > MaxMagnitude)
                {
                    IsFaulted = true;
                    return 0;
                }
            }

            if (magnitude > 0 && ReadBit())
            {
                magnitude = -magnitude;
            }

            return IsFaulted ? 0 : magnitude;
        }

        private bool ReadBit()
        {
            if (IsFaulted || _bit >= 8L * _data.Length)
            {
                IsFaulted = true;
                return false;
            }

            bool set = ((_data[(int)(_bit >> 3)] >> (int)(_bit & 7)) & 1) != 0;
            _bit++;
            return set;
        }
    }

    /// <summary>Reusable arrays for one glyph, grown to the largest glyph seen.</summary>
    private sealed class Scratch
    {
        private ushort[] _ends = [];
        private int[] _xs = [];
        private int[] _ys = [];
        private int[] _values = [];

        public ushort[] Ends(int count)
        {
            return _ends.Length >= count ? _ends : _ends = new ushort[count];
        }

        public Span<int> Xs(int count)
        {
            return (_xs.Length >= count ? _xs : _xs = new int[count]).AsSpan(0, count);
        }

        public Span<int> Ys(int count)
        {
            return (_ys.Length >= count ? _ys : _ys = new int[count]).AsSpan(0, count);
        }

        public Span<int> Values(int count)
        {
            return (_values.Length >= count ? _values : _values = new int[count]).AsSpan(0, count);
        }
    }

    /// <summary>Collects the rebuilt glyphs and their offsets, growing its buffer up to the size limit.</summary>
    private sealed class GlyphBuffer
    {
        private readonly long _maxOutput;
        private readonly int _alignment;
        private readonly long[] _offsets;
        private byte[] _buffer = new byte[4096];
        private int _length;
        private int _maxCodeLength;

        public GlyphBuffer(int glyphCount, int alignment, long maxOutput)
        {
            _maxOutput = maxOutput;
            _alignment = alignment;
            _offsets = new long[glyphCount + 1];
        }

        public bool Overflowed { get; private set; }

        public void StartGlyph(int glyph)
        {
            _offsets[glyph] = _length;
        }

        // Makes room for a glyph of at most `size` bytes plus padding; an empty span when the limit would be exceeded.
        public Span<byte> Reserve(long size)
        {
            long needed = _length + size + _alignment;
            if (needed > _maxOutput || needed > int.MaxValue)
            {
                Overflowed = true;
                return default;
            }

            if (needed > _buffer.Length)
            {
                long grown = Math.Min(Math.Max(needed, (long)_buffer.Length * 2), Math.Min(_maxOutput + _alignment, int.MaxValue));
                Array.Resize(ref _buffer, (int)Math.Max(grown, needed));
            }

            Span<byte> span = _buffer.AsSpan(_length, (int)size);
            span.Clear();
            return span;
        }

        public void Commit(int size, int codeLength)
        {
            int padded = (size + _alignment - 1) & ~(_alignment - 1);
            _buffer.AsSpan(_length + size, padded - size).Clear();
            _length += padded;
            _maxCodeLength = Math.Max(_maxCodeLength, codeLength);
        }

        public GlyphTables Finish(int indexFormat)
        {
            int glyphCount = _offsets.Length - 1;
            _offsets[glyphCount] = _length;
            if (indexFormat == 0 && _length > 2 * ushort.MaxValue)
            {
                indexFormat = 1;
            }

            byte[] loca = new byte[(glyphCount + 1) * (indexFormat == 0 ? 2 : 4)];
            for (int i = 0; i <= glyphCount; i++)
            {
                if (indexFormat == 0)
                {
                    BinaryPrimitives.WriteUInt16BigEndian(loca.AsSpan(2 * i), (ushort)(_offsets[i] / 2));
                }
                else
                {
                    BinaryPrimitives.WriteUInt32BigEndian(loca.AsSpan(4 * i), (uint)_offsets[i]);
                }
            }

            return new GlyphTables(_buffer.AsSpan(0, _length).ToArray(), loca, indexFormat, _maxCodeLength);
        }
    }
}
