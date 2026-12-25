// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Text;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Shaping;
using PowerSharp.Text.Tests.Fonts.OpenType;

namespace PowerSharp.Text.Tests.Shaping;

/// <summary>
/// The shaping buffer and its first stages (T12.04.01): normalization of decomposed and precomposed input against what the face maps,
/// character-to-glyph mapping with variation sequences, mirroring in right-to-left items, and grapheme-merged, monotonic cluster maps.
/// </summary>
/// <remarks>
/// The faces are built from the tables of the bundled Noto Sans Hebrew (spec 36 FR-TST-005, never system fonts) with a character map
/// written by the test, so every expected glyph ID is the one the test put into the <c>cmap</c>; the expected characters come from the
/// Unicode Character Database values written next to them.
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class ShapingBufferTests
{
    private const string BaseFont = "Noto Sans Hebrew";
    private const int CombiningAcute = 0x0301;
    private const int CombiningGrave = 0x0300;
    private const int CombiningDotBelow = 0x0323;
    private const int Snowman = 0x2603;

    private static readonly (uint Selector, (uint Start, int Additional)[] Defaults, (uint CodePoint, int Glyph)[] NonDefaults)[] s_snowmanSequences =
    [
        (0xFE0E, [(Snowman, 0)], []),
        (0xFE0F, [], [(Snowman, 16)]),
    ];

    private static readonly Dictionary<int, int> s_latin = new()
    {
        ['A'] = 1,
        ['e'] = 2,
        [CombiningAcute] = 3,
        [0x00E9] = 4, // LATIN SMALL LETTER E WITH ACUTE = e + U+0301
        [CombiningDotBelow] = 5,
        ['a'] = 6,
        ['('] = 7,
        [')'] = 8,
        ['['] = 9,
        [']'] = 10,
        [0x2264] = 11, // LESS-THAN OR EQUAL TO; its mirror U+2265 is not mapped
        [0x212B] = 12, // ANGSTROM SIGN, canonical singleton of U+00C5
        [Snowman] = 13,
        ['b'] = 14,
        [CombiningGrave] = 15,
        [0x1100] = 17, // HANGUL CHOSEONG KIYEOK
        [0x1161] = 18, // HANGUL JUNGSEONG A
        [0xFFFD] = 20,
    };

    [TestMethod]
    [Requirement("FR-LYT-141")]
    [Requirement("FR-LYT-149")]
    public void Precomposed_FaceWithTheComposite_KeepsOneGlyph()
    {
        FontFace face = SyntheticFace(s_latin);

        ShapedText shaped = Shape(Text(0x00E9), face);

        AssertGlyphs(shaped, 4);
        AssertClusters(shaped, 0);
        Assert.AreEqual(new Range(0, 1), shaped.GetClusterRange(0));
    }

    [TestMethod]
    [Requirement("FR-LYT-141")]
    [Requirement("FR-LYT-149")]
    public void Decomposed_FaceWithTheComposite_IsRecomposed()
    {
        FontFace face = SyntheticFace(s_latin);

        ShapedText shaped = Shape(Text('A', 'e', CombiningAcute), face);

        AssertGlyphs(shaped, 1, 4);
        AssertClusters(shaped, 0, 1);
        Assert.AreEqual(new Range(1, 3), shaped.GetClusterRange(1));
    }

    [TestMethod]
    [Requirement("FR-LYT-141")]
    [Requirement("FR-LYT-149")]
    public void Precomposed_FaceWithoutTheComposite_IsDecomposedIntoOneCluster()
    {
        FontFace face = SyntheticFace(Without(s_latin, 0x00E9));

        ShapedText shaped = Shape(Text('A', 0x00E9), face);

        AssertGlyphs(shaped, 1, 2, 3);
        AssertClusters(shaped, 0, 1, 1);
        CollectionAssert.AreEqual(new[] { GlyphFlags.None, GlyphFlags.None, GlyphFlags.Mark }, shaped.Flags.ToArray());
        Assert.AreEqual(new Range(1, 2), shaped.GetClusterRange(1));
        Assert.AreEqual(new Range(1, 2), shaped.GetClusterRange(2));
    }

    [TestMethod]
    [Requirement("FR-LYT-141")]
    public void Decomposed_FaceWithoutTheComposite_StaysDecomposed()
    {
        FontFace face = SyntheticFace(Without(s_latin, 0x00E9));

        ShapedText shaped = Shape(Text('e', CombiningAcute), face);

        AssertGlyphs(shaped, 2, 3);
        AssertClusters(shaped, 0, 0);
    }

    [TestMethod]
    [Requirement("FR-LYT-141")]
    public void Marks_AreReorderedCanonically()
    {
        // U+0323 has combining class 220 (below) and U+0301 class 230 (above): canonical order puts the dot below first. The face has
        // no precomposed a with dot below (U+1EA1), so nothing composes.
        FontFace face = SyntheticFace(s_latin);

        ShapedText shaped = Shape(Text('a', CombiningAcute, CombiningDotBelow), face);

        AssertGlyphs(shaped, 6, 5, 3);
        AssertClusters(shaped, 0, 0, 0);
        Assert.AreEqual(new Range(0, 3), shaped.GetClusterRange(2));
    }

    [TestMethod]
    [Requirement("FR-LYT-141")]
    public void Composition_TakesOnlyCompositesTheFaceMaps()
    {
        // e + U+0323 + U+0301: e with dot below (U+1EB9) is not in the face, so the acute, not blocked by the class-220 dot, composes
        // with the e into U+00E9, which the face maps: e with acute, then the dot below.
        FontFace face = SyntheticFace(s_latin);

        ShapedText shaped = Shape(Text('e', CombiningAcute, CombiningDotBelow), face);

        AssertGlyphs(shaped, 4, 5);
        AssertClusters(shaped, 0, 0);
    }

    [TestMethod]
    [Requirement("FR-LYT-141")]
    public void Singleton_TheFaceMaps_IsNotDecomposed()
    {
        // U+212B ANGSTROM SIGN decomposes canonically to the single code point U+00C5, which the face does not have.
        FontFace face = SyntheticFace(s_latin);

        ShapedText shaped = Shape(Text(0x212B), face);

        AssertGlyphs(shaped, 12);
    }

    [TestMethod]
    [Requirement("FR-LYT-141")]
    public void Hangul_IsComposedOrDecomposedAsTheFaceMaps()
    {
        // U+AC00 HANGUL SYLLABLE GA is U+1100 U+1161 (Unicode Standard section 3.12).
        FontFace jamoOnly = SyntheticFace(s_latin);
        FontFace syllable = SyntheticFace(new Dictionary<int, int>(s_latin) { [0xAC00] = 19 });

        ShapedText decomposed = Shape(Text(0xAC00), jamoOnly);
        ShapedText composed = Shape(Text(0x1100, 0x1161), syllable);

        AssertGlyphs(decomposed, 17, 18);
        AssertClusters(decomposed, 0, 0);
        AssertGlyphs(composed, 19);
        Assert.AreEqual(new Range(0, 2), composed.GetClusterRange(0));
    }

    [TestMethod]
    [Requirement("FR-LYT-141")]
    public void Unmapped_AndUnpairedSurrogate_GetGlyphZeroAndReplacementCharacter()
    {
        FontFace face = SyntheticFace(s_latin);

        ShapedText shaped = Shape(Text('z', 0xD800, 'A'), face);

        // 'z' is not in the face; the unpaired surrogate is read as U+FFFD, which the face maps to glyph 20.
        AssertGlyphs(shaped, 0, 20, 1);
        AssertClusters(shaped, 0, 1, 2);
    }

    [TestMethod]
    [Requirement("FR-LYT-141")]
    [Requirement("FR-LYT-149")]
    public void VariationSequence_ListedNonDefault_TakesTheSequenceGlyph()
    {
        FontFace face = SyntheticFace(s_latin, s_snowmanSequences);

        ShapedText shaped = Shape(Text(Snowman, 0xFE0F), face);

        // The selector keeps its own entry (glyph 0, not mapped) in the snowman's cluster until the finishing stage hides it; this face
        // has no space glyph to make it invisible with, so it is removed and the snowman's cluster keeps both characters.
        AssertGlyphs(shaped, 16);
        AssertClusters(shaped, 0);
        Assert.AreEqual(new Range(0, 2), shaped.GetClusterRange(0));
    }

    [TestMethod]
    [Requirement("FR-LYT-141")]
    public void VariationSequence_DefaultOrNotListed_TakesTheBaseGlyph()
    {
        FontFace face = SyntheticFace(s_latin, s_snowmanSequences);

        ShapedText byDefault = Shape(Text(Snowman, 0xFE0E), face);
        ShapedText notListed = Shape(Text(Snowman, 0xE0100), face);
        ShapedText noFormat14 = Shape(Text(Snowman, 0xFE0F), SyntheticFace(s_latin));

        // The selectors are hidden: the face has no space glyph, so their entries are removed (DefaultIgnorables).
        AssertGlyphs(byDefault, 13);
        AssertGlyphs(notListed, 13);
        AssertClusters(notListed, 0);
        Assert.AreEqual(new Range(0, 3), notListed.GetClusterRange(0));
        AssertGlyphs(noFormat14, 13);
    }

    [TestMethod]
    [Requirement("FR-LYT-141")]
    [Requirement("FR-LYT-149")]
    public void MirroredBrackets_RightToLeft_TakeTheMirrorGlyphInVisualOrder()
    {
        FontFace face = SyntheticFace(s_latin);

        ShapedText rtl = Shape("(a]", face, TextDirection.RightToLeft);
        ShapedText ltr = Shape("(a]", face);

        // Logical: '(' -> ')' (8), 'a' (6), ']' -> '[' (9); visual order reverses them.
        AssertGlyphs(rtl, 9, 6, 8);
        AssertClusters(rtl, 2, 1, 0);
        Assert.AreEqual(TextDirection.RightToLeft, rtl.Direction);
        Assert.AreEqual(new Range(2, 3), rtl.GetClusterRange(0));
        Assert.AreEqual(new Range(0, 1), rtl.GetClusterRange(2));
        AssertGlyphs(ltr, 7, 6, 10);
        AssertClusters(ltr, 0, 1, 2);
    }

    [TestMethod]
    [Requirement("FR-LYT-141")]
    public void Mirroring_MirrorNotInTheFace_KeepsTheGlyph()
    {
        FontFace face = SyntheticFace(s_latin);

        ShapedText shaped = Shape(Text(0x2264), face, TextDirection.RightToLeft);

        AssertGlyphs(shaped, 11);
    }

    [TestMethod]
    [Requirement("FR-LYT-141")]
    public void Mirroring_FaceWithRtlm_MirrorsTheCharactersWithAPairAnyway()
    {
        // A GSUB with 'rtlm' in every language system (chapter 12 section 6.8). OpenType mirrors characters with a Bidi_Mirroring_Glyph first and leaves only the others to the
        // feature, so '(' and ']' are exchanged: a font has no need to repeat them there. The 'latn' script has only the 'TRK ' language system, so the item asks for Turkish.
        byte[] gsub = LayoutTestData.LayoutTable([("rtlm", [])], []);
        FontFace face = SyntheticFace(s_latin, gsub: gsub);

        ShapedText shaped = Shape("(a]", face, TextDirection.RightToLeft, LanguageSystemTag.FromLanguage("tr"));
        ShapedText common = Shape("(]", face, TextDirection.RightToLeft);

        AssertGlyphs(shaped, 9, 6, 8);

        // Only Common characters: no script tag, so the 'DFLT' script and its default language system, which has 'rtlm'.
        AssertGlyphs(common, 9, 8);
    }

    [TestMethod]
    [Requirement("FR-LYT-141")]
    public void Mirroring_ImageTheFaceDoesNotMap_IsLeftToRtlm()
    {
        // Glyph 11 is that of U+2264, whose mirror image U+2265 the face does not map; its 'rtlm' has a form for it.
        byte[] gsub = LayoutTestData.LayoutTable([("rtlm", [0])], [LayoutTestData.Lookup(1, 0, ShapingTestFaces.Single(11, 6))]);
        FontFace face = SyntheticFace(s_latin, gsub: gsub);

        AssertGlyphs(Shape(Text(0x2264), face, TextDirection.RightToLeft), 6);
        AssertGlyphs(Shape(Text(0x2264), face, TextDirection.LeftToRight), 11);
    }

    [TestMethod]
    [Requirement("FR-LYT-141")]
    [Requirement("FR-LYT-144")]
    public void Mirroring_RtlmNotInTheChosenLanguageSystem_MirrorsTheCharacters()
    {
        // The 'latn' script of the GSUB has no default language system, so a Latin item without a language gets no feature and the
        // characters are mirrored: '(' -> ')' (8), ']' -> '[' (9).
        byte[] gsub = LayoutTestData.LayoutTable([("rtlm", [])], []);
        FontFace face = SyntheticFace(s_latin, gsub: gsub);

        ShapedText shaped = Shape("(a]", face, TextDirection.RightToLeft);

        AssertGlyphs(shaped, 9, 6, 8);
    }

    [TestMethod]
    [Requirement("FR-LYT-149")]
    public void ClusterMap_ContextOffsets_AreIndexesInTheContext()
    {
        FontFace face = SyntheticFace(Without(s_latin, 0x00E9));
        string context = Text('x', 'y', 'A', 'b', CombiningGrave, CombiningAcute, 'e', CombiningAcute, 'z');

        // The item (A, b with grave and acute, e with acute) starts at 2 and ends at 8.
        ShapedText shaped = TextShaper.Shared.Shape(context, 2, 6, new ShapingRequest(face, 12, TextDirection.LeftToRight, ScriptTag.Unspecified, LanguageSystemTag.Default, false));

        AssertGlyphs(shaped, 1, 14, 15, 3, 2, 3);
        AssertClusters(shaped, 2, 3, 3, 3, 6, 6);
        Assert.AreEqual(2, shaped.TextStart);
        Assert.AreEqual(6, shaped.TextLength);
        Assert.AreEqual(new Range(2, 3), shaped.GetClusterRange(0));
        Assert.AreEqual(new Range(3, 6), shaped.GetClusterRange(2));
        Assert.AreEqual(new Range(6, 8), shaped.GetClusterRange(5));
        Assert.AreEqual(Text('b', CombiningGrave, CombiningAcute), context[shaped.GetClusterRange(1)]);
    }

    [TestMethod]
    [Requirement("FR-LYT-140")]
    public void Positions_StartFromTheFaceAdvances()
    {
        FontFace face = SyntheticFace(s_latin);

        ShapedText horizontal = Shape("Ae", face);
        ShapedText vertical = TextShaper.Shared.Shape("Ae", 0, 2, new ShapingRequest(face, 12, TextDirection.LeftToRight, ScriptTag.Unspecified, LanguageSystemTag.Default, true));

        GlyphPosition[] expected =
        [
            new(face.GetGlyphMetrics(1).Advance, 0, 0, 0),
            new(face.GetGlyphMetrics(2).Advance, 0, 0, 0),
        ];
        CollectionAssert.AreEqual(expected, horizontal.Positions.ToArray());
        Assert.IsGreaterThan(0, expected[0].XAdvance);
        GlyphPosition[] expectedVertical =
        [
            new(0, -face.GetGlyphMetrics(1, vertical: true).Advance, 0, 0),
            new(0, -face.GetGlyphMetrics(2, vertical: true).Advance, 0, 0),
        ];
        CollectionAssert.AreEqual(expectedVertical, vertical.Positions.ToArray());
        Assert.IsTrue(vertical.IsVertical);
    }

    [TestMethod]
    [Requirement("FR-LYT-141")]
    public void RealFont_PrecomposedAndDecomposed_ShapeAlike()
    {
        FontFace face = LoadSingle(TestFontFiles.Get("Noto Sans").ReadAllBytes());
        Assert.IsTrue(face.TryGetGlyph(0x00E9, out ushort composite));

        ShapedText precomposed = Shape(Text(0x00E9), face);
        ShapedText decomposed = Shape(Text('e', CombiningAcute), face);

        CollectionAssert.AreEqual(new[] { composite }, precomposed.GlyphIds.ToArray());
        CollectionAssert.AreEqual(new[] { composite }, decomposed.GlyphIds.ToArray());
        Assert.AreEqual(new Range(0, 2), decomposed.GetClusterRange(0));
    }

    [TestMethod]
    [Requirement("FR-LYT-140")]
    public void Shape_EmptyItem_GivesNoGlyphs()
    {
        FontFace face = SyntheticFace(s_latin);

        ShapedText shaped = TextShaper.Shared.Shape("abc", 3, 0, new ShapingRequest(face, 12, TextDirection.LeftToRight, ScriptTag.Unspecified, LanguageSystemTag.Default, false));

        Assert.AreEqual(0, shaped.GlyphCount);
        Assert.AreEqual(3, shaped.TextStart);
    }

    [TestMethod]
    [Requirement("FR-LYT-140")]
    public void Shape_InvalidArguments_Throw()
    {
        FontFace face = SyntheticFace(s_latin);
        var request = new ShapingRequest(face, 12, TextDirection.LeftToRight, ScriptTag.Unspecified, LanguageSystemTag.Default, false);

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => TextShaper.Shared.Shape("abc", -1, 1, request));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => TextShaper.Shared.Shape("abc", 2, 2, request));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => TextShaper.Shared.Shape("abc", 4, 0, request));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => TextShaper.Shared.Shape("abc", 0, 1, request with { EmSize = float.NaN }));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => TextShaper.Shared.Shape("abc", 0, 1, request with { EmSize = 0 }));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => TextShaper.Shared.Shape("abc", 0, 1, request with { Direction = (TextDirection)7 }));
        Assert.ThrowsExactly<ArgumentException>(() => TextShaper.Shared.Shape("abc", 0, 1, default));
        ShapedText shaped = Shape("ab", face);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => shaped.GetClusterRange(2));
    }

    [TestMethod]
    [Requirement("FR-LYT-149")]
    [DataRow(new[] { 0, 1, 2, 3 }, new[] { 0, 1, 2, 3 })]
    [DataRow(new[] { 0, 5, 3, 5 }, new[] { 0, 3, 3, 3 })]
    [DataRow(new[] { 3, 2, 1, 0 }, new[] { 0, 0, 0, 0 })]
    [DataRow(new[] { 0, 2, 1, 4, 6, 5, 7 }, new[] { 0, 1, 1, 4, 5, 5, 7 })]
    [DataRow(new[] { 0, 0, 4, 1, 1, 9 }, new[] { 0, 0, 1, 1, 1, 9 })]
    public void MakeClustersMonotonic_MergesEveryCrossingRun(int[] clusters, int[] expected)
    {
        ShapingBuffer buffer = Buffer(clusters);

        buffer.MakeClustersMonotonic();

        CollectionAssert.AreEqual(expected, Clusters(buffer));
    }

    [TestMethod]
    [Requirement("FR-LYT-149")]
    [DataRow(new[] { 0, 1, 1, 2, 3, 3 }, 2, 4, new[] { 0, 1, 1, 1, 3, 3 })]
    [DataRow(new[] { 0, 1, 1, 2, 3, 3 }, 3, 5, new[] { 0, 1, 1, 2, 2, 2 })]
    [DataRow(new[] { 0, 1, 2 }, 1, 2, new[] { 0, 1, 2 })]
    [DataRow(new[] { 4, 2, 7 }, 0, 3, new[] { 2, 2, 2 })]
    public void MergeClusters_ExtendsToTheWholeClustersAtBothEnds(int[] clusters, int start, int end, int[] expected)
    {
        ShapingBuffer buffer = Buffer(clusters);

        buffer.MergeClusters(start, end);

        CollectionAssert.AreEqual(expected, Clusters(buffer));
    }

    [TestMethod]
    [Requirement("FR-LYT-153")]
    public void Buffer_StopsAtMaxBufferFactorGlyphsPerCodeUnit()
    {
        var buffer = new ShapingBuffer(0, 2, TextDirection.LeftToRight, false);
        int added = 0;
        while (buffer.TryAdd('a', 0))
        {
            added++;
        }

        Assert.AreEqual(2 * ShapingBuffer.MaxBufferFactor, added);
        Assert.AreEqual(added, buffer.Count);
    }

    private static ShapedText Shape(string text, FontFace face, TextDirection direction = TextDirection.LeftToRight, LanguageSystemTag language = default)
    {
        return TextShaper.Shared.Shape(text, 0, text.Length, new ShapingRequest(face, 12, direction, ScriptTag.Unspecified, language, false));
    }

    private static string Text(params int[] codePoints)
    {
        var builder = new StringBuilder();
        foreach (int codePoint in codePoints)
        {
            // A surrogate code point is written as the unpaired code unit it is.
            builder.Append(codePoint is >= 0xD800 and <= 0xDFFF ? ((char)codePoint).ToString() : char.ConvertFromUtf32(codePoint));
        }

        return builder.ToString();
    }

    private static void AssertClusters(ShapedText shaped, params int[] expected)
    {
        CollectionAssert.AreEqual(expected, shaped.Clusters.ToArray());
    }

    private static void AssertGlyphs(ShapedText shaped, params int[] expected)
    {
        CollectionAssert.AreEqual(expected, shaped.GlyphIds.ToArray().Select(static glyph => (int)glyph).ToArray());
    }

    private static ShapingBuffer Buffer(int[] clusters)
    {
        var buffer = new ShapingBuffer(0, clusters.Length, TextDirection.LeftToRight, false);
        foreach (int cluster in clusters)
        {
            Assert.IsTrue(buffer.TryAdd('a', cluster));
        }

        return buffer;
    }

    private static int[] Clusters(ShapingBuffer buffer)
    {
        return [.. buffer.Info.ToArray().Select(static info => info.Cluster)];
    }

    private static Dictionary<int, int> Without(Dictionary<int, int> map, int codePoint)
    {
        var copy = new Dictionary<int, int>(map);
        copy.Remove(codePoint);
        return copy;
    }

    /// <summary>A face with the tables of the base font, its own <c>cmap</c> (format 12, and format 14 when sequences are given) and no layout tables but an optional <c>GSUB</c>.</summary>
    private static FontFace SyntheticFace(
        IReadOnlyDictionary<int, int> map,
        (uint Selector, (uint Start, int Additional)[] Defaults, (uint CodePoint, int Glyph)[] NonDefaults)[]? sequences = null,
        byte[]? gsub = null)
    {
        List<(string Tag, byte[] Data)> tables = [.. ReadTables(TestFontFiles.Get(BaseFont).ReadAllBytes()).Where(static t => t.Tag is not ("cmap" or "GSUB" or "GPOS" or "GDEF"))];
        List<(uint Start, uint End, uint Glyph)> groups = [.. map.OrderBy(static p => p.Key).Select(static p => ((uint)p.Key, (uint)p.Key, (uint)p.Value))];
        List<(int Platform, int Encoding, byte[] Subtable)> subtables = [];
        if (sequences is not null)
        {
            subtables.Add((0, 5, TableBytes.CmapFormat14(sequences)));
        }

        subtables.Add((3, 10, TableBytes.CmapFormat12(12, groups)));
        tables.Add(("cmap", TableBytes.Cmap([.. subtables])));
        if (gsub is not null)
        {
            tables.Add(("GSUB", gsub));
        }

        FontFace face = LoadSingle(SfntTestFonts.Font(SfntTestFonts.TrueType, tables));
        Assert.IsGreaterThan(map.Values.Max(), face.GlyphCount);
        return face;
    }

    private static FontFace LoadSingle(byte[] data)
    {
        var sink = new CollectingDiagnosticsSink();
        IReadOnlyList<FontFace> faces = FontFace.Load(data, new FontLoadOptions { Diagnostics = sink });
        Assert.HasCount(1, faces, string.Join("; ", sink.Diagnostics.Select(static d => d.Code.Value + " " + d.Message)));
        return faces[0];
    }

    private static List<(string Tag, byte[] Data)> ReadTables(byte[] font)
    {
        int count = BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(4));
        var tables = new List<(string Tag, byte[] Data)>(count);
        for (int i = 0; i < count; i++)
        {
            int record = 12 + (16 * i);
            string tag = Encoding.ASCII.GetString(font, record, 4);
            int offset = (int)BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(record + 8));
            int length = (int)BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(record + 12));
            tables.Add((tag, font.AsSpan(offset, length).ToArray()));
        }

        return tables;
    }
}
