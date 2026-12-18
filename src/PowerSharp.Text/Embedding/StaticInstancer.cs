// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Fonts.OpenType;
using PowerSharp.Text.Fonts.OpenType.Tables;
using PowerSharp.Text.Fonts.Variations;
using GlyphBox = PowerSharp.Text.Embedding.TrueTypeSubsetWriter.GlyphBox;
using SubsetBounds = PowerSharp.Text.Embedding.TrueTypeSubsetWriter.SubsetBounds;

namespace PowerSharp.Text.Embedding;

/// <summary>
/// A static instance of a variable face made by <see cref="StaticInstancer.Instantiate"/>: a standalone font without variation tables
/// whose outlines, metrics and layout values are those of the face at one location of its design space (chapter 12 FR-LYT-364).
/// </summary>
public sealed class StaticInstance
{
    internal StaticInstance(ReadOnlyMemory<byte> fontProgram, FontFace face, VariationCoordinates coordinates)
    {
        FontProgram = fontProgram;
        Face = face;
        Coordinates = coordinates;
    }

    /// <summary>
    /// Gets the bytes of the instance: a standalone sfnt font, with TrueType outlines for a face with TrueType outlines and with a
    /// CID-keyed <c>CFF </c> table in an <c>OTTO</c> font for a face with <c>CFF2</c> outlines. For a static face it is
    /// <see cref="FontFace.GetFontProgram"/> of the face. The bytes must not be changed.
    /// </summary>
    public ReadOnlyMemory<byte> FontProgram { get; }

    /// <summary>Gets the instance read back as a face; the face itself when it is static.</summary>
    public FontFace Face { get; }

    /// <summary>Gets the location of the instance in the design space of the variable face, one coordinate per axis at most; the default for a static face.</summary>
    public VariationCoordinates Coordinates { get; }
}

/// <summary>
/// Makes static instances of variable fonts for targets that cannot carry variations, such as PDF and EOT (chapter 12 FR-LYT-364,
/// section 6.17; spec 27 FR-PDF-211): the outline, metric and layout deltas of an instance are applied and the variation tables dropped.
/// </summary>
/// <remarks>
/// <para>
/// <b>Outlines.</b> A face with TrueType outlines gets a new <c>glyf</c> and <c>loca</c>: each point of a simple glyph moves by its
/// <c>gvar</c> delta (inferred for the points a tuple does not list, as <see cref="FontFace.GetOutline"/> does) and is rounded to whole
/// font units, halves away from zero; each component of a composite glyph that is placed by x and y offsets moves by its delta, rounded the
/// same way, while components placed by point matching follow the points they match. The glyph boxes are those of the new points. The
/// TrueType instructions are left out, with <c>cvt </c>, <c>fpgm</c>, <c>prep</c>, <c>hdmx</c>, <c>VDMX</c> and <c>LTSH</c>, because
/// <c>cvar</c> is not applied and the device metrics no longer hold; <c>maxp</c> is cleared of the values that only instructions use.
/// </para>
/// <para>
/// A face with <c>CFF2</c> outlines gets a <c>CFF </c> table (Adobe Technical Note #5176) in place of <c>CFF2</c>, written CID-keyed
/// with the <c>ROS</c> Adobe-Identity-0, CID equal to glyph ID, one Font DICT and no subroutines, so that it serves both the
/// <c>CIDFontType0C</c> program of a PDF font (spec 27 FR-PDF-182) and an OpenType file. Each charstring is the outline the
/// <c>CFF2</c> charstring draws at the instance, written with <c>rmoveto</c>, <c>rlineto</c> and <c>rrcurveto</c> and the exact 16.16
/// differences of its points, so that the outline is the same as <see cref="FontFace.GetOutline"/> at the instance; the width is the
/// advance of the instance. Hints are not kept. A face whose <c>CFF2</c> table is unusable gets empty glyphs. A face with <c>CFF </c>
/// outlines or only bitmaps keeps its glyph tables; only its metrics and layout tables vary.
/// </para>
/// <para>
/// <b>Metrics.</b> <c>hmtx</c> takes the advances of <see cref="FontFace.GetGlyphMetrics"/> at the instance (<c>HVAR</c>, else the
/// phantom points), and the left side bearing of every glyph with an outline is the <c>xMin</c> of its new box. <c>vmtx</c> takes the
/// vertical advances and top side bearings of the instance (<c>VVAR</c>, else the phantom points), and <c>VORG</c> of a <c>CFF2</c> face the
/// vertical origins. <c>hhea</c> and <c>vhea</c> get the extremes of the instance and the <c>MVAR</c> caret values (<c>hcrs</c>,
/// <c>hcrn</c>, <c>hcof</c>, and <c>vasc</c>, <c>vdsc</c>, <c>vlgp</c>, <c>vcrs</c>, <c>vcrn</c>, <c>vcof</c>); <c>head</c> the union of the
/// glyph boxes; <c>OS/2</c> the <c>MVAR</c> values of its typographic, Windows, x-height, cap height, subscript, superscript and strikeout
/// fields, <c>usWeightClass</c> from the <c>wght</c> axis, <c>usWidthClass</c> from the <c>wdth</c> axis (the nearest class) and
/// <c>xAvgCharWidth</c> as the average of the advances that are not zero; <c>post</c> the <c>MVAR</c> underline values and, with a
/// <c>slnt</c> axis, its value as <c>italicAngle</c>; <c>gasp</c> the <c>MVAR</c> range limits (<c>gsp0</c> to <c>gsp9</c>). The axis values
/// in user units are those of the named instance at the location, else found by bisection through the normalization of the face. Every
/// <c>MVAR</c> value is rounded as <see cref="FontFace.GetMetrics"/> rounds it. The <c>hhea</c> line metrics, which <c>MVAR</c> cannot
/// vary, stay.
/// </para>
/// <para>
/// <b>Layout.</b> Every variation-index table (delta format <c>0x8000</c>) of a <c>GPOS</c> value record or anchor and of a <c>GDEF</c>
/// ligature caret is folded into the value it adjusts, with the rounded delta of the <c>GDEF</c> item variation store at the instance, and
/// its offset is set to null; the store itself is dropped. The feature variations of <c>GSUB</c> and <c>GPOS</c> are applied: the
/// feature records that the first matching record substitutes point at their alternate feature tables (in place when the offset fits, else
/// at a copy at the end of the table), and the feature variations offset is set to null. A delta whose value field the value record does not
/// have, and an alternate feature table that no 16-bit offset can reach, cannot be applied and are reported with PS1202.
/// </para>
/// <para>
/// <b>Dropped.</b> <c>fvar</c>, <c>gvar</c>, <c>avar</c>, <c>cvar</c>, <c>HVAR</c>, <c>VVAR</c>, <c>MVAR</c>, <c>STAT</c>, <c>CFF2</c>
/// (with its variation store) and <c>DSIG</c>. Every other table is copied as it is; tables that carry their own variation data
/// (<c>COLR</c> version 1, <c>BASE</c> version 1.1) keep it and show their default values once <c>fvar</c> is gone.
/// </para>
/// <para>
/// The output is deterministic: the tables are written in tag order with fresh checksums, and nothing depends on the clock or the culture.
/// The result is read back before it is returned. Every read is bounds-checked; a glyph whose data does not hold what its header announces is
/// written empty, and an instance that would exceed <c>Font.MaxFileSize</c> is refused with PS1201. The <c>fsType</c> embedding permissions
/// are not checked here, and the <c>name</c> table is kept.
/// </para>
/// </remarks>
public static partial class StaticInstancer
{
    private const uint FvarTag = 0x66766172;
    private const uint AvarTag = 0x61766172;
    private const uint CvarTag = 0x63766172;
    private const uint StatTag = 0x53544154;
    private const uint CvtTag = 0x63767420;
    private const uint FpgmTag = 0x6670676D;
    private const uint PrepTag = 0x70726570;
    private const uint HdmxTag = 0x68646D78;
    private const uint VdmxTag = 0x56444D58;
    private const uint LtshTag = 0x4C545348;
    private const uint GaspTag = 0x67617370;
    private const uint VheaTag = 0x76686561;
    private const uint VorgTag = 0x564F5247;
    private const uint WidthTag = 0x77647468;

    // MVAR value tags that VariationTables do not name (OpenType 1.9.1, "MVAR", value tags).
    private const uint HorizontalCaretRise = 0x68637273;
    private const uint HorizontalCaretRun = 0x6863726E;
    private const uint HorizontalCaretOffset = 0x68636F66;
    private const uint VerticalCaretRise = 0x76637273;
    private const uint VerticalCaretRun = 0x7663726E;
    private const uint VerticalCaretOffset = 0x76636F66;
    private const uint GaspRange0 = 0x67737030;

    // The usWidthClass values 1 to 9 and the wdth percentages they stand for (OpenType 1.9.1, "OS/2", usWidthClass).
    private static readonly double[] s_widthPercentages = [50, 62.5, 75, 87.5, 100, 112.5, 125, 150, 200];

    /// <summary>Makes the static instance of a variable face at a location of its design space.</summary>
    /// <param name="face">The face.</param>
    /// <param name="coordinates">The location, for example <see cref="NamedInstance.Coordinates"/> or the coordinates of a glyph run; coordinates beyond the axes of the face are ignored.</param>
    /// <returns>The instance; for a static face (no usable <c>fvar</c> table) the face itself and its font program.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="face"/> is <see langword="null"/>.</exception>
    /// <exception cref="CorruptDocumentException">The instance would be larger than <c>Font.MaxFileSize</c> (PS1201, reported first).</exception>
    /// <exception cref="InvalidOperationException">A glyph of a <c>CFF2</c> face draws an outline longer than a charstring can hold, or the instance could not be read back (PS1201 says why).</exception>
    public static StaticInstance Instantiate(FontFace face, in VariationCoordinates coordinates)
    {
        ArgumentNullException.ThrowIfNull(face);
        if (face.Variations is not { } space)
        {
            return new StaticInstance(face.GetFontProgram(), face, default);
        }

        ReadOnlySpan<int> normalized = coordinates.Normalized;
        var location = VariationCoordinates.FromNormalized(normalized[..Math.Min(normalized.Length, space.Axes.Count)]);
        return new InstanceBuilder(face, space, location).Build();
    }

    private static ReadOnlyMemory<byte> Table(SfntDirectory directory, uint tag)
    {
        return directory.TryGetTable(tag, out ReadOnlyMemory<byte> data) ? data : ReadOnlyMemory<byte>.Empty;
    }

    private static int S16(ReadOnlySpan<byte> data, int position)
    {
        return BinaryPrimitives.ReadInt16BigEndian(data.Slice(position));
    }

    private static int U16(ReadOnlySpan<byte> data, int position)
    {
        return BinaryPrimitives.ReadUInt16BigEndian(data.Slice(position));
    }

    private static void Put16(Span<byte> data, int position, int value)
    {
        BinaryPrimitives.WriteUInt16BigEndian(data.Slice(position), unchecked((ushort)value));
    }

    private static short ClampToInt16(long value)
    {
        return (short)Math.Clamp(value, short.MinValue, short.MaxValue);
    }

    private static void Pad(System.Buffers.ArrayBufferWriter<byte> output)
    {
        int padding = (4 - (output.WrittenCount & 3)) & 3;
        output.GetSpan(padding)[..padding].Clear();
        output.Advance(padding);
    }

    private static void CheckSize(FontFace face, long length)
    {
        if (length > TableSource.MaxFileSize)
        {
            FontFaults.ThrowUnusable(face.Reporter, face.Directory.Source.Name, null, "The static instance of the face would be larger than Font.MaxFileSize (512 MiB).");
        }
    }

    /// <summary>Builds one instance: the outlines, the metrics and the other tables of the face at one location.</summary>
    private sealed class InstanceBuilder
    {
        private readonly FontFace _face;
        private readonly VariationSpace _space;
        private readonly VariationCoordinates _coordinates;
        private readonly SfntDirectory _directory;
        private readonly DiagnosticsReporter _silent = new(DiagnosticsSinks.Null);
        private readonly FontFace.VariationTables? _tables;
        private readonly ItemVariationInstance? _mvarDeltas;
        private readonly int _glyphCount;

        public InstanceBuilder(FontFace face, VariationSpace space, VariationCoordinates coordinates)
        {
            _face = face;
            _space = space;
            _coordinates = coordinates;
            _directory = face.Directory;
            _glyphCount = face.GlyphCount;
            _tables = face.GetVariationTables();
            _mvarDeltas = _tables?.Mvar?.Store is { } store ? _tables.GetInstance(store, coordinates) : null;
        }

        public StaticInstance Build()
        {
            int count = _glyphCount;
            int[] advances = new int[count];
            int[] sideBearings = new int[count];
            for (int glyph = 0; glyph < count; glyph++)
            {
                GlyphMetrics metrics = _face.GetGlyphMetrics((ushort)glyph, _coordinates);
                advances[glyph] = metrics.Advance;
                sideBearings[glyph] = metrics.SideBearing;
            }

            var replaced = new Dictionary<uint, ReadOnlyMemory<byte>>();
            GlyphBox[] boxes;
            bool longLoca = false;
            uint sfntVersion = _directory.SfntVersion;
            switch (_face.OutlineFormat)
            {
                case FontOutlineFormat.TrueType:
                    TrueTypeOutlines outlines = InstantiateGlyphs(_face, _coordinates, _silent);
                    replaced[SfntTag.Glyf] = outlines.Glyf;
                    replaced[SfntTag.Loca] = outlines.Loca;
                    boxes = outlines.Boxes;
                    longLoca = outlines.LongLoca;
                    break;
                case FontOutlineFormat.Cff2:
                    boxes = new GlyphBox[count];
                    replaced[SfntTag.Cff] = WriteCff(_face, _coordinates, advances, boxes, _silent);
                    sfntVersion = SfntDirectory.OpenTypeCffVersion;
                    break;
                default:
                    boxes = BoxesOfOutlines();
                    break;
            }

            for (int glyph = 0; glyph < count; glyph++)
            {
                if (boxes[glyph].HasContours)
                {
                    sideBearings[glyph] = boxes[glyph].XMin;
                }
            }

            var bounds = SubsetBounds.Of(boxes);
            var horizontal = MetricsTable.Create(advances, sideBearings);
            replaced[SfntTag.Hmtx] = horizontal.Table;
            replaced[SfntTag.Hhea] = MetricsHeader(Table(_directory, SfntTag.Hhea), horizontal, boxes, vertical: false);
            if (VerticalMetrics() is { } vertical)
            {
                replaced[HmtxTable.VerticalTag] = vertical.Table;
                replaced[VheaTag] = MetricsHeader(Table(_directory, VheaTag), vertical, boxes, vertical: true);
            }

            replaced[SfntTag.Head] = Head(Table(_directory, SfntTag.Head), bounds, longLoca);
            AddIfPresent(replaced, SfntTag.Maxp, Maxp(Table(_directory, SfntTag.Maxp)));
            AddIfPresent(replaced, SfntTag.Os2, Os2(Table(_directory, SfntTag.Os2), advances));
            AddIfPresent(replaced, SfntTag.Post, Post(Table(_directory, SfntTag.Post)));
            AddIfPresent(replaced, GaspTag, Gasp(Table(_directory, GaspTag)));
            if (_face.OutlineFormat == FontOutlineFormat.Cff2)
            {
                AddIfPresent(replaced, VorgTag, Vorg(Table(_directory, VorgTag)));
            }

            AddLayoutTables(_face, _coordinates, replaced);

            var tables = new List<KeyValuePair<uint, ReadOnlyMemory<byte>>>(_directory.Count + 1);
            long total = 0;
            foreach (SfntTableRecord record in _directory.Records)
            {
                if (IsDropped(record.Tag, _face.OutlineFormat))
                {
                    continue;
                }

                ReadOnlyMemory<byte> data;
                if (replaced.Remove(record.Tag, out ReadOnlyMemory<byte> written))
                {
                    data = written;
                }
                else if (!_directory.Source.TryGetTable(record, out data))
                {
                    continue;
                }

                total += (data.Length + 3L) & ~3L;
                tables.Add(new KeyValuePair<uint, ReadOnlyMemory<byte>>(record.Tag, data));
            }

            // Tables the face lacks: CFF in place of CFF2, and the tables that a tolerant face did without; the builder sorts them by tag.
            foreach (KeyValuePair<uint, ReadOnlyMemory<byte>> table in replaced)
            {
                total += (table.Value.Length + 3L) & ~3L;
                tables.Add(table);
            }

            CheckSize(_face, total + SfntDirectory.OffsetTableLength + ((long)tables.Count * SfntDirectory.TableRecordLength));
            byte[] program = FontProgramBuilder.Build(sfntVersion, tables);
            var source = TableSource.FromMemory(program, _face.Reporter, _directory.Source.Name);
            IReadOnlyList<FontFace> faces = FontFace.Load(source, 0, _face.Reporter);
            if (faces.Count == 0)
            {
                throw new InvalidOperationException("The static instance could not be read back; PS1201 says why.");
            }

            return new StaticInstance(program, faces[0], _coordinates);
        }

        private static bool IsDropped(uint tag, FontOutlineFormat format)
        {
            return tag is FvarTag or AvarTag or CvarTag or StatTag or GvarTable.GvarTag or HvarTable.HvarTag or HvarTable.VvarTag or MvarTable.MvarTag
                    or SfntTag.Dsig or SfntTag.Cff2 or HdmxTag or VdmxTag or LtshTag
                || (format == FontOutlineFormat.TrueType && tag is CvtTag or FpgmTag or PrepTag);
        }

        private static void AddIfPresent(Dictionary<uint, ReadOnlyMemory<byte>> tables, uint tag, ReadOnlyMemory<byte> data)
        {
            if (!data.IsEmpty)
            {
                tables[tag] = data;
            }
        }

        // The boxes of a face whose glyph tables are kept: the bounds of its glyphs at the instance, widened to whole units.
        private GlyphBox[] BoxesOfOutlines()
        {
            var boxes = new GlyphBox[_glyphCount];
            for (int glyph = 0; glyph < _glyphCount; glyph++)
            {
                GlyphOutline outline = _face.GetOutline((ushort)glyph, _coordinates);
                if (!outline.IsEmpty)
                {
                    PowerSharp.Primitives.Geometry.RectangleF box = outline.Bounds;
                    boxes[glyph] = new GlyphBox(true, ClampToInt16((long)Math.Floor(box.Left)), ClampToInt16((long)Math.Floor(box.Top)), ClampToInt16((long)Math.Ceiling(box.Right)), ClampToInt16((long)Math.Ceiling(box.Bottom)));
                }
            }

            return boxes;
        }

        private int Vary(uint tag, int value)
        {
            return _tables?.Mvar is { } mvar && mvar.TryGetDelta(tag, _mvarDeltas, out double delta) ? ItemVariationInstance.Round(value + delta) : value;
        }

        // Varies a signed 16-bit field of a table copy in place, when the table holds it.
        private void VaryInt16(byte[] table, int position, uint tag)
        {
            if (table.Length >= position + 2)
            {
                Put16(table, position, ClampToInt16(Vary(tag, S16(table, position))));
            }
        }

        // Varies an unsigned 16-bit field of a table copy in place, when the table holds it.
        private void VaryUInt16(byte[] table, int position, uint tag)
        {
            if (table.Length >= position + 2)
            {
                Put16(table, position, Math.Clamp(Vary(tag, U16(table, position)), 0, ushort.MaxValue));
            }
        }

        private MetricsTable? VerticalMetrics()
        {
            HheaTable? vhea = VheaTable.Load(_directory, _silent);
            if (vhea is null || VmtxTable.Load(_directory, _silent, vhea, _glyphCount) is null)
            {
                return null;
            }

            int[] advances = new int[_glyphCount];
            int[] bearings = new int[_glyphCount];
            for (int glyph = 0; glyph < _glyphCount; glyph++)
            {
                GlyphMetrics metrics = _face.GetGlyphMetrics((ushort)glyph, _coordinates, vertical: true);
                advances[glyph] = metrics.Advance;
                bearings[glyph] = metrics.SideBearing;
            }

            return MetricsTable.Create(advances, bearings);
        }

        /// <summary>Writes <c>hhea</c> or <c>vhea</c>: the header of the face with the metric count, the extremes of the instance and the <c>MVAR</c> values.</summary>
        private byte[] MetricsHeader(ReadOnlyMemory<byte> source, MetricsTable metrics, GlyphBox[] boxes, bool vertical)
        {
            const int Length = 36;
            byte[] table = new byte[Length];
            if (source.Length >= Length)
            {
                source.Span[..Length].CopyTo(table);
            }
            else
            {
                // A face without hhea gets one from its metrics (vhea is only written when the face has a usable one).
                FontMetrics line = _face.GetMetrics(_coordinates);
                BinaryPrimitives.WriteUInt32BigEndian(table, 0x00010000);
                Put16(table, 4, ClampToInt16(line.Ascender));
                Put16(table, 6, ClampToInt16(line.Descender));
                Put16(table, 8, ClampToInt16(line.LineGap));
                Put16(table, 18, 1);
            }

            long advanceMax = 0;
            long minStart = long.MaxValue;
            long minEnd = long.MaxValue;
            long maxExtent = long.MinValue;
            for (int glyph = 0; glyph < metrics.Advances.Length; glyph++)
            {
                int advance = metrics.Advances[glyph];
                advanceMax = Math.Max(advanceMax, advance);
                GlyphBox box = boxes[glyph];
                if (!box.HasContours)
                {
                    continue;
                }

                int size = vertical ? box.YMax - box.YMin : box.XMax - box.XMin;
                long extent = (long)metrics.Bearings[glyph] + size;
                minStart = Math.Min(minStart, metrics.Bearings[glyph]);
                minEnd = Math.Min(minEnd, advance - extent);
                maxExtent = Math.Max(maxExtent, extent);
            }

            bool anyContours = maxExtent != long.MinValue;
            Put16(table, 10, (int)Math.Min(advanceMax, ushort.MaxValue));
            Put16(table, 12, anyContours ? ClampToInt16(minStart) : 0);
            Put16(table, 14, anyContours ? ClampToInt16(minEnd) : 0);
            Put16(table, 16, anyContours ? ClampToInt16(maxExtent) : 0);
            Put16(table, 34, metrics.LongMetricCount);
            if (vertical)
            {
                VaryInt16(table, 4, MvarTable.VerticalAscender);
                VaryInt16(table, 6, MvarTable.VerticalDescender);
                VaryInt16(table, 8, MvarTable.VerticalLineGap);
            }

            VaryInt16(table, 18, vertical ? VerticalCaretRise : HorizontalCaretRise);
            VaryInt16(table, 20, vertical ? VerticalCaretRun : HorizontalCaretRun);
            VaryInt16(table, 22, vertical ? VerticalCaretOffset : HorizontalCaretOffset);
            return table;
        }

        private byte[] Head(ReadOnlyMemory<byte> source, SubsetBounds bounds, bool longLoca)
        {
            byte[] table = source.Span[..HeadTable.Length].ToArray();
            if (bounds.HasBounds)
            {
                Put16(table, 36, bounds.XMin);
                Put16(table, 38, bounds.YMin);
                Put16(table, 40, bounds.XMax);
                Put16(table, 42, bounds.YMax);
            }
            else
            {
                table.AsSpan(36, 8).Clear();
            }

            if (_face.OutlineFormat == FontOutlineFormat.TrueType)
            {
                Put16(table, 50, longLoca ? 1 : 0);
                Put16(table, 52, 0);
            }

            return table;
        }

        private ReadOnlyMemory<byte> Maxp(ReadOnlyMemory<byte> source)
        {
            if (_face.OutlineFormat != FontOutlineFormat.TrueType || source.Length < MaxpTable.Length10 || BinaryPrimitives.ReadUInt32BigEndian(source.Span) != MaxpTable.Version10)
            {
                return source;
            }

            // Without instructions nothing uses the twilight zone, storage, functions or the stack (OpenType 1.9.1, "maxp").
            byte[] table = source.ToArray();
            Put16(table, 14, 1);
            table.AsSpan(16, 12).Clear();
            return table;
        }

        private ReadOnlyMemory<byte> Os2(ReadOnlyMemory<byte> source, int[] advances)
        {
            if (source.Length < 78)
            {
                return source;
            }

            byte[] table = source.ToArray();
            long sum = 0;
            int nonZero = 0;
            foreach (int advance in advances)
            {
                if (advance > 0)
                {
                    sum += advance;
                    nonZero++;
                }
            }

            if (nonZero > 0)
            {
                Put16(table, 2, ClampToInt16(ItemVariationInstance.Round(sum / (double)nonZero)));
            }

            if (UserValue(VariationSpace.WeightTag) is double weight)
            {
                Put16(table, 4, Math.Clamp(ItemVariationInstance.Round(weight), 1, 1000));
            }

            if (UserValue(WidthTag) is double width)
            {
                Put16(table, 6, WidthClass(width));
            }

            VaryInt16(table, 10, MvarTable.SubscriptXSize);
            VaryInt16(table, 12, MvarTable.SubscriptYSize);
            VaryInt16(table, 14, MvarTable.SubscriptXOffset);
            VaryInt16(table, 16, MvarTable.SubscriptYOffset);
            VaryInt16(table, 18, MvarTable.SuperscriptXSize);
            VaryInt16(table, 20, MvarTable.SuperscriptYSize);
            VaryInt16(table, 22, MvarTable.SuperscriptXOffset);
            VaryInt16(table, 24, MvarTable.SuperscriptYOffset);
            VaryInt16(table, 26, MvarTable.StrikeoutSize);
            VaryInt16(table, 28, MvarTable.StrikeoutOffset);
            VaryInt16(table, 68, MvarTable.HorizontalAscender);
            VaryInt16(table, 70, MvarTable.HorizontalDescender);
            VaryInt16(table, 72, MvarTable.HorizontalLineGap);
            VaryUInt16(table, 74, MvarTable.HorizontalClippingAscent);
            VaryUInt16(table, 76, MvarTable.HorizontalClippingDescent);
            if (U16(table, 0) >= 2)
            {
                VaryInt16(table, 86, MvarTable.XHeight);
                VaryInt16(table, 88, MvarTable.CapHeight);
            }

            return table;
        }

        private ReadOnlyMemory<byte> Post(ReadOnlyMemory<byte> source)
        {
            if (source.Length < PostTable.HeaderLength)
            {
                return source;
            }

            byte[] table = source.ToArray();
            if (UserValue(VariationSpace.SlantTag) is double slant)
            {
                BinaryPrimitives.WriteInt32BigEndian(table.AsSpan(4), (int)Math.Round(Math.Clamp(slant, -90, 90) * 65536, MidpointRounding.AwayFromZero));
            }

            VaryInt16(table, 8, MvarTable.UnderlineOffset);
            VaryInt16(table, 10, MvarTable.UnderlineSize);
            return table;
        }

        private ReadOnlyMemory<byte> Gasp(ReadOnlyMemory<byte> source)
        {
            if (source.Length < 4 || _tables?.Mvar is null)
            {
                return source;
            }

            byte[] table = source.ToArray();
            int ranges = Math.Min(U16(table, 2), Math.Min(10, (table.Length - 4) / 4));
            for (int i = 0; i < ranges; i++)
            {
                VaryUInt16(table, 4 + (4 * i), GaspRange0 + (uint)i);
            }

            return table;
        }

        // VORG of a CFF2 face: the default stays, and every glyph whose origin at the instance differs gets a record.
        private ReadOnlyMemory<byte> Vorg(ReadOnlyMemory<byte> source)
        {
            if (source.Length < 8)
            {
                return source;
            }

            int defaultOrigin = S16(source.Span, 4);
            var records = new List<(int Glyph, int Origin)>();
            for (int glyph = 0; glyph < _glyphCount; glyph++)
            {
                int origin = _face.GetGlyphMetrics((ushort)glyph, _coordinates, vertical: true).OriginY;
                if (origin != defaultOrigin)
                {
                    records.Add((glyph, origin));
                }
            }

            byte[] table = new byte[8 + (4 * records.Count)];
            source.Span[..6].CopyTo(table);
            Put16(table, 6, records.Count);
            for (int i = 0; i < records.Count; i++)
            {
                Put16(table, 8 + (4 * i), records[i].Glyph);
                Put16(table, 10 + (4 * i), ClampToInt16(records[i].Origin));
            }

            return table;
        }

        /// <summary>
        /// Finds the user value of an axis at the instance: that of the named instance at the same location, else the value whose
        /// normalization (with the other axes at their defaults) gives the coordinate, found by bisection.
        /// </summary>
        /// <returns>The value; <see langword="null"/> when the face has no such axis.</returns>
        private double? UserValue(uint tag)
        {
            int axis = _space.IndexOf(tag);
            if (axis < 0)
            {
                return null;
            }

            foreach (NamedInstance instance in _space.NamedInstances)
            {
                if (instance.Coordinates == _coordinates && axis < instance.UserCoordinates.Count)
                {
                    return instance.UserCoordinates[axis];
                }
            }

            VariationAxis definition = _space.Axes[axis];
            int target = _coordinates[axis];
            if (target == 0)
            {
                return definition.Default;
            }

            double[] values = new double[_space.Axes.Count];
            for (int i = 0; i < values.Length; i++)
            {
                values[i] = _space.Axes[i].Default;
            }

            double low = target < 0 ? definition.Minimum : definition.Default;
            double high = target < 0 ? definition.Default : definition.Maximum;
            for (int step = 0; step < 48; step++)
            {
                double middle = (low + high) / 2;
                values[axis] = middle;
                if (_space.Normalize(values)[axis] < target)
                {
                    low = middle;
                }
                else
                {
                    high = middle;
                }
            }

            return (low + high) / 2;
        }

        private static int WidthClass(double percentage)
        {
            int best = 0;
            for (int i = 1; i < s_widthPercentages.Length; i++)
            {
                if (Math.Abs(s_widthPercentages[i] - percentage) < Math.Abs(s_widthPercentages[best] - percentage))
                {
                    best = i;
                }
            }

            return best + 1;
        }
    }

    /// <summary>The advances and side bearings of the glyphs and the metrics table made of them, with the fewest long metrics.</summary>
    private sealed record MetricsTable(int[] Advances, int[] Bearings, int LongMetricCount, byte[] Table)
    {
        public static MetricsTable Create(int[] advances, int[] bearings)
        {
            int count = advances.Length;
            int longCount = count;
            while (longCount > 1 && advances[longCount - 1] == advances[longCount - 2])
            {
                longCount--;
            }

            byte[] table = new byte[(longCount * 4) + ((count - longCount) * 2)];
            for (int glyph = 0; glyph < count; glyph++)
            {
                if (glyph < longCount)
                {
                    Put16(table, glyph * 4, Math.Clamp(advances[glyph], 0, ushort.MaxValue));
                    Put16(table, (glyph * 4) + 2, ClampToInt16(bearings[glyph]));
                }
                else
                {
                    Put16(table, (longCount * 4) + ((glyph - longCount) * 2), ClampToInt16(bearings[glyph]));
                }
            }

            return new MetricsTable(advances, bearings, longCount, table);
        }
    }
}
