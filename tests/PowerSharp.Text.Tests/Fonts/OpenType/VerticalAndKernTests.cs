// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;
using PowerSharp.Text.Fonts.OpenType;
using PowerSharp.Text.Fonts.OpenType.Layout;
using PowerSharp.Text.Fonts.OpenType.Tables;

namespace PowerSharp.Text.Tests.Fonts.OpenType;

/// <summary>
/// The vertical metrics (<c>vhea</c>, <c>vmtx</c>, <c>VORG</c>), the <c>kern</c> table and the <c>BASE</c> table (T12.01.06,
/// FR-LYT-016, FR-LYT-017, FR-LYT-020, FR-LYT-024). Tables are built byte by byte; the real-font tests are inconclusive when their
/// fonts are not available.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class VerticalAndKernTests
{
    private const int Ascender = 880;
    private const int Descender = -120;

    // ---- builders ----

    private static byte[] Vmtx(params (int Advance, int Bearing)[] records)
    {
        var writer = new FontTableWriter();
        foreach ((int advance, int bearing) in records)
        {
            writer.U16(advance).S16(bearing);
        }

        return writer.ToArray();
    }

    private static byte[] Vorg(int defaultY, params (int Glyph, int Y)[] records)
    {
        FontTableWriter writer = new FontTableWriter().U16(1).U16(0).S16(defaultY).U16(records.Length);
        foreach ((int glyph, int y) in records)
        {
            writer.U16(glyph).S16(y);
        }

        return writer.ToArray();
    }

    private static VerticalMetrics Metrics(bool vhea, bool vmtx, bool vorg, int glyphCount = 8)
    {
        (TableDiagnostics diagnostics, _) = TableBytes.Context("vhea");
        HheaTable? header = vhea ? VheaTable.Parse(TableBytes.Hhea(ascender: 500, descender: -500, lineGap: 20, numberOfMetrics: 3), diagnostics) : null;
        HmtxTable? metrics = vmtx ? VmtxTable.Parse(Vmtx((1000, 120), (900, 0), (1000, -40)), 3, glyphCount, diagnostics) : null;
        (TableDiagnostics vorgDiagnostics, _) = TableBytes.Context("VORG");
        VorgTable? origins = vorg ? VorgTable.Parse(Vorg(880, (2, 850), (5, 900)), vorgDiagnostics) : null;
        return VerticalMetrics.Create(header, metrics, origins, glyphCount, Ascender, Descender);
    }

    private static byte[] KernHeader(int version, params byte[][] subtables)
    {
        FontTableWriter writer = new FontTableWriter().U16(version).U16(subtables.Length);
        foreach (byte[] subtable in subtables)
        {
            writer.Bytes(subtable);
        }

        return writer.ToArray();
    }

    private static byte[] KernFormat0(int coverage, (int Left, int Right, int Value)[] pairs, int lengthOverride = -1, int countOverride = -1, int trim = 0)
    {
        int length = 14 + (pairs.Length * 6);
        FontTableWriter writer = new FontTableWriter()
            .U16(0).U16(lengthOverride >= 0 ? lengthOverride : length).U16(coverage)
            .U16(countOverride >= 0 ? countOverride : pairs.Length).U16(0).U16(0).U16(0);
        foreach ((int left, int right, int value) in pairs)
        {
            writer.U16(left).U16(right).S16(value);
        }

        byte[] bytes = writer.ToArray();
        return trim > 0 ? bytes[..^trim] : bytes;
    }

    private static byte[] KernFormat2(int coverage)
    {
        // Left classes: glyph 10 -> row 1, glyph 11 -> row 2, glyph 12 -> 0. Right classes: glyph 20 -> column 1, glyph 21 -> column 2.
        const int Left = 14;
        const int Right = 14 + 4 + 6;
        const int ArrayAt = Right + 4 + 4;
        return new FontTableWriter()
            .U16(0).U16(ArrayAt + 18).U16(coverage)
            .U16(6).U16(Left).U16(Right).U16(ArrayAt)
            .U16(10).U16(3).U16(6).U16(12).U16(0)
            .U16(20).U16(2).U16(2).U16(4)
            .S16(0).S16(0).S16(0)
            .S16(0).S16(-50).S16(-60)
            .S16(0).S16(70).S16(80)
            .ToArray();
    }

    private static byte[] AppleKern(int coverage, (int Left, int Right, int Value)[] pairs)
    {
        FontTableWriter writer = new FontTableWriter().U32(0x00010000).U32(1).U32((uint)(16 + (pairs.Length * 6))).U16(coverage).U16(0)
            .U16(pairs.Length).U16(0).U16(0).U16(0);
        foreach ((int left, int right, int value) in pairs)
        {
            writer.U16(left).U16(right).S16(value);
        }

        return writer.ToArray();
    }

    private static KernTable? ParseKern(byte[] data, out CollectingDiagnosticsSink sink)
    {
        (TableDiagnostics diagnostics, sink) = TableBytes.Context("kern");
        return KernTable.Parse(data, diagnostics);
    }

    // ---- vertical metrics ----

    [TestMethod]
    [Requirement("FR-LYT-016")]
    public void VerticalMetrics_FromVheaVmtxAndVorg_UsesTheTables()
    {
        VerticalMetrics metrics = Metrics(vhea: true, vmtx: true, vorg: true);

        Assert.IsTrue(metrics.HasVerticalMetrics);
        Assert.IsTrue(metrics.HasVerticalOrigins);
        Assert.AreEqual(500, metrics.LineAscent);
        Assert.AreEqual(-500, metrics.LineDescent);
        Assert.AreEqual(20, metrics.LineGap);

        // Three records: glyphs after the last repeat its advance and have no bearing of their own.
        Assert.AreEqual(1000, metrics.GetAdvanceHeight(0));
        Assert.AreEqual(900, metrics.GetAdvanceHeight(1));
        Assert.AreEqual(1000, metrics.GetAdvanceHeight(2));
        Assert.AreEqual(1000, metrics.GetAdvanceHeight(7));
        Assert.AreEqual(0, metrics.GetAdvanceHeight(8), "A glyph outside the font.");
        Assert.AreEqual(120, metrics.GetTopSideBearing(0, 800));
        Assert.AreEqual(-40, metrics.GetTopSideBearing(2, 800));
        Assert.AreEqual(880, metrics.GetVerticalOriginY(0, 800), "VORG default.");
        Assert.AreEqual(850, metrics.GetVerticalOriginY(2, 800));
        Assert.AreEqual(900, metrics.GetVerticalOriginY(5, null));

        VerticalGlyphMetrics glyph = metrics.GetMetrics(2, 800);
        Assert.AreEqual(new VerticalGlyphMetrics(1000, -40, 850, false), glyph);
    }

    [TestMethod]
    [Requirement("FR-LYT-016")]
    public void VerticalMetrics_WithoutVorg_OriginIsTopOfBoundsPlusTopSideBearing()
    {
        VerticalMetrics metrics = Metrics(vhea: true, vmtx: true, vorg: false);

        Assert.IsFalse(metrics.HasVerticalOrigins);
        Assert.AreEqual(920, metrics.GetVerticalOriginY(0, 800));
        Assert.AreEqual(760, metrics.GetVerticalOriginY(2, 800));
        Assert.AreEqual(Ascender, metrics.GetVerticalOriginY(0, null), "A glyph without bounds uses the ascender.");
    }

    [TestMethod]
    [Requirement("FR-LYT-016")]
    public void VerticalMetrics_WithoutVerticalTables_DerivesTheValues()
    {
        VerticalMetrics metrics = Metrics(vhea: false, vmtx: false, vorg: false);

        Assert.IsFalse(metrics.HasVerticalMetrics);
        Assert.AreEqual(Ascender - Descender, metrics.GetAdvanceHeight(0));
        Assert.AreEqual(Ascender - Descender, metrics.GetAdvanceHeight(7));
        Assert.AreEqual(0, metrics.GetAdvanceHeight(-1));
        Assert.AreEqual(Ascender - 700, metrics.GetTopSideBearing(3, 700), "Ascender minus the top of the bounds.");
        Assert.AreEqual(0, metrics.GetTopSideBearing(3, null), "An empty glyph.");
        Assert.AreEqual(Ascender, metrics.GetVerticalOriginY(3, 700));
        Assert.AreEqual(500, metrics.LineAscent);
        Assert.AreEqual(-500, metrics.LineDescent);
        Assert.AreEqual(0, metrics.LineGap);
        Assert.AreEqual(new VerticalGlyphMetrics(1000, 180, Ascender, true), metrics.GetMetrics(3, 700));
    }

    [TestMethod]
    [Requirement("FR-LYT-016")]
    public void VerticalMetrics_VmtxWithoutVhea_IsIgnored()
    {
        VerticalMetrics metrics = Metrics(vhea: false, vmtx: true, vorg: false);

        Assert.IsFalse(metrics.HasVerticalMetrics);
        Assert.AreEqual(Ascender - Descender, metrics.GetAdvanceHeight(0));
    }

    [TestMethod]
    [Requirement("FR-LYT-016")]
    public void VerticalMetrics_HorizontalTablesPassedAsVertical_AreIgnored()
    {
        (TableDiagnostics diagnostics, _) = TableBytes.Context("hhea");
        var hhea = HheaTable.Parse(TableBytes.Hhea(numberOfMetrics: 1), diagnostics);
        var hmtx = HmtxTable.Parse(Vmtx((500, 10)), 1, 4, diagnostics);

        var metrics = VerticalMetrics.Create(hhea, hmtx, null, 4, Ascender, Descender);

        Assert.IsFalse(metrics.HasVerticalMetrics);
    }

    [TestMethod]
    [Requirement("FR-LYT-016")]
    [Requirement("FR-LYT-024")]
    public void VerticalMetrics_Load_ReadsTheTablesOfAFace()
    {
        byte[] font = SfntTestFonts.Font(0x00010000, [
            ("vhea", TableBytes.Hhea(ascender: 500, descender: -500, lineGap: 0, numberOfMetrics: 2, version: 0x00011000)),
            ("vmtx", [.. Vmtx((1000, 100), (800, 50)), 0, 7, 0, 8]),
            ("VORG", Vorg(860, (1, 777))),
        ]);
        (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = SfntTestFonts.NewReporter();
        var directory = SfntDirectory.Open(TableSource.FromMemory(font, reporter, "v.otf"), 0, reporter);

        var metrics = VerticalMetrics.Load(directory, reporter, 4, Ascender, Descender);

        Assert.IsTrue(metrics.HasVerticalMetrics);
        Assert.IsTrue(metrics.HasVerticalOrigins);
        Assert.AreEqual(1000, metrics.GetAdvanceHeight(0));
        Assert.AreEqual(800, metrics.GetAdvanceHeight(3));
        Assert.AreEqual(777, metrics.GetVerticalOriginY(1, 0));
        Assert.AreEqual(860, metrics.GetVerticalOriginY(3, 0));
        Assert.AreEqual(0, sink.Diagnostics.Count);

        byte[] none = SfntTestFonts.Font(0x00010000, [("head", TableBytes.Head())]);
        var fallback = VerticalMetrics.Load(SfntDirectory.Open(TableSource.FromMemory(none, reporter, "n.ttf"), 0, reporter), reporter, 4, Ascender, Descender);
        Assert.IsFalse(fallback.HasVerticalMetrics);
        Assert.AreEqual(Ascender - Descender, fallback.GetAdvanceHeight(0));
        Assert.AreEqual(0, sink.Diagnostics.Count, "A face without vertical tables reports nothing.");
    }

    [TestMethod]
    [Requirement("FR-LYT-016")]
    [Requirement("FR-LYT-024")]
    public void VerticalMetrics_ShortVmtx_IsRepairedAndReported()
    {
        (TableDiagnostics diagnostics, CollectingDiagnosticsSink sink) = TableBytes.Context("vmtx");
        HheaTable? vhea = VheaTable.Parse(TableBytes.Hhea(numberOfMetrics: 4), diagnostics);

        HmtxTable? vmtx = VmtxTable.Parse(Vmtx((1000, 1), (900, 2)), 4, 4, diagnostics);
        var metrics = VerticalMetrics.Create(vhea, vmtx, null, 4, Ascender, Descender);

        Assert.IsTrue(metrics.HasVerticalMetrics);
        Assert.AreEqual(900, metrics.GetAdvanceHeight(3), "A record that is missing repeats the last advance.");
        Assert.IsGreaterThan(0, TableBytes.Faults(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-016")]
    [Requirement("FR-LYT-024")]
    public void Vhea_ShorterThan36Bytes_IsIgnoredAndTheFallbackApplies()
    {
        (TableDiagnostics diagnostics, CollectingDiagnosticsSink sink) = TableBytes.Context("vhea");

        HheaTable? vhea = VheaTable.Parse(TableBytes.Hhea().AsSpan(0, 30).ToArray(), diagnostics);

        Assert.IsNull(vhea);
        Assert.AreEqual(1, TableBytes.Faults(sink));
        HmtxTable? vmtx = VmtxTable.Parse(Vmtx((1000, 0)), 1, 1, diagnostics);
        Assert.IsFalse(VerticalMetrics.Create(vhea, vmtx, null, 4, Ascender, Descender).HasVerticalMetrics);
    }

    // ---- VORG ----

    [TestMethod]
    [Requirement("FR-LYT-016")]
    public void Vorg_Parse_FindsRecordsAndFallsBackToTheDefault()
    {
        (TableDiagnostics diagnostics, CollectingDiagnosticsSink sink) = TableBytes.Context("VORG");

        VorgTable vorg = VorgTable.Parse(Vorg(880, (3, 801), (10, -5), (20, 777), (65535, 1)), diagnostics)!;

        Assert.AreEqual(0, vorg.MinorVersion);
        Assert.AreEqual(880, vorg.DefaultVertOriginY);
        Assert.AreEqual(4, vorg.RecordCount);
        Assert.IsTrue(vorg.TryGetVertOriginY(3, out short a));
        Assert.AreEqual((short)801, a);
        Assert.AreEqual((short)-5, vorg.GetVertOriginY(10));
        Assert.AreEqual((short)777, vorg.GetVertOriginY(20));
        Assert.AreEqual((short)1, vorg.GetVertOriginY(65535));
        Assert.AreEqual((short)880, vorg.GetVertOriginY(4));
        Assert.IsFalse(vorg.TryGetVertOriginY(4, out _));
        Assert.IsFalse(vorg.TryGetVertOriginY(-1, out _));
        Assert.IsFalse(vorg.TryGetVertOriginY(70000, out _));
        Assert.AreEqual(0, TableBytes.Faults(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-016")]
    public void Vorg_WithoutRecords_AnswersTheDefault()
    {
        (TableDiagnostics diagnostics, _) = TableBytes.Context("VORG");

        VorgTable vorg = VorgTable.Parse(Vorg(-7), diagnostics)!;

        Assert.AreEqual(0, vorg.RecordCount);
        Assert.AreEqual((short)-7, vorg.GetVertOriginY(0));
    }

    [TestMethod]
    [Requirement("FR-LYT-016")]
    [Requirement("FR-LYT-024")]
    public void Vorg_Faults_AreRepairedWithPs1202()
    {
        (TableDiagnostics shortDiagnostics, CollectingDiagnosticsSink shortSink) = TableBytes.Context("VORG");
        Assert.IsNull(VorgTable.Parse(new byte[6], shortDiagnostics));
        Assert.AreEqual(1, TableBytes.Faults(shortSink));

        (TableDiagnostics versionDiagnostics, CollectingDiagnosticsSink versionSink) = TableBytes.Context("VORG");
        byte[] wrongVersion = Vorg(1);
        wrongVersion[1] = 2;
        Assert.IsNull(VorgTable.Parse(wrongVersion, versionDiagnostics));
        Assert.AreEqual(1, TableBytes.Faults(versionSink));

        // A count of 60,000 over 2 records: the records that are there are kept.
        (TableDiagnostics countDiagnostics, CollectingDiagnosticsSink countSink) = TableBytes.Context("VORG");
        byte[] count = Vorg(5, (1, 10), (2, 20));
        count[6] = 0xEA;
        count[7] = 0x60;
        VorgTable truncated = VorgTable.Parse(count, countDiagnostics)!;
        Assert.AreEqual(2, truncated.RecordCount);
        Assert.AreEqual((short)20, truncated.GetVertOriginY(2));
        Assert.AreEqual(1, TableBytes.Faults(countSink));

        // Records out of order: the search needs ascending order, so the records from the first violation on are dropped.
        (TableDiagnostics orderDiagnostics, CollectingDiagnosticsSink orderSink) = TableBytes.Context("VORG");
        VorgTable unordered = VorgTable.Parse(Vorg(5, (4, 40), (2, 20), (9, 90)), orderDiagnostics)!;
        Assert.AreEqual(1, unordered.RecordCount);
        Assert.AreEqual((short)40, unordered.GetVertOriginY(4));
        Assert.AreEqual((short)5, unordered.GetVertOriginY(9));
        Assert.AreEqual(1, TableBytes.Faults(orderSink));
    }

    // ---- kern ----

    [TestMethod]
    [Requirement("FR-LYT-017")]
    public void Kern_Format0_GivesPairValues()
    {
        byte[] data = KernHeader(0, KernFormat0(0x0001, [(1, 2, -80), (1, 3, 25), (2, 2, 7), (300, 4, -1), (65535, 65535, 32767)]));

        KernTable kern = ParseKern(data, out CollectingDiagnosticsSink sink)!;

        Assert.IsFalse(kern.IsApple);
        Assert.AreEqual(1, kern.Subtables.Count);
        Assert.AreEqual(KernSubtableFormat.OrderedPairs, kern.Subtables[0].Format);
        Assert.AreEqual(-80, kern.GetKerning(1, 2));
        Assert.AreEqual(25, kern.GetKerning(1, 3));
        Assert.AreEqual(7, kern.GetKerning(2, 2));
        Assert.AreEqual(-1, kern.GetKerning(300, 4));
        Assert.AreEqual(32767, kern.GetKerning(65535, 65535));
        Assert.AreEqual(0, kern.GetKerning(2, 1), "The pair is directional.");
        Assert.AreEqual(0, kern.GetKerning(0, 0));
        Assert.AreEqual(0, kern.GetKerning(-1, 2));
        Assert.AreEqual(0, kern.GetKerning(1, 70000));
        Assert.AreEqual(0, TableBytes.Faults(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-017")]
    public void Kern_Format0_WithNoPairs_GivesZero()
    {
        KernTable kern = ParseKern(KernHeader(0, KernFormat0(0x0001, [])), out CollectingDiagnosticsSink sink)!;

        Assert.AreEqual(1, kern.Subtables.Count);
        Assert.AreEqual(0, kern.GetKerning(1, 2));
        Assert.AreEqual(0, TableBytes.Faults(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-017")]
    public void Kern_Format2_MapsGlyphsToClassesAndReadsTheArray()
    {
        KernTable kern = ParseKern(KernHeader(0, KernFormat2(0x0201)), out CollectingDiagnosticsSink sink)!;

        Assert.AreEqual(KernSubtableFormat.ClassArray, kern.Subtables[0].Format);
        Assert.AreEqual(-50, kern.GetKerning(10, 20));
        Assert.AreEqual(-60, kern.GetKerning(10, 21));
        Assert.AreEqual(70, kern.GetKerning(11, 20));
        Assert.AreEqual(80, kern.GetKerning(11, 21));
        Assert.AreEqual(0, kern.GetKerning(12, 20), "Class 0 does not kern.");
        Assert.AreEqual(0, kern.GetKerning(10, 22), "Outside the right class table.");
        Assert.AreEqual(0, kern.GetKerning(9, 20), "Outside the left class table.");
        Assert.AreEqual(0, TableBytes.Faults(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-017")]
    public void Kern_Subtables_AccumulateWithOverrideAndMinimum()
    {
        (int, int, int)[] first = [(1, 2, -80)];
        (int, int, int)[] second = [(1, 2, -30), (1, 3, 10)];
        KernTable additive = ParseKern(KernHeader(0, KernFormat0(0x0001, first), KernFormat0(0x0001, second)), out _)!;
        Assert.AreEqual(-110, additive.GetKerning(1, 2));
        Assert.AreEqual(10, additive.GetKerning(1, 3));

        KernTable overriding = ParseKern(KernHeader(0, KernFormat0(0x0001, first), KernFormat0(0x0009, second)), out _)!;
        Assert.AreEqual(-30, overriding.GetKerning(1, 2), "The override bit replaces the sum so far.");
        Assert.AreEqual(10, overriding.GetKerning(1, 3));

        (int, int, int)[] limit = [(1, 2, -40)];
        KernTable minimum = ParseKern(KernHeader(0, KernFormat0(0x0001, first), KernFormat0(0x0003, limit)), out _)!;
        Assert.AreEqual(-40, minimum.GetKerning(1, 2), "A minimum limits how tight the pair may get.");
        Assert.AreEqual(0, minimum.GetKerning(1, 3));
    }

    [TestMethod]
    [Requirement("FR-LYT-017")]
    public void Kern_VerticalCrossStreamAndUnknownFormats_AreSkipped()
    {
        (int, int, int)[] pairs = [(1, 2, -80)];
        byte[] unknownFormat = new FontTableWriter().U16(0).U16(8).U16(0x0101).U16(0).ToArray();
        byte[] data = KernHeader(
            0,
            KernFormat0(0x0000, pairs),
            KernFormat0(0x0005, pairs),
            unknownFormat,
            KernFormat0(0x0001, [(1, 2, -5)]));

        KernTable kern = ParseKern(data, out CollectingDiagnosticsSink sink)!;

        Assert.AreEqual(1, kern.Subtables.Count);
        Assert.AreEqual(3, kern.SkippedSubtableCount);
        Assert.AreEqual(-5, kern.GetKerning(1, 2));
        Assert.AreEqual(0, TableBytes.Faults(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-017")]
    public void Kern_AppleVersion1_ReadsFormat0()
    {
        KernTable kern = ParseKern(AppleKern(0x0000, [(4, 5, -33), (4, 6, 12)]), out CollectingDiagnosticsSink sink)!;

        Assert.IsTrue(kern.IsApple);
        Assert.AreEqual(1, kern.Subtables.Count);
        Assert.AreEqual(-33, kern.GetKerning(4, 5));
        Assert.AreEqual(12, kern.GetKerning(4, 6));
        Assert.AreEqual(0, TableBytes.Faults(sink));

        // Vertical (0x8000), cross-stream (0x4000) and variation (0x2000) subtables are skipped; so is a format other than 0.
        foreach (int coverage in new[] { 0x8000, 0x4000, 0x2000, 0x0002 })
        {
            KernTable skipped = ParseKern(AppleKern(coverage, [(4, 5, -33)]), out _)!;
            Assert.AreEqual(0, skipped.Subtables.Count, "Coverage " + coverage);
            Assert.AreEqual(1, skipped.SkippedSubtableCount, "Coverage " + coverage);
        }
    }

    [TestMethod]
    [Requirement("FR-LYT-017")]
    [Requirement("FR-LYT-024")]
    public void Kern_Faults_AreRepairedWithPs1202()
    {
        // A length that is smaller than the pairs (the field has 16 bits): the pair count decides.
        KernTable wrapped = ParseKern(KernHeader(0, KernFormat0(0x0001, [(1, 2, -80), (1, 3, 9)], lengthOverride: 6), KernFormat0(0x0001, [(7, 7, 1)])), out CollectingDiagnosticsSink wrappedSink)!;
        Assert.AreEqual(2, wrapped.Subtables.Count);
        Assert.AreEqual(9, wrapped.GetKerning(1, 3));
        Assert.AreEqual(1, wrapped.GetKerning(7, 7));
        Assert.AreEqual(1, TableBytes.Faults(wrappedSink));

        // A pair count beyond the data: the pairs that are there are kept.
        KernTable cut = ParseKern(KernHeader(0, KernFormat0(0x0001, [(1, 2, -80), (1, 3, 9)], countOverride: 60000)), out CollectingDiagnosticsSink cutSink)!;
        Assert.AreEqual(-80, cut.GetKerning(1, 2));
        Assert.AreEqual(9, cut.GetKerning(1, 3));
        Assert.IsGreaterThan(0, TableBytes.Faults(cutSink));

        // A table that ends in the middle of the last pair.
        KernTable trimmed = ParseKern(KernHeader(0, KernFormat0(0x0001, [(1, 2, -80), (1, 3, 9)], trim: 3)), out CollectingDiagnosticsSink trimSink)!;
        Assert.AreEqual(-80, trimmed.GetKerning(1, 2));
        Assert.AreEqual(0, trimmed.GetKerning(1, 3));
        Assert.IsGreaterThan(0, TableBytes.Faults(trimSink));

        // A header that promises more subtables than there are.
        byte[] more = KernHeader(0, KernFormat0(0x0001, [(1, 2, -80)]));
        more[3] = 5;
        KernTable missing = ParseKern(more, out CollectingDiagnosticsSink moreSink)!;
        Assert.AreEqual(-80, missing.GetKerning(1, 2));
        Assert.AreEqual(1, TableBytes.Faults(moreSink));

        // Unsorted pairs are sorted so that the search finds them; the first of a duplicate wins.
        KernTable sorted = ParseKern(KernHeader(0, KernFormat0(0x0001, [(5, 5, 50), (1, 2, -80), (3, 3, 30), (1, 2, 99)])), out CollectingDiagnosticsSink sortSink)!;
        Assert.AreEqual(-80, sorted.GetKerning(1, 2));
        Assert.AreEqual(30, sorted.GetKerning(3, 3));
        Assert.AreEqual(50, sorted.GetKerning(5, 5));
        Assert.AreEqual(1, TableBytes.Faults(sortSink));

        // A format 2 subtable whose class table lies outside the subtable is dropped, the others stay.
        byte[] broken = KernFormat2(0x0201);
        broken[9] = 0xF0;
        KernTable dropped = ParseKern(KernHeader(0, broken, KernFormat0(0x0001, [(1, 2, 4)])), out CollectingDiagnosticsSink brokenSink)!;
        Assert.AreEqual(1, dropped.Subtables.Count);
        Assert.AreEqual(4, dropped.GetKerning(1, 2));
        Assert.AreEqual(1, TableBytes.Faults(brokenSink));
    }

    [TestMethod]
    [Requirement("FR-LYT-017")]
    [Requirement("FR-LYT-024")]
    public void Kern_UnusableHeaders_AreIgnored()
    {
        Assert.IsNull(ParseKern(new byte[3], out CollectingDiagnosticsSink shortSink));
        Assert.AreEqual(1, TableBytes.Faults(shortSink));

        Assert.IsNull(ParseKern(new FontTableWriter().U16(7).U16(0).ToArray(), out CollectingDiagnosticsSink versionSink));
        Assert.AreEqual(1, TableBytes.Faults(versionSink));

        KernTable empty = ParseKern(new FontTableWriter().U16(0).U16(0).ToArray(), out CollectingDiagnosticsSink emptySink)!;
        Assert.AreEqual(0, empty.Subtables.Count);
        Assert.AreEqual(0, empty.GetKerning(1, 2));
        Assert.AreEqual(0, TableBytes.Faults(emptySink));
    }

    [TestMethod]
    [Requirement("FR-LYT-017")]
    public void Kern_Load_ReadsTheTableOfAFace()
    {
        byte[] font = SfntTestFonts.Font(0x00010000, [("kern", KernHeader(0, KernFormat0(0x0001, [(1, 2, -80)])))]);
        (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = SfntTestFonts.NewReporter();
        var directory = SfntDirectory.Open(TableSource.FromMemory(font, reporter, "k.ttf"), 0, reporter);

        Assert.AreEqual(-80, KernTable.Load(directory, reporter)!.GetKerning(1, 2));
        Assert.AreEqual(0, sink.Diagnostics.Count);
        Assert.IsNull(VorgTable.Load(directory, reporter));
    }

    // ---- BASE ----
    private sealed class Blob
    {
        private readonly List<byte> _bytes = [];

        public int Alloc(int length)
        {
            int position = _bytes.Count;
            _bytes.AddRange(new byte[length]);
            return position;
        }

        public void U16(int at, int value)
        {
            _bytes[at] = (byte)(value >> 8);
            _bytes[at + 1] = (byte)value;
        }

        public void U32(int at, uint value)
        {
            U16(at, (int)(value >> 16));
            U16(at + 2, (int)(value & 0xFFFF));
        }

        public void Tag(int at, string tag)
        {
            U32(at, SfntTestFonts.Tag(tag));
        }

        /// <summary>Writes the offset from <paramref name="parent"/> to <paramref name="child"/> into the field at <paramref name="at"/>; children follow their parents.</summary>
        public void Link(int at, int parent, int child)
        {
            U16(at, child - parent);
        }

        public byte[] ToArray()
        {
            return [.. _bytes];
        }
    }

    /// <summary>
    /// A <c>BASE</c> table (version 1.1): a horizontal axis with the tags romn and ideo and the scripts DFLT, kana and latn, and a
    /// vertical axis with the tag ideo and the script kana. The structures are laid out parents first, so every offset is positive.
    /// <paramref name="damage"/> receives the table and the positions of structures (see the end of this method).
    /// </summary>
    private static byte[] BuildBase(Action<Blob, int[]>? damage = null)
    {
        var b = new Blob();
        int header = b.Alloc(12);
        int axis = b.Alloc(4);
        int tags = b.Alloc(2 + 8);
        int scripts = b.Alloc(2 + 18);
        int dflt = b.Alloc(6);
        int kana = b.Alloc(6 + 6);
        int latn = b.Alloc(6);
        int dfltValues = b.Alloc(4 + 4);
        int kanaValues = b.Alloc(4 + 4);
        int latnValues = b.Alloc(4 + 4);
        int kanaMinMax = b.Alloc(6 + 8);
        int janMinMax = b.Alloc(6);
        int vertAxis = b.Alloc(4);
        int vertTags = b.Alloc(2 + 4);
        int vertScripts = b.Alloc(2 + 6);
        int vertKana = b.Alloc(6);
        int vertValues = b.Alloc(4 + 2);
        int zero = b.Alloc(4);
        int emBottom = b.Alloc(4);
        int reference = b.Alloc(8);
        int withDevice = b.Alloc(6);
        int kanaMin = b.Alloc(4);
        int kanaMax = b.Alloc(4);
        int vertMax = b.Alloc(4);
        int janMin = b.Alloc(4);
        int janMax = b.Alloc(4);
        int vertCoordinate = b.Alloc(4);
        int device = b.Alloc(6 + 2);
        int store = b.Alloc(8 + 4);
        int regions = b.Alloc(4);
        int itemData = b.Alloc(6);

        b.U16(header, 1);
        b.U16(header + 2, 1);
        b.Link(header + 4, header, axis);
        b.Link(header + 6, header, vertAxis);
        b.U32(header + 8, (uint)(store - header));

        // Horizontal axis.
        b.Link(axis, axis, tags);
        b.Link(axis + 2, axis, scripts);
        b.U16(tags, 2);
        b.Tag(tags + 2, "romn");
        b.Tag(tags + 6, "ideo");
        b.U16(scripts, 3);
        b.Tag(scripts + 2, "DFLT");
        b.Link(scripts + 6, scripts, dflt);
        b.Tag(scripts + 8, "kana");
        b.Link(scripts + 12, scripts, kana);
        b.Tag(scripts + 14, "latn");
        b.Link(scripts + 18, scripts, latn);

        // BaseScripts: DFLT (romn only), kana (default ideo, extents, one language system) and latn (romn and ideo).
        b.Link(dflt, dflt, dfltValues);
        b.Link(kana, kana, kanaValues);
        b.Link(kana + 2, kana, kanaMinMax);
        b.U16(kana + 4, 1);
        b.Tag(kana + 6, "JAN ");
        b.Link(kana + 10, kana, janMinMax);
        b.Link(latn, latn, latnValues);

        b.U16(dfltValues, 0);
        b.U16(dfltValues + 2, 2);
        b.Link(dfltValues + 4, dfltValues, zero);
        b.U16(kanaValues, 1);
        b.U16(kanaValues + 2, 2);
        b.Link(kanaValues + 4, kanaValues, reference);
        b.Link(kanaValues + 6, kanaValues, withDevice);
        b.U16(latnValues, 0);
        b.U16(latnValues + 2, 2);
        b.Link(latnValues + 4, latnValues, zero);
        b.Link(latnValues + 6, latnValues, emBottom);

        // MinMax tables: kana has a minimum, a maximum and the feature vert that only has a maximum; JAN has both.
        b.Link(kanaMinMax, kanaMinMax, kanaMin);
        b.Link(kanaMinMax + 2, kanaMinMax, kanaMax);
        b.U16(kanaMinMax + 4, 1);
        b.Tag(kanaMinMax + 6, "vert");
        b.U16(kanaMinMax + 10, 0);
        b.Link(kanaMinMax + 12, kanaMinMax, vertMax);
        b.Link(janMinMax, janMinMax, janMin);
        b.Link(janMinMax + 2, janMinMax, janMax);

        // Vertical axis.
        b.Link(vertAxis, vertAxis, vertTags);
        b.Link(vertAxis + 2, vertAxis, vertScripts);
        b.U16(vertTags, 1);
        b.Tag(vertTags + 2, "ideo");
        b.U16(vertScripts, 1);
        b.Tag(vertScripts + 2, "kana");
        b.Link(vertScripts + 6, vertScripts, vertKana);
        b.Link(vertKana, vertKana, vertValues);
        b.U16(vertValues, 0);
        b.U16(vertValues + 2, 1);
        b.Link(vertValues + 4, vertValues, vertCoordinate);

        // Coordinates: format 1 except the referenced one (format 2) and the one with a device table (format 3).
        foreach ((int at, int value) in new[] { (zero, 0), (emBottom, -120), (kanaMin, -200), (kanaMax, 900), (vertMax, 1000), (janMin, -250), (janMax, 950), (vertCoordinate, -500) })
        {
            b.U16(at, 1);
            b.U16(at + 2, value);
        }

        b.U16(reference, 2);
        b.U16(reference + 2, -88);
        b.U16(reference + 4, 5);
        b.U16(reference + 6, 3);
        b.U16(withDevice, 3);
        b.U16(withDevice + 2, -90);
        b.Link(withDevice + 4, withDevice, device);

        // The device table gives +1 pixel at 9 and 12 ppem and -1 at 10 ppem (2-bit deltas, delta format 1).
        b.U16(device, 9);
        b.U16(device + 2, 12);
        b.U16(device + 4, 1);
        b.U16(device + 6, 0x7100);

        // Item variation store: format 1, a region list, one item variation data table.
        b.U16(store, 1);
        b.U32(store + 2, (uint)(regions - store));
        b.U16(store + 6, 1);
        b.U32(store + 8, (uint)(itemData - store));

        int[] marks = [axis, tags, scripts, kana, kanaValues, kanaMinMax, withDevice, vertAxis, store, latn, latnValues, device, reference, dflt, dfltValues];
        damage?.Invoke(b, marks);
        return b.ToArray();
    }

    private static readonly uint s_kana = SfntTestFonts.Tag("kana");
    private static readonly uint s_latn = SfntTestFonts.Tag("latn");

    private static BaseTable? ParseBase(byte[] data, out CollectingDiagnosticsSink sink)
    {
        (DiagnosticsReporter reporter, sink) = SfntTestFonts.NewReporter();
        return BaseTable.Parse(data, reporter, "base.otf");
    }

    [TestMethod]
    [Requirement("FR-LYT-020")]
    public void Base_Parse_GivesBaselinesPerScript()
    {
        BaseTable table = ParseBase(BuildBase(), out CollectingDiagnosticsSink sink)!;

        Assert.AreEqual(1, table.MinorVersion);
        Assert.AreEqual(0, sink.Diagnostics.Count, string.Join("; ", sink.Diagnostics.Select(static d => d.Message)));
        BaseAxis horizontal = table.HorizontalAxis!;
        CollectionAssert.AreEqual(new[] { BaseTag.Roman, BaseTag.IdeographicEmBoxBottom }, horizontal.BaselineTags.ToArray());
        Assert.AreEqual(3, horizontal.Scripts.Count);

        Assert.IsTrue(horizontal.TryGetBaseline(s_latn, BaseTag.Roman, out BaseCoordinate roman));
        Assert.AreEqual(new BaseCoordinate(1, 0, 0, 0, default), roman);
        Assert.IsTrue(horizontal.TryGetBaseline(s_latn, BaseTag.IdeographicEmBoxBottom, out BaseCoordinate ideo));
        Assert.AreEqual((short)-120, ideo.Coordinate);
        Assert.IsTrue(horizontal.TryGetDefaultBaseline(s_latn, out uint latinDefault));
        Assert.AreEqual(BaseTag.Roman, latinDefault);

        Assert.IsTrue(horizontal.TryGetBaseline(s_kana, BaseTag.Roman, out BaseCoordinate referenced));
        Assert.AreEqual(2, referenced.Format);
        Assert.AreEqual((short)-88, referenced.Coordinate);
        Assert.AreEqual((ushort)5, referenced.ReferenceGlyph);
        Assert.AreEqual((ushort)3, referenced.ReferencePoint);
        Assert.IsTrue(horizontal.TryGetBaseline(s_kana, BaseTag.IdeographicEmBoxBottom, out BaseCoordinate withDevice));
        Assert.AreEqual(3, withDevice.Format);
        Assert.AreEqual((short)-90, withDevice.Coordinate);
        Assert.AreEqual(DeviceTableKind.Device, withDevice.Device.Kind);
        Assert.AreEqual(1, withDevice.Device.GetDelta(9));
        Assert.AreEqual(-1, withDevice.Device.GetDelta(10));
        Assert.AreEqual(1, withDevice.Device.GetDelta(12));
        Assert.IsTrue(horizontal.TryGetDefaultBaseline(s_kana, out uint kanaDefault));
        Assert.AreEqual(BaseTag.IdeographicEmBoxBottom, kanaDefault);

        Assert.IsFalse(horizontal.TryGetBaseline(s_latn, BaseTag.Hanging, out _), "A baseline the axis does not list.");
    }

    [TestMethod]
    [Requirement("FR-LYT-020")]
    public void Base_Parse_GivesExtentsPerScriptLanguageAndFeature()
    {
        BaseTable table = ParseBase(BuildBase(), out _)!;
        BaseAxis horizontal = table.HorizontalAxis!;
        uint jan = SfntTestFonts.Tag("JAN ");
        uint vert = SfntTestFonts.Tag("vert");

        BaseExtents script = horizontal.GetExtents(s_kana);
        Assert.AreEqual((short)-200, script.Min!.Value.Coordinate);
        Assert.AreEqual((short)900, script.Max!.Value.Coordinate);

        BaseExtents language = horizontal.GetExtents(s_kana, jan);
        Assert.AreEqual((short)-250, language.Min!.Value.Coordinate);
        Assert.AreEqual((short)950, language.Max!.Value.Coordinate);

        BaseExtents feature = horizontal.GetExtents(s_kana, 0, vert);
        Assert.AreEqual((short)-200, feature.Min!.Value.Coordinate, "The feature record has no minimum: the script's is used.");
        Assert.AreEqual((short)1000, feature.Max!.Value.Coordinate);

        BaseExtents unknownLanguage = horizontal.GetExtents(s_kana, SfntTestFonts.Tag("ZZZ "));
        Assert.AreEqual(script, unknownLanguage, "A language system that is not listed uses the script's table.");

        BaseExtents none = horizontal.GetExtents(s_latn);
        Assert.IsNull(none.Min);
        Assert.IsNull(none.Max);
        Assert.AreEqual(1, horizontal.FindScript(s_kana)!.LanguageSystems.Count);
        Assert.AreEqual(1, horizontal.FindScript(s_kana)!.DefaultMinMax!.Features.Count);
    }

    [TestMethod]
    [Requirement("FR-LYT-020")]
    public void Base_Axes_AreIndependentAndScriptsFallBackToDflt()
    {
        BaseTable table = ParseBase(BuildBase(), out _)!;
        BaseAxis vertical = table.VerticalAxis!;
        BaseAxis horizontal = table.HorizontalAxis!;

        CollectionAssert.AreEqual(new[] { BaseTag.IdeographicEmBoxBottom }, vertical.BaselineTags.ToArray());
        Assert.IsTrue(vertical.TryGetBaseline(s_kana, BaseTag.IdeographicEmBoxBottom, out BaseCoordinate coordinate));
        Assert.AreEqual((short)-500, coordinate.Coordinate);
        Assert.IsFalse(vertical.TryGetBaseline(s_latn, BaseTag.IdeographicEmBoxBottom, out _), "The vertical axis has no DFLT script.");
        Assert.IsNull(vertical.FindScript(s_latn));

        uint arab = SfntTestFonts.Tag("arab");
        Assert.AreEqual(BaseTag.DefaultScript, horizontal.FindScript(arab)!.Tag, "An unlisted script uses DFLT.");
        Assert.IsNull(horizontal.FindScript(arab, useDefault: false));
        Assert.IsTrue(horizontal.TryGetBaseline(arab, BaseTag.Roman, out _));
        Assert.IsFalse(horizontal.TryGetBaseline(arab, BaseTag.IdeographicEmBoxBottom, out _), "DFLT has a null offset for the second baseline.");
        Assert.IsNotNull(horizontal.FindScript(BaseTag.DefaultScript));
    }

    [TestMethod]
    [Requirement("FR-LYT-020")]
    public void Base_Version10_HasNoVariationStore()
    {
        byte[] data = BuildBase();
        data[3] = 0;
        BaseTable table = ParseBase(data, out CollectingDiagnosticsSink sink)!;

        Assert.AreEqual(0, table.MinorVersion);
        Assert.AreEqual(-1L, table.ItemVariationStorePosition);
        Assert.AreEqual(0, sink.Diagnostics.Count);
        Assert.IsNotNull(table.HorizontalAxis);

        BaseTable current = ParseBase(BuildBase(), out _)!;
        Assert.IsGreaterThan(0L, current.ItemVariationStorePosition);
    }

    [TestMethod]
    [Requirement("FR-LYT-020")]
    public void Base_Registered_BaselineTagsHaveTheirOpenTypeValues()
    {
        Assert.AreEqual(BaseTag.Roman, SfntTestFonts.Tag("romn"));
        Assert.AreEqual(BaseTag.IdeographicEmBoxBottom, SfntTestFonts.Tag("ideo"));
        Assert.AreEqual(BaseTag.IdeographicEmBoxTop, SfntTestFonts.Tag("idtp"));
        Assert.AreEqual(BaseTag.IdeographicFaceBottom, SfntTestFonts.Tag("icfb"));
        Assert.AreEqual(BaseTag.IdeographicFaceTop, SfntTestFonts.Tag("icft"));
        Assert.AreEqual(BaseTag.Hanging, SfntTestFonts.Tag("hang"));
        Assert.AreEqual(BaseTag.Math, SfntTestFonts.Tag("math"));
        Assert.AreEqual(BaseTag.DefaultScript, SfntTestFonts.Tag("DFLT"));
        Assert.AreEqual(BaseTag.Table, SfntTestFonts.Tag("BASE"));
    }

    [TestMethod]
    [Requirement("FR-LYT-020")]
    [Requirement("FR-LYT-024")]
    public void Base_Faults_DisableOnlyTheStructureThatHoldsThem()
    {
        // A header that is too short, and a major version that is not 1.
        Assert.IsNull(ParseBase(new byte[6], out CollectingDiagnosticsSink shortSink));
        Assert.AreEqual(1, TableBytes.Faults(shortSink));
        byte[] major = BuildBase();
        major[1] = 2;
        Assert.IsNull(ParseBase(major, out CollectingDiagnosticsSink majorSink));
        Assert.AreEqual(1, TableBytes.Faults(majorSink));

        // The vertical axis lies outside the table: the horizontal axis stays.
        byte[] axis = BuildBase();
        axis[6] = 0xFF;
        axis[7] = 0xF0;
        BaseTable noVertical = ParseBase(axis, out CollectingDiagnosticsSink axisSink)!;
        Assert.IsNull(noVertical.VerticalAxis);
        Assert.IsNotNull(noVertical.HorizontalAxis);
        Assert.AreEqual(1, TableBytes.Faults(axisSink));

        // The item variation store lies outside the table: ignored.
        byte[] store = BuildBase();
        store[8] = 0x7F;
        BaseTable noStore = ParseBase(store, out CollectingDiagnosticsSink storeSink)!;
        Assert.AreEqual(-1L, noStore.ItemVariationStorePosition);
        Assert.AreEqual(1, TableBytes.Faults(storeSink));

        // The tag list count is larger than the table: no baseline tags, so the scripts keep no coordinates.
        byte[] tags = BuildBase((blob, marks) => blob.U16(marks[1], 60000));
        BaseTable noTags = ParseBase(tags, out CollectingDiagnosticsSink tagSink)!;
        Assert.AreEqual(0, noTags.HorizontalAxis!.BaselineTags.Count);
        Assert.IsFalse(noTags.HorizontalAxis.TryGetBaseline(s_latn, BaseTag.Roman, out _));
        Assert.AreEqual(3, noTags.HorizontalAxis.Scripts.Count);
        Assert.IsGreaterThan(1, TableBytes.Faults(tagSink));

        // The script list count is larger than the table: no scripts.
        byte[] scripts = BuildBase((blob, marks) => blob.U16(marks[2], 60000));
        BaseTable noScripts = ParseBase(scripts, out CollectingDiagnosticsSink scriptSink)!;
        Assert.AreEqual(0, noScripts.HorizontalAxis!.Scripts.Count);
        Assert.AreEqual(2, noScripts.HorizontalAxis.BaselineTags.Count);
        Assert.AreEqual(1, TableBytes.Faults(scriptSink));

        // One script has an offset outside the table: it is dropped, the others stay.
        byte[] oneScript = BuildBase((blob, marks) => blob.U16(marks[2] + 12, 0xFFF0));
        BaseTable droppedScript = ParseBase(oneScript, out CollectingDiagnosticsSink oneSink)!;
        Assert.AreEqual(2, droppedScript.HorizontalAxis!.Scripts.Count);
        Assert.IsNull(droppedScript.HorizontalAxis.FindScript(s_kana, useDefault: false));
        Assert.IsNotNull(droppedScript.HorizontalAxis.FindScript(s_latn, useDefault: false));
        Assert.AreEqual(1, TableBytes.Faults(oneSink));

        // A default baseline index beyond the coordinates is dropped; the coordinates stay.
        byte[] index = BuildBase((blob, marks) => blob.U16(marks[4], 7));
        BaseTable noDefault = ParseBase(index, out CollectingDiagnosticsSink indexSink)!;
        Assert.IsFalse(noDefault.HorizontalAxis!.TryGetDefaultBaseline(s_kana, out _));
        Assert.IsTrue(noDefault.HorizontalAxis.TryGetBaseline(s_kana, BaseTag.Roman, out _));
        Assert.AreEqual(1, TableBytes.Faults(indexSink));

        // A min/max table outside the table: the script has no extents.
        byte[] minMax = BuildBase((blob, marks) => blob.U16(marks[3] + 2, 0xFFF0));
        BaseTable noMinMax = ParseBase(minMax, out CollectingDiagnosticsSink minMaxSink)!;
        Assert.IsNull(noMinMax.HorizontalAxis!.GetExtents(s_kana).Min);
        Assert.AreEqual(1, TableBytes.Faults(minMaxSink));

        // A coordinate of an unknown format and a device table of a reserved format are each ignored.
        byte[] coordinate = BuildBase((blob, marks) => blob.U16(marks[6], 9));
        BaseTable noCoordinate = ParseBase(coordinate, out CollectingDiagnosticsSink coordinateSink)!;
        Assert.IsFalse(noCoordinate.HorizontalAxis!.TryGetBaseline(s_kana, BaseTag.IdeographicEmBoxBottom, out _));
        Assert.AreEqual(1, TableBytes.Faults(coordinateSink));
        byte[] device = BuildBase((blob, marks) => blob.U16(marks[11] + 4, 7));
        BaseTable noDevice = ParseBase(device, out CollectingDiagnosticsSink deviceSink)!;
        Assert.IsTrue(noDevice.HorizontalAxis!.TryGetBaseline(s_kana, BaseTag.IdeographicEmBoxBottom, out BaseCoordinate plain));
        Assert.AreEqual(DeviceTableKind.None, plain.Device.Kind);
        Assert.AreEqual(1, TableBytes.Faults(deviceSink));
    }

    [TestMethod]
    [Requirement("FR-LYT-020")]
    [Requirement("FR-LYT-024")]
    public void Base_StructuresThatShareBytes_AreBoundedByTheValidationBudget()
    {
        // 1,000 scripts that all point at one script with 1,000 language systems that all point at one min/max table: 2 million
        // visits for a table of 14 KB. The budget stops the walk and reports it; nothing throws and nothing grows without bound.
        const int Count = 1000;
        var b = new Blob();
        int header = b.Alloc(8);
        int axis = b.Alloc(4);
        int scripts = b.Alloc(2 + (Count * 6));
        int script = b.Alloc(6 + (Count * 6));
        int minMax = b.Alloc(6);
        b.U16(header, 1);
        b.Link(header + 4, header, axis);
        b.Link(axis + 2, axis, scripts);
        b.U16(scripts, Count);
        b.U16(script + 4, Count);
        for (int i = 0; i < Count; i++)
        {
            b.Tag(scripts + 2 + (i * 6), "scr ");
            b.Link(scripts + 6 + (i * 6), scripts, script);
            b.Tag(script + 6 + (i * 6), "lang");
            b.Link(script + 10 + (i * 6), script, minMax);
        }

        BaseTable table = ParseBase(b.ToArray(), out CollectingDiagnosticsSink sink)!;

        Assert.IsLessThan(Count, table.HorizontalAxis!.Scripts.Count);
        Assert.IsGreaterThan(0, TableBytes.Faults(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-020")]
    public void Base_Load_ReadsTheTableOfAFace()
    {
        byte[] font = SfntTestFonts.Font(0x00010000, [("BASE", BuildBase())]);
        (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = SfntTestFonts.NewReporter();
        var directory = SfntDirectory.Open(TableSource.FromMemory(font, reporter, "b.otf"), 0, reporter);

        BaseTable table = BaseTable.Load(directory, reporter)!;

        Assert.IsTrue(table.HorizontalAxis!.TryGetBaseline(s_latn, BaseTag.Roman, out _));
        Assert.AreEqual(0, sink.Diagnostics.Count);
        Assert.IsNull(BaseTable.Load(SfntDirectory.Open(TableSource.FromMemory(SfntTestFonts.Font(0x00010000, [("head", TableBytes.Head())]), reporter, "x.ttf"), 0, reporter), reporter));
    }

    // ---- real fonts ----

    private static SfntDirectory? OpenFont(string path, int faceIndex, out DiagnosticsReporter reporter, out CollectingDiagnosticsSink sink)
    {
        (reporter, sink) = SfntTestFonts.NewReporter();
        return SfntDirectory.Open(TableSource.FromMemory(File.ReadAllBytes(path), reporter, Path.GetFileName(path)), faceIndex, reporter);
    }

    private static SfntDirectory? OpenSystemFont(string fileName, int faceIndex, out DiagnosticsReporter reporter, out CollectingDiagnosticsSink sink)
    {
        string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), fileName);
        if (!File.Exists(path))
        {
            Assert.Inconclusive("The system font " + fileName + " is not installed.");
        }

        return OpenFont(path, faceIndex, out reporter, out sink);
    }

    [TestMethod]
    [Requirement("FR-LYT-016")]
    public void NotoSansCjk_HasVerticalMetricsAndVerticalOrigins()
    {
        string path = TestFontFiles.Get("Noto Sans CJK SC").Path;
        SfntDirectory directory = OpenFont(path, 0, out DiagnosticsReporter reporter, out CollectingDiagnosticsSink sink)!;
        HeadTable head = HeadTable.Load(directory, reporter)!;
        MaxpTable maxp = MaxpTable.Load(directory, reporter)!;
        HheaTable hhea = HheaTable.Load(directory, reporter)!;
        CmapTable cmap = CmapTable.Load(directory, reporter, maxp.GlyphCount)!;

        var metrics = VerticalMetrics.Load(directory, reporter, maxp.GlyphCount, hhea.Ascender, hhea.Descender);

        Assert.IsTrue(metrics.HasVerticalMetrics);
        Assert.IsTrue(metrics.HasVerticalOrigins);
        Assert.IsTrue(cmap.TryGetGlyph(0x4E2D, out ushort glyph));
        Assert.AreEqual(head.UnitsPerEm, metrics.GetAdvanceHeight(glyph), "A full-width ideograph advances one em vertically.");
        Assert.IsTrue(metrics.GetVerticalOriginY(glyph, null) is > 0 and <= 1000);
        Assert.IsGreaterThan(0, metrics.LineAscent);
        Assert.IsLessThan(0, metrics.LineDescent);
        Assert.AreEqual(0, sink.Diagnostics.Count, string.Join("; ", sink.Diagnostics.Select(static d => d.Message)));
    }

    [TestMethod]
    [Requirement("FR-LYT-020")]
    public void NotoSansCjk_BaseTableHasIdeographicBaselines()
    {
        string path = TestFontFiles.Get("Noto Sans CJK SC").Path;
        SfntDirectory directory = OpenFont(path, 0, out DiagnosticsReporter reporter, out CollectingDiagnosticsSink sink)!;

        var table = BaseTable.Load(directory, reporter);

        Assert.IsNotNull(table);
        Assert.IsNotNull(table.HorizontalAxis);
        Assert.IsTrue(table.HorizontalAxis.BaselineTags.Contains(BaseTag.Roman));
        Assert.IsTrue(table.HorizontalAxis.BaselineTags.Contains(BaseTag.IdeographicEmBoxBottom));
        Assert.IsTrue(table.HorizontalAxis.TryGetBaseline(SfntTestFonts.Tag("hani"), BaseTag.IdeographicEmBoxBottom, out BaseCoordinate bottom));
        Assert.IsTrue(table.HorizontalAxis.TryGetBaseline(SfntTestFonts.Tag("latn"), BaseTag.Roman, out BaseCoordinate roman));
        Assert.AreEqual((short)0, roman.Coordinate);
        Assert.IsLessThan(0, bottom.Coordinate);
        Assert.AreEqual(0, sink.Diagnostics.Count, string.Join("; ", sink.Diagnostics.Select(static d => d.Message)));
    }

    [TestMethod]
    [Requirement("FR-LYT-016")]
    public void Arial_WithoutVerticalTables_UsesTheFallback()
    {
        SfntDirectory directory = OpenSystemFont("arial.ttf", 0, out DiagnosticsReporter reporter, out CollectingDiagnosticsSink sink)!;
        MaxpTable maxp = MaxpTable.Load(directory, reporter)!;
        HheaTable hhea = HheaTable.Load(directory, reporter)!;

        var metrics = VerticalMetrics.Load(directory, reporter, maxp.GlyphCount, hhea.Ascender, hhea.Descender);

        Assert.IsFalse(metrics.HasVerticalMetrics);
        Assert.IsFalse(metrics.HasVerticalOrigins);
        Assert.AreEqual(hhea.Ascender - hhea.Descender, metrics.GetAdvanceHeight(5));
        Assert.AreEqual(hhea.Ascender, metrics.GetVerticalOriginY(5, 1000));
        Assert.AreEqual(0, sink.Diagnostics.Count);
    }

    [TestMethod]
    [Requirement("FR-LYT-017")]
    public void Arial_KernTableGivesPairValues()
    {
        SfntDirectory directory = OpenSystemFont("arial.ttf", 0, out DiagnosticsReporter reporter, out CollectingDiagnosticsSink sink)!;
        MaxpTable maxp = MaxpTable.Load(directory, reporter)!;
        CmapTable cmap = CmapTable.Load(directory, reporter, maxp.GlyphCount)!;

        var kern = KernTable.Load(directory, reporter);

        Assert.IsNotNull(kern);
        Assert.IsFalse(kern.IsApple);
        Assert.IsGreaterThan(0, kern.Subtables.Count);
        Assert.IsTrue(cmap.TryGetGlyph('A', out ushort a));
        Assert.IsTrue(cmap.TryGetGlyph('V', out ushort v));
        Assert.IsTrue(cmap.TryGetGlyph('i', out ushort i));
        Assert.IsLessThan(0, kern.GetKerning(a, v), "AV kerns tighter.");
        Assert.AreEqual(0, kern.GetKerning(i, i));
        Assert.AreEqual(0, sink.Diagnostics.Count, string.Join("; ", sink.Diagnostics.Select(static d => d.Message)));
    }

    [TestMethod]
    [Requirement("FR-LYT-016")]
    [Requirement("FR-LYT-020")]
    public void MsGothic_HasVerticalTablesAndBase()
    {
        SfntDirectory directory = OpenSystemFont("msgothic.ttc", 0, out DiagnosticsReporter reporter, out CollectingDiagnosticsSink sink)!;
        MaxpTable maxp = MaxpTable.Load(directory, reporter)!;
        HheaTable hhea = HheaTable.Load(directory, reporter)!;

        var metrics = VerticalMetrics.Load(directory, reporter, maxp.GlyphCount, hhea.Ascender, hhea.Descender);
        var table = BaseTable.Load(directory, reporter);

        Assert.IsTrue(metrics.HasVerticalMetrics);
        Assert.IsTrue(Enumerable.Range(0, Math.Min(maxp.GlyphCount, 500)).Any(glyph => metrics.GetAdvanceHeight(glyph) > 0), "Some glyph has a vertical advance.");
        Assert.IsNotNull(table);
        Assert.IsTrue(table.HorizontalAxis is not null || table.VerticalAxis is not null);
        Assert.AreEqual(0, sink.Diagnostics.Count, string.Join("; ", sink.Diagnostics.Select(static d => d.Message)));
    }
}
