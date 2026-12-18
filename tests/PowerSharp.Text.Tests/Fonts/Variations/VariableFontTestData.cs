// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Text.Tests.Fonts.OpenType;

namespace PowerSharp.Text.Tests.Fonts.Variations;

/// <summary>One tuple variation of a glyph for <see cref="VariableFontTestData.GlyphVariationData"/>.</summary>
/// <param name="Peak">The embedded peak tuple in <c>F2DOT14</c> units, or <see langword="null"/> to use the shared tuple <paramref name="SharedIndex"/>.</param>
/// <param name="SharedIndex">The index of the shared peak tuple when <paramref name="Peak"/> is <see langword="null"/>.</param>
/// <param name="Start">The start tuple of an intermediate region, or <see langword="null"/>.</param>
/// <param name="End">The end tuple of an intermediate region, or <see langword="null"/>.</param>
/// <param name="Points">The private point numbers; <see langword="null"/> to use the shared point numbers, empty for "every point".</param>
/// <param name="X">The x deltas, one per point listed (or per point of the glyph for "every point").</param>
/// <param name="Y">The y deltas.</param>
internal sealed record TupleSpec(int[]? Peak, int SharedIndex, int[]? Start, int[]? End, int[]? Points, int[] X, int[] Y);

/// <summary>
/// Writes the variation tables of a variable TrueType font byte by byte (<c>fvar</c>, <c>gvar</c>, <c>HVAR</c>/<c>VVAR</c>, <c>MVAR</c>,
/// item variation stores and delta-set index maps) and assembles a face around them, for T12.15.02 and T12.15.03. No variable font is in
/// the bundled font set, so the tests build their own and compute the expected values by hand.
/// </summary>
internal static class VariableFontTestData
{
    /// <summary>The <c>F2DOT14</c> value of 1.0.</summary>
    public const int One = 16384;

    /// <summary>The <c>F2DOT14</c> value of 0.5.</summary>
    public const int OneHalf = 8192;

    /// <summary>The advance widths of the five test glyphs in <c>hmtx</c>.</summary>
    public static readonly int[] Advances = [500, 900, 1000, 1100, 300];

    /// <summary>The left side bearings of the five test glyphs in <c>hmtx</c>.</summary>
    public static readonly int[] SideBearings = [0, 0, 10, 0, 0];

    /// <summary>The contours of glyph 1: a square, a three-point contour for interpolation, and two triangles.</summary>
    public static readonly (int X, int Y)[][] Glyph1Contours =
    [
        [(0, 0), (0, 100), (100, 100), (100, 0)],
        [(200, 0), (300, 40), (400, 100)],
        [(500, 0), (600, 0), (550, 80)],
        [(700, 0), (800, 0), (750, 80)],
    ];

    /// <summary>
    /// The test glyphs: 0 empty; 1 the simple glyph of <see cref="Glyph1Contours"/>; 2 a composite of glyph 1 at (10, 20) and glyph 1 scaled
    /// by 0.5 at the scaled offset (300, 0); 3 a composite of glyph 1 at (0, 0) and glyph 1 placed by matching its point 0 to point 2 of
    /// the first component; 4 empty, like a space.
    /// </summary>
    /// <returns>The glyph data of <c>glyf</c>.</returns>
    public static byte[][] Glyphs()
    {
        GlyfPoint[][] contours = [.. Glyph1Contours.Select(static c => GlyfTestData.On(c))];
        return
        [
            [],
            GlyfTestData.Simple(contours),
            GlyfTestData.Composite(new GlyfComponent(1, 10, 20), new GlyfComponent(1, 300, 0, Transform: [0x2000], ExtraFlags: GlyfTestData.ScaledOffset)),
            GlyfTestData.Composite(new GlyfComponent(1), new GlyfComponent(1, 2, 0, PointMatching: true)),
            [],
        ];
    }

    /// <summary>The <c>gvar</c> table of the test glyphs, with the shared tuples (wght 1) and (wght 0.5).</summary>
    /// <returns>The table.</returns>
    public static byte[] StandardGvar()
    {
        int[] t1X = [.. Enumerable.Repeat(10, 13), 0, 40, 0, 0];
        int[] t1Y = [.. Enumerable.Repeat(5, 13), 0, 0, 30, -10];
        byte[] glyph1 = GlyphVariationData(
            [],
            new TupleSpec(null, 0, null, null, null, t1X, t1Y),
            new TupleSpec([0, One], 0, null, null, [1, 3, 4, 6, 8], [-8, 4, 10, 30, 5], [6, -2, 0, 20, -5]),
            new TupleSpec(null, 1, [0, 0], [One, 0], [0], [100], [0]));
        byte[] glyph2 = GlyphVariationData(null, new TupleSpec([One, 0], 0, null, null, [1, 3], [20, 50], [10, 0]));
        byte[] glyph3 = GlyphVariationData(null, new TupleSpec([One, 0], 0, null, null, [1], [999], [999]));
        byte[] glyph4 = GlyphVariationData(null, new TupleSpec(null, 0, null, null, [1], [60], [0]));
        return Gvar(2, [[One, 0], [OneHalf, 0]], [[], glyph1, glyph2, glyph3, glyph4]);
    }

    /// <summary>Writes a <c>gvar</c> table.</summary>
    /// <param name="axisCount">The axis count of the header.</param>
    /// <param name="sharedTuples">The shared tuples.</param>
    /// <param name="glyphs">The glyph variation data of each glyph; empty for none.</param>
    /// <param name="longOffsets">Whether the offsets are 32-bit.</param>
    /// <returns>The table.</returns>
    public static byte[] Gvar(int axisCount, int[][] sharedTuples, byte[][] glyphs, bool longOffsets = true)
    {
        int offsetsLength = (glyphs.Length + 1) * (longOffsets ? 4 : 2);
        int sharedOffset = 20 + offsetsLength;
        int dataOffset = sharedOffset + (sharedTuples.Length * axisCount * 2);
        FontTableWriter writer = new FontTableWriter().U16(1).U16(0).U16(axisCount).U16(sharedTuples.Length).U32((uint)sharedOffset)
            .U16(glyphs.Length).U16(longOffsets ? 1 : 0).U32((uint)dataOffset);
        var data = new FontTableWriter();
        foreach (byte[] glyph in glyphs)
        {
            Offset(writer, data.Length, longOffsets);
            data.Bytes(glyph);
            if (data.Length % 2 != 0)
            {
                data.U8(0);
            }
        }

        Offset(writer, data.Length, longOffsets);
        foreach (int[] tuple in sharedTuples)
        {
            foreach (int value in tuple)
            {
                writer.S16(value);
            }
        }

        return writer.Bytes(data.ToArray()).ToArray();
    }

    /// <summary>Writes the glyph variation data of one glyph.</summary>
    /// <param name="sharedPoints">The shared point numbers (empty for "every point"), or <see langword="null"/> for none.</param>
    /// <param name="tuples">The tuples.</param>
    /// <returns>The data.</returns>
    public static byte[] GlyphVariationData(int[]? sharedPoints, params TupleSpec[] tuples)
    {
        var headers = new FontTableWriter();
        var serialized = new FontTableWriter();
        if (sharedPoints is not null)
        {
            serialized.Bytes(PackedPoints(sharedPoints));
        }

        foreach (TupleSpec tuple in tuples)
        {
            byte[] body = [.. tuple.Points is null ? [] : PackedPoints(tuple.Points), .. PackedDeltas(tuple.X), .. PackedDeltas(tuple.Y)];
            int index = tuple.Peak is null ? tuple.SharedIndex : 0x8000;
            index |= tuple.Start is not null ? 0x4000 : 0;
            index |= tuple.Points is not null ? 0x2000 : 0;
            headers.U16(body.Length).U16(index);
            foreach (int value in (tuple.Peak ?? []).Concat(tuple.Start ?? []).Concat(tuple.End ?? []))
            {
                headers.S16(value);
            }

            serialized.Bytes(body);
        }

        int count = tuples.Length | (sharedPoints is not null ? 0x8000 : 0);
        return new FontTableWriter().U16(count).U16(4 + headers.Length).Bytes(headers.ToArray()).Bytes(serialized.ToArray()).ToArray();
    }

    /// <summary>Packs point numbers: one run per 128 numbers, 16-bit when a difference exceeds a byte; empty for "every point".</summary>
    /// <param name="points">The point numbers, not decreasing.</param>
    /// <returns>The packed numbers.</returns>
    public static byte[] PackedPoints(int[] points)
    {
        var writer = new FontTableWriter();
        if (points.Length < 128)
        {
            writer.U8(points.Length);
        }
        else
        {
            writer.U8(0x80 | (points.Length >> 8)).U8(points.Length & 0xFF);
        }

        int last = 0;
        for (int i = 0; i < points.Length; i += 128)
        {
            int[] run = [.. points.Skip(i).Take(128)];
            int[] differences = new int[run.Length];
            for (int k = 0; k < run.Length; k++)
            {
                differences[k] = run[k] - last;
                last = run[k];
            }

            bool words = differences.Any(static d => d > 255);
            writer.U8((words ? 0x80 : 0) | (run.Length - 1));
            foreach (int difference in differences)
            {
                _ = words ? writer.U16(difference) : writer.U8(difference);
            }
        }

        return writer.ToArray();
    }

    /// <summary>Packs deltas: runs of up to 64, zero runs for all-zero chunks, 16-bit when a value exceeds a signed byte.</summary>
    /// <param name="deltas">The deltas.</param>
    /// <returns>The packed deltas.</returns>
    public static byte[] PackedDeltas(int[] deltas)
    {
        var writer = new FontTableWriter();
        for (int i = 0; i < deltas.Length; i += 64)
        {
            int[] run = [.. deltas.Skip(i).Take(64)];
            if (run.All(static d => d == 0))
            {
                writer.U8(0x80 | (run.Length - 1));
                continue;
            }

            bool words = run.Any(static d => d is < sbyte.MinValue or > sbyte.MaxValue);
            writer.U8((words ? 0x40 : 0) | (run.Length - 1));
            foreach (int delta in run)
            {
                _ = words ? writer.S16(delta) : writer.U8(delta & 0xFF);
            }
        }

        return writer.ToArray();
    }

    /// <summary>
    /// Writes an item variation store with the given regions (start, peak, end per axis) and one item variation data subtable of 8-bit or
    /// 16-bit deltas, each row with one delta per region in order.
    /// </summary>
    /// <param name="regions">The regions: for each, the (start, peak, end) of each axis.</param>
    /// <param name="rows">The rows of deltas.</param>
    /// <param name="words">Whether every delta is 16-bit.</param>
    /// <returns>The store.</returns>
    public static byte[] Store((int Start, int Peak, int End)[][] regions, int[][] rows, bool words = false)
    {
        int axisCount = regions.Length == 0 ? 0 : regions[0].Length;
        int regionListOffset = 12;
        int dataOffset = regionListOffset + 4 + (regions.Length * axisCount * 6);
        FontTableWriter writer = new FontTableWriter().U16(1).U32((uint)regionListOffset).U16(1).U32((uint)dataOffset)
            .U16(axisCount).U16(regions.Length);
        foreach ((int Start, int Peak, int End)[] region in regions)
        {
            foreach ((int start, int peak, int end) in region)
            {
                writer.S16(start).S16(peak).S16(end);
            }
        }

        writer.U16(rows.Length).U16(words ? regions.Length : 0).U16(regions.Length);
        for (int r = 0; r < regions.Length; r++)
        {
            writer.U16(r);
        }

        foreach (int[] row in rows)
        {
            foreach (int delta in row)
            {
                _ = words ? writer.S16(delta) : writer.U8(delta & 0xFF);
            }
        }

        return writer.ToArray();
    }

    /// <summary>The two regions of the metric stores: wght from 0 to 1 and wdth from 0 to 1.</summary>
    public static (int Start, int Peak, int End)[][] WeightAndWidthRegions => [[(0, One, One), (0, 0, 0)], [(0, 0, 0), (0, One, One)]];

    /// <summary>Writes a delta-set index map of format 0 with one-byte entries of four inner bits.</summary>
    /// <param name="entries">The entries: outer index in the high four bits, inner index in the low four.</param>
    /// <returns>The map.</returns>
    public static byte[] IndexMap(params int[] entries)
    {
        return new FontTableWriter().U8(0).U8(0x03).U16(entries.Length).Bytes([.. entries.Select(static e => (byte)e)]).ToArray();
    }

    /// <summary>Writes an <c>HVAR</c> or <c>VVAR</c> table: the store, then the maps in order.</summary>
    /// <param name="vertical">Whether the table is <c>VVAR</c>.</param>
    /// <param name="store">The item variation store.</param>
    /// <param name="maps">The advance, start bearing, end bearing (and for <c>VVAR</c> origin) maps; <see langword="null"/> for none.</param>
    /// <returns>The table.</returns>
    public static byte[] MetricsVariations(bool vertical, byte[] store, params byte[]?[] maps)
    {
        int headerLength = vertical ? 24 : 20;
        int mapCount = vertical ? 4 : 3;
        FontTableWriter writer = new FontTableWriter().U16(1).U16(0).U32((uint)headerLength);
        int offset = headerLength + store.Length;
        for (int i = 0; i < mapCount; i++)
        {
            byte[]? map = i < maps.Length ? maps[i] : null;
            writer.U32(map is null ? 0u : (uint)offset);
            offset += map?.Length ?? 0;
        }

        writer.Bytes(store);
        foreach (byte[]? map in maps)
        {
            if (map is not null)
            {
                writer.Bytes(map);
            }
        }

        return writer.ToArray();
    }

    /// <summary>Writes an <c>MVAR</c> table with value records in the given order.</summary>
    /// <param name="store">The item variation store.</param>
    /// <param name="records">The value records.</param>
    /// <param name="recordSize">The record size; larger than 8 pads each record.</param>
    /// <returns>The table.</returns>
    public static byte[] Mvar(byte[] store, (string Tag, int Outer, int Inner)[] records, int recordSize = 8)
    {
        int storeOffset = 12 + (records.Length * recordSize);
        FontTableWriter writer = new FontTableWriter().U16(1).U16(0).U16(0).U16(recordSize).U16(records.Length).U16(records.Length == 0 ? 0 : storeOffset);
        foreach ((string tag, int outer, int inner) in records)
        {
            writer.Tag(tag).U16(outer).U16(inner).Zeros(recordSize - 8);
        }

        return records.Length == 0 ? writer.ToArray() : writer.Bytes(store).ToArray();
    }

    /// <summary>Writes an <c>fvar</c> table with the axes wght 100 to 900 (default 400) and wdth 75 to 125 (default 100), no instances.</summary>
    /// <returns>The table.</returns>
    public static byte[] Fvar()
    {
        FontTableWriter writer = new FontTableWriter().U16(1).U16(0).U16(16).U16(2).U16(2).U16(20).U16(0).U16(10);
        writer.Tag("wght").S32(100 << 16).S32(400 << 16).S32(900 << 16).U16(0).U16(256);
        writer.Tag("wdth").S32(75 << 16).S32(100 << 16).S32(125 << 16).U16(0).U16(257);
        return writer.ToArray();
    }

    /// <summary>
    /// Assembles a variable TrueType face: the test glyphs, <c>fvar</c> and the given extra tables (such as <c>gvar</c>, <c>HVAR</c> or
    /// <c>MVAR</c>); with <paramref name="vertical"/>, <c>vhea</c> and a <c>vmtx</c> of advance height 1000 and top side bearing 50.
    /// </summary>
    /// <param name="vertical">Whether to add vertical metrics.</param>
    /// <param name="extra">The extra tables.</param>
    /// <returns>The font data.</returns>
    public static byte[] Font(bool vertical, params (string Tag, byte[] Data)[] extra)
    {
        (byte[] glyf, byte[] loca) = GlyfTestData.Tables(Glyphs());
        var hmtx = new FontTableWriter();
        var vmtx = new FontTableWriter();
        for (int i = 0; i < Advances.Length; i++)
        {
            hmtx.U16(Advances[i]).S16(SideBearings[i]);
            vmtx.U16(1000).S16(50);
        }

        List<(string Tag, byte[] Data)> tables =
        [
            ("head", TableBytes.Head(unitsPerEm: 1000, indexToLocFormat: 1, xMin: 0, yMin: 0, xMax: 1000, yMax: 1000)),
            ("hhea", TableBytes.Hhea(numberOfMetrics: Advances.Length)),
            ("maxp", TableBytes.Maxp10(Advances.Length)),
            ("hmtx", hmtx.ToArray()),
            ("cmap", TableBytes.Cmap((3, 1, TableBytes.CmapFormat4([new TableBytes.Segment('a', 'a', 1 - 'a'), new TableBytes.Segment(0xFFFF, 0xFFFF, 1)])))),
            ("loca", loca),
            ("glyf", glyf),
            ("OS/2", TableBytes.Os2(4)),
            ("post", TableBytes.PostHeader(0x00030000).ToArray()),
            ("name", Names()),
            ("fvar", Fvar()),
        ];
        if (vertical)
        {
            tables.Add(("vhea", TableBytes.Hhea(ascender: 500, descender: -500, lineGap: 0, numberOfMetrics: Advances.Length)));
            tables.Add(("vmtx", vmtx.ToArray()));
        }

        tables.AddRange(extra);
        return SfntTestFonts.Font(SfntTestFonts.TrueType, tables);
    }

    private static FontTableWriter Offset(FontTableWriter writer, int offset, bool longOffsets)
    {
        return longOffsets ? writer.U32((uint)offset) : writer.U16(offset / 2);
    }

    /// <summary>Writes the <c>name</c> table of the test faces, with the axis names of <see cref="Fvar"/> (IDs 256 and 257).</summary>
    /// <returns>The table.</returns>
    public static byte[] Names()
    {
        (int Id, string Text)[] names = [(1, "Var Test"), (2, "Regular"), (4, "Var Test"), (6, "VarTest-Regular"), (256, "Weight"), (257, "Width")];
        FontTableWriter header = new FontTableWriter().U16(0).U16(names.Length).U16(6 + (12 * names.Length));
        var storage = new FontTableWriter();
        foreach ((int id, string text) in names)
        {
            byte[] data = Encoding.BigEndianUnicode.GetBytes(text);
            header.U16(3).U16(1).U16(0x0409).U16(id).U16(data.Length).U16(storage.Length);
            storage.Bytes(data);
        }

        return header.Bytes(storage.ToArray()).ToArray();
    }
}
