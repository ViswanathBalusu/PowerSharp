// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Fonts.OpenType.Tables;
using PowerSharp.Text.Fonts.Variations;
using PowerSharp.Text.Tests.Fonts.OpenType;
using static PowerSharp.Text.Tests.Fonts.Variations.VariableFontTestData;

namespace PowerSharp.Text.Tests.Fonts.Variations;

/// <summary>
/// Metric variations (T12.15.03, FR-LYT-332): the item variation store, delta-set index maps, <c>HVAR</c> and <c>VVAR</c> advances and
/// side bearings with the <c>gvar</c> phantom points as the fallback, and <c>MVAR</c> font-wide metrics. The tables are written byte by
/// byte (<see cref="VariableFontTestData"/>); the expected values were worked out by hand and the arithmetic is in the comments.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class MetricVariationTests
{
    private static readonly VariationCoordinates s_wght1 = VariationCoordinates.FromNormalized([One]);
    private static readonly VariationCoordinates s_halfHalf = VariationCoordinates.FromNormalized([OneHalf, OneHalf]);
    private static readonly VariationCoordinates s_threeQuartersOne = VariationCoordinates.FromNormalized([12288, One]);

    // ------------------------------------------------------------------ item variation store and delta-set index maps

    [TestMethod]
    [Requirement("FR-LYT-332")]
    public void ItemVariationStore_ScalesWordAndByteDeltasAndKeepsFractions()
    {
        // Regions wght [0, 1, 1] and wdth [0, 1, 1]; row 0 (40, -10), row 1 (5, 0). At (0.5, 0.5) both scalars are 0.5.
        byte[] table = Store(WeightAndWidthRegions, [[40, -10], [5, 0]]);
        ItemVariationStore store = ItemVariationStore.Parse(table, 0)!;

        ItemVariationInstance instance = store.CreateInstance([OneHalf, OneHalf]);

        Assert.AreEqual(2, store.RegionCount);
        Assert.AreEqual(15, instance.GetDelta(0, 0));
        Assert.AreEqual(2.5, instance.GetDelta(0, 1));
        Assert.AreEqual(3, instance.GetRoundedDelta(0, 1));
        Assert.AreEqual(0, instance.GetDelta(0, 2), "an inner index without a row");
        Assert.AreEqual(0, instance.GetDelta(1, 0), "an outer index without data");
        Assert.AreEqual(0, instance.GetDelta(0xFFFF, 0xFFFF), "no variation");
        Assert.IsTrue(store.CreateInstance([]).IsNeutral);

        // 16-bit deltas: 300 and -700 at (1, 0.25): 300 + 0.25 * -700 = 125.
        ItemVariationStore words = ItemVariationStore.Parse(Store(WeightAndWidthRegions, [[300, -700]], words: true), 0)!;
        Assert.AreEqual(125, words.CreateInstance([One, 4096]).GetDelta(0, 0));
    }

    [TestMethod]
    [Requirement("FR-LYT-332")]
    public void ItemVariationStore_LongWordsAreRead()
    {
        // LONG_WORDS (0x8000) with one word: the row is one int32 and one int16; at (1, 1): 100000 - 3 = 99997.
        byte[] table = new FontTableWriter().U16(1).U32(12).U16(1).U32(40)
            .U16(2).U16(2).S16(0).S16(One).S16(One).S16(0).S16(0).S16(0).S16(0).S16(0).S16(0).S16(0).S16(One).S16(One)
            .U16(1).U16(0x8001).U16(2).U16(0).U16(1).S32(100_000).S16(-3).ToArray();

        ItemVariationStore store = ItemVariationStore.Parse(table, 0)!;

        Assert.AreEqual(99_997, store.CreateInstance([One, One]).GetDelta(0, 0));
    }

    [TestMethod]
    [Requirement("FR-LYT-332")]
    public void ItemVariationStore_AxisScalarFollowsTheSpecification()
    {
        // Peak 0: the axis does not count. Inconsistent ranges do not count either. Otherwise 0 outside, linear inside.
        Assert.AreEqual(1, ItemVariationStore.AxisScalar(-One, 0, One, 5000));
        Assert.AreEqual(1, ItemVariationStore.AxisScalar(OneHalf, 4096, One, 0), "start above peak");
        Assert.AreEqual(1, ItemVariationStore.AxisScalar(-One, OneHalf, One, 0), "start and end of different signs");
        Assert.AreEqual(0, ItemVariationStore.AxisScalar(0, OneHalf, One, -100));
        Assert.AreEqual(0.5, ItemVariationStore.AxisScalar(0, OneHalf, One, 4096));
        Assert.AreEqual(0.5, ItemVariationStore.AxisScalar(0, OneHalf, One, 12288));
        Assert.AreEqual(1, ItemVariationStore.AxisScalar(0, OneHalf, One, OneHalf));
        Assert.AreEqual(0, ItemVariationStore.AxisScalar(0, OneHalf, One, One));
    }

    [TestMethod]
    [Requirement("FR-LYT-332")]
    public void DeltaSetIndexMap_ReadsEntriesAndUsesTheLastOneBeyondTheCount()
    {
        // Format 0, 1-byte entries with 4 inner bits: 0x12 is outer 1, inner 2; 0x05 is outer 0, inner 5.
        Assert.IsTrue(DeltaSetIndexMap.TryParse(IndexMap(0x12, 0x05), 0, out DeltaSetIndexMap map));
        Assert.AreEqual((1, 2), map.Map(0));
        Assert.AreEqual((0, 5), map.Map(1));
        Assert.AreEqual((0, 5), map.Map(40));

        // Format 1, 32-bit count, 2-byte entries (0x10) with 16 inner bits (0x0F): 0x0003 is outer 0, inner 3.
        byte[] format1 = new FontTableWriter().U8(1).U8(0x1F).U32(1).U16(3).ToArray();
        Assert.IsTrue(DeltaSetIndexMap.TryParse(format1, 0, out DeltaSetIndexMap wide));
        Assert.AreEqual((0, 3), wide.Map(7));

        // Without entries every item has no variation; the missing map is the implicit one.
        Assert.IsTrue(DeltaSetIndexMap.TryParse(IndexMap(), 0, out DeltaSetIndexMap empty));
        Assert.AreEqual((0xFFFF, 0xFFFF), empty.Map(3));
        Assert.AreEqual((0, 9), default(DeltaSetIndexMap).Map(9));
        Assert.IsFalse(default(DeltaSetIndexMap).IsPresent);

        // Entries that do not fit, and an unknown format, are rejected.
        Assert.IsFalse(DeltaSetIndexMap.TryParse(IndexMap(1, 2, 3).AsMemory(0, 5), 0, out _));
        Assert.IsFalse(DeltaSetIndexMap.TryParse(new byte[] { 2, 0, 0, 0 }, 0, out _));
    }

    // ------------------------------------------------------------------ HVAR and VVAR

    [TestMethod]
    [Requirement("FR-LYT-332")]
    public void Hvar_AdvancesAndLeftSideBearings()
    {
        FontFace face = Load(false, ("gvar", StandardGvar()), ("HVAR", Hvar()));

        // Glyph 1 at (0.5, 0.5): advance 900 + 0.5 * 40 + 0.5 * -10 = 915; bearing (row 5 through the map) 0 + 0.5 * 7 + 0.5 * 3 = 5.
        GlyphMetrics half = face.GetGlyphMetrics(1, s_halfHalf);
        Assert.AreEqual(915, half.Advance);
        Assert.AreEqual(5, half.SideBearing);

        // At (0.75, 1): advance 900 + 30 - 10 = 920; bearing 5.25 + 3 = 8.25, rounded to 8.
        GlyphMetrics other = face.GetGlyphMetrics(1, s_threeQuartersOne);
        Assert.AreEqual(920, other.Advance);
        Assert.AreEqual(8, other.SideBearing);

        // Glyph 3: 1100 + 0.5 * 5 = 1102.5, rounded away from zero to 1103. Glyph 2 maps past the end of the bearing map and uses its
        // last entry (row 5): 10 + 5 = 15; its advance is 1000 + 0.5 * 50 = 1025.
        Assert.AreEqual(1103, face.GetGlyphMetrics(3, s_halfHalf).Advance);
        Assert.AreEqual(1025, face.GetGlyphMetrics(2, s_halfHalf).Advance);
        Assert.AreEqual(15, face.GetGlyphMetrics(2, s_halfHalf).SideBearing);

        // The bounds are those of the varied outline (gvar), whatever HVAR says.
        Assert.AreEqual(RectangleF.FromEdges(101, 0, 805, 112.5f), half.Bounds);

        // The default instance is untouched.
        Assert.AreEqual(face.GetGlyphMetrics(1), face.GetGlyphMetrics(1, VariationCoordinates.Default));
        Assert.AreEqual(900, face.GetGlyphMetrics(1).Advance);
    }

    [TestMethod]
    [Requirement("FR-LYT-332")]
    public void WithoutHvar_PhantomPointsGiveTheAdvanceAndBearing()
    {
        FontFace face = Load(false, ("gvar", StandardGvar()));

        // Glyph 1 at (0.5, 0.5): the advance point moves by 0.5 * 40 = 20 and the bearing point does not move: 920. The bearing is the
        // varied xMin (101) minus the bearing point (0 - 0 + 0): 101.
        GlyphMetrics half = face.GetGlyphMetrics(1, s_halfHalf);
        Assert.AreEqual(920, half.Advance);
        Assert.AreEqual(101, half.SideBearing);

        // At wght 1 the whole glyph moves by (10, 5): advance 900 + 40 = 940, bearing 10.
        Assert.AreEqual(940, face.GetGlyphMetrics(1, s_wght1).Advance);
        Assert.AreEqual(10, face.GetGlyphMetrics(1, s_wght1).SideBearing);

        // Glyph 4 has no outline, only phantom points: 300 + 60 = 360. Glyph 2 (composite): 1000 + 50 = 1050.
        Assert.AreEqual(360, face.GetGlyphMetrics(4, s_wght1).Advance);
        Assert.AreEqual(1050, face.GetGlyphMetrics(2, s_wght1).Advance);
    }

    [TestMethod]
    [Requirement("FR-LYT-332")]
    public void Vertical_PhantomPointsAndVvar()
    {
        FontFace phantoms = Load(true, ("gvar", StandardGvar()));

        // vmtx gives advance height 1000 and top bearing 50; the top origin point moves by 0.5 * 30 = 15 and the advance height point
        // by 0.5 * -10 = -5, so the advance is 1000 + 15 + 5 = 1020. The top of the glyph moves from 100 to 112.5, so the bearing is
        // 50 + 15 - 12.5 = 52.5 (53), and the origin is the top (113 after ceiling) plus the bearing: 165.5 (166).
        GlyphMetrics vertical = phantoms.GetGlyphMetrics(1, s_halfHalf, vertical: true);
        Assert.AreEqual(1020, vertical.Advance);
        Assert.AreEqual(53, vertical.SideBearing);
        Assert.AreEqual(166, vertical.OriginY);
        Assert.IsTrue(vertical.IsVertical);

        // VVAR without a bearing map: the advance comes from VVAR (1000 + 0.5 * 24 = 1012) and the bearing still from the phantom points.
        byte[] store = Store(WeightAndWidthRegions, [[0, 0], [24, 0], [0, 0], [0, 0], [0, 0]]);
        FontFace vvar = Load(true, ("gvar", StandardGvar()), ("VVAR", MetricsVariations(true, store)));
        GlyphMetrics fromVvar = vvar.GetGlyphMetrics(1, s_halfHalf, vertical: true);
        Assert.AreEqual(1012, fromVvar.Advance);
        Assert.AreEqual(53, fromVvar.SideBearing);
    }

    [TestMethod]
    [Requirement("FR-LYT-332")]
    public void Hvar_Damaged_IsIgnoredAndThePhantomPointsApply()
    {
        byte[] hvar = Hvar();
        hvar[0] = 0;
        hvar[1] = 2;
        (FontFace face, CollectingDiagnosticsSink sink) = LoadWithSink(false, ("gvar", StandardGvar()), ("HVAR", hvar));

        Assert.AreEqual(920, face.GetGlyphMetrics(1, s_halfHalf).Advance);
        Assert.HasCount(1, SfntTestFonts.Of(sink, "PS1202"));
    }

    // ------------------------------------------------------------------ MVAR

    [TestMethod]
    [Requirement("FR-LYT-332")]
    [Requirement("FR-LYT-290")]
    public void Mvar_VariesTheFontWideMetrics()
    {
        FontFace face = Load(false, ("MVAR", Mvar(false)));
        FontMetrics defaults = face.Metrics;
        Assert.AreEqual((1800, -400, 1900, 1000, 75, -150, 50), (defaults.TypoAscender, defaults.TypoDescender, defaults.WinAscent, defaults.XHeight, defaults.UnderlineThickness, defaults.UnderlinePosition, defaults.StrikeoutSize));

        // At wght 0.5 every delta is halved: hasc +10, hdsc -5, hcla +3.5 (1903.5 rounds to 1904), xhgt +3, unds +1.5 (76.5 rounds to
        // 77), undo -2, strs +5. The hhea ascender has no tag and keeps its value.
        FontMetrics varied = face.GetMetrics(VariationCoordinates.FromNormalized([OneHalf]));
        Assert.AreEqual(1810, varied.TypoAscender);
        Assert.AreEqual(-405, varied.TypoDescender);
        Assert.AreEqual(1904, varied.WinAscent);
        Assert.AreEqual(1003, varied.XHeight);
        Assert.AreEqual(77, varied.UnderlineThickness);
        Assert.AreEqual(-152, varied.UnderlinePosition);
        Assert.AreEqual(55, varied.StrikeoutSize);
        Assert.AreEqual(defaults.Ascender, varied.Ascender);
        Assert.AreEqual(defaults.CapHeight, varied.CapHeight);
        Assert.AreEqual(defaults.WinDescent, varied.WinDescent);

        Assert.AreSame(defaults, face.GetMetrics(VariationCoordinates.Default));
    }

    [TestMethod]
    [Requirement("FR-LYT-332")]
    public void Mvar_RecordsOutOfOrderAreSortedAndPaddedRecordsAreRead()
    {
        (FontFace face, CollectingDiagnosticsSink sink) = LoadWithSink(false, ("MVAR", Mvar(true, recordSize: 10)));

        FontMetrics varied = face.GetMetrics(VariationCoordinates.FromNormalized([One]));

        // At wght 1: xhgt +6 and hasc +20 are found although the records are reversed.
        Assert.AreEqual(1006, varied.XHeight);
        Assert.AreEqual(1820, varied.TypoAscender);
        Assert.HasCount(1, SfntTestFonts.Of(sink, "PS1202"));
    }

    [TestMethod]
    [Requirement("FR-LYT-435")]
    public void DamagedTables_NeverReadOutsideTheirBytes()
    {
        byte[][] tables = [Hvar(), MetricsVariations(true, Store(WeightAndWidthRegions, [[1, 2]]), IndexMap(0), IndexMap(0), IndexMap(0), IndexMap(0)), Mvar(false)];
        foreach (byte[] table in tables)
        {
            for (int length = 0; length <= table.Length; length++)
            {
                Exercise(table[..length]);
            }

            for (int position = 0; position + 1 < table.Length; position++)
            {
                byte[] damaged = [.. table];
                damaged[position] = 0xFF;
                damaged[position + 1] = 0xFF;
                Exercise(damaged);
            }
        }
    }

    private static void Exercise(byte[] table)
    {
        (TableDiagnostics diagnostics, _) = TableBytes.Context("HVAR");
        int[][] instances = [[OneHalf, OneHalf], [One, -One], []];
        foreach (bool vertical in new[] { false, true })
        {
            if (HvarTable.Parse(table, diagnostics, vertical) is { } metrics)
            {
                foreach (int[] coordinates in instances)
                {
                    ItemVariationInstance instance = metrics.Store.CreateInstance(coordinates);
                    for (int glyph = 0; glyph < 8; glyph++)
                    {
                        _ = metrics.GetAdvanceDelta(glyph, instance);
                        _ = metrics.TryGetStartBearingDelta(glyph, instance, out _);
                        _ = metrics.TryGetEndBearingDelta(glyph, instance, out _);
                        _ = metrics.TryGetOriginDelta(glyph, instance, out _);
                    }
                }
            }
        }

        if (MvarTable.Parse(table, diagnostics) is { } mvar)
        {
            foreach (int[] coordinates in instances)
            {
                ItemVariationInstance? instance = mvar.Store?.CreateInstance(coordinates);
                foreach (uint tag in new[] { MvarTable.HorizontalAscender, MvarTable.XHeight, MvarTable.UnderlineSize, 0xFFFFFFFFu })
                {
                    _ = mvar.TryGetDelta(tag, instance, out _);
                }
            }
        }

        foreach (long position in new long[] { 0, 4, 12, 20 })
        {
            if (ItemVariationStore.Parse(table, position) is { } store)
            {
                ItemVariationInstance instance = store.CreateInstance([OneHalf, OneHalf]);
                for (int outer = 0; outer < 3; outer++)
                {
                    for (int inner = 0; inner < 8; inner++)
                    {
                        _ = instance.GetDelta(outer, inner);
                    }
                }
            }

            if (DeltaSetIndexMap.TryParse(table, position, out DeltaSetIndexMap map))
            {
                for (int item = 0; item < 8; item++)
                {
                    _ = map.Map(item);
                }
            }
        }
    }

    // HVAR: rows 0-4 are the advances of glyphs 0-4 (implicit mapping); row 5 is a bearing row, which the bearing map (entries 0 and
    // 5) gives to glyph 1 and, as its last entry, to every glyph after it.
    private static byte[] Hvar()
    {
        byte[] store = Store(WeightAndWidthRegions, [[0, 0], [40, -10], [50, 0], [5, 0], [60, 0], [7, 3]]);
        return MetricsVariations(false, store, null, IndexMap(0x00, 0x05));
    }

    // MVAR: one region (wght 0 to 1) and one row per value: hasc 20, hcla 7, hdsc -10, strs 10, undo -4, unds 3, xhgt 6.
    private static byte[] Mvar(bool reversed, int recordSize = 8)
    {
        byte[] store = Store([[(0, One, One), (0, 0, 0)]], [[20], [7], [-10], [10], [-4], [3], [6]]);
        (string Tag, int Outer, int Inner)[] records =
            [("hasc", 0, 0), ("hcla", 0, 1), ("hdsc", 0, 2), ("strs", 0, 3), ("undo", 0, 4), ("unds", 0, 5), ("xhgt", 0, 6)];
        return VariableFontTestData.Mvar(store, reversed ? [.. records.Reverse()] : records, recordSize);
    }

    private static FontFace Load(bool vertical, params (string Tag, byte[] Data)[] tables)
    {
        (FontFace face, CollectingDiagnosticsSink sink) = LoadWithSink(vertical, tables);
        Assert.IsEmpty(SfntTestFonts.Of(sink, "PS1202"), string.Join("; ", sink.Diagnostics.Select(static d => d.Message)));
        return face;
    }

    private static (FontFace Face, CollectingDiagnosticsSink Sink) LoadWithSink(bool vertical, params (string Tag, byte[] Data)[] tables)
    {
        var sink = new CollectingDiagnosticsSink();
        FontFace face = FontFace.Load(Font(vertical, tables), new FontLoadOptions { Diagnostics = sink }).Single();
        for (ushort glyph = 0; glyph < face.GlyphCount; glyph++)
        {
            _ = face.GetGlyphMetrics(glyph, s_halfHalf);
            _ = face.GetGlyphMetrics(glyph, s_halfHalf, vertical: true);
        }

        _ = face.GetMetrics(s_halfHalf);
        return (face, sink);
    }
}
