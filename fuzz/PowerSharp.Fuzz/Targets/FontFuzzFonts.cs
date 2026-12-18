// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Text;

namespace PowerSharp.Fuzz.Targets;

/// <summary>
/// The seed fonts of the font table targets (T12.21.03, FR-LYT-435, TR-LYT-002): small fonts of 14 glyphs written byte by byte, with
/// TrueType or CFF outlines, a <c>cmap</c> of formats 4, 12 and 14, <c>GDEF</c>, <c>GSUB</c> and <c>GPOS</c> with every lookup type, the
/// legacy <c>kern</c> table, vertical metrics, colour tables, a collection, a CFF2 font and a bitmap-only font. Every font is below the
/// 4,096 bytes of the engine's input length, so a campaign mutates whole fonts.
/// </summary>
/// <remarks>
/// <para>
/// The glyphs: 0 <c>.notdef</c>, 1 A, 2 B, 3 C, 4 f, 5 i, 6 the ligature of f and i, 7 space, 8 a combining acute (a mark), 9 A with the
/// acute as a composite, 10 an Arabic letter beh and 11 to 13 its initial, medial and final forms. The characters are U+0041 to U+0043,
/// U+0066, U+0069, U+0020, U+0301, U+00C1 (the composite), U+0628 and U+FB01.
/// </para>
/// <para>
/// The layout lookups give a known result: <c>liga</c> turns f and i into glyph 6, <c>ccmp</c> turns glyph 9 into glyphs 1 and 8,
/// <c>init</c>, <c>medi</c> and <c>fina</c> turn the Arabic letter into glyphs 11, 12 and 13, <c>kern</c> moves B after A by -40 and C after
/// B by -30, and <c>mark</c> attaches the acute to A, B and C.
/// </para>
/// </remarks>
internal static class FontFuzzFonts
{
    /// <summary>The number of glyphs of every seed font.</summary>
    public const int GlyphCount = 14;

    /// <summary>The units per em of every seed font.</summary>
    public const int UnitsPerEm = 1000;

    private const uint TrueType = 0x00010000;
    private const uint OpenTypeCff = 0x4F54544F;

    // The advance widths of glyphs 0 to 11; glyphs 12 and 13 repeat the last one (the hmtx table has 12 long metrics).
    private static readonly int[] s_advances = [600, 700, 650, 650, 400, 300, 650, 250, 0, 700, 650, 600];

    private static readonly Lazy<byte[]> s_trueTypeFull = new(() => Assemble(TrueType, [.. TrueTypeTables(glyphNames: true), .. Layout(), .. Vertical()]));
    private static readonly Lazy<byte[]> s_trueTypeLegacyKern = new(() => Assemble(TrueType, [.. TrueTypeTables(glyphNames: false, fullCmap: false), ("kern", Kern())]));
    private static readonly Lazy<byte[]> s_trueTypeColor = new(() => Assemble(TrueType, [.. TrueTypeTables(glyphNames: false), ("COLR", Colr()), ("CPAL", Cpal())]));
    private static readonly Lazy<byte[]> s_trueTypeMinimal = new(() => Assemble(TrueType, TrueTypeTables(glyphNames: false, fullCmap: false)));
    private static readonly Lazy<byte[]> s_openTypeCff = new(() => Assemble(OpenTypeCff, [("CFF ", CffFont()), ("maxp", MaxpCff()), .. Common(glyphNames: false, cff: true), .. Layout()]));
    private static readonly Lazy<byte[]> s_openTypeCff2 = new(() => Assemble(OpenTypeCff, [("CFF2", Cff2Font()), ("maxp", MaxpCff()), .. Common(glyphNames: false, cff: true), ("GDEF", Gdef())]));
    private static readonly Lazy<byte[]> s_bitmapOnly = new(() => Assemble(TrueType, [("maxp", MaxpCff()), .. Common(glyphNames: false, cff: true), ("CBDT", Cbdt()), ("CBLC", Cblc())]));
    private static readonly Lazy<byte[]> s_collection = new(CreateCollection);

    /// <summary>Gets a TrueType font with every table: outlines, <c>cmap</c>, layout, vertical metrics and glyph names.</summary>
    public static byte[] Full => s_trueTypeFull.Value;

    /// <summary>Gets a TrueType font with the legacy <c>kern</c> table and no <c>GPOS</c>.</summary>
    public static byte[] LegacyKern => s_trueTypeLegacyKern.Value;

    /// <summary>Gets a TrueType font with <c>COLR</c> version 1 (a paint graph with a cycle) and <c>CPAL</c>.</summary>
    public static byte[] Color => s_trueTypeColor.Value;

    /// <summary>Gets a TrueType font without layout tables.</summary>
    public static byte[] Minimal => s_trueTypeMinimal.Value;

    /// <summary>Gets an OpenType font with CFF outlines and the layout tables of <see cref="Full"/>.</summary>
    public static byte[] Cff => s_openTypeCff.Value;

    /// <summary>Gets an OpenType font whose outlines are in a <c>CFF2</c> table.</summary>
    public static byte[] Cff2 => s_openTypeCff2.Value;

    /// <summary>Gets a font without outlines, only a <c>CBDT</c> table of colour bitmaps.</summary>
    public static byte[] BitmapOnly => s_bitmapOnly.Value;

    /// <summary>Gets a TrueType collection of two faces that share their outline tables.</summary>
    public static byte[] Collection => s_collection.Value;

    /// <summary>Assembles an sfnt font; the tables are sorted by tag and get checksums.</summary>
    /// <param name="version">The sfnt version.</param>
    /// <param name="tables">The tables.</param>
    /// <returns>The font.</returns>
    public static byte[] Assemble(uint version, IEnumerable<(string Tag, byte[] Data)> tables)
    {
        List<(string Tag, byte[] Data)> sorted = [.. tables];
        sorted.Sort(static (a, b) => string.CompareOrdinal(a.Tag, b.Tag));
        byte[] font = FontContainers.Sfnt(sorted);
        BinaryPrimitives.WriteUInt32BigEndian(font, version);
        return font;
    }

    /// <summary>Gets the tables of <see cref="Full"/> that a layout table input replaces: the outline, metric and mapping tables.</summary>
    /// <returns>The tables without <c>GDEF</c>, <c>GSUB</c>, <c>GPOS</c> and <c>kern</c>.</returns>
    public static List<(string Tag, byte[] Data)> Base()
    {
        return [.. TrueTypeTables(glyphNames: true), .. Vertical()];
    }

    /// <summary>Writes the <c>GSUB</c> table of <see cref="Full"/>.</summary>
    /// <returns>The table.</returns>
    public static byte[] Gsub()
    {
        return LayoutTable(
            [("calt", [5]), ("ccmp", [4]), ("dlig", [10]), ("fina", [2]), ("init", [0]), ("isol", [11]), ("liga", [3]), ("medi", [1]), ("rclt", [8]), ("salt", [7]), ("vert", [9])],
            [
                Lookup(1, 0, Single2([10], [11])),
                Lookup(1, 0, Single2([10], [12])),
                Lookup(1, 0, Single1([10], 3)),
                Lookup(4, 0x0008, Ligature(4, 5, 6)),
                Lookup(2, 0, Multiple(9, [1, 8])),
                Lookup(6, 0x0010, 0, ChainContext3([], [[1], [2]], [[3]], [(0, 6)])),
                Lookup(1, 0, Single1([1], 2)),
                Lookup(3, 0, Alternate(1, [2, 3])),
                Lookup(8, 0, ReverseChain([], [[3]], [2], [1])),
                Lookup(7, 0, Extension(1, Single1([2], 1))),
                Lookup(5, 0, Context3([[1], [2]], [(1, 6)])),
                Lookup(1, 0, Single2([10], [10])),
            ]);
    }

    /// <summary>Writes the <c>GPOS</c> table of <see cref="Full"/>.</summary>
    /// <returns>The table.</returns>
    public static byte[] Gpos()
    {
        return LayoutTable(
            [("curs", [3]), ("kern", [0, 1, 4, 5]), ("mark", [2, 6])],
            [
                Lookup(2, 0, PairGlyphs(1, 2, -40)),
                Lookup(2, 0, PairClasses()),
                Lookup(4, 0, MarkToBase()),
                Lookup(3, 0, Cursive()),
                Lookup(1, 0, SinglePosition(7, -50)),
                Lookup(8, 0, ChainContext3([], [[1], [2]], [], [(0, 4)])),
                Lookup(5, 0, MarkToLigature()),
            ]);
    }

    /// <summary>Writes the <c>GDEF</c> table of <see cref="Full"/>: glyph classes, attach points, ligature carets, mark attachment classes and mark glyph sets.</summary>
    /// <returns>The table.</returns>
    public static byte[] Gdef()
    {
        FontBytes w = new();
        w.U16(1, 2);
        int classDef = w.Offset16();
        int attachList = w.Offset16();
        int ligCaretList = w.Offset16();
        int markAttachClassDef = w.Offset16();
        int markGlyphSets = w.Offset16();

        w.Here16(classDef, 0);
        _ = w.ClassDef2((1, 5, 1), (6, 6, 2), (7, 7, 1), (8, 8, 3), (9, 13, 1));

        w.Here16(attachList, 0);
        int attach = w.Position;
        int attachCoverage = w.Offset16();
        w.U16(1);
        int attachPoint = w.Offset16();
        w.Here16(attachPoint, attach);
        w.U16(1, 2);
        w.Here16(attachCoverage, attach);
        _ = w.Coverage1(1);

        w.Here16(ligCaretList, 0);
        int ligCarets = w.Position;
        int ligCoverage = w.Offset16();
        w.U16(1);
        int ligGlyph = w.Offset16();
        w.Here16(ligGlyph, ligCarets);
        int ligGlyphStart = w.Position;
        w.U16(1);
        int caret = w.Offset16();
        w.Here16(caret, ligGlyphStart);
        w.U16(1, 300);
        w.Here16(ligCoverage, ligCarets);
        _ = w.Coverage1(6);

        w.Here16(markAttachClassDef, 0);
        _ = w.ClassDef2((8, 8, 1));

        w.Here16(markGlyphSets, 0);
        int sets = w.Position;
        w.U16(1, 1);
        int setOffset = w.Offset32();
        w.Here32(setOffset, sets);
        _ = w.Coverage1(8);
        return w.ToArray();
    }

    /// <summary>Writes the legacy <c>kern</c> table: one horizontal subtable of format 0 with two pairs.</summary>
    /// <returns>The table.</returns>
    public static byte[] Kern()
    {
        FontBytes w = new();
        w.U16(0, 1);
        w.U16(0, 14 + (6 * 2), 1, 2, 12, 1, 0);
        w.U16(1, 2, -50);
        w.U16(2, 3, -30);
        return w.ToArray();
    }

    // The tables with the outlines of the TrueType fonts: glyf, loca, and the maxp that counts them.
    private static List<(string, byte[])> Outlined()
    {
        List<byte[]> glyphs =
        [
            [],
            Glyph((100, 0, true), (300, 700, true), (500, 0, true)),
            Glyph((100, 0, true), (100, 700, true), (300, 800, false), (500, 700, true), (500, 0, true)),
            Glyph((50, 0, true), (50, 600, true), (550, 600, true), (550, 0, true)),
            Glyph((50, 0, true), (50, 650, true), (250, 700, false), (250, 0, true)),
            Glyph((50, 0, true), (50, 500, true), (150, 500, true), (150, 0, true)),
            Glyph((50, 0, true), (50, 700, true), (350, 700, true), (350, 0, true)),
            [],
            Glyph((0, 0, true), (80, 150, true), (160, 0, true)),
            Composite((1, 0, 0), (8, 250, 700)),
            Glyph((50, 0, true), (50, 400, true), (500, 400, true), (500, 0, true)),
            Glyph((50, 0, true), (50, 500, true), (400, 500, true), (400, 0, true)),
            Glyph((50, 0, true), (50, 450, true), (450, 450, true), (450, 0, true)),
            Glyph((50, 0, true), (50, 300, true), (550, 300, true), (550, 0, true)),
        ];
        FontBytes glyf = new();
        FontBytes loca = new();
        foreach (byte[] glyph in glyphs)
        {
            loca.U32((uint)glyf.Position);
            glyf.Bytes(glyph);
        }

        loca.U32((uint)glyf.Position);
        return [("glyf", glyf.ToArray()), ("loca", loca.ToArray())];
    }

    // The tables of the TrueType fonts without layout: the outlines, maxp, and the tables that every seed font has.
    private static List<(string, byte[])> TrueTypeTables(bool glyphNames, bool fullCmap = true)
    {
        return [.. Outlined(), ("maxp", Maxp()), .. Common(glyphNames, fullCmap: fullCmap)];
    }

    private static byte[] Maxp()
    {
        return new FontBytes().U32(0x00010000).U16(GlyphCount, 5, 2, 10, 2, 2, 0, 0, 0, 0, 0, 0, 2, 1).ToArray();
    }

    private static byte[] MaxpCff()
    {
        return new FontBytes().U32(0x00005000).U16(GlyphCount).ToArray();
    }

    // A simple glyph: one contour, 16-bit coordinate deltas, no instructions. Points are x, y, on-curve.
    private static byte[] Glyph(params (int X, int Y, bool On)[] points)
    {
        FontBytes w = new();
        w.U16(1, points.Min(static p => p.X), points.Min(static p => p.Y), points.Max(static p => p.X), points.Max(static p => p.Y), points.Length - 1, 0);
        foreach ((int _, int _, bool on) in points)
        {
            w.U8(on ? 1 : 0);
        }

        int previous = 0;
        foreach ((int x, int _, bool _) in points)
        {
            w.U16(x - previous);
            previous = x;
        }

        previous = 0;
        foreach ((int _, int y, bool _) in points)
        {
            w.U16(y - previous);
            previous = y;
        }

        return w.Align(4).ToArray();
    }

    // A composite glyph of components given as glyph, dx, dy; the points of the bounding box are those of the first component.
    private static byte[] Composite(params (int Glyph, int Dx, int Dy)[] components)
    {
        FontBytes w = new();
        w.U16(-1, 0, 0, 800, 800);
        for (int i = 0; i < components.Length; i++)
        {
            // ARG_1_AND_2_ARE_WORDS | ARGS_ARE_XY_VALUES, and MORE_COMPONENTS for every component but the last.
            w.U16(i < components.Length - 1 ? 0x0023 : 0x0003, components[i].Glyph, components[i].Dx, components[i].Dy);
        }

        return w.Align(4).ToArray();
    }

    // The tables that every seed font has: head, hhea, hmtx, cmap, name, OS/2 and post.
    private static List<(string, byte[])> Common(bool glyphNames, bool cff = false, bool fullCmap = true)
    {
        FontBytes head = new();
        head.U32(0x00010000).U32(0x00010000).U32(0).U32(0x5F0F3CF5).U16(0x000B, UnitsPerEm);
        head.U32(0).U32(0).U32(0).U32(0).U16(0, -200, 800, 800, 0, 8, 2, cff ? 0 : 1, 0);

        FontBytes hhea = new();
        hhea.U32(0x00010000).U16(800, -200, 0, 700, 0, 0, 800, 1, 0, 0, 0, 0, 0, 0, 0, s_advances.Length);

        FontBytes hmtx = new();
        foreach (int advance in s_advances)
        {
            hmtx.U16(advance, 50);
        }

        hmtx.U16(50, 50);

        List<(string, byte[])> tables =
        [
            ("head", head.ToArray()),
            ("hhea", hhea.ToArray()),
            ("hmtx", hmtx.ToArray()),
            ("cmap", Cmap(fullCmap)),
            ("name", Name()),
            ("OS/2", Os2()),
            ("post", Post(glyphNames)),
        ];
        return tables;
    }

    private static byte[] Os2()
    {
        FontBytes w = new();
        w.U16(3, 600, 400, 5, 0);
        w.U16(650, 600, 0, 140, 650, 600, 0, 480, 50, 258, 0);
        w.U8(2, 0, 5, 3, 0, 0, 0, 2, 0, 4);
        w.U32(1).U32(0).U32(0).U32(0);
        w.Tag("FUZZ");
        w.U16(0x0040, 0x20, 0xFFFF, 800, -200, 0, 900, 250);
        w.U32(1).U32(0);
        w.U16(500, 700, 0, 0x20, 3);
        return w.ToArray();
    }

    private static byte[] Post(bool glyphNames)
    {
        FontBytes w = new();
        if (!glyphNames)
        {
            return w.U32(0x00030000).U32(0).U16(-100, 50).U32(0).U32(0).U32(0).U32(0).U32(0).ToArray();
        }

        string[] names = ["A", "B", "C", "f", "i", "f_i", "space", "acutecomb", "Aacute", "beh", "beh.init", "beh.medi", "beh.fina"];
        w.U32(0x00020000).U32(0).U16(-100, 50).U32(0).U32(0).U32(0).U32(0).U32(0);
        w.U16(GlyphCount, 0);
        for (int i = 0; i < names.Length; i++)
        {
            w.U16(258 + i);
        }

        foreach (string name in names)
        {
            w.U8(name.Length).Bytes(Encoding.ASCII.GetBytes(name));
        }

        return w.ToArray();
    }

    private static byte[] Name()
    {
        (int Platform, int Encoding, int Language, int Id, string Text)[] records =
        [
            (1, 0, 0, 1, "FuzzSans"),
            (3, 1, 0x409, 1, "FuzzSans"),
            (3, 1, 0x409, 2, "Regular"),
            (3, 1, 0x409, 4, "FuzzSans Regular"),
            (3, 1, 0x409, 6, "FuzzSans-Regular"),
        ];
        FontBytes storage = new();
        FontBytes w = new();
        w.U16(0, records.Length, 6 + (12 * records.Length));
        foreach ((int platform, int encoding, int language, int id, string text) in records)
        {
            byte[] bytes = platform == 3 ? Encoding.BigEndianUnicode.GetBytes(text) : Encoding.ASCII.GetBytes(text);
            w.U16(platform, encoding, language, id, bytes.Length, storage.Position);
            storage.Bytes(bytes);
        }

        return w.Bytes(storage.ToArray()).ToArray();
    }

    // The cmap: Unicode variation sequences (0, 5, format 14), the BMP (3, 1, format 4) and the full range (3, 10, format 12).
    private static byte[] Cmap(bool full)
    {
        FontBytes w = new();
        w.U16(0, full ? 3 : 2);
        w.U16(0, 5);
        int variation = w.Offset32();
        w.U16(3, 1);
        int bmp = w.Offset32();
        int fullOffset = -1;
        if (full)
        {
            w.U16(3, 10);
            fullOffset = w.Offset32();
        }

        w.Here32(variation, 0);
        int uvs = w.Position;
        w.U16(14);
        int uvsLength = w.Offset32();
        w.U32(1);
        w.U24(0xFE0F);
        int defaultUvs = w.Offset32();
        int nonDefaultUvs = w.Offset32();
        w.Here32(defaultUvs, uvs);
        w.U32(1).U24(0x41).U8(0);
        w.Here32(nonDefaultUvs, uvs);
        w.U32(1).U24(0x42).U16(3);
        w.Here32(uvsLength, uvs);

        w.Here32(bmp, 0);
        (int Start, int End, int Delta, int[]? Glyphs)[] segments =
        [
            (0x20, 0x20, 7 - 0x20, null),
            (0x41, 0x43, 1 - 0x41, null),
            (0x61, 0x63, 0, [1, 2, 3]),
            (0x66, 0x66, 4 - 0x66, null),
            (0x69, 0x69, 5 - 0x69, null),
            (0xC1, 0xC1, 9 - 0xC1, null),
            (0x301, 0x301, 8 - 0x301, null),
            (0x628, 0x628, 10 - 0x628, null),
            (0xFB01, 0xFB01, 6 - 0xFB01, null),
            (0xFFFF, 0xFFFF, 1, null),
        ];
        int count = segments.Length;
        int selector = (int)Math.Log2(count);
        w.U16(4, 16 + (8 * count) + (2 * 3), 0, 2 * count, 2 << selector, selector, (2 * count) - (2 << selector));
        foreach ((int _, int end, int _, int[]? _) in segments)
        {
            w.U16(end);
        }

        w.U16(0);
        foreach ((int start, int _, int _, int[]? _) in segments)
        {
            w.U16(start);
        }

        foreach ((int _, int _, int delta, int[]? _) in segments)
        {
            w.U16(delta);
        }

        for (int i = 0; i < count; i++)
        {
            w.U16(segments[i].Glyphs is null ? 0 : (count - i) * 2);
        }

        w.U16(1, 2, 3);

        if (full)
        {
            w.Here32(fullOffset, 0);
            (int Start, int End, int Glyph)[] groups = [(0x20, 0x20, 7), (0x41, 0x43, 1), (0x61, 0x63, 1), (0x66, 0x66, 4), (0x69, 0x69, 5), (0xC1, 0xC1, 9), (0x301, 0x301, 8), (0x628, 0x628, 10), (0xFB01, 0xFB01, 6), (0x1F600, 0x1F600, 3)];
            w.U16(12, 0);
            w.U32((uint)(16 + (12 * groups.Length))).U32(0).U32((uint)groups.Length);
            foreach ((int start, int end, int glyph) in groups)
            {
                w.U32((uint)start).U32((uint)end).U32((uint)glyph);
            }
        }
        return w.ToArray();
    }

    // The vertical tables: vhea, vmtx for every glyph, and VORG with one exception.
    private static List<(string, byte[])> Vertical()
    {
        FontBytes vhea = new();
        vhea.U32(0x00011000).U16(500, -500, 0, 1000, 0, 0, 800, 0, 1, 0, 0, 0, 0, 0, 0, GlyphCount);
        FontBytes vmtx = new();
        for (int i = 0; i < GlyphCount; i++)
        {
            vmtx.U16(1000, 0);
        }

        FontBytes vorg = new();
        vorg.U16(1, 0, 800, 1, 1, 900);
        return [("VORG", vorg.ToArray()), ("vhea", vhea.ToArray()), ("vmtx", vmtx.ToArray())];
    }

    // GDEF, GSUB and GPOS.
    private static List<(string, byte[])> Layout()
    {
        return [("GDEF", Gdef()), ("GSUB", Gsub()), ("GPOS", Gpos())];
    }

    // A COLR table of version 1: a base glyph with two layers, the second of which paints the base glyph again (a cycle).
    private static byte[] Colr()
    {
        FontBytes w = new();
        w.U16(1, 1);
        int baseRecords = w.Offset32();
        int layerRecords = w.Offset32();
        w.U16(2);
        int baseGlyphList = w.Offset32();
        int layerList = w.Offset32();
        _ = w.Offset32();
        _ = w.Offset32();
        _ = w.Offset32();

        w.Here32(baseRecords, 0);
        w.U16(2, 0, 2);
        w.Here32(layerRecords, 0);
        w.U16(3, 0, 4, 1);

        w.Here32(baseGlyphList, 0);
        int list = w.Position;
        w.U32(1);
        w.U16(1);
        int paint = w.Offset32();
        w.Here32(paint, list);
        w.U8(1, 2).U32(0);

        w.Here32(layerList, 0);
        int layers = w.Position;
        w.U32(2);
        int first = w.Offset32();
        int second = w.Offset32();
        w.Here32(first, layers);
        w.U8(2).U16(0, 0x4000);
        w.Here32(second, layers);
        w.U8(11).U16(1);
        return w.ToArray();
    }

    private static byte[] Cpal()
    {
        FontBytes w = new();
        w.U16(0, 2, 1, 2).U32(14).U16(0);
        w.U8(0, 0, 255, 255, 255, 0, 0, 255);
        return w.ToArray();
    }

    // A CBLC table with no strikes and a CBDT table of its version: enough for a face of bitmaps.
    private static byte[] Cblc()
    {
        return new FontBytes().U16(3, 0).U32(0).ToArray();
    }

    private static byte[] Cbdt()
    {
        return new FontBytes().U16(3, 0).ToArray();
    }

    // The CFF font of the OpenType seed: the 14 glyphs as Type 2 charstrings, with local and global subroutines.
    private static byte[] CffFont()
    {
        CffSeedBuilder builder = new();
        builder.Strings.AddRange(["f_i", "acutecomb", "Aacute", "beh", "beh.init", "beh.medi", "beh.fina"]);
        string[] programs =
        [
            "endchar",
            "50 100 0 rmoveto 200 700 rlineto 200 -700 rlineto endchar",
            "0 20 hstemhm 10 20 vstemhm hintmask 0xC0 100 0 rmoveto 300 hlineto 600 vlineto -300 hlineto endchar",
            "100 0 rmoveto 100 200 100 100 100 -100 rrcurveto -300 hlineto endchar",
            "-107 callsubr 100 hlineto endchar",
            "-107 callgsubr endchar",
            "0 0 rmoveto 50 0 50 50 50 0 50 0 50 -50 50 0 50 flex 100 vlineto endchar",
            "-100 endchar",
            "300 500 rmoveto 10 20 add 30 10 sub mul 100 div 40 hlineto 60 vlineto -40 hlineto endchar",
            "0 0 rmoveto 100 hlineto 100 vlineto -100 hlineto endchar",
            "0 0 rmoveto 10 20 1 2 3 4 5 6 rlinecurve endchar",
            "0 0 rmoveto 50 100 100 100 hhcurveto 50 vlineto endchar",
            "0 0 rmoveto 50 100 100 100 vvcurveto endchar",
            "0 0 rmoveto 10 20 30 40 50 60 70 80 rcurveline endchar",
        ];
        foreach (string program in programs)
        {
            builder.Glyphs.Add(Type2.Compile(program));
        }

        builder.LocalSubrs.Add(Type2.Compile("50 0 rmoveto 400 vlineto return"));
        builder.GlobalSubrs.Add(Type2.Compile("30 0 rmoveto 100 hlineto 100 vlineto -100 hlineto return"));
        builder.Charset = CffSeedBuilder.Charset1((34, 2), (71, 0), (74, 0), (391, 0), (1, 0), (392, 1), (394, 3));
        builder.Encoding = CffSeedBuilder.Encoding0(65, 66, 67, 102, 105);
        return builder.Build();
    }

    // A CFF2 table (OpenType 1.9 section "CFF2"): the header, a Top DICT with CharStrings and FDArray, and the INDEXes with 32-bit counts.
    private static byte[] Cff2Font()
    {
        FontBytes w = new();
        w.U8(2, 0, 5);
        int topLength = w.Offset16();
        int top = w.Position;
        int charStrings = w.Position;
        w.U8(29).U32(0).U8(17);
        int fdArray = w.Position;
        w.U8(29).U32(0).U8(12, 36);
        w.Set16(topLength, w.Position - top);
        w.U32(0);

        byte[] glyph1 = Type2.Compile("100 0 rmoveto 300 hlineto 300 vlineto -300 hlineto");
        byte[] glyph2 = Type2.Compile("0 0 rmoveto 100 200 100 100 100 -100 rrcurveto");
        int charStringsAt = w.Position;
        w.U32(2).U8(1, 1, 1 + glyph1.Length, 1 + glyph1.Length + glyph2.Length).Bytes(glyph1).Bytes(glyph2);

        int fdArrayAt = w.Position;
        byte[] fontDict = [139, 139, 18];
        w.U32(1).U8(1, 1, 1 + fontDict.Length).Bytes(fontDict);

        byte[] bytes = w.ToArray();
        WriteOffset(bytes, charStrings + 1, charStringsAt);
        WriteOffset(bytes, fdArray + 1, fdArrayAt);
        return bytes;
    }

    private static void WriteOffset(byte[] bytes, int at, int value)
    {
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(at), value);
    }

    // A collection of two faces: the second has its own name table and OS/2 and shares the others with the first.
    private static byte[] CreateCollection()
    {
        List<(string Tag, byte[] Data)> first = [.. TrueTypeTables(glyphNames: false, fullCmap: false)];
        List<(string Tag, byte[] Data)> second = [.. first];
        int name = second.FindIndex(static t => t.Tag == "name");
        int os2 = second.FindIndex(static t => t.Tag == "OS/2");
        byte[] otherName = (byte[])second[name].Data.Clone();
        otherName[^1] ^= 0x20;
        byte[] otherOs2 = (byte[])second[os2].Data.Clone();
        otherOs2[4] = 0x02;
        otherOs2[5] = 0xBC;
        second[name] = ("name", otherName);
        second[os2] = ("OS/2", otherOs2);
        return WriteCollection([first, second]);
    }

    // A TrueType collection, version 1.0. Tables that two faces share as the same array are stored once.
    private static byte[] WriteCollection(IReadOnlyList<List<(string Tag, byte[] Data)>> faces)
    {
        int position = 12 + (4 * faces.Count);
        List<int> directories = [];
        foreach (List<(string Tag, byte[] Data)> face in faces)
        {
            directories.Add(position);
            position += 12 + (16 * face.Count);
        }

        Dictionary<byte[], int> offsets = new(ReferenceEqualityComparer.Instance);
        FontBytes data = new();
        foreach (List<(string Tag, byte[] Data)> face in faces)
        {
            foreach ((string _, byte[] table) in face)
            {
                if (!offsets.ContainsKey(table))
                {
                    offsets[table] = position + data.Position;
                    data.Bytes(table).Align(4);
                }
            }
        }

        FontBytes w = new();
        w.Tag("ttcf").U16(1, 0).U32((uint)faces.Count);
        foreach (int directory in directories)
        {
            w.U32((uint)directory);
        }

        foreach (List<(string Tag, byte[] Data)> face in faces)
        {
            List<(string Tag, byte[] Data)> sorted = [.. face];
            sorted.Sort(static (a, b) => string.CompareOrdinal(a.Tag, b.Tag));
            int searchRange = 16 << (int)Math.Log2(sorted.Count);
            w.U32(TrueType).U16(sorted.Count, searchRange, (int)Math.Log2(sorted.Count), (16 * sorted.Count) - searchRange);
            foreach ((string tag, byte[] table) in sorted)
            {
                w.Tag(tag).U32(Checksum(table)).U32((uint)offsets[table]).U32((uint)table.Length);
            }
        }

        return w.Bytes(data.ToArray()).ToArray();
    }

    private static uint Checksum(ReadOnlySpan<byte> data)
    {
        uint sum = 0;
        Span<byte> word = stackalloc byte[4];
        for (int i = 0; i < data.Length; i += 4)
        {
            word.Clear();
            data.Slice(i, Math.Min(4, data.Length - i)).CopyTo(word);
            sum = unchecked(sum + BinaryPrimitives.ReadUInt32BigEndian(word));
        }

        return sum;
    }

    // ------------------------------------------------------------------ OpenType layout

    // Writes a GSUB or GPOS table: a script list with DFLT, arab and latn (with the language TRK), one feature per entry that refers to its lookups, and the lookups.
    private static byte[] LayoutTable(IReadOnlyList<(string Tag, int[] Lookups)> features, IReadOnlyList<Action<FontBytes, int>> lookups)
    {
        FontBytes w = new();
        w.U16(1, 0);
        int scriptListField = w.Offset16();
        int featureListField = w.Offset16();
        int lookupListField = w.Offset16();
        int[] all = [.. Enumerable.Range(0, features.Count)];

        w.Here16(scriptListField, 0);
        int scriptList = w.Position;
        w.U16(3);
        w.Tag("DFLT");
        int dflt = w.Offset16();
        w.Tag("arab");
        int arab = w.Offset16();
        w.Tag("latn");
        int latn = w.Offset16();
        foreach (int field in new[] { dflt, arab })
        {
            w.Here16(field, scriptList);
            int script = w.Position;
            int defaultLangSys = w.Offset16();
            w.U16(0);
            w.Here16(defaultLangSys, script);
            w.U16(0, 0xFFFF, all.Length).U16(all);
        }

        w.Here16(latn, scriptList);
        int latnScript = w.Position;
        int latnDefault = w.Offset16();
        w.U16(1);
        w.Tag("TRK ");
        int trk = w.Offset16();
        w.Here16(latnDefault, latnScript);
        w.U16(0, 0xFFFF, all.Length).U16(all);
        w.Here16(trk, latnScript);
        w.U16(0, 0, all.Length).U16(all);

        w.Here16(featureListField, 0);
        int featureList = w.Position;
        w.U16(features.Count);
        List<int> featureFields = [];
        foreach ((string tag, int[] _) in features)
        {
            w.Tag(tag);
            featureFields.Add(w.Offset16());
        }

        for (int i = 0; i < features.Count; i++)
        {
            w.Here16(featureFields[i], featureList);
            w.U16(0, features[i].Lookups.Length).U16(features[i].Lookups);
        }

        w.Here16(lookupListField, 0);
        int lookupList = w.Position;
        w.U16(lookups.Count);
        List<int> lookupFields = [];
        for (int i = 0; i < lookups.Count; i++)
        {
            lookupFields.Add(w.Offset16());
        }

        for (int i = 0; i < lookups.Count; i++)
        {
            w.Here16(lookupFields[i], lookupList);
            lookups[i](w, w.Position);
        }

        return w.ToArray();
    }

    // A lookup with its subtables; markFilteringSet is written when flag 0x0010 is set.
    private static Action<FontBytes, int> Lookup(int type, int flags, params Action<FontBytes>[] subtables)
    {
        return Lookup(type, flags, -1, subtables);
    }

    private static Action<FontBytes, int> Lookup(int type, int flags, int markFilteringSet, params Action<FontBytes>[] subtables)
    {
        return (w, lookup) =>
        {
            w.U16(type, flags, subtables.Length);
            List<int> fields = [];
            for (int i = 0; i < subtables.Length; i++)
            {
                fields.Add(w.Offset16());
            }

            if (markFilteringSet >= 0)
            {
                w.U16(markFilteringSet);
            }

            for (int i = 0; i < subtables.Length; i++)
            {
                w.Here16(fields[i], lookup);
                subtables[i](w);
            }
        };
    }

    private static Action<FontBytes> Extension(int extensionType, Action<FontBytes> target)
    {
        return w =>
        {
            int extension = w.Position;
            w.U16(1, extensionType);
            int field = w.Offset32();
            w.Here32(field, extension);
            target(w);
        };
    }

    // GSUB lookup type 1, format 1: a delta for every glyph of the coverage.
    private static Action<FontBytes> Single1(int[] glyphs, int delta)
    {
        return w =>
        {
            int start = w.Position;
            w.U16(1);
            int coverage = w.Offset16();
            w.U16(delta);
            w.Here16(coverage, start);
            _ = w.Coverage1(glyphs);
        };
    }

    // Type 1, format 2: one substitute per glyph of the coverage.
    private static Action<FontBytes> Single2(int[] glyphs, int[] substitutes)
    {
        return w =>
        {
            int start = w.Position;
            w.U16(2);
            int coverage = w.Offset16();
            w.U16(substitutes.Length).U16(substitutes);
            w.Here16(coverage, start);
            _ = w.Coverage1(glyphs);
        };
    }

    // Type 2: one glyph becomes a sequence.
    private static Action<FontBytes> Multiple(int glyph, int[] sequence)
    {
        return w =>
        {
            int start = w.Position;
            w.U16(1);
            int coverage = w.Offset16();
            w.U16(1);
            int sequenceField = w.Offset16();
            w.Here16(sequenceField, start);
            w.U16(sequence.Length).U16(sequence);
            w.Here16(coverage, start);
            _ = w.Coverage1(glyph);
        };
    }

    // Type 3: one glyph has alternates.
    private static Action<FontBytes> Alternate(int glyph, int[] alternates)
    {
        return w =>
        {
            int start = w.Position;
            w.U16(1);
            int coverage = w.Offset16();
            w.U16(1);
            int set = w.Offset16();
            w.Here16(set, start);
            w.U16(alternates.Length).U16(alternates);
            w.Here16(coverage, start);
            _ = w.Coverage1(glyph);
        };
    }

    // Type 4: the glyph followed by the second glyph is replaced by the ligature.
    private static Action<FontBytes> Ligature(int first, int second, int ligature)
    {
        return w =>
        {
            int start = w.Position;
            w.U16(1);
            int coverage = w.Offset16();
            w.U16(1);
            int set = w.Offset16();
            w.Here16(set, start);
            int setStart = w.Position;
            w.U16(1);
            int ligatureField = w.Offset16();
            w.Here16(ligatureField, setStart);
            w.U16(ligature, 2, second);
            w.Here16(coverage, start);
            _ = w.Coverage1(first);
        };
    }

    // Type 5, format 3: a context of coverages; the records name the lookups to apply.
    private static Action<FontBytes> Context3(int[][] input, (int Index, int Lookup)[] records)
    {
        return w =>
        {
            int start = w.Position;
            w.U16(3, input.Length, records.Length);
            List<int> fields = [];
            for (int i = 0; i < input.Length; i++)
            {
                fields.Add(w.Offset16());
            }

            foreach ((int index, int lookup) in records)
            {
                w.U16(index, lookup);
            }

            for (int i = 0; i < input.Length; i++)
            {
                w.Here16(fields[i], start);
                _ = w.Coverage1(input[i]);
            }
        };
    }

    // Type 6 (GSUB) and type 8 (GPOS), format 3: backtrack, input and lookahead coverages.
    private static Action<FontBytes> ChainContext3(int[][] backtrack, int[][] input, int[][] lookahead, (int Index, int Lookup)[] records)
    {
        return w =>
        {
            int start = w.Position;
            w.U16(3, backtrack.Length);
            List<(int Field, int[] Glyphs)> coverages = [];
            foreach (int[] glyphs in backtrack)
            {
                coverages.Add((w.Offset16(), glyphs));
            }

            w.U16(input.Length);
            foreach (int[] glyphs in input)
            {
                coverages.Add((w.Offset16(), glyphs));
            }

            w.U16(lookahead.Length);
            foreach (int[] glyphs in lookahead)
            {
                coverages.Add((w.Offset16(), glyphs));
            }

            w.U16(records.Length);
            foreach ((int index, int lookup) in records)
            {
                w.U16(index, lookup);
            }

            foreach ((int field, int[] glyphs) in coverages)
            {
                w.Here16(field, start);
                _ = w.Coverage1(glyphs);
            }
        };
    }

    // Type 8 of GSUB: reverse chaining single substitution.
    private static Action<FontBytes> ReverseChain(int[][] backtrack, int[][] lookahead, int[] glyphs, int[] substitutes)
    {
        return w =>
        {
            int start = w.Position;
            w.U16(1);
            int coverage = w.Offset16();
            w.U16(backtrack.Length);
            List<(int Field, int[] Glyphs)> coverages = [];
            foreach (int[] set in backtrack)
            {
                coverages.Add((w.Offset16(), set));
            }

            w.U16(lookahead.Length);
            foreach (int[] set in lookahead)
            {
                coverages.Add((w.Offset16(), set));
            }

            w.U16(substitutes.Length).U16(substitutes);
            w.Here16(coverage, start);
            _ = w.Coverage1(glyphs);
            foreach ((int field, int[] set) in coverages)
            {
                w.Here16(field, start);
                _ = w.Coverage1(set);
            }
        };
    }

    // GPOS type 1, format 1: an x advance for every glyph of the coverage.
    private static Action<FontBytes> SinglePosition(int glyph, int advance)
    {
        return w =>
        {
            int start = w.Position;
            w.U16(1);
            int coverage = w.Offset16();
            w.U16(0x0004, advance);
            w.Here16(coverage, start);
            _ = w.Coverage1(glyph);
        };
    }

    // Type 2, format 1: the pair of two glyphs.
    private static Action<FontBytes> PairGlyphs(int first, int second, int advance)
    {
        return w =>
        {
            int start = w.Position;
            w.U16(1);
            int coverage = w.Offset16();
            w.U16(0x0004, 0, 1);
            int set = w.Offset16();
            w.Here16(set, start);
            w.U16(1, second, advance);
            w.Here16(coverage, start);
            _ = w.Coverage1(first);
        };
    }

    // Type 2, format 2: pairs by class. B and C (class 1 of the first glyph) kern by -30 with A (class 1 of the second glyph).
    private static Action<FontBytes> PairClasses()
    {
        return w =>
        {
            int start = w.Position;
            w.U16(2);
            int coverage = w.Offset16();
            w.U16(0x0004, 0);
            int classDef1 = w.Offset16();
            int classDef2 = w.Offset16();
            w.U16(2, 2);
            w.U16(0, 0, 0, -30);
            w.Here16(coverage, start);
            _ = w.Coverage1(2, 3);
            w.Here16(classDef1, start);
            _ = w.ClassDef2((2, 3, 1));
            w.Here16(classDef2, start);
            _ = w.ClassDef2((1, 1, 1));
        };
    }

    // Writes an anchor of format 1 and returns its position.
    private static int Anchor(FontBytes w, int x, int y)
    {
        int at = w.Position;
        w.U16(1, x, y);
        return at;
    }

    // Type 4: the acute attaches to the top of A, B and C.
    private static Action<FontBytes> MarkToBase()
    {
        return w =>
        {
            int start = w.Position;
            w.U16(1);
            int markCoverage = w.Offset16();
            int baseCoverage = w.Offset16();
            w.U16(1);
            int markArray = w.Offset16();
            int baseArray = w.Offset16();

            w.Here16(markCoverage, start);
            _ = w.Coverage1(8);
            w.Here16(baseCoverage, start);
            _ = w.Coverage1(1, 2, 3);

            w.Here16(markArray, start);
            int marks = w.Position;
            w.U16(1, 0);
            int markAnchor = w.Offset16();
            w.Here16(markAnchor, marks);
            _ = Anchor(w, 80, 0);

            w.Here16(baseArray, start);
            int bases = w.Position;
            w.U16(3);
            int[] anchors = [w.Offset16(), w.Offset16(), w.Offset16()];
            int[] xs = [300, 300, 300];
            for (int i = 0; i < anchors.Length; i++)
            {
                w.Here16(anchors[i], bases);
                _ = Anchor(w, xs[i], 700 + (50 * i));
            }
        };
    }

    // Type 5: the acute attaches to the second component of the f-i ligature.
    private static Action<FontBytes> MarkToLigature()
    {
        return w =>
        {
            int start = w.Position;
            w.U16(1);
            int markCoverage = w.Offset16();
            int ligatureCoverage = w.Offset16();
            w.U16(1);
            int markArray = w.Offset16();
            int ligatureArray = w.Offset16();

            w.Here16(markCoverage, start);
            _ = w.Coverage1(8);
            w.Here16(ligatureCoverage, start);
            _ = w.Coverage1(6);

            w.Here16(markArray, start);
            int marks = w.Position;
            w.U16(1, 0);
            int markAnchor = w.Offset16();
            w.Here16(markAnchor, marks);
            _ = Anchor(w, 80, 0);

            w.Here16(ligatureArray, start);
            int ligatures = w.Position;
            w.U16(1);
            int attach = w.Offset16();
            w.Here16(attach, ligatures);
            int attachStart = w.Position;
            w.U16(2);
            int first = w.Offset16();
            int second = w.Offset16();
            w.Here16(first, attachStart);
            _ = Anchor(w, 100, 700);
            w.Here16(second, attachStart);
            _ = Anchor(w, 450, 700);
        };
    }

    // Type 3: the four Arabic forms join: each has an entry and an exit anchor.
    private static Action<FontBytes> Cursive()
    {
        return w =>
        {
            int start = w.Position;
            w.U16(1);
            int coverage = w.Offset16();
            w.U16(4);
            List<(int Entry, int Exit)> records = [];
            for (int i = 0; i < 4; i++)
            {
                records.Add((w.Offset16(), w.Offset16()));
            }

            w.Here16(coverage, start);
            _ = w.Coverage1(10, 11, 12, 13);
            for (int i = 0; i < records.Count; i++)
            {
                w.Here16(records[i].Entry, start);
                _ = Anchor(w, 0, 100 * i);
                w.Here16(records[i].Exit, start);
                _ = Anchor(w, 600, 100 * i);
            }
        };
    }
}
