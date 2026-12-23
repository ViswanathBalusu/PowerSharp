// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Numerics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Fonts.OpenType;
using PowerSharp.Text.Fonts.OpenType.Tables;

namespace PowerSharp.Text.Embedding;

/// <summary>
/// Writes the subset of a face with TrueType outlines (chapter 12 section 6.18.3, FR-LYT-358, FR-LYT-359, FR-LYT-361, FR-LYT-363): it
/// collects the glyphs, maps them to their subset IDs, rebuilds the tables and reads the result back. See <see cref="FontSubsetter"/>.
/// The glyph collection, the tables that do not hold outlines and the read-back serve the CFF subsetter too
/// (<see cref="CffSubsetWriter"/>).
/// </summary>
/// <remarks>
/// Glyph data is copied with exact lengths: a simple glyph ends after its last coordinate and a composite glyph after its last
/// component (and its instructions when hinting is kept), so the bytes a damaged <c>loca</c> lets a glyph run into are not copied. A
/// glyph whose data does not hold what its header announces is broken, has no outline in the face, and is written empty. A component
/// that refers to a glyph beyond the glyph count, which the face leaves out, is left out of the subset glyph too. Every read is
/// bounds-checked, and every buffer is sized by the glyph count and the tables of the face.
/// </remarks>
internal static class TrueTypeSubsetWriter
{
    private const uint GaspTag = 0x67617370;
    private const uint CvtTag = 0x63767420;
    private const uint FpgmTag = 0x6670676D;
    private const uint PrepTag = 0x70726570;
    private const uint VdmxTag = 0x56444D58;
    private const uint HdmxTag = 0x68646D78;
    private const uint LtshTag = 0x4C545348;
    private const uint VheaTag = 0x76686561;

    private const int FlagRepeat = 0x08;
    private const int ComponentArgsAreWords = 0x0001;
    private const int ComponentHaveScale = 0x0008;
    private const int ComponentMoreComponents = 0x0020;
    private const int ComponentHaveXYScale = 0x0040;
    private const int ComponentHaveTwoByTwo = 0x0080;
    private const int ComponentHaveInstructions = 0x0100;

    private static readonly Dictionary<string, int> s_standardNames = CreateStandardNames();

    /// <summary>Makes the subset of a face.</summary>
    /// <param name="face">The face, with TrueType outlines.</param>
    /// <param name="request">What to keep.</param>
    /// <returns>The subset.</returns>
    public static FontSubset Write(FontFace face, SubsetRequest request)
    {
        var silent = new DiagnosticsReporter(DiagnosticsSinks.Null);
        SfntDirectory directory = face.Directory;
        int glyphCount = face.GlyphCount;
        ReadOnlyMemory<byte> glyf = Table(directory, SfntTag.Glyf);
        var glyphs = new GlyphSource(glyf, LocaTable.Load(directory, silent, face.Head, glyphCount, glyf.Length));

        // Step 1: collect the glyphs (chapter 12 section 6.18.3).
        bool[] keep = CollectGlyphs(face, request, out CharacterMapping characters);
        AddComponents(glyphs, keep);

        // Step 2: map old to new glyph IDs.
        var map = new SubsetGlyphMap(keep, request.RetainGlyphIds);

        // Step 3: rebuild the tables.
        var tables = new List<KeyValuePair<uint, ReadOnlyMemory<byte>>>();
        Outlines outlines = WriteOutlines(glyphs, map, request.KeepHinting);
        tables.Add(Entry(SfntTag.Glyf, outlines.Glyf));
        tables.Add(Entry(SfntTag.Loca, outlines.Loca));
        AddSharedTables(face, request, map, characters, outlines.Bounds, outlines.LongLoca, tables);
        if (request.KeepHinting)
        {
            AddIfPresent(tables, CvtTag, Table(directory, CvtTag));
            AddIfPresent(tables, FpgmTag, Table(directory, FpgmTag));
            AddIfPresent(tables, PrepTag, Table(directory, PrepTag));
            AddIfPresent(tables, VdmxTag, Table(directory, VdmxTag));
            AddIfPresent(tables, HdmxTag, Hdmx(Table(directory, HdmxTag), glyphCount, map));
            AddIfPresent(tables, LtshTag, Ltsh(Table(directory, LtshTag), glyphCount, map));
        }

        // Step 4: write the tables in tag order with fresh checksums, then read the result back.
        return Finish(face, request, SfntDirectory.TrueTypeVersion, tables, map, characters);
    }

    /// <summary>
    /// Collects the glyphs of a subset before the outline format adds the glyphs its outlines use (chapter 12 section 6.18.3, step 1):
    /// <c>.notdef</c>, the glyphs of the requested code points and variation sequences, the extra glyphs and the <c>GSUB</c> closure.
    /// </summary>
    /// <param name="face">The face.</param>
    /// <param name="request">What to keep.</param>
    /// <param name="characters">The characters of the subset, for its <c>cmap</c>.</param>
    /// <returns>For each glyph of the face, whether it is kept.</returns>
    public static bool[] CollectGlyphs(FontFace face, SubsetRequest request, out CharacterMapping characters)
    {
        int glyphCount = face.GlyphCount;
        bool[] keep = new bool[glyphCount];
        keep[0] = true;
        characters = CharacterMapping.Collect(face, request, keep);
        if (request.ExtraGlyphs is { } extra)
        {
            foreach (ushort glyph in extra)
            {
                if (glyph < glyphCount)
                {
                    keep[glyph] = true;
                }
            }
        }

        if (request.LayoutClosure && face.Gsub is { } gsub)
        {
            LayoutClosure.Close(gsub, keep);
        }

        return keep;
    }

    /// <summary>
    /// Adds the tables of a subset that do not hold outlines (chapter 12 section 6.18.3, step 3): <c>hmtx</c>, <c>hhea</c>,
    /// <c>vmtx</c>, <c>vhea</c>, <c>head</c>, <c>maxp</c>, <c>cmap</c>, <c>post</c>, <c>name</c>, <c>OS/2</c>, <c>gasp</c> and, with
    /// <see cref="SubsetRequest.KeepLayoutTables"/>, the subset layout tables.
    /// </summary>
    /// <param name="face">The face.</param>
    /// <param name="request">What to keep.</param>
    /// <param name="map">The glyph mapping.</param>
    /// <param name="characters">The characters of the subset.</param>
    /// <param name="bounds">The boxes of the subset glyphs.</param>
    /// <param name="longLoca">The <c>indexToLocFormat</c> of <c>head</c>: whether <c>loca</c> has 32-bit offsets.</param>
    /// <param name="tables">The tables of the subset, by tag.</param>
    public static void AddSharedTables(FontFace face, SubsetRequest request, SubsetGlyphMap map, CharacterMapping characters, SubsetBounds bounds, bool longLoca, List<KeyValuePair<uint, ReadOnlyMemory<byte>>> tables)
    {
        var silent = new DiagnosticsReporter(DiagnosticsSinks.Null);
        SfntDirectory directory = face.Directory;
        Metrics horizontal = HorizontalMetrics(face, map);
        tables.Add(Entry(SfntTag.Hmtx, horizontal.Table));
        tables.Add(Entry(SfntTag.Hhea, MetricsHeader(Table(directory, SfntTag.Hhea), face, horizontal, bounds, vertical: false)));
        if (VerticalMetrics(face, map, silent) is { } vertical)
        {
            tables.Add(Entry(HmtxTable.VerticalTag, vertical.Table));
            tables.Add(Entry(VheaTag, MetricsHeader(Table(directory, VheaTag), face, vertical, bounds, vertical: true)));
        }

        tables.Add(Entry(SfntTag.Head, Head(Table(directory, SfntTag.Head), bounds, longLoca)));
        tables.Add(Entry(SfntTag.Maxp, Maxp(Table(directory, SfntTag.Maxp), map.SubsetGlyphCount, request.KeepHinting)));
        tables.Add(Entry(SfntTag.Cmap, characters.WriteCmap(map)));
        tables.Add(Entry(SfntTag.Post, Post(face, map, request.KeepGlyphNames)));
        AddIfPresent(tables, SfntTag.Name, request.Names == SubsetNameTable.Minimal ? MinimalNames(Table(directory, SfntTag.Name)) : Table(directory, SfntTag.Name));
        AddIfPresent(tables, SfntTag.Os2, Os2(Table(directory, SfntTag.Os2), characters));
        AddIfPresent(tables, GaspTag, Table(directory, GaspTag));
        if (request.KeepLayoutTables)
        {
            LayoutTableSubsetter.AddTables(face, map, tables);
        }
    }

    /// <summary>Writes the tables of a subset in tag order with fresh checksums (chapter 12 section 6.18.3, step 4) and reads the result back.</summary>
    /// <param name="face">The face.</param>
    /// <param name="request">What was kept.</param>
    /// <param name="sfntVersion">The <c>sfntVersion</c> of the subset: <c>0x00010000</c> or <c>OTTO</c>.</param>
    /// <param name="tables">The tables of the subset, by tag.</param>
    /// <param name="map">The glyph mapping.</param>
    /// <param name="characters">The characters of the subset.</param>
    /// <returns>The subset.</returns>
    /// <exception cref="InvalidOperationException">The subset could not be read back (PS1201 says why).</exception>
    public static FontSubset Finish(FontFace face, SubsetRequest request, uint sfntVersion, List<KeyValuePair<uint, ReadOnlyMemory<byte>>> tables, SubsetGlyphMap map, CharacterMapping characters)
    {
        byte[] program = FontProgramBuilder.Build(sfntVersion, tables);
        var source = TableSource.FromMemory(program, face.Reporter, face.Directory.Source.Name);
        IReadOnlyList<FontFace> faces = FontFace.Load(source, 0, face.Reporter);
        if (faces.Count == 0)
        {
            throw new InvalidOperationException("The subset font could not be read back; PS1201 says why.");
        }

        var characterMap = new SortedDictionary<int, ushort>();
        foreach ((int codePoint, ushort glyph) in characters.Requested)
        {
            if (map.TryMap(glyph, out ushort mapped))
            {
                characterMap.Add(codePoint, mapped);
            }
        }

        return new FontSubset(program, faces[0], [.. map.KeptGlyphs], map.SubsetIdByOriginal, map.OriginalIdBySubset, request.RetainGlyphIds, characterMap);
    }

    private static Dictionary<string, int> CreateStandardNames()
    {
        var names = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int i = 0; i < PostTable.StandardNameCount; i++)
        {
            if (PostTable.GetStandardName(i) is { } name)
            {
                names.TryAdd(name, i);
            }
        }

        return names;
    }

    private static ReadOnlyMemory<byte> Table(SfntDirectory directory, uint tag)
    {
        return directory.TryGetTable(tag, out ReadOnlyMemory<byte> data) ? data : ReadOnlyMemory<byte>.Empty;
    }

    private static KeyValuePair<uint, ReadOnlyMemory<byte>> Entry(uint tag, ReadOnlyMemory<byte> data)
    {
        return new KeyValuePair<uint, ReadOnlyMemory<byte>>(tag, data);
    }

    private static void AddIfPresent(List<KeyValuePair<uint, ReadOnlyMemory<byte>>> tables, uint tag, ReadOnlyMemory<byte> data)
    {
        if (!data.IsEmpty)
        {
            tables.Add(Entry(tag, data));
        }
    }

    private static ushort U16(ReadOnlySpan<byte> data, int position)
    {
        return BinaryPrimitives.ReadUInt16BigEndian(data.Slice(position));
    }

    private static short S16(ReadOnlySpan<byte> data, int position)
    {
        return BinaryPrimitives.ReadInt16BigEndian(data.Slice(position));
    }

    private static void Put16(Span<byte> data, int position, int value)
    {
        BinaryPrimitives.WriteUInt16BigEndian(data.Slice(position), unchecked((ushort)value));
    }

    private static short ClampToInt16(long value)
    {
        return (short)Math.Clamp(value, short.MinValue, short.MaxValue);
    }

    // ---- Glyph collection and outlines ---------------------------------------------------------------------------------------------

    /// <summary>Adds the components of every kept composite glyph, through every level of nesting.</summary>
    private static void AddComponents(GlyphSource glyphs, bool[] keep)
    {
        var pending = new Stack<int>();
        for (int glyph = 0; glyph < keep.Length; glyph++)
        {
            if (keep[glyph])
            {
                pending.Push(glyph);
            }
        }

        var components = new List<int>();
        while (pending.Count > 0)
        {
            components.Clear();
            ReadComponents(glyphs.Get(pending.Pop()), components);
            foreach (int component in components)
            {
                if (component < keep.Length && !keep[component])
                {
                    keep[component] = true;
                    pending.Push(component);
                }
            }
        }
    }

    private static void ReadComponents(ReadOnlySpan<byte> data, List<int> components)
    {
        if (data.Length < GlyfTable.HeaderLength || S16(data, 0) >= 0)
        {
            return;
        }

        int position = GlyfTable.HeaderLength;
        while (TryReadComponent(data, position, out int flags, out int glyph, out int length))
        {
            components.Add(glyph);
            position += length;
            if ((flags & ComponentMoreComponents) == 0)
            {
                break;
            }
        }
    }

    private static bool TryReadComponent(ReadOnlySpan<byte> data, int position, out int flags, out int glyph, out int length)
    {
        flags = 0;
        glyph = 0;
        length = 0;
        if (data.Length - position < 4)
        {
            return false;
        }

        flags = U16(data, position);
        glyph = U16(data, position + 2);
        int argBytes = (flags & ComponentArgsAreWords) != 0 ? 4 : 2;
        int transformBytes = (flags & ComponentHaveScale) != 0 ? 2 : (flags & ComponentHaveXYScale) != 0 ? 4 : (flags & ComponentHaveTwoByTwo) != 0 ? 8 : 0;
        length = 4 + argBytes + transformBytes;
        return data.Length - position >= length;
    }

    private static Outlines WriteOutlines(GlyphSource glyphs, SubsetGlyphMap map, bool keepHinting)
    {
        int count = map.SubsetGlyphCount;

        // A rewritten glyph is never longer than the original, so the buffer does not grow; a subset is a small part of the table.
        int capacity = 16;
        for (int glyph = 0; glyph < count; glyph++)
        {
            int original = map.OriginalIdBySubset[glyph];
            capacity += original >= 0 ? glyphs.Get(original).Length + 3 : 0;
        }

        var glyf = new ArrayBufferWriter<byte>(capacity);
        int[] offsets = new int[count + 1];
        var boxes = new GlyphBox[count];
        for (int glyph = 0; glyph < count; glyph++)
        {
            offsets[glyph] = glyf.WrittenCount;
            int original = map.OriginalIdBySubset[glyph];
            if (original >= 0 && RewriteGlyph(glyphs.Get(original), map, keepHinting, glyf, out GlyphBox box))
            {
                boxes[glyph] = box;
                int padding = (4 - (glyf.WrittenCount & 3)) & 3;
                glyf.GetSpan(padding)[..padding].Clear();
                glyf.Advance(padding);
            }
        }

        offsets[count] = glyf.WrittenCount;
        bool longFormat = glyf.WrittenCount > 2 * ushort.MaxValue;
        byte[] loca = new byte[(count + 1) * (longFormat ? 4 : 2)];
        for (int i = 0; i <= count; i++)
        {
            if (longFormat)
            {
                BinaryPrimitives.WriteUInt32BigEndian(loca.AsSpan(i * 4), (uint)offsets[i]);
            }
            else
            {
                Put16(loca, i * 2, offsets[i] / 2);
            }
        }

        // An empty glyf table is padded to one word, so that every reader finds the table.
        byte[] glyfBytes = glyf.WrittenCount == 0 ? new byte[4] : glyf.WrittenSpan.ToArray();
        return new Outlines(glyfBytes, loca, longFormat, SubsetBounds.Of(boxes));
    }

    /// <summary>Writes one glyph of the subset with its components renumbered and, without hinting, its instructions removed.</summary>
    /// <returns><see langword="false"/> when the glyph is written empty.</returns>
    private static bool RewriteGlyph(ReadOnlySpan<byte> data, SubsetGlyphMap map, bool keepHinting, ArrayBufferWriter<byte> output, out GlyphBox box)
    {
        box = default;
        if (data.Length < GlyfTable.HeaderLength)
        {
            return false;
        }

        int contours = S16(data, 0);
        var header = new GlyphBox(contours != 0, S16(data, 2), S16(data, 4), S16(data, 6), S16(data, 8));
        bool written = contours > 0 ? RewriteSimple(data, contours, keepHinting, output) : contours < 0 && RewriteComposite(data, map, keepHinting, output);
        if (written)
        {
            box = header;
        }

        return written;
    }

    private static bool RewriteSimple(ReadOnlySpan<byte> data, int contours, bool keepHinting, ArrayBufferWriter<byte> output)
    {
        int endPoints = GlyfTable.HeaderLength;
        int instructionsAt = endPoints + (2 * contours) + 2;
        if (data.Length < instructionsAt)
        {
            return false;
        }

        int points = U16(data, instructionsAt - 4) + 1;
        int flagsAt = instructionsAt + U16(data, instructionsAt - 2);
        if (flagsAt > data.Length)
        {
            return false;
        }

        int position = flagsAt;
        long coordinateBytes = 0;
        for (int point = 0; point < points;)
        {
            if (position >= data.Length)
            {
                return false;
            }

            int flags = data[position++];
            int repeat = 1;
            if ((flags & FlagRepeat) != 0)
            {
                if (position >= data.Length)
                {
                    return false;
                }

                repeat += data[position++];
            }

            repeat = Math.Min(repeat, points - point);
            int x = (flags & 0x02) != 0 ? 1 : (flags & 0x10) != 0 ? 0 : 2;
            int y = (flags & 0x04) != 0 ? 1 : (flags & 0x20) != 0 ? 0 : 2;
            coordinateBytes += (long)repeat * (x + y);
            point += repeat;
        }

        long end = position + coordinateBytes;
        if (end > data.Length)
        {
            return false;
        }

        if (keepHinting)
        {
            output.Write(data[..(int)end]);
            return true;
        }

        output.Write(data[..(instructionsAt - 2)]);
        output.Write<byte>([0, 0]);
        output.Write(data[flagsAt..(int)end]);
        return true;
    }

    private static bool RewriteComposite(ReadOnlySpan<byte> data, SubsetGlyphMap map, bool keepHinting, ArrayBufferWriter<byte> output)
    {
        var components = new List<(int Flags, ushort Glyph, int Position, int Length)>();
        int position = GlyfTable.HeaderLength;
        bool more = true;
        bool instructions = false;
        while (more && TryReadComponent(data, position, out int flags, out int glyph, out int length))
        {
            if (map.TryMap(glyph, out ushort mapped))
            {
                components.Add((flags, mapped, position, length));
            }

            instructions = (flags & ComponentHaveInstructions) != 0;
            more = (flags & ComponentMoreComponents) != 0;
            position += length;
        }

        if (components.Count == 0)
        {
            return false;
        }

        ReadOnlySpan<byte> program = default;
        if (keepHinting && instructions && !more && data.Length - position >= 2 && data.Length - position - 2 >= U16(data, position))
        {
            program = data.Slice(position, 2 + U16(data, position));
        }

        output.Write(data[..GlyfTable.HeaderLength]);
        Span<byte> field = stackalloc byte[4];
        for (int i = 0; i < components.Count; i++)
        {
            (int flags, ushort glyph, int at, int length) = components[i];
            flags &= ~(ComponentMoreComponents | ComponentHaveInstructions);
            flags |= i + 1 < components.Count ? ComponentMoreComponents : !program.IsEmpty ? ComponentHaveInstructions : 0;
            Put16(field, 0, flags);
            Put16(field, 2, glyph);
            output.Write(field);
            output.Write(data.Slice(at + 4, length - 4));
        }

        output.Write(program);
        return true;
    }

    // ---- Metrics -------------------------------------------------------------------------------------------------------------------

    private static Metrics HorizontalMetrics(FontFace face, SubsetGlyphMap map)
    {
        int count = map.SubsetGlyphCount;
        int[] advances = new int[count];
        int[] bearings = new int[count];
        HmtxTable? hmtx = face.Hmtx;
        for (int glyph = 0; glyph < count; glyph++)
        {
            int original = map.OriginalIdBySubset[glyph];
            if (original < 0)
            {
                continue;
            }

            if (hmtx is not null)
            {
                advances[glyph] = hmtx.GetAdvance(original);
                bearings[glyph] = hmtx.GetSideBearing(original);
            }
            else
            {
                GlyphMetrics metrics = face.GetGlyphMetrics((ushort)original);
                advances[glyph] = metrics.Advance;
                bearings[glyph] = metrics.SideBearing;
            }
        }

        return Metrics.Create(advances, bearings);
    }

    private static Metrics? VerticalMetrics(FontFace face, SubsetGlyphMap map, DiagnosticsReporter silent)
    {
        HheaTable? vhea = VheaTable.Load(face.Directory, silent);
        HmtxTable? vmtx = vhea is null ? null : VmtxTable.Load(face.Directory, silent, vhea, face.GlyphCount);
        if (vmtx is null)
        {
            return null;
        }

        int count = map.SubsetGlyphCount;
        int[] advances = new int[count];
        int[] bearings = new int[count];
        for (int glyph = 0; glyph < count; glyph++)
        {
            int original = map.OriginalIdBySubset[glyph];
            if (original >= 0)
            {
                advances[glyph] = vmtx.GetAdvance(original);
                bearings[glyph] = vmtx.GetSideBearing(original);
            }
        }

        return Metrics.Create(advances, bearings);
    }

    /// <summary>Writes <c>hhea</c> or <c>vhea</c>: the header of the face with the metric count and the extremes of the subset.</summary>
    private static byte[] MetricsHeader(ReadOnlyMemory<byte> source, FontFace face, Metrics metrics, SubsetBounds bounds, bool vertical)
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
            FontMetrics line = face.Metrics;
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
            GlyphBox box = bounds.Boxes[glyph];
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
        return table;
    }

    // ---- head, maxp, OS/2, post, name ----------------------------------------------------------------------------------------------

    private static byte[] Head(ReadOnlyMemory<byte> source, SubsetBounds bounds, bool longLoca)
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

        Put16(table, 50, longLoca ? 1 : 0);
        Put16(table, 52, 0);
        return table;
    }

    private static byte[] Maxp(ReadOnlyMemory<byte> source, int glyphCount, bool keepHinting)
    {
        byte[] table = source.ToArray();
        Put16(table, 4, glyphCount);
        if (!keepHinting && table.Length >= MaxpTable.Length10 && BinaryPrimitives.ReadUInt32BigEndian(table) == MaxpTable.Version10)
        {
            // Without instructions nothing uses the twilight zone, storage, functions or the stack (OpenType 1.9.1, "maxp").
            Put16(table, 14, 1);
            table.AsSpan(16, 12).Clear();
        }

        return table;
    }

    private static ReadOnlyMemory<byte> Os2(ReadOnlyMemory<byte> source, CharacterMapping characters)
    {
        const int LastCharIndex = 66;
        if (source.Length < LastCharIndex + 2 || characters.LowestCode < 0)
        {
            return source;
        }

        byte[] table = source.ToArray();
        Put16(table, LastCharIndex - 2, Math.Min(characters.LowestCode, ushort.MaxValue));
        Put16(table, LastCharIndex, Math.Min(characters.HighestCode, ushort.MaxValue));
        return table;
    }

    private static byte[] Post(FontFace face, SubsetGlyphMap map, bool keepGlyphNames)
    {
        const int HeaderLength = PostTable.HeaderLength;
        var table = new ArrayBufferWriter<byte>(HeaderLength + (keepGlyphNames ? 4 * map.SubsetGlyphCount : 0));
        Span<byte> header = table.GetSpan(HeaderLength)[..HeaderLength];
        header.Clear();
        ReadOnlySpan<byte> source = Table(face.Directory, SfntTag.Post).Span;
        if (source.Length >= HeaderLength)
        {
            source[..HeaderLength].CopyTo(header);
        }
        else
        {
            FontMetrics metrics = face.Metrics;
            Put16(header, 8, ClampToInt16(metrics.UnderlinePosition));
            Put16(header, 10, ClampToInt16(metrics.UnderlineThickness));
            BinaryPrimitives.WriteUInt32BigEndian(header.Slice(12), metrics.IsFixedPitch ? 1u : 0u);
        }

        PostTable? post = face.Post;
        bool names = keepGlyphNames && post is { HasGlyphNames: true };
        BinaryPrimitives.WriteUInt32BigEndian(header, names ? PostTable.Version2 : PostTable.Version3);
        table.Advance(HeaderLength);
        if (!names)
        {
            return table.WrittenSpan.ToArray();
        }

        int count = map.SubsetGlyphCount;
        var custom = new Dictionary<string, int>(StringComparer.Ordinal);
        var strings = new ArrayBufferWriter<byte>();
        Span<byte> field = stackalloc byte[2];
        Put16(field, 0, count);
        table.Write(field);
        for (int glyph = 0; glyph < count; glyph++)
        {
            int original = map.OriginalIdBySubset[glyph];
            int index = 0;
            if (original >= 0 && post!.TryGetGlyphName(original, out string? name))
            {
                if (s_standardNames.TryGetValue(name, out int standard))
                {
                    index = standard;
                }
                else if (custom.TryGetValue(name, out int known))
                {
                    index = known;
                }
                else if (TryWritePascal(strings, name) && PostTable.StandardNameCount + custom.Count <= short.MaxValue)
                {
                    index = PostTable.StandardNameCount + custom.Count;
                    custom.Add(name, index);
                }
            }

            Put16(field, 0, index);
            table.Write(field);
        }

        table.Write(strings.WrittenSpan);
        return table.WrittenSpan.ToArray();
    }

    private static bool TryWritePascal(ArrayBufferWriter<byte> output, string name)
    {
        if (name.Length is 0 or > byte.MaxValue)
        {
            return false;
        }

        foreach (char character in name)
        {
            if (character is < (char)0x21 or > (char)0x7E)
            {
                return false;
            }
        }

        Span<byte> bytes = output.GetSpan(name.Length + 1);
        bytes[0] = (byte)name.Length;
        for (int i = 0; i < name.Length; i++)
        {
            bytes[i + 1] = (byte)name[i];
        }

        output.Advance(name.Length + 1);
        return true;
    }

    /// <summary>Keeps the naming records of <see cref="SubsetNameTable.Minimal"/>: name IDs 0 to 6, 16 and 17, with language IDs.</summary>
    private static ReadOnlyMemory<byte> MinimalNames(ReadOnlyMemory<byte> source)
    {
        const int RecordLength = 12;
        ReadOnlySpan<byte> data = source.Span;
        if (data.Length < 6)
        {
            return source;
        }

        int count = Math.Min(U16(data, 2), (data.Length - 6) / RecordLength);
        int storage = U16(data, 4);
        var kept = new List<(int Record, int Offset, int Length)>();
        for (int i = 0; i < count; i++)
        {
            int record = 6 + (i * RecordLength);
            int nameId = U16(data, record + 6);
            int length = U16(data, record + 8);
            int offset = storage + U16(data, record + 10);
            if (nameId is (> 6 and not 16 and not 17) || U16(data, record + 4) >= 0x8000 || offset + length > data.Length)
            {
                continue;
            }

            kept.Add((record, offset, length));
        }

        int stringStart = 6 + (kept.Count * RecordLength);
        int total = stringStart;
        foreach ((int _, int _, int length) in kept)
        {
            total += length;
        }

        byte[] table = new byte[total];
        Put16(table, 0, 0);
        Put16(table, 2, kept.Count);
        Put16(table, 4, stringStart);
        int next = 0;
        for (int i = 0; i < kept.Count; i++)
        {
            (int record, int offset, int length) = kept[i];
            int at = 6 + (i * RecordLength);
            data.Slice(record, 10).CopyTo(table.AsSpan(at));
            Put16(table, at + 10, next);
            data.Slice(offset, length).CopyTo(table.AsSpan(stringStart + next));
            next += length;
        }

        return table;
    }

    // ---- Hinting tables ------------------------------------------------------------------------------------------------------------

    private static ReadOnlyMemory<byte> Hdmx(ReadOnlyMemory<byte> source, int glyphCount, SubsetGlyphMap map)
    {
        ReadOnlySpan<byte> data = source.Span;
        if (data.Length < 8)
        {
            return ReadOnlyMemory<byte>.Empty;
        }

        int records = S16(data, 2);
        uint size = BinaryPrimitives.ReadUInt32BigEndian(data.Slice(4));
        if (records < 0 || size < 2u + (uint)glyphCount || 8 + ((long)records * size) > data.Length)
        {
            return ReadOnlyMemory<byte>.Empty;
        }

        int count = map.SubsetGlyphCount;
        int newSize = (2 + count + 3) & ~3;
        byte[] table = new byte[8 + (records * newSize)];
        Put16(table, 2, records);
        BinaryPrimitives.WriteUInt32BigEndian(table.AsSpan(4), (uint)newSize);
        for (int r = 0; r < records; r++)
        {
            int from = 8 + (int)(r * size);
            int to = 8 + (r * newSize);
            table[to] = data[from];
            table[to + 1] = data[from + 1];
            for (int glyph = 0; glyph < count; glyph++)
            {
                int original = map.OriginalIdBySubset[glyph];
                table[to + 2 + glyph] = original >= 0 ? data[from + 2 + original] : (byte)0;
            }
        }

        return table;
    }

    private static ReadOnlyMemory<byte> Ltsh(ReadOnlyMemory<byte> source, int glyphCount, SubsetGlyphMap map)
    {
        ReadOnlySpan<byte> data = source.Span;
        if (data.Length < 4 + glyphCount)
        {
            return ReadOnlyMemory<byte>.Empty;
        }

        int count = map.SubsetGlyphCount;
        byte[] table = new byte[4 + count];
        Put16(table, 2, count);
        for (int glyph = 0; glyph < count; glyph++)
        {
            int original = map.OriginalIdBySubset[glyph];
            table[4 + glyph] = original >= 0 ? data[4 + original] : (byte)1;
        }

        return table;
    }

    /// <summary>The glyph data of a face: <c>glyf</c> with the ranges of its <c>loca</c> after repairs.</summary>
    private sealed class GlyphSource
    {
        private readonly ReadOnlyMemory<byte> _glyf;
        private readonly LocaTable? _loca;

        public GlyphSource(ReadOnlyMemory<byte> glyf, LocaTable? loca)
        {
            _glyf = glyf;
            _loca = loca;
        }

        public ReadOnlySpan<byte> Get(int glyph)
        {
            return _loca is not null && _loca.TryGetRange(glyph, out int offset, out int length) && length > 0 && (long)offset + length <= _glyf.Length
                ? _glyf.Span.Slice(offset, length)
                : default;
        }
    }

    /// <summary>The box of a subset glyph: the header of a written TrueType glyph, or the control box of a CFF glyph.</summary>
    /// <param name="HasContours">Whether the glyph has an outline, and with it a box.</param>
    /// <param name="XMin">The lowest x.</param>
    /// <param name="YMin">The lowest y.</param>
    /// <param name="XMax">The highest x.</param>
    /// <param name="YMax">The highest y.</param>
    internal readonly record struct GlyphBox(bool HasContours, short XMin, short YMin, short XMax, short YMax);

    /// <summary>The boxes of the subset glyphs, by subset glyph ID, and their union for <c>head</c>.</summary>
    /// <param name="Boxes">The boxes, by subset glyph ID.</param>
    /// <param name="HasBounds">Whether any glyph has a box.</param>
    /// <param name="XMin">The lowest x of every box.</param>
    /// <param name="YMin">The lowest y of every box.</param>
    /// <param name="XMax">The highest x of every box.</param>
    /// <param name="YMax">The highest y of every box.</param>
    internal sealed record SubsetBounds(GlyphBox[] Boxes, bool HasBounds, short XMin, short YMin, short XMax, short YMax)
    {
        /// <summary>Makes the bounds of the boxes of the subset glyphs.</summary>
        /// <param name="boxes">The boxes, by subset glyph ID.</param>
        /// <returns>The bounds.</returns>
        public static SubsetBounds Of(GlyphBox[] boxes)
        {
            bool any = false;
            short xMin = 0;
            short yMin = 0;
            short xMax = 0;
            short yMax = 0;
            foreach (GlyphBox box in boxes)
            {
                if (box.HasContours)
                {
                    xMin = any ? Math.Min(xMin, box.XMin) : box.XMin;
                    yMin = any ? Math.Min(yMin, box.YMin) : box.YMin;
                    xMax = any ? Math.Max(xMax, box.XMax) : box.XMax;
                    yMax = any ? Math.Max(yMax, box.YMax) : box.YMax;
                    any = true;
                }
            }

            return new SubsetBounds(boxes, any, xMin, yMin, xMax, yMax);
        }
    }

    /// <summary>The written <c>glyf</c> and <c>loca</c> with the glyph boxes and their union.</summary>
    private sealed record Outlines(byte[] Glyf, byte[] Loca, bool LongLoca, SubsetBounds Bounds);

    /// <summary>The advances and side bearings of the subset glyphs and the metrics table made of them, with the fewest long metrics.</summary>
    private sealed record Metrics(int[] Advances, int[] Bearings, int LongMetricCount, byte[] Table)
    {
        public static Metrics Create(int[] advances, int[] bearings)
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

            return new Metrics(advances, bearings, longCount, table);
        }
    }

    /// <summary>The characters of a subset: how the requested code points map to glyphs and the <c>cmap</c> made from them.</summary>
    internal sealed class CharacterMapping
    {
        private readonly SortedDictionary<int, ushort> _unicode = [];
        private readonly SortedDictionary<int, ushort> _symbol = [];
        private readonly SortedDictionary<int, (SortedSet<int> Defaults, SortedDictionary<int, ushort> Glyphs)> _variations = [];
        private bool _writeUnicode = true;
        private bool _writeSymbol;

        /// <summary>Gets the requested code points that the face maps, with their original glyph IDs.</summary>
        public SortedDictionary<int, ushort> Requested { get; } = [];

        /// <summary>Gets the lowest code the <c>cmap</c> of the subset maps, or -1.</summary>
        public int LowestCode { get; private set; } = -1;

        /// <summary>Gets the highest code the <c>cmap</c> of the subset maps, or -1.</summary>
        public int HighestCode { get; private set; } = -1;

        public static CharacterMapping Collect(FontFace face, SubsetRequest request, bool[] keep)
        {
            var mapping = new CharacterMapping();
            CmapTable cmap = face.Cmap;
            bool symbolOnly = cmap.UsesSymbolMapping;
            mapping._writeUnicode = !symbolOnly;
            mapping._writeSymbol = cmap.HasSymbolSubtable;
            int[] codePoints = [.. new SortedSet<int>(request.CodePoints)];
            var selectors = new List<int>();
            foreach (int codePoint in codePoints)
            {
                if (codePoint is < 0 or > 0x10FFFF)
                {
                    continue;
                }

                if (IsVariationSelector(codePoint))
                {
                    selectors.Add(codePoint);
                }

                if (face.TryGetGlyph(codePoint, out ushort glyph) && glyph < keep.Length)
                {
                    keep[glyph] = true;
                    mapping.Requested[codePoint] = glyph;
                    if (!symbolOnly)
                    {
                        mapping._unicode[codePoint] = glyph;
                        mapping.Extend(codePoint);
                    }
                }

                if (mapping._writeSymbol && TryGetSymbolCode(cmap, codePoint, out int code, out ushort symbolGlyph) && symbolGlyph < keep.Length)
                {
                    keep[symbolGlyph] = true;
                    mapping._symbol[code] = symbolGlyph;
                    mapping.Requested.TryAdd(codePoint, symbolGlyph);
                    mapping.Extend(code);
                }
            }

            if (!symbolOnly && cmap.HasVariationSequences)
            {
                foreach (int selector in selectors)
                {
                    foreach (int codePoint in codePoints)
                    {
                        if (codePoint is < 0 or > 0x10FFFF || IsVariationSelector(codePoint))
                        {
                            continue;
                        }

                        switch (cmap.TryGetVariation(codePoint, selector, out ushort glyph))
                        {
                            case CmapVariationResult.Glyph when glyph < keep.Length:
                                keep[glyph] = true;
                                mapping.Variation(selector).Glyphs[codePoint] = glyph;
                                break;
                            case CmapVariationResult.UseDefaultGlyph when mapping._unicode.ContainsKey(codePoint):
                                mapping.Variation(selector).Defaults.Add(codePoint);
                                break;
                        }
                    }
                }
            }

            return mapping;
        }

        /// <summary>Writes the <c>cmap</c> of the subset.</summary>
        public byte[] WriteCmap(SubsetGlyphMap map)
        {
            var subtables = new List<(int Platform, int Encoding, byte[] Data)>();
            if (_writeUnicode || !_writeSymbol)
            {
                var bmp = new List<(int Code, ushort Glyph)>();
                var all = new List<(int Code, ushort Glyph)>();
                foreach ((int code, ushort glyph) in _unicode)
                {
                    ushort mapped = Map(map, glyph);
                    all.Add((code, mapped));
                    if (code < 0xFFFF)
                    {
                        bmp.Add((code, mapped));
                    }
                }

                byte[]? format4 = Format4(bmp);
                if (format4 is not null)
                {
                    subtables.Add((3, 1, format4));
                }

                if (format4 is null || bmp.Count != all.Count)
                {
                    subtables.Add((3, 10, Format12(all)));
                }
            }

            if (_writeSymbol)
            {
                var symbol = new List<(int Code, ushort Glyph)>();
                foreach ((int code, ushort glyph) in _symbol)
                {
                    if (code < 0xFFFF)
                    {
                        symbol.Add((code, Map(map, glyph)));
                    }
                }

                subtables.Add((3, 0, Format4(symbol) ?? Format4([])!));
            }

            if (_variations.Count > 0)
            {
                subtables.Add((0, 5, Format14(map)));
            }

            subtables.Sort(static (left, right) => left.Platform != right.Platform ? left.Platform.CompareTo(right.Platform) : left.Encoding.CompareTo(right.Encoding));
            int headerLength = 4 + (8 * subtables.Count);
            int total = headerLength;
            foreach ((int _, int _, byte[] data) in subtables)
            {
                total += data.Length;
            }

            byte[] table = new byte[total];
            Put16(table, 2, subtables.Count);
            int position = headerLength;
            for (int i = 0; i < subtables.Count; i++)
            {
                (int platform, int encoding, byte[] data) = subtables[i];
                int record = 4 + (8 * i);
                Put16(table, record, platform);
                Put16(table, record + 2, encoding);
                BinaryPrimitives.WriteUInt32BigEndian(table.AsSpan(record + 4), (uint)position);
                data.CopyTo(table, position);
                position += data.Length;
            }

            return table;
        }

        private static ushort Map(SubsetGlyphMap map, ushort glyph)
        {
            return map.TryMap(glyph, out ushort mapped) ? mapped : (ushort)0;
        }

        private static bool IsVariationSelector(int codePoint)
        {
            return codePoint is (>= 0x180B and <= 0x180D) or 0x180F or (>= 0xFE00 and <= 0xFE0F) or (>= 0xE0100 and <= 0xE01EF);
        }

        /// <summary>Finds the code a symbol subtable maps a code point with (FR-LYT-011): U+0020 to U+00FF as U+F020 to U+F0FF first.</summary>
        private static bool TryGetSymbolCode(CmapTable cmap, int codePoint, out int code, out ushort glyph)
        {
            code = codePoint;
            if (codePoint is >= 0x20 and <= 0xFF && cmap.TryGetSymbolGlyph(codePoint + 0xF000, out glyph) && glyph != 0)
            {
                code = codePoint + 0xF000;
                return true;
            }

            return cmap.TryGetSymbolGlyph(codePoint, out glyph) && glyph != 0 && codePoint <= 0xFFFF;
        }

        /// <summary>Writes a format 4 subtable; <see langword="null"/> when the mapping does not fit its 16-bit length.</summary>
        private static byte[]? Format4(List<(int Code, ushort Glyph)> entries)
        {
            var segments = new List<(int Start, int End, bool Delta)>();
            int glyphArrayLength = 0;
            for (int i = 0; i < entries.Count;)
            {
                int j = i;
                bool delta = true;
                while (j + 1 < entries.Count && entries[j + 1].Code == entries[j].Code + 1)
                {
                    j++;
                    delta &= entries[j].Glyph - entries[j].Code == entries[i].Glyph - entries[i].Code;
                }

                segments.Add((i, j, delta));
                glyphArrayLength += delta ? 0 : j - i + 1;
                i = j + 1;
            }

            int segmentCount = segments.Count + 1;
            long length = 16 + (8L * segmentCount) + (2L * glyphArrayLength);
            if (length > ushort.MaxValue)
            {
                return null;
            }

            byte[] table = new byte[length];
            int searchRange = 2 << BitOperations.Log2((uint)segmentCount);
            Put16(table, 0, 4);
            Put16(table, 2, (int)length);
            Put16(table, 6, segmentCount * 2);
            Put16(table, 8, searchRange);
            Put16(table, 10, BitOperations.Log2((uint)segmentCount));
            Put16(table, 12, (segmentCount * 2) - searchRange);
            int ends = 14;
            int starts = ends + (2 * segmentCount) + 2;
            int deltas = starts + (2 * segmentCount);
            int rangeOffsets = deltas + (2 * segmentCount);
            int glyphArray = rangeOffsets + (2 * segmentCount);
            int nextGlyph = 0;
            for (int s = 0; s < segments.Count; s++)
            {
                (int first, int last, bool delta) = segments[s];
                Put16(table, ends + (2 * s), entries[last].Code);
                Put16(table, starts + (2 * s), entries[first].Code);
                if (delta)
                {
                    Put16(table, deltas + (2 * s), entries[first].Glyph - entries[first].Code);
                    continue;
                }

                Put16(table, rangeOffsets + (2 * s), (glyphArray + (2 * nextGlyph)) - (rangeOffsets + (2 * s)));
                for (int k = first; k <= last; k++)
                {
                    Put16(table, glyphArray + (2 * nextGlyph++), entries[k].Glyph);
                }
            }

            int final = segments.Count;
            Put16(table, ends + (2 * final), 0xFFFF);
            Put16(table, starts + (2 * final), 0xFFFF);
            Put16(table, deltas + (2 * final), 1);
            return table;
        }

        private static byte[] Format12(List<(int Code, ushort Glyph)> entries)
        {
            var groups = new List<(int Start, int End, int Glyph)>();
            foreach ((int code, ushort glyph) in entries)
            {
                if (groups.Count > 0 && groups[^1].End + 1 == code && groups[^1].Glyph + (code - groups[^1].Start) == glyph)
                {
                    groups[^1] = (groups[^1].Start, code, groups[^1].Glyph);
                }
                else
                {
                    groups.Add((code, code, glyph));
                }
            }

            byte[] table = new byte[16 + (12 * groups.Count)];
            Put16(table, 0, 12);
            BinaryPrimitives.WriteUInt32BigEndian(table.AsSpan(4), (uint)table.Length);
            BinaryPrimitives.WriteUInt32BigEndian(table.AsSpan(12), (uint)groups.Count);
            for (int i = 0; i < groups.Count; i++)
            {
                Span<byte> group = table.AsSpan(16 + (12 * i));
                BinaryPrimitives.WriteUInt32BigEndian(group, (uint)groups[i].Start);
                BinaryPrimitives.WriteUInt32BigEndian(group.Slice(4), (uint)groups[i].End);
                BinaryPrimitives.WriteUInt32BigEndian(group.Slice(8), (uint)groups[i].Glyph);
            }

            return table;
        }

        private byte[] Format14(SubsetGlyphMap map)
        {
            var output = new SubsetNode();
            var records = new List<(int Selector, SubsetNode? Defaults, SubsetNode? Glyphs)>();
            foreach ((int selector, (SortedSet<int> defaults, SortedDictionary<int, ushort> glyphs)) in _variations)
            {
                SubsetNode? defaultTable = null;
                if (defaults.Count > 0)
                {
                    var ranges = new List<(int Start, int Additional)>();
                    foreach (int codePoint in defaults)
                    {
                        if (ranges.Count > 0 && ranges[^1].Start + ranges[^1].Additional + 1 == codePoint && ranges[^1].Additional < byte.MaxValue)
                        {
                            ranges[^1] = (ranges[^1].Start, ranges[^1].Additional + 1);
                        }
                        else
                        {
                            ranges.Add((codePoint, 0));
                        }
                    }

                    defaultTable = new SubsetNode().U32((uint)ranges.Count);
                    foreach ((int start, int additional) in ranges)
                    {
                        defaultTable.U24(start).U8(additional);
                    }
                }

                SubsetNode? glyphTable = null;
                if (glyphs.Count > 0)
                {
                    glyphTable = new SubsetNode().U32((uint)glyphs.Count);
                    foreach ((int codePoint, ushort glyph) in glyphs)
                    {
                        glyphTable.U24(codePoint).U16(Map(map, glyph));
                    }
                }

                records.Add((selector, defaultTable, glyphTable));
            }

            // Header: format, length (patched below) and the selector records, each with two 32-bit offsets from the subtable start.
            output.U16(14).U32(0).U32((uint)records.Count);
            foreach ((int selector, SubsetNode? defaults, SubsetNode? glyphs) in records)
            {
                output.U24(selector).Offset32(defaults).Offset32(glyphs);
            }

            SubsetPacker.TryPack(output, out byte[] packed);
            BinaryPrimitives.WriteUInt32BigEndian(packed.AsSpan(2), (uint)packed.Length);
            return packed;
        }

        private (SortedSet<int> Defaults, SortedDictionary<int, ushort> Glyphs) Variation(int selector)
        {
            if (!_variations.TryGetValue(selector, out (SortedSet<int> Defaults, SortedDictionary<int, ushort> Glyphs) entry))
            {
                entry = ([], []);
                _variations.Add(selector, entry);
            }

            return entry;
        }

        private void Extend(int code)
        {
            LowestCode = LowestCode < 0 ? code : Math.Min(LowestCode, code);
            HighestCode = Math.Max(HighestCode, code);
        }
    }
}
