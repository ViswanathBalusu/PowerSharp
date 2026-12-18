// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Text;

namespace PowerSharp.Export.Pdf.Tests.Fonts;

/// <summary>One point of a glyph contour of <see cref="SyntheticTrueTypeFont"/>.</summary>
/// <param name="X">The x coordinate in font units.</param>
/// <param name="Y">The y coordinate in font units.</param>
/// <param name="On">Whether the point is on the curve.</param>
internal readonly record struct SyntheticPoint(int X, int Y, bool On = true);

/// <summary>One glyph of <see cref="SyntheticTrueTypeFont"/>: contours, or components of a composite.</summary>
/// <param name="Advance">The advance width.</param>
/// <param name="Contours">The contours of a simple glyph; empty for a glyph that draws nothing.</param>
/// <param name="Components">The components of a composite glyph (glyph ID, x offset, y offset), or <see langword="null"/>.</param>
/// <param name="Variation">The deltas of the glyph at the default axis peak, or <see langword="null"/> for a glyph that does not vary.</param>
internal sealed record SyntheticGlyph(int Advance, SyntheticPoint[][] Contours, (int Glyph, int Dx, int Dy)[]? Components = null, SyntheticVariation? Variation = null);

/// <summary>
/// The deltas of a simple glyph at the peak of the single axis (normalized 1.0): one pair per point in contour order, then the four phantom
/// points (left side bearing, advance, top, bottom).
/// </summary>
/// <param name="X">The x deltas.</param>
/// <param name="Y">The y deltas.</param>
internal sealed record SyntheticVariation(int[] X, int[] Y);

/// <summary>
/// Writes small TrueType fonts byte by byte, so that the tests of the embedder hold fonts whose every glyph, advance and name is known:
/// a <c>glyf</c> font with simple and composite glyphs, optionally with a <c>wght</c> axis (<c>fvar</c> and <c>gvar</c>), and collections.
/// The glyph writer is independent of the production code: every coordinate is a 16-bit word, with no flag packing.
/// </summary>
internal static class SyntheticTrueTypeFont
{
    public const int UnitsPerEm = 1000;

    /// <summary>The glyphs of the standard font: .notdef, A, B, a composite of A and B, a curve, a space, three glyphs of equal width and one wider.</summary>
    public static SyntheticGlyph[] StandardGlyphs { get; } =
    [
        new(500, [Square(50, 0, 450, 700)]),
        new(600, [[new(0, 0), new(250, 700), new(500, 0)]], Variation: new SyntheticVariation([0, 40, 100, 0, 100, 0, 0], [0, 20, 0, 0, 0, 0, 0])),
        new(600, [Square(50, 0, 450, 700)]),
        new(700, [], Components: [(1, 0, 0), (2, 100, 50)]),
        new(550, [[new(0, 0), new(250, 500, false), new(500, 0)]]),
        new(300, []),
        new(600, [Square(100, 100, 300, 300)]),
        new(600, [Square(100, 100, 400, 400)]),
        new(600, [Square(100, 100, 500, 500)]),
        new(900, [Square(0, 0, 900, 100)]),
    ];

    /// <summary>The code points of the standard glyphs: A to D map to glyphs 1 to 4, a space to glyph 5 and F to glyph 6.</summary>
    public static IReadOnlyDictionary<int, int> StandardCharacters { get; } = new Dictionary<int, int>
    {
        [' '] = 5,
        ['A'] = 1,
        ['B'] = 2,
        ['C'] = 3,
        ['D'] = 4,
        ['F'] = 6,
    };

    /// <summary>The axis of the variable fonts: <c>wght</c> from 100 to 900 with the default 400.</summary>
    public const string AxisTag = "wght";

    public static SyntheticPoint[] Square(int left, int bottom, int right, int top)
    {
        return [new(left, bottom), new(left, top), new(right, top), new(right, bottom)];
    }

    /// <summary>Writes a font with the standard glyphs.</summary>
    /// <param name="postScriptName">The PostScript name (name ID 6).</param>
    /// <param name="family">The family name (name ID 1).</param>
    /// <param name="variable">Whether the font has the <c>wght</c> axis.</param>
    /// <param name="fsType">The embedding permissions.</param>
    /// <param name="weight">The weight class.</param>
    /// <param name="italicAngle">The italic angle in degrees (the <c>post</c> table); 0 for upright.</param>
    /// <param name="capHeight">The cap height of <c>OS/2</c>; 0 for none.</param>
    /// <param name="serifClass">The high byte of <c>sFamilyClass</c>.</param>
    /// <param name="glyphs">The glyphs, or <see langword="null"/> for <see cref="StandardGlyphs"/>.</param>
    /// <param name="unitsPerEm">The font units per em; the glyph data is not scaled.</param>
    /// <returns>The font file.</returns>
    public static byte[] Build(
        string postScriptName = "Synth-Regular",
        string family = "Synth",
        bool variable = false,
        int fsType = 0,
        int weight = 400,
        int italicAngle = 0,
        int capHeight = 700,
        int serifClass = 8,
        SyntheticGlyph[]? glyphs = null,
        int unitsPerEm = UnitsPerEm)
    {
        List<KeyValuePair<string, byte[]>> tables = Tables(glyphs ?? StandardGlyphs, postScriptName, family, variable, fsType, weight, italicAngle, capHeight, serifClass, unitsPerEm);
        return Assemble(tables, 0);
    }

    /// <summary>Writes a collection whose faces are the given fonts (single fonts of <see cref="Build"/>); each keeps its own tables.</summary>
    /// <param name="fonts">The fonts.</param>
    /// <returns>The collection file.</returns>
    public static byte[] Collection(params byte[][] fonts)
    {
        // Read the tables of each font back from its directory and lay them out again behind the headers of the collection.
        List<List<KeyValuePair<string, byte[]>>> faces = [];
        foreach (byte[] font in fonts)
        {
            int count = BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(4));
            List<KeyValuePair<string, byte[]>> tables = [];
            for (int i = 0; i < count; i++)
            {
                ReadOnlySpan<byte> entry = font.AsSpan(12 + (16 * i), 16);
                int offset = (int)BinaryPrimitives.ReadUInt32BigEndian(entry[8..]);
                int length = (int)BinaryPrimitives.ReadUInt32BigEndian(entry[12..]);
                tables.Add(new(Encoding.ASCII.GetString(entry[..4]), font.AsSpan(offset, length).ToArray()));
            }

            faces.Add(tables);
        }

        int headerLength = 12 + (4 * faces.Count);
        List<byte[]> blocks = [];
        List<int> directoryOffsets = [];
        int position = headerLength;
        foreach (List<KeyValuePair<string, byte[]>> tables in faces)
        {
            directoryOffsets.Add(position);
            byte[] block = Assemble(tables, position);
            blocks.Add(block);
            position += block.Length;
        }

        byte[] file = new byte[position];
        Encoding.ASCII.GetBytes("ttcf").CopyTo(file, 0);
        BinaryPrimitives.WriteUInt32BigEndian(file.AsSpan(4), 0x00010000);
        BinaryPrimitives.WriteUInt32BigEndian(file.AsSpan(8), (uint)faces.Count);
        for (int i = 0; i < faces.Count; i++)
        {
            BinaryPrimitives.WriteUInt32BigEndian(file.AsSpan(12 + (4 * i)), (uint)directoryOffsets[i]);
            blocks[i].CopyTo(file, directoryOffsets[i]);
        }

        return file;
    }

    private static List<KeyValuePair<string, byte[]>> Tables(SyntheticGlyph[] glyphs, string postScriptName, string family, bool variable, int fsType, int weight, int italicAngle, int capHeight, int serifClass, int unitsPerEm)
    {
        (byte[] glyf, byte[] loca) = GlyfAndLoca(glyphs, out int xMin, out int yMin, out int xMax, out int yMax);
        List<KeyValuePair<string, byte[]>> tables =
        [
            new("head", Head(xMin, yMin, xMax, yMax, italicAngle != 0, unitsPerEm)),
            new("hhea", Hhea(glyphs.Length, glyphs.Max(static g => g.Advance))),
            new("maxp", Maxp(glyphs.Length)),
            new("hmtx", Hmtx(glyphs)),
            new("cmap", Cmap(glyphs.Length)),
            new("loca", loca),
            new("glyf", glyf),
            new("post", Post(italicAngle)),
            new("name", Name(family, postScriptName)),
            new("OS/2", Os2(weight, fsType, capHeight, serifClass, italicAngle != 0)),
        ];
        if (variable)
        {
            tables.Add(new("fvar", Fvar()));
            tables.Add(new("gvar", Gvar(glyphs)));
        }

        return tables;
    }

    // The sfnt container: the directory at <baseOffset> and the tables behind it, with offsets counted from the start of the file.
    private static byte[] Assemble(List<KeyValuePair<string, byte[]>> tables, int baseOffset)
    {
        tables.Sort(static (a, b) => string.CompareOrdinal(a.Key, b.Key));
        int count = tables.Count;
        int entrySelector = (int)Math.Floor(Math.Log2(count));
        int searchRange = (1 << entrySelector) * 16;
        int length = 12 + (16 * count);
        foreach (KeyValuePair<string, byte[]> table in tables)
        {
            length += (table.Value.Length + 3) & ~3;
        }

        byte[] font = new byte[length];
        BinaryPrimitives.WriteUInt32BigEndian(font, 0x00010000);
        BinaryPrimitives.WriteUInt16BigEndian(font.AsSpan(4), (ushort)count);
        BinaryPrimitives.WriteUInt16BigEndian(font.AsSpan(6), (ushort)searchRange);
        BinaryPrimitives.WriteUInt16BigEndian(font.AsSpan(8), (ushort)entrySelector);
        BinaryPrimitives.WriteUInt16BigEndian(font.AsSpan(10), (ushort)((count * 16) - searchRange));
        int offset = 12 + (16 * count);
        for (int i = 0; i < count; i++)
        {
            byte[] data = tables[i].Value;
            Span<byte> entry = font.AsSpan(12 + (16 * i), 16);
            Encoding.ASCII.GetBytes(tables[i].Key).CopyTo(entry);
            BinaryPrimitives.WriteUInt32BigEndian(entry[4..], Checksum(data));
            BinaryPrimitives.WriteUInt32BigEndian(entry[8..], (uint)(baseOffset + offset));
            BinaryPrimitives.WriteUInt32BigEndian(entry[12..], (uint)data.Length);
            data.CopyTo(font.AsSpan(offset));
            offset += (data.Length + 3) & ~3;
        }

        return font;
    }

    private static uint Checksum(byte[] data)
    {
        uint sum = 0;
        for (int i = 0; i < data.Length; i += 4)
        {
            uint word = 0;
            for (int k = 0; k < 4; k++)
            {
                word = (word << 8) | (i + k < data.Length ? data[i + k] : (uint)0);
            }

            sum += word;
        }

        return sum;
    }

    private static (byte[] Glyf, byte[] Loca) GlyfAndLoca(SyntheticGlyph[] glyphs, out int xMin, out int yMin, out int xMax, out int yMax)
    {
        xMin = int.MaxValue;
        yMin = int.MaxValue;
        xMax = int.MinValue;
        yMax = int.MinValue;
        using MemoryStream glyf = new();
        byte[] loca = new byte[(glyphs.Length + 1) * 4];
        for (int g = 0; g < glyphs.Length; g++)
        {
            BinaryPrimitives.WriteUInt32BigEndian(loca.AsSpan(g * 4), (uint)glyf.Length);
            byte[] data = EncodeGlyph(glyphs[g], glyphs, ref xMin, ref yMin, ref xMax, ref yMax);
            glyf.Write(data);
        }

        BinaryPrimitives.WriteUInt32BigEndian(loca.AsSpan(glyphs.Length * 4), (uint)glyf.Length);
        return (glyf.ToArray(), loca);
    }

    private static byte[] EncodeGlyph(SyntheticGlyph glyph, SyntheticGlyph[] all, ref int xMin, ref int yMin, ref int xMax, ref int yMax)
    {
        if (glyph.Components is { } components)
        {
            return EncodeComposite(components, all, ref xMin, ref yMin, ref xMax, ref yMax);
        }

        if (glyph.Contours.Length == 0)
        {
            return [];
        }

        List<byte> data = [];
        SyntheticPoint[] points = [.. glyph.Contours.SelectMany(static c => c)];
        int gxMin = points.Min(static p => p.X);
        int gyMin = points.Min(static p => p.Y);
        int gxMax = points.Max(static p => p.X);
        int gyMax = points.Max(static p => p.Y);
        xMin = Math.Min(xMin, gxMin);
        yMin = Math.Min(yMin, gyMin);
        xMax = Math.Max(xMax, gxMax);
        yMax = Math.Max(yMax, gyMax);
        Word(data, glyph.Contours.Length);
        Word(data, gxMin);
        Word(data, gyMin);
        Word(data, gxMax);
        Word(data, gyMax);
        int end = -1;
        foreach (SyntheticPoint[] contour in glyph.Contours)
        {
            end += contour.Length;
            Word(data, end);
        }

        Word(data, 0);
        foreach (SyntheticPoint point in points)
        {
            data.Add(point.On ? (byte)1 : (byte)0);
        }

        // Every coordinate is a 16-bit difference to the previous point (neither flag for a short vector is set).
        int previous = 0;
        foreach (SyntheticPoint point in points)
        {
            Word(data, point.X - previous);
            previous = point.X;
        }

        previous = 0;
        foreach (SyntheticPoint point in points)
        {
            Word(data, point.Y - previous);
            previous = point.Y;
        }

        while (data.Count % 4 != 0)
        {
            data.Add(0);
        }

        return [.. data];
    }

    // Components with word arguments that are offsets (ARG_1_AND_2_ARE_WORDS | ARGS_ARE_XY_VALUES), MORE_COMPONENTS on all but the last.
    private static byte[] EncodeComposite((int Glyph, int Dx, int Dy)[] components, SyntheticGlyph[] all, ref int xMin, ref int yMin, ref int xMax, ref int yMax)
    {
        List<byte> data = [];
        int cxMin = int.MaxValue;
        int cyMin = int.MaxValue;
        int cxMax = int.MinValue;
        int cyMax = int.MinValue;
        foreach ((int glyph, int dx, int dy) in components)
        {
            SyntheticPoint[] points = [.. all[glyph].Contours.SelectMany(static c => c)];
            cxMin = Math.Min(cxMin, points.Min(static p => p.X) + dx);
            cyMin = Math.Min(cyMin, points.Min(static p => p.Y) + dy);
            cxMax = Math.Max(cxMax, points.Max(static p => p.X) + dx);
            cyMax = Math.Max(cyMax, points.Max(static p => p.Y) + dy);
        }

        xMin = Math.Min(xMin, cxMin);
        yMin = Math.Min(yMin, cyMin);
        xMax = Math.Max(xMax, cxMax);
        yMax = Math.Max(yMax, cyMax);
        Word(data, -1);
        Word(data, cxMin);
        Word(data, cyMin);
        Word(data, cxMax);
        Word(data, cyMax);
        for (int i = 0; i < components.Length; i++)
        {
            Word(data, 0x0003 | (i < components.Length - 1 ? 0x0020 : 0));
            Word(data, components[i].Glyph);
            Word(data, components[i].Dx);
            Word(data, components[i].Dy);
        }

        while (data.Count % 4 != 0)
        {
            data.Add(0);
        }

        return [.. data];
    }

    private static void Word(List<byte> data, int value)
    {
        data.Add((byte)(value >> 8));
        data.Add((byte)value);
    }

    private static byte[] Head(int xMin, int yMin, int xMax, int yMax, bool italic, int unitsPerEm)
    {
        byte[] head = new byte[54];
        BinaryPrimitives.WriteUInt32BigEndian(head, 0x00010000);
        BinaryPrimitives.WriteUInt32BigEndian(head.AsSpan(12), 0x5F0F3CF5);
        BinaryPrimitives.WriteUInt16BigEndian(head.AsSpan(18), (ushort)unitsPerEm);
        BinaryPrimitives.WriteInt16BigEndian(head.AsSpan(36), (short)xMin);
        BinaryPrimitives.WriteInt16BigEndian(head.AsSpan(38), (short)yMin);
        BinaryPrimitives.WriteInt16BigEndian(head.AsSpan(40), (short)xMax);
        BinaryPrimitives.WriteInt16BigEndian(head.AsSpan(42), (short)yMax);
        BinaryPrimitives.WriteUInt16BigEndian(head.AsSpan(44), (ushort)(italic ? 2 : 0));
        BinaryPrimitives.WriteUInt16BigEndian(head.AsSpan(46), 8);
        BinaryPrimitives.WriteInt16BigEndian(head.AsSpan(50), 1);
        return head;
    }

    private static byte[] Hhea(int glyphCount, int advanceMax)
    {
        byte[] hhea = new byte[36];
        BinaryPrimitives.WriteUInt32BigEndian(hhea, 0x00010000);
        BinaryPrimitives.WriteInt16BigEndian(hhea.AsSpan(4), 800);
        BinaryPrimitives.WriteInt16BigEndian(hhea.AsSpan(6), -200);
        BinaryPrimitives.WriteInt16BigEndian(hhea.AsSpan(8), 100);
        BinaryPrimitives.WriteUInt16BigEndian(hhea.AsSpan(10), (ushort)advanceMax);
        BinaryPrimitives.WriteInt16BigEndian(hhea.AsSpan(18), 1);
        BinaryPrimitives.WriteUInt16BigEndian(hhea.AsSpan(34), (ushort)glyphCount);
        return hhea;
    }

    private static byte[] Maxp(int glyphCount)
    {
        byte[] maxp = new byte[32];
        BinaryPrimitives.WriteUInt32BigEndian(maxp, 0x00010000);
        BinaryPrimitives.WriteUInt16BigEndian(maxp.AsSpan(4), (ushort)glyphCount);
        BinaryPrimitives.WriteUInt16BigEndian(maxp.AsSpan(6), 16);
        BinaryPrimitives.WriteUInt16BigEndian(maxp.AsSpan(8), 4);
        BinaryPrimitives.WriteUInt16BigEndian(maxp.AsSpan(10), 32);
        BinaryPrimitives.WriteUInt16BigEndian(maxp.AsSpan(12), 8);
        BinaryPrimitives.WriteUInt16BigEndian(maxp.AsSpan(14), 2);
        BinaryPrimitives.WriteUInt16BigEndian(maxp.AsSpan(28), 4);
        BinaryPrimitives.WriteUInt16BigEndian(maxp.AsSpan(30), 2);
        return maxp;
    }

    // hmtx with one long metric per glyph; the left side bearing of a glyph is the xMin of its box, as the format requires.
    private static byte[] Hmtx(SyntheticGlyph[] glyphs)
    {
        byte[] hmtx = new byte[glyphs.Length * 4];
        for (int g = 0; g < glyphs.Length; g++)
        {
            SyntheticPoint[] points = [.. (glyphs[g].Components is { } components
                ? components.SelectMany(c => glyphs[c.Glyph].Contours.SelectMany(static x => x).Select(p => new SyntheticPoint(p.X + c.Dx, p.Y + c.Dy)))
                : glyphs[g].Contours.SelectMany(static c => c))];
            BinaryPrimitives.WriteUInt16BigEndian(hmtx.AsSpan(g * 4), (ushort)glyphs[g].Advance);
            BinaryPrimitives.WriteInt16BigEndian(hmtx.AsSpan((g * 4) + 2), (short)(points.Length == 0 ? 0 : points.Min(static p => p.X)));
        }

        return hmtx;
    }

    // cmap, format 4, one segment for each character.
    private static byte[] Cmap(int glyphCount)
    {
        List<KeyValuePair<int, int>> characters = [.. StandardCharacters.Where(c => c.Value < glyphCount).OrderBy(static c => c.Key)];
        int segments = characters.Count + 1;
        int length = 16 + (8 * segments);
        byte[] table = new byte[12 + length];
        BinaryPrimitives.WriteUInt16BigEndian(table.AsSpan(2), 1);
        BinaryPrimitives.WriteUInt16BigEndian(table.AsSpan(4), 3);
        BinaryPrimitives.WriteUInt16BigEndian(table.AsSpan(6), 1);
        BinaryPrimitives.WriteUInt32BigEndian(table.AsSpan(8), 12);
        Span<byte> format = table.AsSpan(12);
        BinaryPrimitives.WriteUInt16BigEndian(format, 4);
        BinaryPrimitives.WriteUInt16BigEndian(format[2..], (ushort)length);
        BinaryPrimitives.WriteUInt16BigEndian(format[6..], (ushort)(segments * 2));
        int entrySelector = (int)Math.Floor(Math.Log2(segments));
        BinaryPrimitives.WriteUInt16BigEndian(format[8..], (ushort)((1 << entrySelector) * 2));
        BinaryPrimitives.WriteUInt16BigEndian(format[10..], (ushort)entrySelector);
        BinaryPrimitives.WriteUInt16BigEndian(format[12..], (ushort)((segments * 2) - ((1 << entrySelector) * 2)));
        for (int i = 0; i < segments; i++)
        {
            bool last = i == characters.Count;
            int codePoint = last ? 0xFFFF : characters[i].Key;
            int glyph = last ? 0 : characters[i].Value;
            BinaryPrimitives.WriteUInt16BigEndian(format[(14 + (2 * i))..], (ushort)codePoint);
            BinaryPrimitives.WriteUInt16BigEndian(format[(16 + (2 * segments) + (2 * i))..], (ushort)codePoint);
            BinaryPrimitives.WriteUInt16BigEndian(format[(16 + (4 * segments) + (2 * i))..], (ushort)(last ? 1 : glyph - codePoint));
        }

        return table;
    }

    private static byte[] Post(int italicAngle)
    {
        byte[] post = new byte[32];
        BinaryPrimitives.WriteUInt32BigEndian(post, 0x00030000);
        BinaryPrimitives.WriteInt32BigEndian(post.AsSpan(4), italicAngle * 65536);
        BinaryPrimitives.WriteInt16BigEndian(post.AsSpan(8), -100);
        BinaryPrimitives.WriteInt16BigEndian(post.AsSpan(10), 50);
        return post;
    }

    private static byte[] Name(string family, string postScriptName)
    {
        (int Id, string Text)[] names = [(1, family), (2, "Regular"), (4, family + " Regular"), (6, postScriptName), (256, "Weight")];
        List<byte> header = [];
        List<byte> storage = [];
        Word(header, 0);
        Word(header, names.Length);
        Word(header, 6 + (12 * names.Length));
        foreach ((int id, string text) in names)
        {
            byte[] encoded = Encoding.BigEndianUnicode.GetBytes(text);
            Word(header, 3);
            Word(header, 1);
            Word(header, 0x0409);
            Word(header, id);
            Word(header, encoded.Length);
            Word(header, storage.Count);
            storage.AddRange(encoded);
        }

        return [.. header, .. storage];
    }

    // OS/2 version 2 (96 bytes).
    private static byte[] Os2(int weight, int fsType, int capHeight, int serifClass, bool italic)
    {
        byte[] os2 = new byte[96];
        BinaryPrimitives.WriteUInt16BigEndian(os2, 2);
        BinaryPrimitives.WriteUInt16BigEndian(os2.AsSpan(4), (ushort)weight);
        BinaryPrimitives.WriteUInt16BigEndian(os2.AsSpan(6), 5);
        BinaryPrimitives.WriteUInt16BigEndian(os2.AsSpan(8), (ushort)fsType);
        os2[30] = (byte)serifClass;
        BinaryPrimitives.WriteUInt16BigEndian(os2.AsSpan(62), (ushort)(italic ? 0x0001 : 0x0040));
        BinaryPrimitives.WriteUInt16BigEndian(os2.AsSpan(64), 0x20);
        BinaryPrimitives.WriteUInt16BigEndian(os2.AsSpan(66), 0x46);
        BinaryPrimitives.WriteInt16BigEndian(os2.AsSpan(68), 750);
        BinaryPrimitives.WriteInt16BigEndian(os2.AsSpan(70), -250);
        BinaryPrimitives.WriteInt16BigEndian(os2.AsSpan(72), 50);
        BinaryPrimitives.WriteUInt16BigEndian(os2.AsSpan(74), 900);
        BinaryPrimitives.WriteUInt16BigEndian(os2.AsSpan(76), 300);
        BinaryPrimitives.WriteInt16BigEndian(os2.AsSpan(86), 500);
        BinaryPrimitives.WriteInt16BigEndian(os2.AsSpan(88), (short)capHeight);
        return os2;
    }

    // fvar: the axis wght 100, 400, 900 with no named instances.
    private static byte[] Fvar()
    {
        List<byte> fvar = [];
        Word(fvar, 1);
        Word(fvar, 0);
        Word(fvar, 16);
        Word(fvar, 2);
        Word(fvar, 1);
        Word(fvar, 20);
        Word(fvar, 0);
        Word(fvar, 8);
        fvar.AddRange(Encoding.ASCII.GetBytes(AxisTag));
        foreach (int value in new[] { 100, 400, 900 })
        {
            Word(fvar, value);
            Word(fvar, 0);
        }

        Word(fvar, 0);
        Word(fvar, 256);
        return [.. fvar];
    }

    // gvar for one axis: a glyph with a variation has one tuple with its own peak (1.0) and its own point numbers (all points), 16-bit deltas.
    private static byte[] Gvar(SyntheticGlyph[] glyphs)
    {
        List<byte> data = [];
        List<int> offsets = [];
        foreach (SyntheticGlyph glyph in glyphs)
        {
            offsets.Add(data.Count);
            if (glyph.Variation is { } variation)
            {
                List<byte> serialized = [0];
                PackDeltas(serialized, variation.X);
                PackDeltas(serialized, variation.Y);
                Word(data, 1);
                Word(data, 4 + 6);
                Word(data, serialized.Count);
                Word(data, 0x8000 | 0x2000);
                Word(data, 0x4000);
                data.AddRange(serialized);
                if (data.Count % 2 != 0)
                {
                    data.Add(0);
                }
            }
        }

        offsets.Add(data.Count);
        int arrayOffset = 20 + (4 * offsets.Count);
        List<byte> gvar = [];
        Word(gvar, 1);
        Word(gvar, 0);
        Word(gvar, 1);
        Word(gvar, 0);
        gvar.AddRange(UInt(arrayOffset));
        Word(gvar, glyphs.Length);
        Word(gvar, 1);
        gvar.AddRange(UInt(arrayOffset));
        foreach (int offset in offsets)
        {
            gvar.AddRange(UInt(offset));
        }

        gvar.AddRange(data);
        return [.. gvar];
    }

    private static void PackDeltas(List<byte> destination, int[] deltas)
    {
        for (int i = 0; i < deltas.Length; i += 64)
        {
            int[] run = [.. deltas.Skip(i).Take(64)];
            destination.Add((byte)(0x40 | (run.Length - 1)));
            foreach (int delta in run)
            {
                Word(destination, delta);
            }
        }
    }

    private static byte[] UInt(int value)
    {
        return [(byte)(value >> 24), (byte)(value >> 16), (byte)(value >> 8), (byte)value];
    }
}
