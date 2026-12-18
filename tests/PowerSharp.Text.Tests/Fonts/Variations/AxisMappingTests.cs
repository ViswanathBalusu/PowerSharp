// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Text;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Fonts.OpenType;
using PowerSharp.Text.Fonts.OpenType.Tables;
using PowerSharp.Text.Fonts.Variations;
using PowerSharp.Text.Tests.Fonts.OpenType;

namespace PowerSharp.Text.Tests.Fonts.Variations;

/// <summary>
/// The variation axes, <c>avar</c> versions 1 and 2, <c>STAT</c> names and instance selection (T12.15.01, FR-LYT-330, FR-LYT-331). The
/// tables are written byte by byte here and every expected value was worked out by hand from the OpenType algorithms (the arithmetic is
/// in the comment above each assertion), because no variable font is in the bundled font set.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class AxisMappingTests
{
    private const int NoName = 0xFFFF;

    private readonly record struct AxisSpec(string Tag, double Min, double Default, double Max, int NameId = 0, int Flags = 0);

    private readonly record struct InstanceSpec(int NameId, double[] Coordinates, int PostScriptNameId = NoName);

    private readonly record struct DesignAxis(string Tag, int NameId, int Ordering);

    private readonly record struct ValueSpec(int Format, int Axis, int Flags, int NameId, double Value = 0, double Min = 0, double Max = 0, double Linked = 0, (int Axis, double Value)[]? Records = null);

    // wght 100..900 (default 400), wdth 75..125 (100), slnt -12..0 (0), ital 0..1 (0).
    private static AxisSpec[] StandardAxes => [new("wght", 100, 400, 900, 256), new("wdth", 75, 100, 125, 257), new("slnt", -12, 0, 0, 258), new("ital", 0, 0, 1, 259)];

    private static InstanceSpec[] StandardInstances =>
    [
        new(260, [300, 100, 0, 0]),             // 0 Light
        new(261, [400, 100, 0, 0]),             // 1 Regular
        new(262, [600, 100, 0, 0], 265),        // 2 SemiBold with a PostScript name
        new(263, [700, 100, 0, 0]),             // 3 Bold
        new(264, [700, 75, 0, 0]),              // 4 Bold Condensed
        new(999, [400, 100, 0, 1]),             // 5 name ID missing: named by STAT
        new(998, [400, 100, -12, 0]),           // 6 name ID missing and STAT has no slnt axis
    ];

    private static byte[] StandardNames => NameBytes(
        (1, "Test Sans"), (16, "Test Sans Variable"), (256, "Weight"), (257, "Width"), (258, "Slant"), (259, "Italic"),
        (260, "Light"), (261, "Regular"), (262, "SemiBold"), (263, "Bold"), (264, "Bold Condensed"), (265, "TestSans-SemiBold"),
        (266, "Normal"), (267, "Condensed"), (268, "Black Condensed Special"), (269, "Roman"), (270, "Italic"));

    // Design axes of STAT, with an ordering that differs from the order of the table: width, weight, italic.
    private static DesignAxis[] StandardDesignAxes => [new("wght", 256, 1), new("wdth", 257, 0), new("ital", 259, 2)];

    private static ValueSpec[] StandardValues =>
    [
        new(3, 0, 0x0002, 261, Value: 400, Linked: 700),                      // Regular, elidable
        new(1, 0, 0, 260, Value: 300),                                         // Light
        new(1, 0, 0, 263, Value: 700),                                         // Bold
        new(2, 0, 0, 262, Value: 600, Min: 550, Max: 650),                     // SemiBold, a range
        new(1, 1, 0x0002, 266, Value: 100),                                    // Normal width, elidable
        new(1, 1, 0, 267, Value: 75),                                          // Condensed
        new(4, -1, 0, 268, Records: [(0, 900), (1, 75)]),                      // the combination of weight 900 and width 75
        new(1, 2, 0x0002, 269, Value: 0),                                      // Roman, elidable
        new(1, 2, 0, 270, Value: 1),                                           // Italic
    ];

    // Segment map of wght: -1 -> -1, -0.5 -> -0.25, 0 -> 0, 0.5 -> 0.75, 1 -> 1 in F2DOT14 units.
    private static int[] WeightMap => [-16384, -16384, -8192, -4096, 0, 0, 8192, 12288, 16384, 16384];

    [TestMethod]
    [Requirement("FR-LYT-330")]
    public void Fvar_ReadsAxesFlagsAndInstances()
    {
        (TableDiagnostics diagnostics, CollectingDiagnosticsSink sink) = TableBytes.Context("fvar");
        AxisSpec[] axes = [.. StandardAxes];
        axes[2] = axes[2] with { Flags = 1 };

        FvarTable table = FvarTable.Parse(Fvar(axes, StandardInstances), diagnostics)!;

        Assert.AreEqual(0, TableBytes.Faults(sink));
        Assert.HasCount(4, table.Axes);
        Assert.AreEqual(SfntTestFonts.Tag("wght"), table.Axes[0].Tag);
        Assert.AreEqual(100d, table.Axes[0].Minimum);
        Assert.AreEqual(400d, table.Axes[0].Default);
        Assert.AreEqual(900d, table.Axes[0].Maximum);
        Assert.AreEqual(256, table.Axes[0].NameId);
        Assert.IsFalse(table.Axes[0].IsHidden);
        Assert.AreEqual(-12d, table.Axes[2].Minimum);
        Assert.IsTrue(table.Axes[2].IsHidden);
        Assert.AreEqual(2, table.IndexOf(SfntTestFonts.Tag("slnt")));
        Assert.AreEqual(-1, table.IndexOf(SfntTestFonts.Tag("opsz")));
        Assert.HasCount(7, table.Instances);
        Assert.AreEqual(262, table.Instances[2].SubfamilyNameId);
        Assert.AreEqual(265, table.Instances[2].PostScriptNameId);
        Assert.AreEqual(FvarInstance.NoPostScriptName, table.Instances[0].PostScriptNameId);
        AssertDoubles(table.Instances[4].Coordinates, 700d, 75d, 0d, 0d);
    }

    [TestMethod]
    [Requirement("FR-LYT-330")]
    public void Fvar_InstanceRecordsWithoutPostScriptNameAndLongerRecordsAreRead()
    {
        (TableDiagnostics diagnostics, CollectingDiagnosticsSink sink) = TableBytes.Context("fvar");
        InstanceSpec[] instances = [new(260, [300, 100, 0, 0]), new(263, [700, 100, 0, 0])];

        FvarTable plain = FvarTable.Parse(Fvar(StandardAxes, instances, postScript: false), diagnostics)!;
        FvarTable longer = FvarTable.Parse(Fvar(StandardAxes, [new(260, [300, 100, 0, 0], 270)], axisPadding: 4, instancePadding: 6), diagnostics)!;

        Assert.AreEqual(FvarInstance.NoPostScriptName, plain.Instances[1].PostScriptNameId);
        AssertDoubles(plain.Instances[1].Coordinates, 700d, 100d, 0d, 0d);
        Assert.AreEqual(270, longer.Instances[0].PostScriptNameId);
        Assert.AreEqual(900d, longer.Axes[0].Maximum, "Axis records longer than 20 bytes are read with their own size.");
        Assert.AreEqual(0, TableBytes.Faults(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-330")]
    public void Fvar_UnusableTablesAreIgnoredWithOneFaultEach()
    {
        byte[] good = Fvar(StandardAxes, StandardInstances);
        byte[] wrongVersion = [.. good];
        wrongVersion[1] = 2;
        byte[] smallAxisRecords = [.. good];
        smallAxisRecords[11] = 16;
        byte[] noAxes = [.. good];
        noAxes[9] = 0;
        byte[] tooManyAxes = [.. good];
        tooManyAxes[9] = 65;

        byte[][] bad = [good[..15], wrongVersion, smallAxisRecords, noAxes, tooManyAxes, good[..(16 + 30)]];
        foreach (byte[] table in bad)
        {
            (TableDiagnostics diagnostics, CollectingDiagnosticsSink sink) = TableBytes.Context("fvar");

            Assert.IsNull(FvarTable.Parse(table, diagnostics), Convert.ToHexString(table[..Math.Min(table.Length, 16)]));
            Assert.AreEqual(1, TableBytes.Faults(sink));
        }
    }

    [TestMethod]
    [Requirement("FR-LYT-330")]
    public void Fvar_RepairsAxisOrderAndDropsInstancesThatDoNotFit()
    {
        (TableDiagnostics diagnostics, CollectingDiagnosticsSink sink) = TableBytes.Context("fvar");
        AxisSpec[] axes = [new("wght", 100, 50, 900, 256), new("wdth", 125, 100, 75, 257)];

        byte[] bytes = Fvar(axes, [new(260, [300, 100]), new(261, [400, 100]), new(262, [500, 100])]);
        FvarTable table = FvarTable.Parse(bytes.AsSpan(..^8), diagnostics)!;

        // The default 50 is limited to the minimum 100; the maximum 75 below the minimum 125 becomes 125 and the default 100 becomes 125.
        Assert.AreEqual(100d, table.Axes[0].Default);
        Assert.AreEqual(125d, table.Axes[1].Minimum);
        Assert.AreEqual(125d, table.Axes[1].Maximum);
        Assert.AreEqual(125d, table.Axes[1].Default);
        Assert.HasCount(1, table.Instances.Where(static i => i.SubfamilyNameId == 260));
        Assert.HasCount(2, table.Instances, "The third record is cut off by 8 bytes and dropped.");
        Assert.AreEqual(2, TableBytes.Faults(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-331")]
    public void Normalize_WithoutAvar_FollowsTheNormalizationAlgorithm()
    {
        VariationSpace space = Space(avar: null, stat: null);

        // wght: 100 -> -1, 250 -> -0.5, 300 -> -1/3, 400 -> 0, 600 -> 0.4, 650 -> 0.5, 700 -> 0.6, 900 -> 1.
        // wdth: 75 -> -1, 90 -> -10/25 = -0.4, 125 -> 1. slnt: -12 -> -1, -6 -> -0.5, anything above 0 is limited to 0.
        // F2DOT14 = round-half-up(value * 16384): -5461.33 -> -5461, 6553.6 -> 6554, 9830.4 -> 9830, -6553.6 -> -6554.
        AssertCoordinates(space.Normalize([100, 100, 0, 0]), -16384);
        AssertCoordinates(space.Normalize([250, 100, 0, 0]), -8192);
        AssertCoordinates(space.Normalize([300, 100, 0, 0]), -5461);
        AssertCoordinates(space.Normalize([400, 100, 0, 0]));
        AssertCoordinates(space.Normalize([600, 100, 0, 0]), 6554);
        AssertCoordinates(space.Normalize([650, 100, 0, 0]), 8192);
        AssertCoordinates(space.Normalize([700, 100, 0, 0]), 9830);
        AssertCoordinates(space.Normalize([900, 100, 0, 0]), 16384);
        AssertCoordinates(space.Normalize([400, 75, 0, 0]), 0, -16384);
        AssertCoordinates(space.Normalize([400, 90, 0, 0]), 0, -6554);
        AssertCoordinates(space.Normalize([400, 125, 0, 0]), 0, 16384);
        AssertCoordinates(space.Normalize([400, 100, -12, 0]), 0, 0, -16384);
        AssertCoordinates(space.Normalize([400, 100, -6, 0]), 0, 0, -8192);
        AssertCoordinates(space.Normalize([400, 100, 5, 1]), 0, 0, 0, 16384);
    }

    [TestMethod]
    [Requirement("FR-LYT-331")]
    public void Normalize_LimitsValuesToTheAxisAndFillsMissingOnesWithDefaults()
    {
        VariationSpace space = Space(avar: null, stat: null);

        AssertCoordinates(space.Normalize([50, 100, 0, 0]), -16384);
        AssertCoordinates(space.Normalize([1000, 100, 0, 0]), 16384);
        AssertCoordinates(space.Normalize([double.NaN, 100, 0, 0]));
        AssertCoordinates(space.Normalize([double.PositiveInfinity, double.NegativeInfinity]), 16384, -16384);
        AssertCoordinates(space.Normalize([]));
        AssertCoordinates(space.Normalize([700]), 9830);
        AssertCoordinates(space.Normalize([700, 100, 0, 0, 5, 6, 7]), 9830);
    }

    [TestMethod]
    [Requirement("FR-LYT-331")]
    public void Avar1_MapsEachAxisThroughItsSegmentMap()
    {
        VariationSpace space = Space(Avar1(WeightMap, [], [], []), stat: null);

        // 250 -> -0.5 -> -8192 -> -4096 and 650 -> 8192 -> 12288 are pairs of the map.
        AssertCoordinates(space.Normalize([250, 100, 0, 0]), -4096);
        AssertCoordinates(space.Normalize([650, 100, 0, 0]), 12288);
        AssertCoordinates(space.Normalize([400, 100, 0, 0]));
        AssertCoordinates(space.Normalize([100, 100, 0, 0]), -16384);
        AssertCoordinates(space.Normalize([900, 100, 0, 0]), 16384);

        // 700 -> 9830: between (8192 -> 12288) and (16384 -> 16384): 12288 + 4096 * (9830 - 8192) / 8192 = 12288 + 819 = 13107.
        AssertCoordinates(space.Normalize([700, 100, 0, 0]), 13107);

        // 600 -> 6554: between (0 -> 0) and (8192 -> 12288): 12288 * 6554 / 8192 = 9831.
        AssertCoordinates(space.Normalize([600, 100, 0, 0]), 9831);

        // 300 -> -5461: between (-8192 -> -4096) and (0 -> 0): -4096 + 4096 * (8192 - 5461) / 8192 = -2730.5, rounded away from zero.
        AssertCoordinates(space.Normalize([300, 100, 0, 0]), -2731);

        // Axes whose map is empty are not changed.
        AssertCoordinates(space.Normalize([400, 90, 0, 0]), 0, -6554);
    }

    [TestMethod]
    [Requirement("FR-LYT-331")]
    public void Avar1_SegmentMapRulesOutsideAndBetweenPairs()
    {
        (TableDiagnostics diagnostics, CollectingDiagnosticsSink sink) = TableBytes.Context("avar");
        int[] shifted = [-8192, -8000, 8192, 8000];
        AvarTable table = AvarTable.Parse(Avar1([], [0, 100], shifted, [-16384, -16384, 0, 0, 0, 500, 16384, 16384]), diagnostics)!;

        // No pair: the identity.
        Assert.AreEqual(1234, table.MapSegment(0, 1234));

        // One pair (0 -> 100): shifted by 100 everywhere, then limited to 1.0.
        Assert.AreEqual(150, table.MapSegment(1, 50));
        Assert.AreEqual(16384, table.MapSegment(1, 16380));

        // Two pairs (-8192 -> -8000), (8192 -> 8000): at or beyond the end pairs a shift by that pair's difference.
        Assert.AreEqual(-16192, table.MapSegment(2, -16384));
        Assert.AreEqual(16192, table.MapSegment(2, 16384));

        // Between them: -8000 + 16000 * (0 + 8192) / 16384 = 0 and -8000 + 16000 * (4096 + 8192) / 16384 = 4000.
        Assert.AreEqual(0, table.MapSegment(2, 0));
        Assert.AreEqual(4000, table.MapSegment(2, 4096));

        // A repeated input value maps to the first pair's output (the map is not ascending at an equal input, so there is no fault).
        Assert.AreEqual(0, table.MapSegment(3, 0));

        // An axis the table does not cover, and values beyond 1.0 and -1.0.
        Assert.AreEqual(77, table.MapSegment(9, 77));
        Assert.AreEqual(16384, table.MapSegment(9, 99999));
        Assert.AreEqual(-16384, table.MapSegment(0, -99999));
        Assert.AreEqual(0, TableBytes.Faults(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-331")]
    public void Avar1_AMapThatDoesNotAscendIsReportedAndStillUsed()
    {
        (TableDiagnostics diagnostics, CollectingDiagnosticsSink sink) = TableBytes.Context("avar");

        AvarTable table = AvarTable.Parse(Avar1([-16384, -16384, 4096, 0, 0, 0, 16384, 16384]), diagnostics)!;

        Assert.AreEqual(1, TableBytes.Faults(sink));
        Assert.AreEqual(1, table.AxisCount);
        Assert.IsFalse(table.HasAxisVariations);
        Assert.AreEqual(-16384, table.MapSegment(0, -16384));
    }

    [TestMethod]
    [Requirement("FR-LYT-331")]
    public void Avar2_AddsTheDeltasOfTheStoreEvaluatedAtTheVersion1Result()
    {
        // The store has one region: wght from 0 through 1 with its peak at 1. Row 0 moves by -2000, row 1 by +1000, row 2 by +30000.
        // At wght = 9830 the region scalar is 9830 / 16384 = 0.59998, so row 0 gives -1199.95 -> -1200 and row 1 gives 599.98 -> 600.
        int[] identity = [];
        short[] rows = [-2000, 1000, 30000];

        // The index map sends axis 0 to row 0 and axis 1 to row 1.
        VariationSpace mapped = Space(Avar2([identity, identity], [0, 1], rows), stat: null, twoAxes: true);
        AssertCoordinates(mapped.Normalize([700, 100]), 9830 - 1200, 600);

        // At the default instance every scalar is 0 and nothing moves; at the maximum the scalar is 1: 16384 - 2000 and 0 + 1000.
        AssertCoordinates(mapped.Normalize([400, 100]));
        AssertCoordinates(mapped.Normalize([900, 100]), 16384 - 2000, 1000);

        // Without an index map the outer index is 0 and the inner index is the axis index: the same result.
        VariationSpace implicitMap = Space(Avar2([identity, identity], null, rows), stat: null, twoAxes: true);
        AssertCoordinates(implicitMap.Normalize([700, 100]), 9830 - 1200, 600);

        // Swapped rows: axis 0 gets +600 and axis 1 gets -1200.
        VariationSpace swapped = Space(Avar2([identity, identity], [1, 0], rows), stat: null, twoAxes: true);
        AssertCoordinates(swapped.Normalize([700, 100]), 9830 + 600, -1200);

        // 30000 * 0.59998 = 17999 would leave the range: the sum is limited to 1.0.
        VariationSpace limited = Space(Avar2([identity, identity], [2, 2], rows), stat: null, twoAxes: true);
        AssertCoordinates(limited.Normalize([700, 100]), 16384, 16384);

        // An index map with fewer entries than axes repeats its last entry: axis 1 also takes row 0.
        VariationSpace shortMap = Space(Avar2([identity, identity], [0], rows), stat: null, twoAxes: true);
        AssertCoordinates(shortMap.Normalize([700, 100]), 9830 - 1200, -1200);
    }

    [TestMethod]
    [Requirement("FR-LYT-331")]
    public void Avar2_EvaluatesTheStoreAtTheResultOfTheSegmentMaps()
    {
        // wght map: (-1 -> -1), (0 -> 0), (8192 -> 4096), (1 -> 1). 9830 -> 4096 + 12288 * (9830 - 8192) / 8192 = 4096 + 2457 = 6553.
        // Scalar 6553 / 16384 = 0.39996: row 0 gives -799.93 -> -800 and row 1 gives 399.96 -> 400.
        int[] map = [-16384, -16384, 0, 0, 8192, 4096, 16384, 16384];
        VariationSpace space = Space(Avar2([map, []], [0, 1], [-2000, 1000]), stat: null, twoAxes: true);

        AssertCoordinates(space.Normalize([700, 100]), 6553 - 800, 400);
    }

    [TestMethod]
    [Requirement("FR-LYT-331")]
    public void Avar2_DamagedVersion2PartFallsBackToTheSegmentMaps()
    {
        byte[] good = Avar2([[], []], [0, 1], [-2000, 1000]);
        byte[] storeOutside = [.. good];
        BinaryPrimitives.WriteUInt32BigEndian(storeOutside.AsSpan(16), (uint)good.Length - 4);
        byte[] mapOutside = [.. good];
        BinaryPrimitives.WriteUInt32BigEndian(mapOutside.AsSpan(12), (uint)good.Length + 8);
        byte[] cutOffsets = good[..16];

        foreach (byte[] table in new[] { storeOutside, mapOutside, cutOffsets })
        {
            (TableDiagnostics diagnostics, CollectingDiagnosticsSink sink) = TableBytes.Context("avar");
            AvarTable parsed = AvarTable.Parse(table, diagnostics)!;

            Assert.IsFalse(parsed.HasAxisVariations);
            Assert.AreEqual(1, TableBytes.Faults(sink));
            Span<int> coordinates = [9830, 0];
            parsed.Map(coordinates);
            Assert.AreEqual(9830, coordinates[0]);
            Assert.AreEqual(0, coordinates[1]);
        }

        (TableDiagnostics goodDiagnostics, CollectingDiagnosticsSink goodSink) = TableBytes.Context("avar");
        Assert.IsTrue(AvarTable.Parse(good, goodDiagnostics)!.HasAxisVariations);
        Assert.AreEqual(0, TableBytes.Faults(goodSink));
    }

    [TestMethod]
    [Requirement("FR-LYT-331")]
    public void Avar_UnusableTablesAreIgnoredWithOneFaultEach()
    {
        byte[] good = Avar1(WeightMap, [], [], []);
        byte[] wrongVersion = [.. good];
        wrongVersion[1] = 3;
        byte[] tooManyAxes = [.. good];
        tooManyAxes[6] = 0;
        tooManyAxes[7] = 65;
        byte[] cutOff = good[..^3];

        foreach (byte[] table in new[] { good[..7], wrongVersion, tooManyAxes, cutOff })
        {
            (TableDiagnostics diagnostics, CollectingDiagnosticsSink sink) = TableBytes.Context("avar");

            Assert.IsNull(AvarTable.Parse(table, diagnostics));
            Assert.AreEqual(1, TableBytes.Faults(sink));
        }
    }

    [TestMethod]
    [Requirement("FR-LYT-330")]
    public void Stat_ReadsAxesAndEveryAxisValueFormat()
    {
        (TableDiagnostics diagnostics, CollectingDiagnosticsSink sink) = TableBytes.Context("STAT");

        StatTable table = StatTable.Parse(Stat(StandardDesignAxes, StandardValues, 261), diagnostics)!;

        Assert.AreEqual(0, TableBytes.Faults(sink));
        Assert.AreEqual(2, table.MinorVersion);
        Assert.AreEqual(261, table.ElidedFallbackNameId);
        Assert.HasCount(3, table.Axes);
        Assert.AreEqual(new StatAxis(SfntTestFonts.Tag("wdth"), 257, 0), table.Axes[1]);
        Assert.AreEqual(1, table.IndexOf(SfntTestFonts.Tag("wdth")));
        Assert.AreEqual(-1, table.IndexOf(SfntTestFonts.Tag("slnt")));
        Assert.HasCount(9, table.AxisValues);

        StatAxisValue linked = table.AxisValues[0];
        Assert.AreEqual(3, linked.Format);
        Assert.AreEqual(400d, linked.Value);
        Assert.AreEqual(700d, linked.LinkedValue);
        Assert.IsTrue(linked.IsElidable);
        Assert.IsFalse(linked.IsOlderSibling);

        StatAxisValue range = table.AxisValues[3];
        Assert.AreEqual(2, range.Format);
        Assert.AreEqual(600d, range.Value);
        Assert.AreEqual(550d, range.RangeMinimum);
        Assert.AreEqual(650d, range.RangeMaximum);
        Assert.AreEqual(262, range.NameId);

        StatAxisValue combination = table.AxisValues[6];
        Assert.AreEqual(4, combination.Format);
        CollectionAssert.AreEqual(new[] { (0, 900d), (1, 75d) }, combination.Records);
    }

    [TestMethod]
    [Requirement("FR-LYT-330")]
    public void Stat_Version10HasNoFallbackName()
    {
        (TableDiagnostics diagnostics, CollectingDiagnosticsSink sink) = TableBytes.Context("STAT");

        StatTable table = StatTable.Parse(Stat(StandardDesignAxes, StandardValues, 261, minor: 0), diagnostics)!;

        Assert.AreEqual(0, TableBytes.Faults(sink));
        Assert.AreEqual(StatTable.NoName, table.ElidedFallbackNameId);
        Assert.HasCount(9, table.AxisValues);
    }

    [TestMethod]
    [Requirement("FR-LYT-330")]
    public void Stat_ComposesStyleNamesInAxisOrderWithoutElidableNames()
    {
        (TableDiagnostics diagnostics, _) = TableBytes.Context("STAT");
        StatTable table = StatTable.Parse(Stat(StandardDesignAxes, StandardValues, 261), diagnostics)!;
        NameTable names = Names();
        uint[] tags = [SfntTestFonts.Tag("wght"), SfntTestFonts.Tag("wdth"), SfntTestFonts.Tag("slnt"), SfntTestFonts.Tag("ital")];

        // Everything is elidable: the fallback name.
        Assert.AreEqual("Regular", table.ComposeStyleName(tags, [400, 100, 0, 0], names));

        // The width axis has ordering 0 and comes first; Normal is elidable: "Condensed Bold".
        Assert.AreEqual("Condensed Bold", table.ComposeStyleName(tags, [700, 75, 0, 0], names));

        // Weight 600 is inside the range 550..650 of SemiBold; weight 300 equals the value of Light.
        Assert.AreEqual("SemiBold", table.ComposeStyleName(tags, [600, 100, 0, 0], names));
        Assert.AreEqual("Light Italic", table.ComposeStyleName(tags, [300, 100, 0, 1], names));

        // The format 4 value for weight 900 and width 75 covers both axes: its name alone.
        Assert.AreEqual("Black Condensed Special", table.ComposeStyleName(tags, [900, 75, 0, 0], names));

        // The slnt axis of the location has no design axis and is ignored.
        Assert.AreEqual("Bold", table.ComposeStyleName(tags, [700, 100, -12, 0], names));

        // Weight 200 has no value: only the elidable names matched, so nothing can name the style; no value at all matches 110 and 0.5.
        Assert.IsNull(table.ComposeStyleName(tags, [200, 100, 0, 0], names));
        Assert.IsNull(table.ComposeStyleName(tags, [200, 110, 0, 0.5], names));
        Assert.IsNull(table.ComposeStyleName([], [], names));

        // A name that the name table lacks makes the style unnameable.
        NameTable sparse = NameTable.Parse(NameBytes((1, "Only")), diagnostics)!;
        Assert.IsNull(table.ComposeStyleName(tags, [700, 100, 0, 0], sparse));

        // A value that equals an axis value is found; a value in a range is found by the range; a value in neither is not found.
        Assert.AreEqual(700d, table.FindAxisValue(0, 700)!.Value);
        Assert.IsNull(table.FindAxisValue(0, 500));
        Assert.AreEqual(262, table.FindAxisValue(0, 560)!.NameId);
    }

    [TestMethod]
    [Requirement("FR-LYT-330")]
    public void Stat_SkipsAxisValuesThatAreCutOffOrInvalidWithOneFault()
    {
        byte[] good = Stat(StandardDesignAxes, StandardValues, 261);
        (TableDiagnostics goodDiagnostics, CollectingDiagnosticsSink goodSink) = TableBytes.Context("STAT");
        StatTable.Parse(good, goodDiagnostics);
        Assert.AreEqual(0, TableBytes.Faults(goodSink));

        // The last table of the file is the Italic value (12 bytes): cut 4 bytes off the end, so it is skipped.
        (TableDiagnostics cutDiagnostics, CollectingDiagnosticsSink cutSink) = TableBytes.Context("STAT");
        StatTable cut = StatTable.Parse(good.AsSpan(..^4), cutDiagnostics)!;
        Assert.HasCount(8, cut.AxisValues);
        Assert.AreEqual(1, TableBytes.Faults(cutSink));

        // A value on axis 7 of 3 axes and a value of format 9 are skipped too.
        ValueSpec[] values = [.. StandardValues, new(1, 7, 0, 260, Value: 5), new(9, 0, 0, 260)];
        (TableDiagnostics badDiagnostics, CollectingDiagnosticsSink badSink) = TableBytes.Context("STAT");
        StatTable bad = StatTable.Parse(Stat(StandardDesignAxes, values, 261), badDiagnostics)!;
        Assert.HasCount(9, bad.AxisValues);
        Assert.AreEqual(1, TableBytes.Faults(badSink));
    }

    [TestMethod]
    [Requirement("FR-LYT-330")]
    public void Stat_UnusableTablesAreIgnoredWithOneFaultEach()
    {
        byte[] good = Stat(StandardDesignAxes, StandardValues, 261);
        byte[] wrongVersion = [.. good];
        wrongVersion[1] = 2;
        byte[] smallAxisRecords = [.. good];
        smallAxisRecords[5] = 4;

        foreach (byte[] table in new[] { good[..17], wrongVersion, smallAxisRecords, good[..24] })
        {
            (TableDiagnostics diagnostics, CollectingDiagnosticsSink sink) = TableBytes.Context("STAT");

            Assert.IsNull(StatTable.Parse(table, diagnostics));
            Assert.AreEqual(1, TableBytes.Faults(sink));
        }
    }

    [TestMethod]
    [Requirement("FR-LYT-330")]
    public void Space_ListsAxesWithNamesAndInstancesWithStatNames()
    {
        VariationSpace space = Space(Avar1(WeightMap, [], [], []), Stat());

        Assert.HasCount(4, space.Axes);
        Assert.AreEqual("Weight", space.Axes[0].Name);
        Assert.AreEqual("Width", space.Axes[1].Name);
        Assert.AreEqual(2, space.Axes[2].Index);
        Assert.AreEqual(new OpenTypeTag(SfntTestFonts.Tag("slnt")), space.Axes[2].Tag);
        Assert.AreEqual(-12d, space.Axes[2].Minimum);
        Assert.AreEqual(0d, space.Axes[2].Maximum);

        Assert.HasCount(7, space.NamedInstances);
        Assert.AreEqual("Light", space.NamedInstances[0].Name);
        Assert.AreEqual("SemiBold", space.NamedInstances[2].Name);
        Assert.AreEqual("TestSans-SemiBold", space.NamedInstances[2].PostScriptName);
        Assert.IsNull(space.NamedInstances[3].PostScriptName);
        Assert.AreEqual("Bold Condensed", space.NamedInstances[4].Name);

        // Instance 5 has no name ID 999: STAT names the location (400, 100, 0, ital 1) "Italic".
        Assert.AreEqual("Italic", space.NamedInstances[5].Name);

        // Instance 6 has no name and STAT has no slnt axis: weight and width are elidable and the design axis ital is 0 (elidable), so "Regular".
        Assert.AreEqual("Regular", space.NamedInstances[6].Name);

        // User values are kept, and the normalized location goes through avar: Bold = 700 -> 9830 -> 13107, Bold Condensed adds wdth -16384.
        AssertDoubles(space.NamedInstances[4].UserCoordinates.ToArray(), 700d, 75d, 0d, 0d);
        AssertCoordinates(space.NamedInstances[3].Coordinates, 13107);
        AssertCoordinates(space.NamedInstances[4].Coordinates, 13107, -16384);
        AssertCoordinates(space.NamedInstances[5].Coordinates, 0, 0, 0, 16384);
        Assert.IsTrue(space.NamedInstances[1].Coordinates.IsDefault);
    }

    [TestMethod]
    [Requirement("FR-LYT-330")]
    public void Space_InstanceWithoutNameOrStatIsDescribedByItsAxisValues()
    {
        VariationSpace space = Space(avar: null, stat: null);

        Assert.AreEqual("wght=400 wdth=100 slnt=-12 ital=0", space.NamedInstances[6].Name);
        Assert.AreEqual("wght=400 wdth=100 slnt=0 ital=1", space.NamedInstances[5].Name);
    }

    [TestMethod]
    [Requirement("FR-LYT-330")]
    public void Select_FindsInstancesByStyleFamilyPostScriptAndStatName()
    {
        VariationSpace space = Space(avar: null, stat: Stat());
        (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = SfntTestFonts.NewReporter();

        // Style name; family and style name with both the typographic ("Test Sans Variable") and the legacy ("Test Sans") family.
        Assert.IsTrue(space.TrySelectByName("SemiBold", reporter, out VariationCoordinates semiBold));
        AssertCoordinates(semiBold, 6554);
        Assert.IsTrue(space.TrySelectByName("Test Sans SemiBold", reporter, out VariationCoordinates legacyFamily));
        Assert.AreEqual(semiBold, legacyFamily);
        Assert.IsTrue(space.TrySelectByName("Test Sans Variable SemiBold", reporter, out VariationCoordinates typographicFamily));
        Assert.AreEqual(semiBold, typographicFamily);

        // Case and runs of white space do not matter.
        Assert.IsTrue(space.TrySelectByName("  test   SANS \t bold   condensed ", reporter, out VariationCoordinates boldCondensed));
        AssertCoordinates(boldCondensed, 9830, -16384);

        // The PostScript name of the instance, and the STAT name of Bold Condensed ("Condensed Bold").
        Assert.IsTrue(space.TrySelectByName("TestSans-SemiBold", reporter, out VariationCoordinates postScript));
        Assert.AreEqual(semiBold, postScript);
        Assert.IsTrue(space.TrySelectByName("Test Sans Condensed Bold", reporter, out VariationCoordinates statName));
        Assert.AreEqual(boldCondensed, statName);

        // The family alone or an empty name is the default instance, silently.
        Assert.IsTrue(space.TrySelectByName("Test Sans", reporter, out VariationCoordinates family));
        Assert.IsTrue(family.IsDefault);
        Assert.IsTrue(space.TrySelectByName(string.Empty, reporter, out VariationCoordinates empty));
        Assert.IsTrue(empty.IsDefault);
        Assert.IsEmpty(SfntTestFonts.Of(sink, "PS1210"));

        Assert.IsTrue(space.TryFindInstance("Bold", out NamedInstance? bold));
        Assert.AreEqual(3, bold.Index);
    }

    [TestMethod]
    [Requirement("FR-LYT-330")]
    public void Select_UnknownNameUsesTheDefaultInstanceAndReportsPs1210()
    {
        VariationSpace space = Space(avar: null, stat: null);
        (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = SfntTestFonts.NewReporter();

        Assert.IsFalse(space.TrySelectByName("Test Sans Heavy", reporter, out VariationCoordinates coordinates));

        Assert.IsTrue(coordinates.IsDefault);
        Assert.HasCount(1, SfntTestFonts.Of(sink, "PS1210"));
        Assert.IsFalse(space.TrySelectByName("Heavy", null, out _), "Without a reporter nothing is reported and nothing throws.");
        Assert.IsFalse(space.TryFindInstance("Heavy", out NamedInstance? none));
        Assert.IsNull(none);
    }

    [TestMethod]
    [Requirement("FR-LYT-331")]
    public void ForStyle_BoldAndItalicSetWeightAndItalAxes()
    {
        VariationSpace space = Space(avar: null, stat: null);

        StyleRequestResult regular = space.ForStyle(bold: false, italic: false);
        StyleRequestResult bold = space.ForStyle(bold: true, italic: false);
        StyleRequestResult italic = space.ForStyle(bold: false, italic: true);
        StyleRequestResult both = space.ForStyle(bold: true, italic: true);

        // wght 700 -> 0.6 -> 9830; ital 1 -> 16384 (index 3); slnt stays at its default.
        Assert.IsTrue(regular.Coordinates.IsDefault);
        Assert.IsFalse(regular.BoldApplied);
        Assert.IsFalse(regular.ItalicApplied);
        AssertCoordinates(bold.Coordinates, 9830);
        Assert.IsTrue(bold.BoldApplied);
        Assert.IsFalse(bold.ItalicApplied);
        AssertCoordinates(italic.Coordinates, 0, 0, 0, 16384);
        Assert.IsTrue(italic.ItalicApplied);
        AssertCoordinates(both.Coordinates, 9830, 0, 0, 16384);
        Assert.IsTrue(both.BoldApplied && both.ItalicApplied);
    }

    [TestMethod]
    [Requirement("FR-LYT-331")]
    public void ForStyle_GoesThroughAvarAndKeepsTheBaseInstance()
    {
        VariationSpace space = Space(Avar1(WeightMap, [], [], []), stat: null);
        NamedInstance light = space.NamedInstances[0];

        // Bold: wght 700 -> 9830 -> 13107 through avar. Light (300) is replaced by 700 for bold and kept for italic: -5461 -> -2731.
        AssertCoordinates(space.ForStyle(true, false).Coordinates, 13107);
        AssertCoordinates(space.ForStyle(true, false, light).Coordinates, 13107);
        AssertCoordinates(space.ForStyle(false, true, light).Coordinates, -2731, 0, 0, 16384);
    }

    [TestMethod]
    [Requirement("FR-LYT-331")]
    public void ForStyle_UsesTheSlantAxisWhenThereIsNoItalAxis()
    {
        AxisSpec[] axes = [new("wght", 100, 400, 900), new("slnt", -12, 0, 0)];
        VariationSpace space = Space(avar: null, stat: null, axes: axes, instances: []);

        // Default angle 12: slnt -12 -> -1 -> -16384. Angle 8: -8 / 12 = -0.6667 -> -10922.67 -> -10923. The sign of the angle is ignored.
        AssertCoordinates(space.ForStyle(false, true).Coordinates, 0, -16384);
        AssertCoordinates(space.ForStyle(false, true, italicAngle: 8).Coordinates, 0, -10923);
        AssertCoordinates(space.ForStyle(false, true, italicAngle: -8).Coordinates, 0, -10923);
        Assert.IsTrue(space.ForStyle(false, true).ItalicApplied);

        // An axis range of -8..0 limits the angle: slnt -8 is -1.
        VariationSpace narrow = Space(avar: null, stat: null, axes: [new("slnt", -8, 0, 0)], instances: []);
        AssertCoordinates(narrow.ForStyle(false, true).Coordinates, -16384);
    }

    [TestMethod]
    [Requirement("FR-LYT-331")]
    public void ForStyle_ReportsWhatTheAxesCouldNotCarry()
    {
        // The weight axis stops at 500: bold sets it to the maximum but that is not bold, so the caller must still synthesize.
        VariationSpace light = Space(avar: null, stat: null, axes: [new("wght", 100, 300, 500)], instances: []);
        StyleRequestResult weak = light.ForStyle(true, false);
        AssertCoordinates(weak.Coordinates, 16384);
        Assert.IsFalse(weak.BoldApplied);

        // A font with neither weight nor slant or italic axes carries nothing.
        VariationSpace width = Space(avar: null, stat: null, axes: [new("wdth", 75, 100, 125)], instances: []);
        StyleRequestResult none = width.ForStyle(true, true);
        Assert.IsTrue(none.Coordinates.IsDefault);
        Assert.IsFalse(none.BoldApplied);
        Assert.IsFalse(none.ItalicApplied);

        // An ital axis fixed at 0 cannot italicize; the slnt axis is tried next.
        VariationSpace fixedItal = Space(avar: null, stat: null, axes: [new("ital", 0, 0, 0), new("slnt", -12, 0, 0)], instances: []);
        StyleRequestResult viaSlant = fixedItal.ForStyle(false, true);
        AssertCoordinates(viaSlant.Coordinates, 0, -16384);
        Assert.IsTrue(viaSlant.ItalicApplied);
    }

    [TestMethod]
    [Requirement("FR-LYT-333")]
    public void VariationCoordinates_AreCanonicalValueKeys()
    {
        var a = VariationCoordinates.FromNormalized([8192, -4096]);
        var b = VariationCoordinates.FromNormalized([8192, -4096, 0, 0]);

        Assert.AreEqual(a, b);
        Assert.IsTrue(a == b);
        Assert.AreEqual(a.GetHashCode(), b.GetHashCode());
        Assert.AreEqual(2, b.Length, "Trailing zeros are dropped.");
        Assert.AreNotEqual(a, VariationCoordinates.FromNormalized([8192, -4095]));
        Assert.IsTrue(a != VariationCoordinates.Default);
        Assert.AreEqual(VariationCoordinates.Default, VariationCoordinates.FromNormalized([0, 0, 0]));
        Assert.AreEqual(VariationCoordinates.Default, VariationCoordinates.FromNormalized([]));
        Assert.IsTrue(default(VariationCoordinates).IsDefault);
        Assert.AreEqual(0, default(VariationCoordinates).Length);
        Assert.AreEqual(-4096, a[1]);
        Assert.AreEqual(0, a[2]);
        Assert.AreEqual(0, a[-1]);
        Assert.AreEqual(0, a[int.MaxValue]);
        Assert.AreEqual("[0.5, -0.25]", a.ToString());
        Assert.AreEqual("[]", VariationCoordinates.Default.ToString());
        Assert.IsTrue(a.Equals((object)b));
        Assert.IsFalse(a.Equals("x"));

        // A value beyond -1.0 and 1.0 is limited; hashes of different locations differ for these samples.
        AssertCoordinates(VariationCoordinates.FromNormalized([20000, -99999]), 16384, -16384);
        Assert.AreNotEqual(a.GetHashCode(), VariationCoordinates.FromNormalized([8192]).GetHashCode());
    }

    [TestMethod]
    [Requirement("FR-LYT-330")]
    public void VariationAxisAndNamedInstance_ValidateTheirArguments()
    {
        var tag = new OpenTypeTag(SfntTestFonts.Tag("wght"));

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new VariationAxis(0, tag, 400, 100, 900, "Weight", false));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new VariationAxis(-1, tag, 100, 400, 900, "Weight", false));
        Assert.ThrowsExactly<ArgumentNullException>(() => new VariationAxis(0, tag, 100, 400, 900, null!, false));
        Assert.ThrowsExactly<ArgumentNullException>(() => new NamedInstance(0, null!, null, [400], default));
        Assert.ThrowsExactly<ArgumentNullException>(() => new NamedInstance(0, "Bold", null, null!, default));
        Assert.AreEqual("wght", new VariationAxis(0, tag, 100, 400, 900, "Weight", false).ToString());
        Assert.AreEqual("Bold", new NamedInstance(0, "Bold", null, [700], default).ToString());
    }

    [TestMethod]
    [Requirement("FR-LYT-330")]
    [Requirement("FR-LYT-331")]
    public void FontFace_ExposesAxesAndNamedInstancesOfAVariableFont()
    {
        List<(string Tag, byte[] Data)> tables = ReadTables(TestFontFiles.Get("Noto Sans Hebrew").ReadAllBytes());
        Assert.IsFalse(tables.Any(static t => t.Tag == "fvar"));
        (FontFace plain, _) = Load(tables);
        Assert.IsEmpty(plain.Axes);
        Assert.IsEmpty(plain.NamedInstances);
        Assert.IsNull(plain.Variations);

        tables = [.. tables.Where(static t => t.Tag != "name"), ("name", StandardNames), ("fvar", Fvar(StandardAxes, StandardInstances)), ("avar", Avar1(WeightMap, [], [], [])), ("STAT", Stat(StandardDesignAxes, StandardValues, 261))];
        (FontFace face, CollectingDiagnosticsSink sink) = Load(tables);

        Assert.HasCount(4, face.Axes);
        Assert.AreEqual("wght", face.Axes[0].Tag.ToString());
        Assert.AreEqual("Weight", face.Axes[0].Name);
        Assert.HasCount(7, face.NamedInstances);
        Assert.AreEqual("Bold", face.NamedInstances[3].Name);
        AssertCoordinates(face.NamedInstances[3].Coordinates, 13107);
        Assert.AreEqual("Italic", face.NamedInstances[5].Name);
        Assert.AreEqual(0, TableBytes.Faults(sink), string.Join("; ", sink.Diagnostics.Select(static d => d.Code.Value + " " + d.Message)));

        Assert.IsTrue(face.Variations!.TrySelectByName("Test Sans SemiBold", null, out VariationCoordinates semiBold));
        AssertCoordinates(semiBold, 9831);
    }

    [TestMethod]
    [Requirement("FR-LYT-331")]
    public void FontFace_AvarForAnotherNumberOfAxesIsReportedAndAppliedToTheAxesBothHave()
    {
        List<(string Tag, byte[] Data)> tables = ReadTables(TestFontFiles.Get("Noto Sans Hebrew").ReadAllBytes());
        tables = [.. tables.Where(static t => t.Tag != "name"), ("name", StandardNames), ("fvar", Fvar(StandardAxes, StandardInstances)), ("avar", Avar1(WeightMap, []))];

        (FontFace face, CollectingDiagnosticsSink sink) = Load(tables);

        Assert.HasCount(4, face.Axes);
        Assert.HasCount(1, SfntTestFonts.Of(sink, "PS1202"));
        AssertCoordinates(face.NamedInstances[3].Coordinates, 13107);
    }

    [TestMethod]
    [Requirement("FR-LYT-330")]
    public void FontFace_BrokenFvarGivesAStaticFace()
    {
        List<(string Tag, byte[] Data)> tables = ReadTables(TestFontFiles.Get("Noto Sans Hebrew").ReadAllBytes());
        tables = [.. tables, ("fvar", Fvar(StandardAxes, StandardInstances)[..10])];

        (FontFace face, CollectingDiagnosticsSink sink) = Load(tables);

        Assert.IsEmpty(face.Axes);
        Assert.IsEmpty(face.NamedInstances);
        Assert.HasCount(1, SfntTestFonts.Of(sink, "PS1202"));
    }

    [TestMethod]
    [Requirement("FR-LYT-435")]
    public void DamagedTables_NeverReadOutsideTheirBytes()
    {
        byte[][] tables =
        [
            Fvar(StandardAxes, StandardInstances),
            Avar1(WeightMap, [], [], []),
            Avar2([WeightMap, []], [0, 1], [-2000, 1000, 30000]),
            Stat(StandardDesignAxes, StandardValues, 261),
        ];
        NameTable names = Names();
        uint[] tags = [SfntTestFonts.Tag("wght"), SfntTestFonts.Tag("wdth")];

        foreach (byte[] table in tables)
        {
            for (int length = 0; length <= table.Length; length++)
            {
                byte[] prefix = table[..length];
                Exercise(prefix, names, tags);
            }

            // Every field set to its largest value in turn: counts and offsets must be checked against the table.
            for (int position = 0; position + 1 < table.Length; position++)
            {
                byte[] damaged = [.. table];
                damaged[position] = 0xFF;
                damaged[position + 1] = 0xFF;
                Exercise(damaged, names, tags);
            }
        }
    }

    private static void Exercise(byte[] table, NameTable names, uint[] tags)
    {
        (TableDiagnostics diagnostics, _) = TableBytes.Context("fvar");
        var fvar = FvarTable.Parse(table, diagnostics);
        var avar = AvarTable.Parse(table, diagnostics);
        var stat = StatTable.Parse(table, diagnostics);
        if (avar is not null)
        {
            Span<int> coordinates = [9830, -3000, 17];
            avar.Map(coordinates);
            _ = avar.MapSegment(5, 100);
        }

        stat?.ComposeStyleName(tags, [700, 75], names);
        if (fvar is not null)
        {
            _ = VariationSpace.Create(fvar, avar, stat, names).Normalize([700, 75]);
        }
    }

    private static (FontFace Face, CollectingDiagnosticsSink Sink) Load(List<(string Tag, byte[] Data)> tables)
    {
        var sink = new CollectingDiagnosticsSink();
        IReadOnlyList<FontFace> faces = FontFace.Load(SfntTestFonts.Font(SfntTestFonts.TrueType, [.. tables]), new FontLoadOptions { Diagnostics = sink });
        return (faces.Single(), sink);
    }

    private static VariationSpace Space(byte[]? avar, byte[]? stat, bool twoAxes = false, AxisSpec[]? axes = null, InstanceSpec[]? instances = null)
    {
        AxisSpec[] axisSpecs = axes ?? (twoAxes ? [.. StandardAxes.Take(2)] : StandardAxes);
        InstanceSpec[] instanceSpecs = instances ?? (twoAxes ? [] : StandardInstances);
        (TableDiagnostics diagnostics, CollectingDiagnosticsSink sink) = TableBytes.Context("fvar");
        FvarTable fvar = FvarTable.Parse(Fvar(axisSpecs, instanceSpecs), diagnostics)!;
        AvarTable? avarTable = avar is null ? null : AvarTable.Parse(avar, diagnostics);
        StatTable? statTable = stat is null ? null : StatTable.Parse(stat, diagnostics);
        Assert.AreEqual(0, TableBytes.Faults(sink), "The fixture tables must be valid.");
        return VariationSpace.Create(fvar, avarTable, statTable, Names());
    }

    private static byte[] Stat()
    {
        return Stat(StandardDesignAxes, StandardValues, 261);
    }

    private static NameTable Names()
    {
        (TableDiagnostics diagnostics, _) = TableBytes.Context("name");
        return NameTable.Parse(StandardNames, diagnostics)!;
    }

    private static void AssertCoordinates(VariationCoordinates actual, params int[] expected)
    {
        CollectionAssert.AreEqual(expected, actual.Normalized.ToArray(), "Expected " + string.Join(",", expected) + " but was " + actual);
    }

    private static void AssertDoubles(IReadOnlyList<double> actual, params double[] expected)
    {
        CollectionAssert.AreEqual(expected, actual.ToArray());
    }

    private static int Fixed(double value)
    {
        return (int)Math.Round(value * 65536);
    }

    private static byte[] NameBytes(params (int Id, string Text)[] names)
    {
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

    private static byte[] Fvar(AxisSpec[] axes, InstanceSpec[] instances, bool postScript = true, int axisPadding = 0, int instancePadding = 0)
    {
        int axisSize = 20 + axisPadding;
        int instanceSize = 4 + (4 * axes.Length) + (postScript ? 2 : 0) + instancePadding;
        FontTableWriter writer = new FontTableWriter().U16(1).U16(0).U16(16).U16(2).U16(axes.Length).U16(axisSize).U16(instances.Length).U16(instanceSize);
        foreach (AxisSpec axis in axes)
        {
            writer.Tag(axis.Tag).S32(Fixed(axis.Min)).S32(Fixed(axis.Default)).S32(Fixed(axis.Max)).U16(axis.Flags).U16(axis.NameId).Zeros(axisPadding);
        }

        foreach (InstanceSpec instance in instances)
        {
            writer.U16(instance.NameId).U16(0);
            foreach (double value in instance.Coordinates)
            {
                writer.S32(Fixed(value));
            }

            if (postScript)
            {
                writer.U16(instance.PostScriptNameId);
            }

            writer.Zeros(instancePadding);
        }

        return writer.ToArray();
    }

    // maps: for each axis the flattened pairs (from, to) in F2DOT14 units.
    private static byte[] Avar1(params int[][] maps)
    {
        return Avar(1, maps).ToArray();
    }

    private static FontTableWriter Avar(int major, int[][] maps)
    {
        FontTableWriter writer = new FontTableWriter().U16(major).U16(0).U16(0).U16(maps.Length);
        foreach (int[] map in maps)
        {
            writer.U16(map.Length / 2);
            foreach (int value in map)
            {
                writer.S16(value);
            }
        }

        return writer;
    }

    // An avar 2 table whose store has the region wght [0, 1, 1] (and nothing on wdth) and one row of deltas per item.
    private static byte[] Avar2(int[][] maps, int[]? indexMapInners, short[] rowDeltas)
    {
        int offsetsEnd = 8 + maps.Sum(static m => 2 + (2 * m.Length)) + 8;
        byte[] indexMap = indexMapInners is null ? [] : new FontTableWriter().U8(0).U8(0x03).U16(indexMapInners.Length).Bytes([.. indexMapInners.Select(static i => (byte)i)]).ToArray();

        // Store: format 1, region list at 12, one item data subtable at 12 + 16 = 28.
        FontTableWriter store = new FontTableWriter().U16(1).U32(12).U16(1).U32(28)
            .U16(2).U16(1).S16(0).S16(16384).S16(16384).S16(0).S16(0).S16(0)
            .U16(rowDeltas.Length).U16(1).U16(1).U16(0);
        foreach (short delta in rowDeltas)
        {
            store.S16(delta);
        }

        return Avar(2, maps)
            .U32(indexMapInners is null ? 0u : (uint)offsetsEnd)
            .U32((uint)(offsetsEnd + indexMap.Length))
            .Bytes(indexMap)
            .Bytes(store.ToArray())
            .ToArray();
    }

    private static byte[] Stat(DesignAxis[] axes, ValueSpec[] values, int fallbackNameId, int minor = 2)
    {
        int headerLength = minor >= 1 ? 20 : 18;
        int offsetsPosition = headerLength + (8 * axes.Length);
        FontTableWriter header = new FontTableWriter().U16(1).U16(minor).U16(8).U16(axes.Length).U32((uint)headerLength).U16(values.Length).U32((uint)offsetsPosition);
        if (minor >= 1)
        {
            header.U16(fallbackNameId);
        }

        foreach (DesignAxis axis in axes)
        {
            header.Tag(axis.Tag).U16(axis.NameId).U16(axis.Ordering);
        }

        var offsets = new FontTableWriter();
        var tables = new FontTableWriter();
        foreach (ValueSpec value in values)
        {
            offsets.U16((2 * values.Length) + tables.Length);
            switch (value.Format)
            {
                case 1:
                    tables.U16(1).U16(value.Axis).U16(value.Flags).U16(value.NameId).S32(Fixed(value.Value));
                    break;
                case 2:
                    tables.U16(2).U16(value.Axis).U16(value.Flags).U16(value.NameId).S32(Fixed(value.Value)).S32(Fixed(value.Min)).S32(Fixed(value.Max));
                    break;
                case 3:
                    tables.U16(3).U16(value.Axis).U16(value.Flags).U16(value.NameId).S32(Fixed(value.Value)).S32(Fixed(value.Linked));
                    break;
                case 4:
                    tables.U16(4).U16(value.Records!.Length).U16(value.Flags).U16(value.NameId);
                    foreach ((int axis, double recordValue) in value.Records)
                    {
                        tables.U16(axis).S32(Fixed(recordValue));
                    }

                    break;
                default:
                    tables.U16(value.Format).U16(value.Axis).U16(value.Flags).U16(value.NameId).S32(0);
                    break;
            }
        }

        return header.Bytes(offsets.ToArray()).Bytes(tables.ToArray()).ToArray();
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
