// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Testing;
using PowerSharp.Text.Caching;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Shaping;
using PowerSharp.Text.Tests.Fonts.OpenType;
using PowerSharp.Text.Tests.Fonts.Variations;

namespace PowerSharp.Text.Tests.Shaping;

/// <summary>
/// Shaping at a variation instance (T12.15.05, FR-LYT-151, FR-LYT-333). In the test font, 'a' is glyph 1 (advance 900); from half of the
/// way to the heaviest weight, <c>rvrn</c> replaces it by glyph 4 (advance 300). <c>HVAR</c> adds 100 and 40 to the advances of these
/// glyphs at the heaviest weight, and <c>GPOS</c> moves the advance by 50 plus 20 at the heaviest weight.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class FeatureVariationTests
{
    private const int One = VariationCoordinates.One;

    private static readonly byte[] s_font = VariableFontTestData.Font(
        vertical: false,
        ("GSUB", LayoutTestData.LayoutTable([("rvrn", [])], [LayoutTestData.Lookup(1, 0, Delta(glyph: 1, delta: 3))], Variations)),
        ("GPOS", LayoutTestData.LayoutTable([("dist", [0])], [LayoutTestData.Lookup(1, 0, Adjust)])),
        ("GDEF", Gdef()),
        ("HVAR", VariableFontTestData.MetricsVariations(
            vertical: false,
            VariableFontTestData.Store(VariableFontTestData.WeightAndWidthRegions, [[0, 0], [100, 0], [0, 0], [0, 0], [40, 0]]))));

    [TestMethod]
    [Requirement("FR-LYT-151")]
    [DataRow(0, 1, 950)]
    [DataRow(One / 4, 1, 980)]
    [DataRow(One / 2, 4, 320 + 50 + 10)]
    [DataRow(One, 4, 340 + 50 + 20)]
    public void TheInstanceSelectsLookupsAndDeltas(int weight, int glyph, int advance)
    {
        FontFace face = FontFace.Load(s_font).Single();

        ShapedText shaped = TextShaper.Shared.Shape("a", 0, 1, Request(face, weight));

        // GPOS moves glyph 1, which is not there once rvrn replaced it.
        int expected = glyph == 1 ? advance : advance - 50 - (int)Math.Round(20d * weight / One);
        Assert.AreEqual((ushort)glyph, shaped.GlyphIds[0]);
        Assert.AreEqual(expected, shaped.Positions[0].XAdvance);
    }

    [TestMethod]
    [Requirement("FR-LYT-333")]
    public void TheCacheKeepsInstancesApart()
    {
        FontFace face = FontFace.Load(s_font).Single();
        var cache = new ShapingCache();

        ushort light = cache.Shape("a", 0, 1, Request(face, 0)).GlyphIds[0];
        ushort heavy = cache.Shape("a", 0, 1, Request(face, One)).GlyphIds[0];
        ushort again = cache.Shape("a", 0, 1, Request(face, One)).GlyphIds[0];

        Assert.AreEqual((ushort)1, light);
        Assert.AreEqual((ushort)4, heavy);
        Assert.AreEqual((ushort)4, again);
    }

    [TestMethod]
    [Requirement("FR-LYT-333")]
    public void MetricsAreTheSameFromTheCacheOfTheInstance()
    {
        FontFace face = FontFace.Load(s_font).Single();
        var heavy = VariationCoordinates.FromNormalized([One]);

        Assert.AreEqual(1000, face.GetGlyphMetrics(1, heavy).Advance);
        Assert.AreEqual(1000, face.GetGlyphMetrics(1, heavy).Advance);
        Assert.AreEqual(900, face.GetGlyphMetrics(1).Advance);
    }

    private static ShapingRequest Request(FontFace face, int weight)
    {
        return new ShapingRequest(face, 100, TextDirection.LeftToRight, ScriptTag.Unspecified, LanguageSystemTag.FromLanguage("tr"), Vertical: false)
        {
            Coordinates = VariationCoordinates.FromNormalized([weight]),
        };
    }

    private static Action<TableWriter> Delta(int glyph, int delta)
    {
        return w =>
        {
            int start = w.Position;
            w.U16(1);
            int coverage = w.Offset16();
            w.U16(delta);
            w.Here16(coverage, start);
            w.Coverage1(glyph);
        };
    }

    // One record: from half of the way to the heaviest weight, feature 0 has lookup 0.
    private static void Variations(TableWriter w, int start)
    {
        w.U16(1, 0);
        w.U32(1);
        int conditions = w.Offset32();
        int substitutions = w.Offset32();
        w.Here32(conditions, start);
        int set = w.Position;
        w.U16(1);
        int condition = w.Offset32();
        w.Here32(condition, set);
        w.U16(1, 0, 0x2000, 0x4000);
        w.Here32(substitutions, start);
        int table = w.Position;
        w.U16(1, 0, 1, 0);
        int alternate = w.Offset32();
        w.Here32(alternate, table);
        w.U16(0, 1, 0);
    }

    // Single positioning: XAdvance 50 with a variation index (delta set 0, 0) for glyph 1.
    private static void Adjust(TableWriter w)
    {
        int start = w.Position;
        w.U16(1);
        int coverage = w.Offset16();
        w.U16(0x0044, 50);
        int device = w.Offset16();
        w.Here16(device, start);
        w.U16(0, 0, 0x8000);
        w.Here16(coverage, start);
        w.Coverage1(1);
    }

    private static byte[] Gdef()
    {
        var w = new TableWriter();
        w.U16(1, 3, 0, 0, 0, 0, 0);
        int store = w.Offset32();
        w.Here32(store, 0);
        return [.. w.ToArray(), .. VariableFontTestData.Store(VariableFontTestData.WeightAndWidthRegions, [[20, 0]])];
    }
}
