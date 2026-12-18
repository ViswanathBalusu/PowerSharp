// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Numerics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;
using PowerSharp.Text.Embedding;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Fonts.OpenType.Cff;
using PowerSharp.Text.Fonts.OpenType.Layout;
using PowerSharp.Text.Tests.Fonts;
using PowerSharp.Text.Tests.Fonts.OpenType;
using PowerSharp.Text.Tests.Fonts.Variations;
using static PowerSharp.Text.Tests.Fonts.Variations.VariableFontTestData;

namespace PowerSharp.Text.Tests.Embedding;

/// <summary>
/// Static instances of variable fonts for targets that cannot carry variations (T12.15.06, FR-LYT-364, spec 27 FR-PDF-211): the
/// instanced outlines are compared with the outlines of the variable face at the same coordinates, the metrics with values worked out by
/// hand from the test tables of <see cref="VariableFontTestData"/>, and the layout tables byte by byte.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class StaticInstancerTests
{
    private static readonly VariationCoordinates s_wght1 = VariationCoordinates.FromNormalized([One]);
    private static readonly VariationCoordinates s_halfHalf = VariationCoordinates.FromNormalized([OneHalf, OneHalf]);
    private static readonly string[] s_variationTags = ["fvar", "gvar", "avar", "cvar", "HVAR", "VVAR", "MVAR", "STAT", "CFF2"];
    private static readonly string[] s_kept = ["glyf", "loca", "head", "hhea", "hmtx", "maxp", "cmap", "name", "OS/2", "post", "vhea", "vmtx"];

    // HVAR at (0.5, 0.5): 500; 900 + 20 - 5 = 915; 1000 + 25 = 1025; 1100 + 2.5 = 1102.5 -> 1103; 300 + 30 = 330.
    private static readonly int[] s_halfHalfAdvances = [500, 915, 1025, 1103, 330];

    public static IEnumerable<object[]> Instances =>
    [
        [new[] { One, 0 }],
        [new[] { OneHalf, OneHalf }],
        [new[] { 12288, One }],
        [new[] { -OneHalf, 0 }],
        [new[] { 4096, -One }],
    ];

    [TestMethod]
    [Requirement("FR-LYT-364")]
    [DynamicData(nameof(Instances))]
    public void TrueType_InstancedOutlines_MatchTheVariableOutlinesAtTheSameCoordinates(int[] location)
    {
        FontFace face = Load(Font(false, ("gvar", StandardGvar())));
        var coordinates = VariationCoordinates.FromNormalized(location);

        StaticInstance instance = StaticInstancer.Instantiate(face, coordinates);

        // Every point is rounded to whole units: 0.5 at most for simple glyphs, 0.25 + 0.25 for the half-scaled component of glyph 2
        // (point and offset delta both scaled by 0.5); the point-matched component of glyph 3 moves by the difference of two rounded points.
        double[] tolerance = [0, 0.5, 0.5, 1.5, 0];
        for (ushort glyph = 0; glyph < face.GlyphCount; glyph++)
        {
            AssertSamePath(face.GetOutline(glyph, coordinates), instance.Face.GetOutline(glyph), tolerance[glyph], glyph);
        }
    }

    [TestMethod]
    [Requirement("FR-LYT-364")]
    public void TrueType_AtWght1_TheDeltasAreWholeUnitsAndTheOutlinesAreExact()
    {
        FontFace face = Load(Font(false, ("gvar", StandardGvar())));

        StaticInstance instance = StaticInstancer.Instantiate(face, s_wght1);

        // At wght 1 T1 moves every point of glyph 1 by (10, 5); glyph 2 gets the component delta (20, 10) before its 0.5 scale.
        for (ushort glyph = 0; glyph < face.GlyphCount; glyph++)
        {
            Assert.AreEqual(face.GetOutline(glyph, s_wght1).Path.ToString(), instance.Face.GetOutline(glyph).Path.ToString(), $"glyph {glyph}");
        }

        Assert.AreEqual("M 10 5 L 10 105 L 110 105 L 110 5 Z M 210 5 L 310 45 L 410 105 Z M 510 5 L 610 5 L 560 85 Z M 710 5 L 810 5 L 760 85 Z", instance.Face.GetOutline(1).Path.ToString());

        // Without HVAR the phantom points give the advances (MetricVariationTests): 940 for glyph 1, 1050 for glyph 2, 360 for glyph 4.
        Assert.AreEqual(940, instance.Face.GetGlyphMetrics(1).Advance);
        Assert.AreEqual(1050, instance.Face.GetGlyphMetrics(2).Advance);
        Assert.AreEqual(360, instance.Face.GetGlyphMetrics(4).Advance);
        Assert.AreEqual(10, instance.Face.GetGlyphMetrics(1).SideBearing, "the left side bearing is the new xMin");
    }

    [TestMethod]
    [Requirement("FR-LYT-364")]
    public void TrueType_GoldenAtHalfAndHalf_RoundsHalvesAwayFromZero()
    {
        // The variable outline at (0.5, 0.5) is "M 101 1.5 L 101 105.5 L 207 105.5 L 207 1.5 Z M 210 2.5 L 315 46.5 L 420 112.5 Z
        // M 507.5 0 L 607.5 0 L 557.5 80 Z M 705 2.5 L 805 2.5 L 755 82.5 Z" (GvarTests); every .5 rounds away from zero.
        FontFace face = Load(Font(false, ("gvar", StandardGvar())));

        StaticInstance instance = StaticInstancer.Instantiate(face, s_halfHalf);

        Assert.AreEqual(
            "M 101 2 L 101 106 L 207 106 L 207 2 Z M 210 3 L 315 47 L 420 113 Z M 508 0 L 608 0 L 558 80 Z M 705 3 L 805 3 L 755 83 Z",
            instance.Face.GetOutline(1).Path.ToString());

        // The glyph header holds the box of the new points. head holds the union of every glyph: glyph 3 places its second component by
        // matching its point 0 (101, 2) to point 2 (207, 106) of the first, a move of (106, 104), so it reaches (805 + 106, 113 + 104).
        byte[] glyf = TableOf(instance.FontProgram, "glyf");
        byte[] loca = TableOf(instance.FontProgram, "loca");
        int glyph1 = Offset(loca, TableOf(instance.FontProgram, "head"), 1);
        Assert.AreEqual((4, 101, 0, 805, 113), (S16(glyf, glyph1), S16(glyf, glyph1 + 2), S16(glyf, glyph1 + 4), S16(glyf, glyph1 + 6), S16(glyf, glyph1 + 8)));
        Assert.AreEqual(0, U16(glyf, glyph1 + 10 + 8), "the instructions are left out");
        byte[] head = TableOf(instance.FontProgram, "head");
        Assert.AreEqual((101, 0, 911, 217), (S16(head, 36), S16(head, 38), S16(head, 40), S16(head, 42)));
        Assert.AreEqual(101, instance.Face.GetGlyphMetrics(1).SideBearing);
        Assert.AreEqual(920, instance.Face.GetGlyphMetrics(1).Advance);
    }

    [TestMethod]
    [Requirement("FR-LYT-364")]
    public void TrueType_VariationTablesAreDropped_AndTheInstanceIsStatic()
    {
        FontFace face = Load(Font(true, ("gvar", StandardGvar()), ("HVAR", Hvar()), ("MVAR", Mvar()), ("STAT", [0, 1, 0, 2]), ("avar", [0, 1, 0, 0, 0, 0, 0, 0]), ("cvar", [0, 1, 0, 0])));

        StaticInstance instance = StaticInstancer.Instantiate(face, s_halfHalf);

        string[] tags = Tags(instance.FontProgram);
        foreach (string tag in s_variationTags)
        {
            CollectionAssert.DoesNotContain(tags, tag);
        }

        CollectionAssert.IsSubsetOf(s_kept, tags);
        Assert.AreEqual(SfntTestFonts.TrueType, BinaryPrimitives.ReadUInt32BigEndian(instance.FontProgram.Span));
        Assert.IsEmpty(instance.Face.Axes);
        Assert.AreEqual(s_halfHalf, instance.Coordinates);
        Assert.AreEqual(FontOutlineFormat.TrueType, instance.Face.OutlineFormat);
    }

    [TestMethod]
    [Requirement("FR-LYT-364")]
    [Requirement("FR-LYT-332")]
    public void TrueType_MetricDeltasAreApplied()
    {
        FontFace face = Load(Font(true, ("gvar", StandardGvar()), ("HVAR", Hvar()), ("MVAR", Mvar())));

        StaticInstance instance = StaticInstancer.Instantiate(face, s_halfHalf);
        FontFace result = instance.Face;

        // HVAR at (0.5, 0.5): 500; 900 + 20 - 5 = 915; 1000 + 25 = 1025; 1100 + 2.5 = 1102.5 -> 1103; 300 + 30 = 330.
        int[] advances = [.. Enumerable.Range(0, 5).Select(g => result.GetGlyphMetrics((ushort)g).Advance)];
        CollectionAssert.AreEqual(s_halfHalfAdvances, advances);

        // hhea: the largest advance and five long metrics (no two trailing advances are equal).
        byte[] hhea = TableOf(instance.FontProgram, "hhea");
        Assert.AreEqual(1103, U16(hhea, 10));
        Assert.AreEqual(5, U16(hhea, 34));

        // vmtx from the phantom points (MetricVariationTests): glyph 1 advance 1020, top side bearing 52.5 -> 53.
        GlyphMetrics vertical = result.GetGlyphMetrics(1, default, vertical: true);
        Assert.AreEqual(1020, vertical.Advance);
        Assert.AreEqual(53, vertical.SideBearing);

        // MVAR at wght 0.5 halves every delta: hasc 1800 + 10, hdsc -400 - 5, hcla 1900 + 3.5 -> 1904, xhgt 1000 + 3, strs 50 + 5,
        // undo -150 - 2, unds 75 + 1.5 -> 77.
        FontMetrics metrics = result.Metrics;
        Assert.AreEqual((1810, -405, 1904, 1003, 55, -152, 77), (metrics.TypoAscender, metrics.TypoDescender, metrics.WinAscent, metrics.XHeight, metrics.StrikeoutSize, metrics.UnderlinePosition, metrics.UnderlineThickness));

        // OS/2: wght 0.5 is 400 + 0.5 * 500 = 650; wdth 0.5 is 100 + 0.5 * 25 = 112.5 %, width class 6; xAvgCharWidth is the mean of
        // the advances that are not zero, (500 + 915 + 1025 + 1103 + 330) / 5 = 774.6 -> 775.
        byte[] os2 = TableOf(instance.FontProgram, "OS/2");
        Assert.AreEqual((775, 650, 6), (S16(os2, 2), U16(os2, 4), U16(os2, 6)));
    }

    [TestMethod]
    [Requirement("FR-LYT-364")]
    public void NamedInstance_GivesTheUserValuesOfOs2()
    {
        // fvar with a named instance "Bold" at wght 700, wdth 100: normalized (300 / 500, 0) = (0.6, 0), 9830.4 -> 9830.
        FontFace face = Load(Font(false, ("gvar", StandardGvar())), fvar: FvarWithInstance());
        NamedInstance bold = face.NamedInstances.Single();

        StaticInstance instance = StaticInstancer.Instantiate(face, bold.Coordinates);

        byte[] os2 = TableOf(instance.FontProgram, "OS/2");
        Assert.AreEqual((700, 5), (U16(os2, 4), U16(os2, 6)));
        Assert.AreEqual(700u, EotCodec.Decode(EotCodec.Encode(instance.FontProgram.Span)).Weight);
    }

    [TestMethod]
    [Requirement("FR-LYT-364")]
    [Requirement("FR-PDF-211")]
    public void TrueType_Instance_CanBeSubsetAndEncodedAsEot()
    {
        FontFace face = Load(Font(false, ("gvar", StandardGvar())));
        StaticInstance instance = StaticInstancer.Instantiate(face, s_halfHalf);

        FontSubset subset = FontSubsetter.Subset(instance.Face, new SubsetRequest(new HashSet<int> { 'a' }, RetainGlyphIds: true));
        byte[] eot = EotCodec.Encode(instance.FontProgram.Span);

        Assert.AreEqual(instance.Face.GetOutline(1).Path.ToString(), subset.Face.GetOutline(1).Path.ToString());
        CollectionAssert.AreEqual(instance.FontProgram.ToArray(), EotCodec.Decode(eot).FontData.ToArray());
    }

    [TestMethod]
    [Requirement("FR-LYT-364")]
    public void StaticFace_IsReturnedAsItIs()
    {
        FontFace face = Load(StaticFont());

        StaticInstance instance = StaticInstancer.Instantiate(face, s_halfHalf);

        Assert.AreSame(face, instance.Face);
        Assert.IsTrue(instance.FontProgram.Span.SequenceEqual(face.GetFontProgram().Span));
        Assert.IsTrue(instance.Coordinates.IsDefault);
    }

    [TestMethod]
    [Requirement("FR-LYT-364")]
    public void DefaultInstance_KeepsTheOutlinesAndDropsTheTables()
    {
        FontFace face = Load(Font(false, ("gvar", StandardGvar()), ("HVAR", Hvar())));

        StaticInstance instance = StaticInstancer.Instantiate(face, VariationCoordinates.Default);

        for (ushort glyph = 0; glyph < face.GlyphCount; glyph++)
        {
            Assert.AreEqual(face.GetOutline(glyph).Path.ToString(), instance.Face.GetOutline(glyph).Path.ToString());
            Assert.AreEqual(face.GetGlyphMetrics(glyph).Advance, instance.Face.GetGlyphMetrics(glyph).Advance);
        }

        CollectionAssert.DoesNotContain(Tags(instance.FontProgram), "gvar");
        CollectionAssert.DoesNotContain(Tags(instance.FontProgram), "HVAR");
    }

    [TestMethod]
    [Requirement("FR-LYT-364")]
    [Requirement("FR-PDF-182")]
    [DataRow(One, 0)]
    [DataRow(One / 4, 0)]
    [DataRow(-One, 0)]
    [DataRow(One, One / 2)]
    [DataRow(0, 0)]
    public void Cff2_BecomesCidKeyedCff_WithTheOutlinesOfTheInstance(int wght, int wdth)
    {
        FontFace face = Load(Cff2Face(Cff2Font().Build()));
        var coordinates = VariationCoordinates.FromNormalized([wght, wdth]);

        StaticInstance instance = StaticInstancer.Instantiate(face, coordinates);

        // The charstrings draw the 16.16 points of the CFF2 outline at the instance, so the outlines are the same to the bit.
        Assert.AreEqual(FontOutlineFormat.Cff, instance.Face.OutlineFormat);
        for (ushort glyph = 0; glyph < face.GlyphCount; glyph++)
        {
            Assert.AreEqual(face.GetOutline(glyph, coordinates).Path.ToString(), instance.Face.GetOutline(glyph).Path.ToString(), $"glyph {glyph}");
            Assert.AreEqual(500, instance.Face.GetGlyphMetrics(glyph).Advance);
        }

        string[] tags = Tags(instance.FontProgram);
        CollectionAssert.Contains(tags, "CFF ");
        CollectionAssert.DoesNotContain(tags, "CFF2");
        CollectionAssert.DoesNotContain(tags, "fvar");
        Assert.AreEqual(SfntTestFonts.OpenTypeCff, BinaryPrimitives.ReadUInt32BigEndian(instance.FontProgram.Span));

        // CID-keyed with ROS Adobe-Identity-0 and CID = glyph ID, as a PDF CIDFontType0C program needs (FR-PDF-182).
        (CffTable cff, CollectingDiagnosticsSink sink) = CffTestFonts.Parse(TableOf(instance.FontProgram, "CFF "));
        Assert.IsTrue(cff.IsCidKeyed);
        Assert.AreEqual(("Adobe", "Identity", 0), (cff.Registry, cff.Ordering, cff.Supplement));
        Assert.AreEqual(6, cff.CidCount);
        Assert.IsEmpty(SfntTestFonts.Of(sink, "PS1202"));
    }

    [TestMethod]
    [Requirement("FR-LYT-364")]
    public void Cff2_HeavyInstance_GoldenOutlineAndBox()
    {
        // Glyph 1 at wght 1 (Cff2Tests): "M 140 60 L 360 60 L 360 360 Z"; hmtx gets its xMin 140 as the left side bearing.
        FontFace face = Load(Cff2Face(Cff2Font().Build()));

        StaticInstance instance = StaticInstancer.Instantiate(face, s_wght1);

        Assert.AreEqual("M 140 60 L 360 60 L 360 360 Z", instance.Face.GetOutline(1).Path.ToString());
        Assert.AreEqual(140, instance.Face.GetGlyphMetrics(1).SideBearing);

        // The subsetter takes the instance as it takes any CFF face.
        FontSubset subset = FontSubsetter.Subset(instance.Face, new SubsetRequest(new HashSet<int> { 'a' }) { IdentityCidKeyed = true });
        Assert.AreEqual("M 140 60 L 360 60 L 360 360 Z", subset.Face.GetOutline(1).Path.ToString());
    }

    [TestMethod]
    [Requirement("FR-LYT-364")]
    public void Layout_VariationIndexDeltasAreFoldedIn_AndFeatureVariationsApplied()
    {
        // GDEF store rows (regions wght 0-1, wdth 0-1): inner 0 (40, 0), inner 1 (20, 10). At (0.5, 0.5): 20 and 15.
        var positions = new LayoutPositions();
        byte[] gdef = Gdef(positions);
        byte[] gpos = Gpos(positions);
        byte[] gsub = Gsub();
        var sink = new CollectingDiagnosticsSink();
        FontFace face = FontFace.Load(Font(false, ("GDEF", gdef), ("GPOS", gpos), ("GSUB", gsub)), new FontLoadOptions { Diagnostics = sink }).Single();

        StaticInstance instance = StaticInstancer.Instantiate(face, s_halfHalf);

        // SinglePos: XAdvance 100 + 20 = 120, its device offset null. Cursive entry anchor: x 50 + 15 = 65, y 60 + 20 = 80.
        byte[] newGpos = TableOf(instance.FontProgram, "GPOS");
        Assert.AreEqual(120, S16(newGpos, positions.SingleValue));
        Assert.AreEqual(0, U16(newGpos, positions.SingleDeviceField));
        Assert.AreEqual((65, 80), (S16(newGpos, positions.Anchor + 2), S16(newGpos, positions.Anchor + 4)));
        Assert.AreEqual((0, 0), (U16(newGpos, positions.Anchor + 6), U16(newGpos, positions.Anchor + 8)));

        // The device of a value record without an XAdvance field cannot be applied: it stays, and PS1202 says so.
        Assert.AreNotEqual(0, U16(newGpos, positions.OrphanDeviceField));
        Assert.IsTrue(SfntTestFonts.Of(sink, "PS1202").Any(static d => LayoutTestData.Fault(d).Contains("variation-index", StringComparison.Ordinal)), string.Join("; ", sink.Diagnostics.Select(static d => d.Message)));

        // GDEF: caret 300 + 15 = 315, the store offset null.
        byte[] newGdef = TableOf(instance.FontProgram, "GDEF");
        Assert.AreEqual(315, S16(newGdef, positions.Caret + 2));
        Assert.AreEqual(0, U16(newGdef, positions.Caret + 4));
        Assert.AreEqual(0u, BinaryPrimitives.ReadUInt32BigEndian(newGdef.AsSpan(14)));

        // GSUB: at wght 0.5 the condition [0.5, 1] holds, so feature 0 now runs lookup 1; the feature variations are gone.
        GsubTable result = instance.Face.Gsub!;
        CollectionAssert.AreEqual(new ushort[] { 1 }, result.Features.GetFeature(0)!.LookupIndices.ToArray());
        Assert.AreEqual(0, result.FeatureVariations.Count);

        // Outside the condition the default lookup stays, and the feature variations go all the same.
        GsubTable light = StaticInstancer.Instantiate(face, VariationCoordinates.FromNormalized([4096])).Face.Gsub!;
        CollectionAssert.AreEqual(new ushort[] { 0 }, light.Features.GetFeature(0)!.LookupIndices.ToArray());
        Assert.AreEqual(0, light.FeatureVariations.Count);
    }

    [TestMethod]
    [Requirement("FR-LYT-435")]
    public void DamagedGvarAndLayout_NeverThrowOrReadOutside()
    {
        byte[] gvar = StandardGvar();
        var positions = new LayoutPositions();
        byte[] gpos = Gpos(positions);
        byte[] gdef = Gdef(positions);
        for (int position = 0; position + 1 < gvar.Length; position += 3)
        {
            byte[] damaged = [.. gvar];
            damaged[position] = 0xFF;
            damaged[position + 1] = 0xFF;
            Exercise(Font(false, ("gvar", damaged)));
        }

        for (int position = 0; position + 1 < gpos.Length; position += 2)
        {
            byte[] damagedGpos = [.. gpos];
            damagedGpos[position] = 0xFF;
            damagedGpos[position + 1] = 0xFF;
            byte[] damagedGdef = [.. gdef];
            if (position + 1 < gdef.Length)
            {
                damagedGdef[position] = 0xFF;
                damagedGdef[position + 1] = 0xFF;
            }

            Exercise(Font(false, ("GPOS", damagedGpos), ("GDEF", damagedGdef)));
        }
    }

    private static void Exercise(byte[] font)
    {
        var sink = new CollectingDiagnosticsSink();
        FontFace face = FontFace.Load(font, new FontLoadOptions { Diagnostics = sink }).Single();
        StaticInstance instance = StaticInstancer.Instantiate(face, s_halfHalf);
        for (ushort glyph = 0; glyph < instance.Face.GlyphCount; glyph++)
        {
            _ = instance.Face.GetOutline(glyph);
        }
    }

    private static void AssertSamePath(GlyphOutline expected, GlyphOutline actual, double tolerance, int glyph)
    {
        CollectionAssert.AreEqual(expected.Path.Verbs.ToArray(), actual.Path.Verbs.ToArray(), $"glyph {glyph}: verbs");
        ReadOnlySpan<Vector2> expectedPoints = expected.Path.Points;
        ReadOnlySpan<Vector2> actualPoints = actual.Path.Points;
        Assert.AreEqual(expectedPoints.Length, actualPoints.Length, $"glyph {glyph}: points");
        for (int i = 0; i < expectedPoints.Length; i++)
        {
            Assert.AreEqual(expectedPoints[i].X, actualPoints[i].X, tolerance + 1e-4, $"glyph {glyph}, point {i}: x");
            Assert.AreEqual(expectedPoints[i].Y, actualPoints[i].Y, tolerance + 1e-4, $"glyph {glyph}, point {i}: y");
        }
    }

    private static FontFace Load(byte[] font, byte[]? fvar = null)
    {
        if (fvar is not null)
        {
            font = ReplaceTable(font, "fvar", fvar);
        }

        var sink = new CollectingDiagnosticsSink();
        FontFace face = FontFace.Load(font, new FontLoadOptions { Diagnostics = sink }).Single();
        Assert.IsEmpty(SfntTestFonts.Of(sink, "PS1202"), string.Join("; ", sink.Diagnostics.Select(static d => d.Message)));
        return face;
    }

    // HVAR of MetricVariationTests: rows 0-4 are the advances of glyphs 0-4; row 5 is the bearing row of glyph 1 and every glyph after it.
    private static byte[] Hvar()
    {
        byte[] store = Store(WeightAndWidthRegions, [[0, 0], [40, -10], [50, 0], [5, 0], [60, 0], [7, 3]]);
        return MetricsVariations(false, store, null, IndexMap(0x00, 0x05));
    }

    // MVAR of MetricVariationTests: one region (wght 0 to 1): hasc 20, hcla 7, hdsc -10, strs 10, undo -4, unds 3, xhgt 6.
    private static byte[] Mvar()
    {
        byte[] store = Store([[(0, One, One), (0, 0, 0)]], [[20], [7], [-10], [10], [-4], [3], [6]]);
        return VariableFontTestData.Mvar(store, [("hasc", 0, 0), ("hcla", 0, 1), ("hdsc", 0, 2), ("strs", 0, 3), ("undo", 0, 4), ("unds", 0, 5), ("xhgt", 0, 6)]);
    }

    // The fvar of VariableFontTestData with one named instance: subfamily name ID 2, wght 700, wdth 100.
    private static byte[] FvarWithInstance()
    {
        FontTableWriter writer = new FontTableWriter().U16(1).U16(0).U16(16).U16(2).U16(2).U16(20).U16(1).U16(12);
        writer.Tag("wght").S32(100 << 16).S32(400 << 16).S32(900 << 16).U16(0).U16(256);
        writer.Tag("wdth").S32(75 << 16).S32(100 << 16).S32(125 << 16).U16(0).U16(257);
        writer.U16(2).U16(0).S32(700 << 16).S32(100 << 16);
        return writer.ToArray();
    }

    // The tables of VariableFontTestData.Font without fvar and gvar: a static TrueType face.
    private static byte[] StaticFont()
    {
        (byte[] glyf, byte[] loca) = GlyfTestData.Tables(Glyphs());
        var hmtx = new FontTableWriter();
        foreach (int advance in Advances)
        {
            hmtx.U16(advance).S16(0);
        }

        return SfntTestFonts.Font(SfntTestFonts.TrueType,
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
        ]);
    }

    // The CFF2 font of Cff2Tests: glyph 1 blends on wght (R0, R1), glyphs 2 and 3 on wdth (R2), glyph 4 calls subroutines, glyph 5 has hints.
    private static Cff2FontBuilder Cff2Font()
    {
        (int Start, int Peak, int End)[][] regions = [[(0, One, One), (0, 0, 0)], [(-One, -One, 0), (0, 0, 0)], [(0, 0, 0), (0, One, One)]];
        var builder = new Cff2FontBuilder
        {
            Store = Cff2FontBuilder.VariationStore(regions, [0, 1], [2]),
            FdSelect = new FontTableWriter().U8(3).U16(3).U16(0).U8(0).U16(3).U8(1).U16(4).U8(0).U16(6).ToArray(),
        };

        builder.Glyphs.AddRange(
        [
            [],
            Charstring("100 50 40 -20 10 0 2 blend rmoveto 200 20 -40 1 blend hlineto 300 vlineto"),
            Charstring("1 vsindex 10 10 rmoveto 100 30 1 blend 0 rlineto 0 100 rlineto"),
            Charstring("10 10 rmoveto 100 30 1 blend 0 rlineto 0 100 rlineto"),
            Charstring("0 0 rmoveto -107 callgsubr 0 rlineto -107 callsubr"),
            Cs.Build(10, 20, "hstemhm", 0, 0, "rmoveto", "hintmask", new byte[] { 0x80 }, 10, 0, 20, 30, 0, 40, "rrcurveto"),
        ]);
        builder.GlobalSubrs.Add(Charstring("50 10 -10 1 blend"));
        byte[] blueValues = [.. new[] { -10, 0, 5, 5, 0, 0, 2 }.SelectMany(CffFontBuilder.Int), CffDict.Blend, CffDict.BlueValues];
        builder.FontDicts.Add(new Cff2TestFontDict(blueValues, [Cs.Build(0, 100, "rlineto")]));
        builder.FontDicts.Add(new Cff2TestFontDict([.. CffFontBuilder.Int(1), CffDict.VsIndex], []));
        return builder;
    }

    private static byte[] Charstring(string program)
    {
        return Cs.Build([.. Cs.Parse(program).Select(static token => token switch
        {
            "vsindex" => new byte[] { 15 },
            "blend" => new byte[] { 16 },
            _ => token,
        })]);
    }

    // A variable OpenType face around a CFF2 table, as in Cff2Tests: six glyphs of advance 500.
    private static byte[] Cff2Face(byte[] cff2)
    {
        const int GlyphCount = 6;
        var hmtx = new FontTableWriter();
        for (int i = 0; i < GlyphCount; i++)
        {
            hmtx.U16(500).S16(0);
        }

        return SfntTestFonts.Font(SfntTestFonts.OpenTypeCff,
        [
            ("head", TableBytes.Head(unitsPerEm: 1000, xMin: 0, yMin: 0, xMax: 1000, yMax: 1000)),
            ("hhea", TableBytes.Hhea(numberOfMetrics: GlyphCount)),
            ("maxp", TableBytes.Maxp05(GlyphCount)),
            ("hmtx", hmtx.ToArray()),
            ("cmap", TableBytes.Cmap((3, 1, TableBytes.CmapFormat4([new TableBytes.Segment('a', 'a', 1 - 'a'), new TableBytes.Segment(0xFFFF, 0xFFFF, 1)])))),
            ("OS/2", TableBytes.Os2(4)),
            ("post", TableBytes.PostHeader(0x00030000).ToArray()),
            ("name", Names()),
            ("fvar", Fvar()),
            ("CFF2", cff2),
        ]);
    }

    // GDEF 1.3: a ligature caret list with one format 3 caret (300, device inner 1) for glyph 2, and the item variation store.
    private static byte[] Gdef(LayoutPositions positions)
    {
        var w = new TableWriter();
        w.U16(1, 3, 0, 0);
        int caretListField = w.Offset16();
        w.U16(0, 0);
        int storeField = w.Offset32();
        w.Here16(caretListField, 0);
        int caretList = w.Position;
        int coverageField = w.Offset16();
        w.U16(1);
        int ligatureField = w.Offset16();
        w.Here16(coverageField, caretList);
        w.Coverage1(2);
        w.Here16(ligatureField, caretList);
        int ligature = w.Position;
        w.U16(1);
        int caretField = w.Offset16();
        w.Here16(caretField, ligature);
        positions.Caret = w.Position;
        w.U16(3, 300);
        int deviceField = w.Offset16();
        w.Here16(deviceField, positions.Caret);
        w.U16(0, 1, 0x8000);
        w.Here32(storeField, 0);
        w.Bytes(Store(WeightAndWidthRegions, [[40, 0], [20, 10]]));
        return w.ToArray();
    }

    // GPOS: lookup 0 SinglePos format 1 (XAdvance 100 with device inner 0), lookup 1 SinglePos format 1 with only an XAdvance device,
    // lookup 2 CursivePos with an entry anchor of format 3 (50, 60) whose x device is inner 1 and y device inner 0.
    private static byte[] Gpos(LayoutPositions positions)
    {
        Action<TableWriter> single = w =>
        {
            int subtable = w.Position;
            w.U16(1);
            int coverage = w.Offset16();
            w.U16(0x44);
            positions.SingleValue = w.Position;
            w.U16(100);
            positions.SingleDeviceField = w.Position;
            int device = w.Offset16();
            w.Here16(coverage, subtable);
            w.Coverage1(1);
            w.Here16(device, subtable);
            w.U16(0, 0, 0x8000);
        };
        Action<TableWriter> orphan = w =>
        {
            int subtable = w.Position;
            w.U16(1);
            int coverage = w.Offset16();
            w.U16(0x40);
            positions.OrphanDeviceField = w.Position;
            int device = w.Offset16();
            w.Here16(coverage, subtable);
            w.Coverage1(1);
            w.Here16(device, subtable);
            w.U16(0, 0, 0x8000);
        };
        Action<TableWriter> cursive = w =>
        {
            int subtable = w.Position;
            w.U16(1);
            int coverage = w.Offset16();
            w.U16(1);
            int entry = w.Offset16();
            w.U16(0);
            w.Here16(coverage, subtable);
            w.Coverage1(1);
            w.Here16(entry, subtable);
            positions.Anchor = w.Position;
            w.U16(3, 50, 60);
            int xDevice = w.Offset16();
            int yDevice = w.Offset16();
            w.Here16(xDevice, positions.Anchor);
            w.U16(0, 1, 0x8000);
            w.Here16(yDevice, positions.Anchor);
            w.U16(0, 0, 0x8000);
        };
        return LayoutTestData.LayoutTable(
            [("kern", [0, 1]), ("curs", [2])],
            [LayoutTestData.Lookup(1, 0, single), LayoutTestData.Lookup(1, 0, orphan), LayoutTestData.Lookup(3, 0, cursive)]);
    }

    // GSUB 1.1: feature 0 runs lookup 0; a feature variation record for wght in [0.5, 1] substitutes a feature that runs lookup 1.
    private static byte[] Gsub()
    {
        Action<TableWriter, int> variations = (w, start) =>
        {
            w.U16(1, 0);
            w.U32(1);
            int conditionSet = w.Offset32();
            int substitution = w.Offset32();
            w.Here32(conditionSet, start);
            int set = w.Position;
            w.U16(1);
            int condition = w.Offset32();
            w.Here32(condition, set);
            w.U16(1, 0, 0x2000, 0x4000);
            w.Here32(substitution, start);
            int table = w.Position;
            w.U16(1, 0, 1, 0);
            int alternate = w.Offset32();
            w.Here32(alternate, table);
            w.U16(0, 1, 1);
        };
        return LayoutTestData.LayoutTable(
            [("rvrn", [0])],
            [LayoutTestData.Lookup(1, 0, SingleSubstitution(1)), LayoutTestData.Lookup(1, 0, SingleSubstitution(2))],
            variations);
    }

    private static Action<TableWriter> SingleSubstitution(int delta)
    {
        return w =>
        {
            int subtable = w.Position;
            w.U16(1);
            int coverage = w.Offset16();
            w.U16(delta);
            w.Here16(coverage, subtable);
            w.Coverage1(1);
        };
    }

    private static string[] Tags(ReadOnlyMemory<byte> font)
    {
        ReadOnlySpan<byte> data = font.Span;
        int count = BinaryPrimitives.ReadUInt16BigEndian(data[4..]);
        return [.. Enumerable.Range(0, count).Select(i => System.Text.Encoding.ASCII.GetString(font.Span.Slice(12 + (16 * i), 4)))];
    }

    private static byte[] TableOf(ReadOnlyMemory<byte> font, string tag)
    {
        ReadOnlySpan<byte> data = font.Span;
        int count = BinaryPrimitives.ReadUInt16BigEndian(data[4..]);
        for (int i = 0; i < count; i++)
        {
            int record = 12 + (16 * i);
            if (System.Text.Encoding.ASCII.GetString(data.Slice(record, 4)) == tag)
            {
                int offset = (int)BinaryPrimitives.ReadUInt32BigEndian(data[(record + 8)..]);
                int length = (int)BinaryPrimitives.ReadUInt32BigEndian(data[(record + 12)..]);
                return data.Slice(offset, length).ToArray();
            }
        }

        Assert.Fail("No table " + tag);
        return [];
    }

    private static byte[] ReplaceTable(byte[] font, string tag, byte[] table)
    {
        var tables = Tags(font).Select(t => (t, t == tag ? table : TableOf(font, t))).ToList();
        return SfntTestFonts.Font(BinaryPrimitives.ReadUInt32BigEndian(font), tables);
    }

    // The offset of a glyph in glyf through loca, in the format head names.
    private static int Offset(byte[] loca, byte[] head, int glyph)
    {
        return S16(head, 50) == 1 ? (int)BinaryPrimitives.ReadUInt32BigEndian(loca.AsSpan(glyph * 4)) : U16(loca, glyph * 2) * 2;
    }

    private static int U16(byte[] data, int position)
    {
        return BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(position));
    }

    private static int S16(byte[] data, int position)
    {
        return BinaryPrimitives.ReadInt16BigEndian(data.AsSpan(position));
    }

    /// <summary>The positions of the values the layout tests check, recorded while the tables are written.</summary>
    private sealed class LayoutPositions
    {
        public int Caret { get; set; }

        public int SingleValue { get; set; }

        public int SingleDeviceField { get; set; }

        public int OrphanDeviceField { get; set; }

        public int Anchor { get; set; }
    }
}
