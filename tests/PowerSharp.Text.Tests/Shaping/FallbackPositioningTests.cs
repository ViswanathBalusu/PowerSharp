// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Text;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Shaping;
using PowerSharp.Text.Tests.Fonts.OpenType;

namespace PowerSharp.Text.Tests.Shaping;

/// <summary>
/// The legacy <c>kern</c> table, fallback mark positioning and default-ignorable characters in <see cref="TextShaper"/> (T12.04.05;
/// FR-LYT-146, FR-LYT-147, FR-LYT-141; chapter 12 sections 6.10.1 and 6.10.4).
/// </summary>
/// <remarks>
/// The faces are the bundled Noto Sans Hebrew with a <c>cmap</c> of the test's own and the <c>kern</c>, GSUB and GPOS tables the test
/// writes byte by byte; Latin letters map to Hebrew letters and combining marks to Hebrew points, which have ink. Expected positions are
/// geometric facts computed from the glyph bounds and advances of the face, independently of the shaper: a mark centred above its base
/// has its ink centre over the base's ink centre and its lowest ink 0.05 em above the base's highest.
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class FallbackPositioningTests
{
    [TestMethod]
    [Requirement("FR-LYT-146")]
    public void KernTableOnly_AdjustsTheAdvanceOfTheLeftGlyph()
    {
        FontFace face = ShapingTestFaces.Build(ShapingTestFaces.LatinMap(), kern: ShapingTestFaces.Kern((ShapingTestFaces.A, ShapingTestFaces.B, -40), (ShapingTestFaces.B, ShapingTestFaces.C, 25)));

        ShapedText shaped = Shape(face, "abca");

        int a = Advance(face, ShapingTestFaces.A);
        int b = Advance(face, ShapingTestFaces.B);
        int c = Advance(face, ShapingTestFaces.C);
        CollectionAssert.AreEqual(new GlyphPosition[] { new(a - 40, 0, 0, 0), new(b + 25, 0, 0, 0), new(c, 0, 0, 0), new(a, 0, 0, 0) }, shaped.Positions.ToArray());
        CollectionAssert.AreEqual(new[] { GlyphFlags.None, GlyphFlags.UnsafeToBreak | GlyphFlags.UnsafeToConcat, GlyphFlags.UnsafeToBreak | GlyphFlags.UnsafeToConcat, GlyphFlags.None }, shaped.Flags.ToArray(), "kerned pairs are unsafe to break");
    }

    [TestMethod]
    [Requirement("FR-LYT-146")]
    public void KernTable_PassesOverMarksAndIgnorables()
    {
        FontFace face = ShapingTestFaces.Build(ShapingTestFaces.LatinMap(space: true), kern: ShapingTestFaces.Kern((ShapingTestFaces.A, ShapingTestFaces.B, -40)));

        ShapedText shaped = Shape(face, "a\u0301\u200Db");

        int a = Advance(face, ShapingTestFaces.A);
        Assert.AreEqual(a - 40, shaped.Positions[0].XAdvance);
        Assert.AreEqual(0, shaped.Positions[1].XAdvance, "the mark");
        Assert.AreEqual(new GlyphPosition(0, 0, 0, 0), shaped.Positions[2], "the joiner");
        Assert.AreEqual(Advance(face, ShapingTestFaces.B), shaped.Positions[3].XAdvance);
    }

    [TestMethod]
    [Requirement("FR-LYT-146")]
    public void KernTable_RightToLeft_PairsTheGlyphsInVisualOrder()
    {
        // In visual order "ab" right to left is B A: the pair (B, A) applies, (A, B) does not.
        FontFace face = ShapingTestFaces.Build(ShapingTestFaces.LatinMap(), kern: ShapingTestFaces.Kern((ShapingTestFaces.A, ShapingTestFaces.B, -40), (ShapingTestFaces.B, ShapingTestFaces.A, -15)));

        ShapedText shaped = Shape(face, "ab", TextDirection.RightToLeft);

        CollectionAssert.AreEqual(new ushort[] { ShapingTestFaces.B, ShapingTestFaces.A }, shaped.GlyphIds.ToArray());
        CollectionAssert.AreEqual(
            new GlyphPosition[] { new(Advance(face, ShapingTestFaces.B) - 15, 0, 0, 0), new(Advance(face, ShapingTestFaces.A), 0, 0, 0) },
            shaped.Positions.ToArray());
    }

    [TestMethod]
    [Requirement("FR-LYT-146")]
    public void KernTable_GposWithKernForTheScript_IsNotUsed()
    {
        // GPOS kern only kerns (x, y); the language system has kern, so the kern table's (a, b) does not apply.
        byte[] gpos = LayoutTestData.LayoutTable([("kern", [0])], [LayoutTestData.Lookup(2, 0, ShapingTestFaces.PairAdjustment(ShapingTestFaces.X, ShapingTestFaces.C, -70))]);
        FontFace face = ShapingTestFaces.Build(ShapingTestFaces.LatinMap(), gpos: gpos, kern: ShapingTestFaces.Kern((ShapingTestFaces.A, ShapingTestFaces.B, -40)));

        ShapedText shaped = Shape(face, "abxc");

        Assert.AreEqual(Advance(face, ShapingTestFaces.A), shaped.Positions[0].XAdvance, "the kern table is not used");
        Assert.AreEqual(Advance(face, ShapingTestFaces.X) - 70, shaped.Positions[2].XAdvance, "GPOS kern applies");
    }

    [TestMethod]
    [Requirement("FR-LYT-146")]
    public void KernTable_GposWithoutKern_IsUsed()
    {
        // GPOS has a mark feature only: the kern table applies, and the GPOS lookup too.
        byte[] gpos = LayoutTestData.LayoutTable([("mark", [0])], [LayoutTestData.Lookup(2, 0, ShapingTestFaces.PairAdjustment(ShapingTestFaces.X, ShapingTestFaces.C, -70))]);
        FontFace face = ShapingTestFaces.Build(ShapingTestFaces.LatinMap(), gpos: gpos, kern: ShapingTestFaces.Kern((ShapingTestFaces.A, ShapingTestFaces.B, -40)));

        ShapedText shaped = Shape(face, "abxc");

        Assert.AreEqual(Advance(face, ShapingTestFaces.A) - 40, shaped.Positions[0].XAdvance);
        Assert.AreEqual(Advance(face, ShapingTestFaces.X) - 70, shaped.Positions[2].XAdvance);
    }

    [TestMethod]
    [Requirement("FR-LYT-146")]
    [Requirement("FR-LYT-145")]
    public void KernTable_FollowsTheKerningThresholdAndWritingMode()
    {
        FontFace face = ShapingTestFaces.Build(ShapingTestFaces.LatinMap(), kern: ShapingTestFaces.Kern((ShapingTestFaces.A, ShapingTestFaces.B, -40)));
        int a = Advance(face, ShapingTestFaces.A);
        ShapingRequest request = ShapingTestFaces.Request(face);

        ShapedText below = TextShaper.Shared.Shape("ab", 0, 2, request with { Features = new FeatureSettings { KerningMinSize = Length.FromPoints(14) } });
        ShapedText reached = TextShaper.Shared.Shape("ab", 0, 2, request with { EmSize = 14, Features = new FeatureSettings { KerningMinSize = Length.FromPoints(14) } });
        ShapedText never = TextShaper.Shared.Shape("ab", 0, 2, request with { Features = new FeatureSettings { KerningMinSize = Length.Zero } });
        ShapedText vertical = TextShaper.Shared.Shape("ab", 0, 2, request with { Vertical = true });

        Assert.AreEqual(a, below.Positions[0].XAdvance, "12 pt is below the threshold");
        Assert.AreEqual(a - 40, reached.Positions[0].XAdvance);
        Assert.AreEqual(a, never.Positions[0].XAdvance, "a zero threshold turns kerning off");
        Assert.AreEqual((0, -face.GetGlyphMetrics(ShapingTestFaces.A, vertical: true).Advance), (vertical.Positions[0].XAdvance, vertical.Positions[0].YAdvance), "the table is horizontal only");
    }

    [TestMethod]
    [Requirement("FR-LYT-147")]
    public void StackedMarks_WithoutGpos_ArePlacedByCombiningClass()
    {
        // Canonical order: U+0316 and U+0317 (class 220, below) before U+0301 and U+0302 (class 230, above).
        FontFace face = ShapingTestFaces.Build(ShapingTestFaces.LatinMap());
        int gap = (int)Math.Round(face.UnitsPerEm * 0.05, MidpointRounding.AwayFromZero);

        ShapedText shaped = Shape(face, "a\u0316\u0317\u0301\u0302b");

        CollectionAssert.AreEqual(
            new ushort[] { ShapingTestFaces.A, ShapingTestFaces.M3, ShapingTestFaces.M4, ShapingTestFaces.M1, ShapingTestFaces.M2, ShapingTestFaces.B },
            shaped.GlyphIds.ToArray());
        GlyphPosition[] p = shaped.Positions.ToArray();
        int advance = Advance(face, ShapingTestFaces.A);
        Assert.IsTrue(p.Skip(1).Take(4).All(static position => position.XAdvance == 0 && position.YAdvance == 0), "marks have no advance");
        Assert.AreEqual(advance, p[0].XAdvance);

        // Ink boxes where a renderer draws them: the marks share the pen after the base, y up.
        RectangleF Ink(int index)
        {
            RectangleF bounds = face.GetGlyphMetrics(shaped.GlyphIds[index]).Bounds;
            Assert.IsGreaterThan(0f, bounds.Width, "glyph " + shaped.GlyphIds[index] + " has ink");
            float pen = index == 0 ? 0 : advance;
            return new RectangleF(pen + p[index].XOffset + bounds.X, p[index].YOffset + bounds.Y, bounds.Width, bounds.Height);
        }

        RectangleF baseInk = Ink(0);
        float centre = (baseInk.Left + baseInk.Right) / 2;
        for (int i = 1; i <= 4; i++)
        {
            RectangleF ink = Ink(i);
            Assert.AreEqual(centre, (ink.Left + ink.Right) / 2, 1f, "mark " + i + " is centred on the base");
        }

        // RectangleF.Top is the lowest y of the ink, Bottom the highest.
        Assert.AreEqual(baseInk.Top - gap, Ink(1).Bottom, "the first below mark hangs 0.05 em under the base");
        Assert.AreEqual(Ink(1).Top - gap, Ink(2).Bottom, "the second below mark hangs under the first");
        Assert.AreEqual(baseInk.Bottom + gap, Ink(3).Top, "the first above mark sits 0.05 em over the base");
        Assert.AreEqual(Ink(3).Bottom + gap, Ink(4).Top, "the second above mark sits over the first");
        Assert.AreEqual(new GlyphPosition(Advance(face, ShapingTestFaces.B), 0, 0, 0), p[5]);
    }

    [TestMethod]
    [Requirement("FR-LYT-147")]
    public void Marks_OfOtherClassesOrWithoutBase_StayWhereTheyAre()
    {
        FontFace face = ShapingTestFaces.Build(ShapingTestFaces.LatinMap());

        // U+0334 is an overlay mark (class 1); a mark at the start of the item has no base.
        ShapedText overlay = Shape(face, "a\u0334");
        ShapedText leading = Shape(face, "\u0301a");

        Assert.AreEqual(new GlyphPosition(0, 0, 0, 0), overlay.Positions[1]);
        Assert.AreEqual(new GlyphPosition(0, 0, 0, 0), leading.Positions[0]);
    }

    [TestMethod]
    [Requirement("FR-LYT-147")]
    public void Marks_RightToLeft_AreCentredOnTheirBase()
    {
        FontFace face = ShapingTestFaces.Build(ShapingTestFaces.LatinMap());
        int gap = (int)Math.Round(face.UnitsPerEm * 0.05, MidpointRounding.AwayFromZero);

        ShapedText shaped = Shape(face, "a\u0301b", TextDirection.RightToLeft);

        // Visual order B M1 A: the pen reaches A after B; the mark, with no advance, is drawn at the same pen as A.
        CollectionAssert.AreEqual(new ushort[] { ShapingTestFaces.B, ShapingTestFaces.M1, ShapingTestFaces.A }, shaped.GlyphIds.ToArray());
        GlyphPosition[] p = shaped.Positions.ToArray();
        int pen = Advance(face, ShapingTestFaces.B);
        RectangleF baseBounds = face.GetGlyphMetrics(ShapingTestFaces.A).Bounds;
        RectangleF markBounds = face.GetGlyphMetrics(ShapingTestFaces.M1).Bounds;
        Assert.AreEqual(pen + ((baseBounds.Left + baseBounds.Right) / 2), pen + p[1].XOffset + ((markBounds.Left + markBounds.Right) / 2), 1f);
        Assert.AreEqual(baseBounds.Bottom + gap, p[1].YOffset + markBounds.Top);
    }

    [TestMethod]
    [Requirement("FR-LYT-141")]
    public void Joiners_BecomeZeroAdvanceInvisibleGlyphs()
    {
        FontFace face = ShapingTestFaces.Build(ShapingTestFaces.LatinMap(space: true));
        Assert.IsTrue(face.TryGetGlyph(' ', out ushort space));

        ShapedText zwj = Shape(face, "a\u200Db");
        ShapedText zwnj = Shape(face, "a\u200Cb");

        foreach (ShapedText shaped in new[] { zwj, zwnj })
        {
            CollectionAssert.AreEqual(new ushort[] { ShapingTestFaces.A, space, ShapingTestFaces.B }, shaped.GlyphIds.ToArray());
            Assert.AreEqual(new GlyphPosition(0, 0, 0, 0), shaped.Positions[1]);
            int[] clusters = [0, 0, 2];
            CollectionAssert.AreEqual(clusters, shaped.Clusters.ToArray(), "the joiner extends the grapheme of 'a'");
        }
    }

    [TestMethod]
    [Requirement("FR-LYT-141")]
    public void Joiners_WithoutASpaceGlyph_AreRemovedIntoTheirNeighbourCluster()
    {
        FontFace face = ShapingTestFaces.Build(ShapingTestFaces.LatinMap());
        Assert.IsFalse(face.TryGetGlyph(' ', out _));

        ShapedText middle = Shape(face, "a\u200Cb");
        ShapedText leading = Shape(face, "\u200Da\u200D");

        CollectionAssert.AreEqual(new ushort[] { ShapingTestFaces.A, ShapingTestFaces.B }, middle.GlyphIds.ToArray());
        int[] clusters = [0, 2];
        CollectionAssert.AreEqual(clusters, middle.Clusters.ToArray());
        Assert.AreEqual(new Range(0, 2), middle.GetClusterRange(0), "the joiner belongs to the glyph before it");
        CollectionAssert.AreEqual(new ushort[] { ShapingTestFaces.A }, leading.GlyphIds.ToArray());
        Assert.AreEqual(new Range(0, 3), leading.GetClusterRange(0), "a leading joiner joins the glyph after it");
    }

    [TestMethod]
    [Requirement("FR-LYT-141")]
    [Requirement("FR-LYT-148")]
    public void ZeroWidthNonJoiner_BlocksTheLigatureAndStaysInvisible()
    {
        byte[] gsub = LayoutTestData.LayoutTable([("liga", [0])], [LayoutTestData.Lookup(4, 0, ShapingTestFaces.Ligature(ShapingTestFaces.A, ShapingTestFaces.Lig, ShapingTestFaces.B))]);
        FontFace face = ShapingTestFaces.Build(ShapingTestFaces.LatinMap(space: true), gsub: gsub);
        Assert.IsTrue(face.TryGetGlyph(' ', out ushort space));

        ShapedText joined = Shape(face, "ab");
        ShapedText blocked = Shape(face, "a\u200Cb");

        CollectionAssert.AreEqual(new ushort[] { ShapingTestFaces.Lig }, joined.GlyphIds.ToArray());
        CollectionAssert.AreEqual(new ushort[] { ShapingTestFaces.A, space, ShapingTestFaces.B }, blocked.GlyphIds.ToArray());
        Assert.AreEqual(new GlyphPosition(0, 0, 0, 0), blocked.Positions[1]);
    }

    [TestMethod]
    [Requirement("FR-LYT-153")]
    public void Substitution_ToAGlyphTheFaceLacks_GivesNotdefAndPS1202()
    {
        // A single substitution whose delta sends A to glyph 0xFFF0, far past the glyph count of the face.
        byte[] gsub = LayoutTestData.LayoutTable([("liga", [0])], [LayoutTestData.Lookup(1, 0, ShapingTestFaces.SingleDelta([ShapingTestFaces.A], 0xFFF0 - ShapingTestFaces.A))]);
        var sink = new CollectingDiagnosticsSink();
        FontFace face = ShapingTestFaces.Build(ShapingTestFaces.LatinMap(), gsub: gsub, sink: sink);
        Assert.IsLessThan(0xFFF0, face.GlyphCount);

        ShapedText shaped = Shape(face, "ab");

        CollectionAssert.AreEqual(new ushort[] { 0, ShapingTestFaces.B }, shaped.GlyphIds.ToArray());
        Assert.AreEqual(face.GetGlyphMetrics(0).Advance, shaped.Positions[0].XAdvance);
        IReadOnlyList<Diagnostic> faults = SfntTestFonts.Of(sink, "PS1202");
        Assert.IsTrue(faults.Any(static d => d.Arguments.Any(static a => a.Value.Contains("glyph count", StringComparison.Ordinal))), string.Join("; ", faults.Select(static d => d.Message)));
    }

    private static ShapedText Shape(FontFace face, string text, TextDirection direction = TextDirection.LeftToRight)
    {
        return TextShaper.Shared.Shape(text, 0, text.Length, ShapingTestFaces.Request(face) with { Direction = direction });
    }

    private static int Advance(FontFace face, int glyph)
    {
        return face.GetGlyphMetrics((ushort)glyph).Advance;
    }
}

/// <summary>
/// Faces and layout tables for the shaping tests of T12.04.05 and T12.04.07: the bundled Noto Sans Hebrew with a <c>cmap</c> of the
/// test's own and optional <c>GSUB</c>, <c>GPOS</c>, <c>GDEF</c> and <c>kern</c> tables. Latin letters map to Hebrew letters and combining
/// marks to Hebrew points, which all have ink.
/// </summary>
internal static class ShapingTestFaces
{
    private static readonly Lazy<byte[]> s_font = new(static () => TestFontFiles.Get("Noto Sans Hebrew").ReadAllBytes());
    private static readonly Lazy<FontFace> s_original = new(static () => FontFace.Load(s_font.Value)[0]);

    /// <summary>Gets the glyph of 'a': alef.</summary>
    public static ushort A => GlyphOf(0x05D0);

    /// <summary>Gets the glyph of 'b': bet.</summary>
    public static ushort B => GlyphOf(0x05D1);

    /// <summary>Gets the glyph of 'c': gimel.</summary>
    public static ushort C => GlyphOf(0x05D2);

    /// <summary>Gets the glyph of 'x': dalet.</summary>
    public static ushort X => GlyphOf(0x05D3);

    /// <summary>Gets the glyph a ligature produces: he.</summary>
    public static ushort Lig => GlyphOf(0x05D4);

    /// <summary>Gets another glyph with a width: vav.</summary>
    public static ushort E => GlyphOf(0x05D5);

    /// <summary>Gets the glyph of U+0301 (class 230): hiriq.</summary>
    public static ushort M1 => GlyphOf(0x05B4);

    /// <summary>Gets the glyph of U+0302 (class 230): holam.</summary>
    public static ushort M2 => GlyphOf(0x05B9);

    /// <summary>Gets the glyph of U+0316 (class 220): qamats.</summary>
    public static ushort M3 => GlyphOf(0x05B8);

    /// <summary>Gets the glyph of U+0317 (class 220): patah.</summary>
    public static ushort M4 => GlyphOf(0x05B7);

    /// <summary>The character map: a, b, c, x, U+0301, U+0302, U+0316, U+0317 and U+0334 (as M4), with or without the space.</summary>
    public static Dictionary<int, int> LatinMap(bool space = false)
    {
        var map = new Dictionary<int, int>
        {
            ['a'] = A,
            ['b'] = B,
            ['c'] = C,
            ['x'] = X,
            [0x0301] = M1,
            [0x0302] = M2,
            [0x0316] = M3,
            [0x0317] = M4,
            [0x0334] = M4,
        };
        if (space)
        {
            map[' '] = GlyphOf(' ');
        }

        return map;
    }

    /// <summary>A request for Latin text in Turkish, the language system <see cref="LayoutTestData.LayoutTable"/> gives every feature: 12 pt, left to right, horizontal.</summary>
    public static ShapingRequest Request(FontFace face)
    {
        return new ShapingRequest(face, 12, TextDirection.LeftToRight, ScriptTag.FromScript(PowerSharp.Primitives.Unicode.UnicodeScript.Latin), LanguageSystemTag.FromLanguage("tr"), false);
    }

    /// <summary>Builds the face; its load diagnostics go to <paramref name="sink"/> when given.</summary>
    public static FontFace Build(Dictionary<int, int> map, byte[]? gsub = null, byte[]? gpos = null, byte[]? gdef = null, byte[]? kern = null, CollectingDiagnosticsSink? sink = null)
    {
        byte[] font = s_font.Value;
        int count = BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(4));
        var tables = new List<(string Tag, byte[] Data)>(count + 4);
        for (int i = 0; i < count; i++)
        {
            int record = 12 + (16 * i);
            string tag = Encoding.ASCII.GetString(font, record, 4);
            int offset = (int)BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(record + 8));
            int length = (int)BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(record + 12));
            if (tag is not ("cmap" or "GSUB" or "GPOS" or "GDEF" or "kern"))
            {
                tables.Add((tag, font.AsSpan(offset, length).ToArray()));
            }
        }

        List<(uint Start, uint End, uint Glyph)> groups = [.. map.OrderBy(static p => p.Key).Select(static p => ((uint)p.Key, (uint)p.Key, (uint)p.Value))];
        tables.Add(("cmap", TableBytes.Cmap((3, 10, TableBytes.CmapFormat12(12, groups)))));
        foreach ((string tag, byte[]? data) in new[] { ("GSUB", gsub), ("GPOS", gpos), ("GDEF", gdef), ("kern", kern) })
        {
            if (data is not null)
            {
                tables.Add((tag, data));
            }
        }

        sink ??= new CollectingDiagnosticsSink();
        IReadOnlyList<FontFace> faces = FontFace.Load(SfntTestFonts.Font(SfntTestFonts.TrueType, tables), new FontLoadOptions { Diagnostics = sink });
        Assert.HasCount(1, faces, string.Join("; ", sink.Diagnostics.Select(static d => d.Code.Value + " " + d.Message)));
        return faces[0];
    }

    /// <summary>A Microsoft <c>kern</c> table of version 0 with one horizontal format 0 subtable of the pairs, sorted as the format requires.</summary>
    public static byte[] Kern(params (int Left, int Right, int Value)[] pairs)
    {
        (int Left, int Right, int Value)[] sorted = [.. pairs.OrderBy(static p => (p.Left << 16) | p.Right)];
        int searchRange = 1;
        int entrySelector = 0;
        while (searchRange * 2 <= sorted.Length)
        {
            searchRange *= 2;
            entrySelector++;
        }

        var w = new TableWriter();
        w.U16(0, 1);
        w.U16(0, 6 + 8 + (6 * sorted.Length), 0x0001);
        w.U16(sorted.Length, searchRange * 6, entrySelector, (sorted.Length - searchRange) * 6);
        foreach ((int left, int right, int value) in sorted)
        {
            w.U16(left, right, value & 0xFFFF);
        }

        return w.ToArray();
    }

    /// <summary>A pair adjustment subtable of format 1 that adds <paramref name="value"/> to the x advance of the first glyph of one pair.</summary>
    public static Action<TableWriter> PairAdjustment(int first, int second, int value)
    {
        return w =>
        {
            int subtable = w.Position;
            w.U16(1);
            int coverage = w.Offset16();
            w.U16(0x0004, 0, 1);
            int set = w.Offset16();
            w.Here16(set, subtable);
            w.U16(1, second, value & 0xFFFF);
            w.Here16(coverage, subtable);
            w.Coverage1(first);
        };
    }

    /// <summary>A mark-to-base subtable: one mark class, each mark anchored at (x, y) and each base at its anchor.</summary>
    public static Action<TableWriter> MarkToBase((int Glyph, int X, int Y)[] marks, (int Glyph, int X, int Y)[] bases)
    {
        return w =>
        {
            (int Glyph, int X, int Y)[] sortedMarks = [.. marks.OrderBy(static m => m.Glyph)];
            (int Glyph, int X, int Y)[] sortedBases = [.. bases.OrderBy(static b => b.Glyph)];
            int subtable = w.Position;
            w.U16(1);
            int markCoverage = w.Offset16();
            int baseCoverage = w.Offset16();
            w.U16(1);
            int markArray = w.Offset16();
            int baseArray = w.Offset16();
            w.Here16(markCoverage, subtable);
            w.Coverage1([.. sortedMarks.Select(static m => m.Glyph)]);
            w.Here16(baseCoverage, subtable);
            w.Coverage1([.. sortedBases.Select(static b => b.Glyph)]);

            w.Here16(markArray, subtable);
            int marksAt = w.Position;
            w.U16(sortedMarks.Length);
            int[] markAnchors = [.. sortedMarks.Select(_ => { w.U16(0); return w.Offset16(); })];
            for (int i = 0; i < sortedMarks.Length; i++)
            {
                w.Here16(markAnchors[i], marksAt);
                w.U16(1, sortedMarks[i].X, sortedMarks[i].Y);
            }

            w.Here16(baseArray, subtable);
            int basesAt = w.Position;
            w.U16(sortedBases.Length);
            int[] baseAnchors = [.. sortedBases.Select(_ => w.Offset16())];
            for (int i = 0; i < sortedBases.Length; i++)
            {
                w.Here16(baseAnchors[i], basesAt);
                w.U16(1, sortedBases[i].X, sortedBases[i].Y);
            }
        };
    }

    /// <summary>A single substitution subtable of format 1.</summary>
    public static Action<TableWriter> SingleDelta(int[] coverage, int delta)
    {
        return w =>
        {
            int subtable = w.Position;
            w.U16(1);
            int field = w.Offset16();
            w.U16(delta & 0xFFFF);
            w.Here16(field, subtable);
            w.Coverage1(coverage);
        };
    }

    /// <summary>A single substitution subtable of format 2 for one glyph.</summary>
    public static Action<TableWriter> Single(int glyph, int substitute)
    {
        return w =>
        {
            int subtable = w.Position;
            w.U16(2);
            int field = w.Offset16();
            w.U16(1, substitute);
            w.Here16(field, subtable);
            w.Coverage1(glyph);
        };
    }

    /// <summary>A multiple substitution subtable for one glyph.</summary>
    public static Action<TableWriter> Multiple(int glyph, params int[] sequence)
    {
        return w =>
        {
            int subtable = w.Position;
            w.U16(1);
            int field = w.Offset16();
            w.U16(1);
            int sequenceField = w.Offset16();
            w.Here16(field, subtable);
            w.Coverage1(glyph);
            w.Here16(sequenceField, subtable);
            w.U16(sequence.Length).U16(sequence);
        };
    }

    /// <summary>A ligature substitution subtable with one ligature.</summary>
    public static Action<TableWriter> Ligature(int first, int ligature, params int[] others)
    {
        return w =>
        {
            int subtable = w.Position;
            w.U16(1);
            int field = w.Offset16();
            w.U16(1);
            int setField = w.Offset16();
            w.Here16(field, subtable);
            w.Coverage1(first);
            w.Here16(setField, subtable);
            int set = w.Position;
            w.U16(1);
            int ligatureField = w.Offset16();
            w.Here16(ligatureField, set);
            w.U16(ligature, others.Length + 1).U16(others);
        };
    }

    /// <summary>A sequence context subtable of format 3 (GSUB type 5, GPOS type 7).</summary>
    public static Action<TableWriter> Context(int[][] input, params (int Sequence, int Lookup)[] records)
    {
        return w =>
        {
            int subtable = w.Position;
            w.U16(3, input.Length, records.Length);
            int[] fields = [.. input.Select(_ => w.Offset16())];
            foreach ((int sequence, int lookup) in records)
            {
                w.U16(sequence, lookup);
            }

            for (int i = 0; i < input.Length; i++)
            {
                w.Here16(fields[i], subtable);
                w.Coverage1(input[i]);
            }
        };
    }

    private static ushort GlyphOf(int codePoint)
    {
        Assert.IsTrue(s_original.Value.TryGetGlyph(codePoint, out ushort glyph), "Noto Sans Hebrew maps U+" + codePoint.ToString("X4", System.Globalization.CultureInfo.InvariantCulture));
        return glyph;
    }
}
