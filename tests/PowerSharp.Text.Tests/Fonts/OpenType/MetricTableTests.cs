// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;
using PowerSharp.Text.Fonts.OpenType;
using PowerSharp.Text.Fonts.OpenType.Tables;

namespace PowerSharp.Text.Tests.Fonts.OpenType;

/// <summary>The metric tables <c>head</c>, <c>hhea</c>, <c>hmtx</c>, <c>vhea</c>, <c>vmtx</c>, <c>maxp</c>, <c>OS/2</c> and <c>post</c> (T12.01.02, FR-LYT-004 to FR-LYT-007, FR-LYT-009, FR-LYT-024).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class MetricTableTests
{
    // ---- head ----

    [TestMethod]
    [Requirement("FR-LYT-004")]
    public void Head_Parse_ReadsEveryField()
    {
        (TableDiagnostics diagnostics, CollectingDiagnosticsSink sink) = TableBytes.Context("head");

        var head = HeadTable.Parse(TableBytes.Head(unitsPerEm: 1000, macStyle: 0x0003, indexToLocFormat: 0), diagnostics);

        Assert.AreEqual(0x00010000u, head.Version);
        Assert.AreEqual(0x00024000, head.FontRevision);
        Assert.AreEqual(0xDEADBEEFu, head.CheckSumAdjustment);
        Assert.IsTrue(head.HasValidMagicNumber);
        Assert.AreEqual((ushort)0x000B, head.Flags);
        Assert.IsTrue(head.BaselineAtZero);
        Assert.IsTrue(head.LeftSideBearingAtZero);
        Assert.AreEqual(1000, head.UnitsPerEm);
        Assert.AreEqual(3_000_000_000L, head.Created);
        Assert.AreEqual(3_100_000_000L, head.Modified);
        Assert.AreEqual((short)-100, head.XMin);
        Assert.AreEqual((short)-200, head.YMin);
        Assert.AreEqual((short)1500, head.XMax);
        Assert.AreEqual((short)1900, head.YMax);
        Assert.IsTrue(head.IsBold);
        Assert.IsTrue(head.IsItalic);
        Assert.AreEqual((ushort)8, head.LowestRecPpem);
        Assert.AreEqual((short)2, head.FontDirectionHint);
        Assert.AreEqual((short)0, head.IndexToLocFormat);
        Assert.IsTrue(head.HasValidIndexToLocFormat);
        Assert.AreEqual((short)0, head.GlyphDataFormat);
        Assert.AreEqual(0, TableBytes.Faults(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-004")]
    [DataRow(16)]
    [DataRow(1000)]
    [DataRow(16384)]
    public void Head_UnitsPerEmInRange_IsAccepted(int unitsPerEm)
    {
        (TableDiagnostics diagnostics, _) = TableBytes.Context("head");

        Assert.AreEqual(unitsPerEm, HeadTable.Parse(TableBytes.Head(unitsPerEm: unitsPerEm), diagnostics).UnitsPerEm);
    }

    [TestMethod]
    [Requirement("FR-LYT-004")]
    [DataRow(0)]
    [DataRow(15)]
    [DataRow(16385)]
    [DataRow(65535)]
    public void Head_UnitsPerEmOutOfRange_IsUnusable(int unitsPerEm)
    {
        (TableDiagnostics diagnostics, CollectingDiagnosticsSink sink) = TableBytes.Context("head");
        byte[] bytes = TableBytes.Head(unitsPerEm: unitsPerEm);

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(() => HeadTable.Parse(bytes, diagnostics));

        Assert.AreEqual("PS1201", exception.Code.Value);
        Assert.HasCount(1, SfntTestFonts.Of(sink, "PS1201"));
        Assert.AreEqual(1018L, SfntTestFonts.Of(sink, "PS1201")[0].Location?.ByteOffset, "The offset is that of unitsPerEm in the file.");
    }

    [TestMethod]
    [Requirement("FR-LYT-004")]
    [DataRow(0)]
    [DataRow(53)]
    public void Head_Truncated_IsUnusable(int length)
    {
        (TableDiagnostics diagnostics, CollectingDiagnosticsSink sink) = TableBytes.Context("head");
        byte[] bytes = TableBytes.Head()[..length];

        Assert.ThrowsExactly<CorruptDocumentException>(() => HeadTable.Parse(bytes, diagnostics));

        Assert.HasCount(1, SfntTestFonts.Of(sink, "PS1201"));
    }

    [TestMethod]
    [Requirement("FR-LYT-004")]
    [Requirement("FR-LYT-024")]
    public void Head_WrongMagicNumber_IsReportedAndTolerated()
    {
        (TableDiagnostics diagnostics, CollectingDiagnosticsSink sink) = TableBytes.Context("head");

        var head = HeadTable.Parse(TableBytes.Head(magic: 0x12345678), diagnostics);

        Assert.IsFalse(head.HasValidMagicNumber);
        Assert.AreEqual(2048, head.UnitsPerEm);
        Assert.AreEqual(1, TableBytes.Faults(sink));
        Assert.AreEqual(1012L, SfntTestFonts.Of(sink, "PS1202")[0].Location?.ByteOffset);
    }

    [TestMethod]
    [Requirement("FR-LYT-004")]
    public void Head_BadIndexToLocFormat_IsReportedAndKept()
    {
        (TableDiagnostics diagnostics, CollectingDiagnosticsSink sink) = TableBytes.Context("head");

        var head = HeadTable.Parse(TableBytes.Head(indexToLocFormat: 7), diagnostics);

        Assert.AreEqual((short)7, head.IndexToLocFormat);
        Assert.IsFalse(head.HasValidIndexToLocFormat);
        Assert.AreEqual(1, TableBytes.Faults(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-004")]
    public void Head_Load_ReadsTheTableOfAFaceAndReturnsNullWithoutOne()
    {
        (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = SfntTestFonts.NewReporter();
        byte[] withHead = SfntTestFonts.Font(SfntTestFonts.TrueType, [("head", TableBytes.Head(unitsPerEm: 512)), ("maxp", TableBytes.Maxp05(5))]);
        byte[] without = SfntTestFonts.Font(SfntTestFonts.TrueType, [("maxp", TableBytes.Maxp05(5))]);

        var directory = SfntDirectory.Open(TableSource.FromMemory(withHead, reporter, "a.ttf"), 0, reporter);
        var missing = SfntDirectory.Open(TableSource.FromMemory(without, reporter, "b.ttf"), 0, reporter);

        Assert.AreEqual(512, HeadTable.Load(directory, reporter)!.UnitsPerEm);
        Assert.IsNull(HeadTable.Load(missing, reporter));
        Assert.AreEqual(5, MaxpTable.Load(missing, reporter)!.GlyphCount);
        Assert.AreEqual(0, sink.Diagnostics.Count);
    }

    // ---- hhea and vhea ----

    [TestMethod]
    [Requirement("FR-LYT-005")]
    public void Hhea_Parse_ReadsEveryField()
    {
        (TableDiagnostics diagnostics, CollectingDiagnosticsSink sink) = TableBytes.Context("hhea");

        HheaTable hhea = HheaTable.Parse(TableBytes.Hhea(), diagnostics)!;

        Assert.IsFalse(hhea.IsVertical);
        Assert.AreEqual(0x00010000u, hhea.Version);
        Assert.AreEqual((short)1900, hhea.Ascender);
        Assert.AreEqual((short)-500, hhea.Descender);
        Assert.AreEqual((short)90, hhea.LineGap);
        Assert.AreEqual((ushort)2500, hhea.AdvanceMax);
        Assert.AreEqual((short)-50, hhea.MinLeadingBearing);
        Assert.AreEqual((short)-60, hhea.MinTrailingBearing);
        Assert.AreEqual((short)1700, hhea.MaxExtent);
        Assert.AreEqual((short)1, hhea.CaretSlopeRise);
        Assert.AreEqual((short)0, hhea.CaretSlopeRun);
        Assert.AreEqual((short)12, hhea.CaretOffset);
        Assert.AreEqual((short)0, hhea.MetricDataFormat);
        Assert.AreEqual(3, hhea.NumberOfMetrics);
        Assert.AreEqual(0, TableBytes.Faults(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-005")]
    public void Vhea_Parse_ReadsTheSameLayoutAsAVerticalHeader()
    {
        (TableDiagnostics diagnostics, _) = TableBytes.Context("vhea");

        HheaTable vhea = HheaTable.ParseVertical(TableBytes.Hhea(ascender: 500, descender: -500, lineGap: 0, numberOfMetrics: 9, version: 0x00011000), diagnostics)!;

        Assert.IsTrue(vhea.IsVertical);
        Assert.AreEqual(0x00011000u, vhea.Version);
        Assert.AreEqual((short)500, vhea.Ascender);
        Assert.AreEqual((short)-500, vhea.Descender);
        Assert.AreEqual(9, vhea.NumberOfMetrics);
    }

    [TestMethod]
    [Requirement("FR-LYT-005")]
    [Requirement("FR-LYT-024")]
    public void Hhea_Truncated_IsIgnoredWithPS1202()
    {
        (TableDiagnostics diagnostics, CollectingDiagnosticsSink sink) = TableBytes.Context("hhea");

        Assert.IsNull(HheaTable.Parse(TableBytes.Hhea().AsSpan(0, 35), diagnostics));
        Assert.IsNull(HheaTable.ParseVertical(TableBytes.Hhea().AsSpan(0, 10), diagnostics));

        Assert.AreEqual(2, TableBytes.Faults(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-005")]
    public void Vhea_AndVmtx_LoadFromAFace()
    {
        (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = SfntTestFonts.NewReporter();
        byte[] vmtx = new FontTableWriter().U16(1000).S16(-20).U16(900).S16(-10).S16(7).ToArray();
        byte[] font = SfntTestFonts.Font(SfntTestFonts.TrueType, [("vhea", TableBytes.Hhea(numberOfMetrics: 2)), ("vmtx", vmtx)]);
        var directory = SfntDirectory.Open(TableSource.FromMemory(font, reporter, "v.ttf"), 0, reporter);

        var vhea = HheaTable.LoadVertical(directory, reporter);
        var table = HmtxTable.LoadVertical(directory, reporter, vhea, glyphCount: 3);

        Assert.IsNotNull(table);
        Assert.IsTrue(table.IsVertical);
        Assert.AreEqual((ushort)900, table.GetAdvance(2));
        Assert.AreEqual((short)7, table.GetSideBearing(2));
        Assert.IsNull(HmtxTable.Load(directory, reporter, HheaTable.Load(directory, reporter), 3));
        Assert.AreEqual(0, sink.Diagnostics.Count);
    }

    // ---- hmtx ----

    private static byte[] Hmtx(int fullRecords, int extraBearings)
    {
        var writer = new FontTableWriter();
        for (int i = 0; i < fullRecords; i++)
        {
            writer.U16(500 + (i * 10)).S16(-i);
        }

        for (int i = 0; i < extraBearings; i++)
        {
            writer.S16(100 + i);
        }

        return writer.ToArray();
    }

    [TestMethod]
    [Requirement("FR-LYT-005")]
    public void Hmtx_ReadsRecordsAndRepeatsTheLastAdvanceForTheRest()
    {
        (TableDiagnostics diagnostics, CollectingDiagnosticsSink sink) = TableBytes.Context("hmtx");

        HmtxTable table = HmtxTable.Parse(Hmtx(3, 4), 3, 7, diagnostics)!;

        Assert.AreEqual(3, table.NumberOfMetrics);
        Assert.AreEqual(7, table.GlyphCount);
        Assert.AreEqual((ushort)500, table.GetAdvance(0));
        Assert.AreEqual((ushort)520, table.GetAdvance(2));
        Assert.AreEqual((short)-2, table.GetSideBearing(2));
        for (int glyph = 3; glyph < 7; glyph++)
        {
            Assert.AreEqual((ushort)520, table.GetAdvance(glyph), "Glyphs after the records repeat the last advance.");
            Assert.AreEqual((short)(100 + glyph - 3), table.GetSideBearing(glyph));
        }

        Assert.IsTrue(table.TryGetMetrics(5, out ushort advance, out short bearing));
        Assert.AreEqual(520, advance);
        Assert.AreEqual(102, bearing);
        Assert.AreEqual(0, TableBytes.Faults(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-005")]
    public void Hmtx_GlyphOutsideTheFont_HasNoMetrics()
    {
        (TableDiagnostics diagnostics, _) = TableBytes.Context("hmtx");
        HmtxTable table = HmtxTable.Parse(Hmtx(2, 0), 2, 2, diagnostics)!;

        Assert.AreEqual((ushort)0, table.GetAdvance(2));
        Assert.AreEqual((short)0, table.GetSideBearing(-1));
        Assert.IsFalse(table.TryGetMetrics(2, out ushort advance, out short bearing));
        Assert.AreEqual(0, advance);
        Assert.AreEqual(0, bearing);
    }

    [TestMethod]
    [Requirement("FR-LYT-005")]
    [Requirement("FR-LYT-024")]
    public void Hmtx_ShortTable_RepairsWithPS1202()
    {
        (TableDiagnostics diagnostics, CollectingDiagnosticsSink sink) = TableBytes.Context("hmtx");

        // The header lists 4 records but the table holds 2 and a half.
        HmtxTable table = HmtxTable.Parse(Hmtx(2, 0).Concat(new byte[] { 0x01, 0xF4 }).ToArray(), 4, 6, diagnostics)!;

        Assert.AreEqual(2, table.NumberOfMetrics);
        Assert.AreEqual((ushort)510, table.GetAdvance(5));
        Assert.AreEqual((short)0, table.GetSideBearing(5));
        Assert.AreEqual(1, TableBytes.Faults(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-024")]
    public void Hmtx_MissingTrailingBearings_GetZeroWithPS1202()
    {
        (TableDiagnostics diagnostics, CollectingDiagnosticsSink sink) = TableBytes.Context("hmtx");

        HmtxTable table = HmtxTable.Parse(Hmtx(2, 1), 2, 6, diagnostics)!;

        Assert.AreEqual((short)100, table.GetSideBearing(2));
        Assert.AreEqual((short)0, table.GetSideBearing(3));
        Assert.AreEqual((short)0, table.GetSideBearing(5));
        Assert.AreEqual(1, TableBytes.Faults(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-024")]
    public void Hmtx_MoreRecordsThanGlyphs_IsCutToTheGlyphCount()
    {
        (TableDiagnostics diagnostics, CollectingDiagnosticsSink sink) = TableBytes.Context("hmtx");

        HmtxTable table = HmtxTable.Parse(Hmtx(5, 0), 5, 3, diagnostics)!;

        Assert.AreEqual(3, table.NumberOfMetrics);
        Assert.AreEqual((ushort)520, table.GetAdvance(2));
        Assert.AreEqual(1, TableBytes.Faults(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-024")]
    public void Hmtx_ZeroRecordsOrNoData_IsIgnored()
    {
        (TableDiagnostics diagnostics, CollectingDiagnosticsSink sink) = TableBytes.Context("hmtx");

        Assert.IsNull(HmtxTable.Parse(Hmtx(2, 0), 0, 2, diagnostics));
        Assert.IsNull(HmtxTable.Parse(new byte[3], 2, 2, diagnostics));
        Assert.IsNull(HmtxTable.Parse(Hmtx(2, 0), 2, 0, diagnostics));

        Assert.IsGreaterThanOrEqualTo(3, TableBytes.Faults(sink));
    }

    // ---- maxp ----

    [TestMethod]
    [Requirement("FR-LYT-006")]
    public void Maxp_Version05_HasOnlyTheGlyphCount()
    {
        (TableDiagnostics diagnostics, CollectingDiagnosticsSink sink) = TableBytes.Context("maxp");

        var maxp = MaxpTable.Parse(TableBytes.Maxp05(1234), diagnostics);

        Assert.AreEqual(0x00005000u, maxp.Version);
        Assert.AreEqual(1234, maxp.GlyphCount);
        Assert.IsFalse(maxp.HasTrueTypeLimits);
        Assert.AreEqual((ushort)0, maxp.MaxPoints);
        Assert.AreEqual(0, TableBytes.Faults(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-006")]
    public void Maxp_Version10_ReadsEveryLimit()
    {
        (TableDiagnostics diagnostics, CollectingDiagnosticsSink sink) = TableBytes.Context("maxp");

        var maxp = MaxpTable.Parse(TableBytes.Maxp10(65535), diagnostics);

        Assert.AreEqual(65535, maxp.GlyphCount);
        Assert.IsTrue(maxp.HasTrueTypeLimits);
        Assert.AreEqual((ushort)100, maxp.MaxPoints);
        Assert.AreEqual((ushort)101, maxp.MaxContours);
        Assert.AreEqual((ushort)102, maxp.MaxCompositePoints);
        Assert.AreEqual((ushort)103, maxp.MaxCompositeContours);
        Assert.AreEqual((ushort)104, maxp.MaxZones);
        Assert.AreEqual((ushort)105, maxp.MaxTwilightPoints);
        Assert.AreEqual((ushort)106, maxp.MaxStorage);
        Assert.AreEqual((ushort)107, maxp.MaxFunctionDefs);
        Assert.AreEqual((ushort)108, maxp.MaxInstructionDefs);
        Assert.AreEqual((ushort)109, maxp.MaxStackElements);
        Assert.AreEqual((ushort)110, maxp.MaxSizeOfInstructions);
        Assert.AreEqual((ushort)111, maxp.MaxComponentElements);
        Assert.AreEqual((ushort)112, maxp.MaxComponentDepth);
        Assert.AreEqual(0, TableBytes.Faults(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-006")]
    [Requirement("FR-LYT-024")]
    public void Maxp_Version10CutShort_KeepsTheLimitsThatFitWithPS1202()
    {
        (TableDiagnostics diagnostics, CollectingDiagnosticsSink sink) = TableBytes.Context("maxp");

        var maxp = MaxpTable.Parse(TableBytes.Maxp10(40).AsSpan(0, 14), diagnostics);

        Assert.AreEqual(40, maxp.GlyphCount);
        Assert.IsFalse(maxp.HasTrueTypeLimits);
        Assert.AreEqual((ushort)100, maxp.MaxPoints);
        Assert.AreEqual((ushort)103, maxp.MaxCompositeContours);
        Assert.AreEqual((ushort)0, maxp.MaxZones);
        Assert.AreEqual(1, TableBytes.Faults(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-006")]
    public void Maxp_UnknownVersion_UsesTheGlyphCountWithPS1202()
    {
        (TableDiagnostics diagnostics, CollectingDiagnosticsSink sink) = TableBytes.Context("maxp");
        byte[] bytes = new FontTableWriter().U32(0x00020000).U16(77).ToArray();

        Assert.AreEqual(77, MaxpTable.Parse(bytes, diagnostics).GlyphCount);

        Assert.AreEqual(1, TableBytes.Faults(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-006")]
    public void Maxp_TooShortOrWithoutGlyphs_IsUnusable()
    {
        (TableDiagnostics diagnostics, CollectingDiagnosticsSink sink) = TableBytes.Context("maxp");
        byte[] noGlyphs = TableBytes.Maxp05(0);
        byte[] shortTable = TableBytes.Maxp05(4)[..5];

        (TableDiagnostics otherDiagnostics, CollectingDiagnosticsSink otherSink) = TableBytes.Context("maxp");

        Assert.ThrowsExactly<CorruptDocumentException>(() => MaxpTable.Parse(noGlyphs, diagnostics));
        Assert.ThrowsExactly<CorruptDocumentException>(() => MaxpTable.Parse(shortTable, otherDiagnostics));

        Assert.HasCount(1, SfntTestFonts.Of(sink, "PS1201"));
        Assert.HasCount(1, SfntTestFonts.Of(otherSink, "PS1201"));
    }

    // ---- OS/2 ----

    [TestMethod]
    [Requirement("FR-LYT-007")]
    public void Os2_Version0_ReadsTheCommonFieldsAndMetrics()
    {
        (TableDiagnostics diagnostics, CollectingDiagnosticsSink sink) = TableBytes.Context("OS/2");

        var os2 = Os2Table.Parse(TableBytes.Os2(0), 0, null, diagnostics);

        Assert.AreEqual(0, os2.Version);
        Assert.IsFalse(os2.IsSynthesized);
        Assert.AreEqual((short)555, os2.XAvgCharWidth);
        Assert.AreEqual(700, os2.WeightClass);
        Assert.AreEqual(3, os2.WidthClass);
        Assert.AreEqual((ushort)0x0104, os2.FsType);
        Assert.AreEqual((short)650, os2.SubscriptXSize);
        Assert.AreEqual((short)600, os2.SubscriptYSize);
        Assert.AreEqual((short)1, os2.SubscriptXOffset);
        Assert.AreEqual((short)-140, os2.SubscriptYOffset);
        Assert.AreEqual((short)651, os2.SuperscriptXSize);
        Assert.AreEqual((short)601, os2.SuperscriptYSize);
        Assert.AreEqual((short)2, os2.SuperscriptXOffset);
        Assert.AreEqual((short)480, os2.SuperscriptYOffset);
        Assert.AreEqual((short)50, os2.StrikeoutSize);
        Assert.AreEqual((short)520, os2.StrikeoutPosition);
        Assert.AreEqual((short)0x0305, os2.FamilyClass);
        CollectionAssert.AreEqual(new byte[] { 2, 11, 6, 4, 2, 3, 5, 4, 2, 4 }, os2.Panose.ToArray());
        Assert.AreEqual(SfntTestFonts.Tag("TEST"), os2.VendorId);
        Assert.AreEqual((ushort)0x00A1, os2.FsSelection);
        Assert.AreEqual((ushort)0x0020, os2.FirstCharIndex);
        Assert.AreEqual((ushort)0xFFFD, os2.LastCharIndex);
        Assert.IsTrue(os2.HasVerticalMetrics);
        Assert.AreEqual((short)1800, os2.TypoAscender);
        Assert.AreEqual((short)-400, os2.TypoDescender);
        Assert.AreEqual((short)80, os2.TypoLineGap);
        Assert.AreEqual(1900, os2.WinAscent);
        Assert.AreEqual(450, os2.WinDescent);
        Assert.IsFalse(os2.HasCodePageRanges);
        Assert.IsFalse(os2.HasHeights);
        Assert.IsFalse(os2.HasOpticalPointSizes);
        Assert.AreEqual((short)0, os2.XHeight);
        Assert.AreEqual(0, TableBytes.Faults(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-007")]
    public void Os2_FsSelectionBits_AreExposed()
    {
        (TableDiagnostics diagnostics, _) = TableBytes.Context("OS/2");

        var all = Os2Table.Parse(TableBytes.Os2(4, selection: 0x03E1), 0, null, diagnostics);
        var none = Os2Table.Parse(TableBytes.Os2(4, selection: 0), 0, null, diagnostics);

        Assert.IsTrue(all.IsItalic);
        Assert.IsTrue(all.IsBold);
        Assert.IsTrue(all.IsRegular);
        Assert.IsTrue(all.UseTypoMetrics);
        Assert.IsTrue(all.IsWws);
        Assert.IsTrue(all.IsOblique);
        Assert.IsFalse(none.IsItalic || none.IsBold || none.IsRegular || none.UseTypoMetrics || none.IsWws || none.IsOblique);
    }

    [TestMethod]
    [Requirement("FR-LYT-007")]
    public void Os2_Version1_AddsCodePageRanges()
    {
        (TableDiagnostics diagnostics, CollectingDiagnosticsSink sink) = TableBytes.Context("OS/2");

        var os2 = Os2Table.Parse(TableBytes.Os2(1), 0, null, diagnostics);

        Assert.IsTrue(os2.HasCodePageRanges);
        Assert.AreEqual(1u, os2.CodePageRange1);
        Assert.AreEqual(0x80000000u, os2.CodePageRange2);
        Assert.IsTrue(os2.HasCodePageRange(0));
        Assert.IsTrue(os2.HasCodePageRange(63));
        Assert.IsFalse(os2.HasCodePageRange(1));
        Assert.IsFalse(os2.HasCodePageRange(64));
        Assert.IsFalse(os2.HasHeights);
        Assert.AreEqual(0, TableBytes.Faults(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-007")]
    [DataRow(2)]
    [DataRow(3)]
    [DataRow(4)]
    public void Os2_Version2To4_AddsHeightsAndContext(int version)
    {
        (TableDiagnostics diagnostics, CollectingDiagnosticsSink sink) = TableBytes.Context("OS/2");

        var os2 = Os2Table.Parse(TableBytes.Os2(version), 0, null, diagnostics);

        Assert.IsTrue(os2.HasHeights);
        Assert.AreEqual((short)1000, os2.XHeight);
        Assert.AreEqual((short)1400, os2.CapHeight);
        Assert.AreEqual((ushort)0, os2.DefaultChar);
        Assert.AreEqual((ushort)0x20, os2.BreakChar);
        Assert.AreEqual((ushort)7, os2.MaxContext);
        Assert.IsFalse(os2.HasOpticalPointSizes);
        Assert.AreEqual(0, TableBytes.Faults(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-007")]
    public void Os2_Version5_AddsOpticalPointSizes()
    {
        (TableDiagnostics diagnostics, CollectingDiagnosticsSink sink) = TableBytes.Context("OS/2");

        var os2 = Os2Table.Parse(TableBytes.Os2(5), 0, null, diagnostics);

        Assert.IsTrue(os2.HasOpticalPointSizes);
        Assert.AreEqual((ushort)120, os2.LowerOpticalPointSize);
        Assert.AreEqual((ushort)1440, os2.UpperOpticalPointSize);
        Assert.AreEqual(5, os2.Version);
        Assert.AreEqual(0, TableBytes.Faults(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-007")]
    public void Os2_UnicodeRangeBits_AreTestedAcrossTheFourWords()
    {
        (TableDiagnostics diagnostics, _) = TableBytes.Context("OS/2");

        var os2 = Os2Table.Parse(TableBytes.Os2(4), 0, null, diagnostics);

        Assert.IsTrue(os2.HasUnicodeRange(0));
        Assert.IsTrue(os2.HasUnicodeRange(31));
        Assert.IsTrue(os2.HasUnicodeRange(33));
        Assert.IsTrue(os2.HasUnicodeRange(66));
        Assert.IsTrue(os2.HasUnicodeRange(96 + 3));
        Assert.IsTrue(os2.HasUnicodeRange(127));
        Assert.IsFalse(os2.HasUnicodeRange(1));
        Assert.IsFalse(os2.HasUnicodeRange(128));
        Assert.IsFalse(os2.HasUnicodeRange(-1));
    }

    [TestMethod]
    [Requirement("FR-LYT-007")]
    public void Os2_Version0Of68Bytes_TakesTheMetricsFromHhea()
    {
        (TableDiagnostics diagnostics, CollectingDiagnosticsSink sink) = TableBytes.Context("OS/2");
        (TableDiagnostics hheaDiagnostics, _) = TableBytes.Context("hhea");
        HheaTable hhea = HheaTable.Parse(TableBytes.Hhea(ascender: 1700, descender: -300, lineGap: 55), hheaDiagnostics)!;

        var os2 = Os2Table.Parse(TableBytes.Os2(0, length: 68), 0, hhea, diagnostics);

        Assert.IsFalse(os2.IsSynthesized);
        Assert.IsFalse(os2.HasVerticalMetrics);
        Assert.AreEqual((short)1700, os2.TypoAscender);
        Assert.AreEqual((short)-300, os2.TypoDescender);
        Assert.AreEqual((short)55, os2.TypoLineGap);
        Assert.AreEqual(1700, os2.WinAscent);
        Assert.AreEqual(300, os2.WinDescent);
        Assert.AreEqual(0, TableBytes.Faults(sink), "The Apple version 0 layout is not a fault.");
    }

    [TestMethod]
    [Requirement("FR-LYT-007")]
    [Requirement("FR-LYT-024")]
    public void Os2_CutShortForItsVersion_ReadsWhatFitsWithPS1202()
    {
        (TableDiagnostics diagnostics, CollectingDiagnosticsSink sink) = TableBytes.Context("OS/2");

        // Version 4 whose table ends after the code page ranges.
        var os2 = Os2Table.Parse(TableBytes.Os2(4, length: 86), 0, null, diagnostics);

        Assert.AreEqual(4, os2.Version);
        Assert.IsTrue(os2.HasCodePageRanges);
        Assert.IsFalse(os2.HasHeights);
        Assert.AreEqual((short)0, os2.CapHeight);
        Assert.AreEqual(1, TableBytes.Faults(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-007")]
    public void Os2_VersionAbove5_IsReadAsVersion5()
    {
        (TableDiagnostics diagnostics, CollectingDiagnosticsSink sink) = TableBytes.Context("OS/2");

        var os2 = Os2Table.Parse(TableBytes.Os2(6), 0, null, diagnostics);

        Assert.AreEqual(6, os2.Version);
        Assert.IsTrue(os2.HasOpticalPointSizes);
        Assert.AreEqual((ushort)1440, os2.UpperOpticalPointSize);
        Assert.AreEqual(0, TableBytes.Faults(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-007")]
    [Requirement("FR-LYT-024")]
    [DataRow(0, 400)]
    [DataRow(1, 100)]
    [DataRow(7, 700)]
    [DataRow(9, 900)]
    [DataRow(10, 10)]
    [DataRow(1000, 1000)]
    [DataRow(1001, 1000)]
    [DataRow(65535, 1000)]
    public void Os2_WeightClass_IsRepaired(int weight, int expected)
    {
        (TableDiagnostics diagnostics, CollectingDiagnosticsSink sink) = TableBytes.Context("OS/2");

        var os2 = Os2Table.Parse(TableBytes.Os2(3, weight: weight), 0, null, diagnostics);

        Assert.AreEqual(expected, os2.WeightClass);
        Assert.AreEqual(expected == weight ? 0 : 1, TableBytes.Faults(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-007")]
    [DataRow(0, 5, 1)]
    [DataRow(1, 1, 0)]
    [DataRow(9, 9, 0)]
    [DataRow(10, 5, 1)]
    public void Os2_WidthClass_IsRepaired(int width, int expected, int faults)
    {
        (TableDiagnostics diagnostics, CollectingDiagnosticsSink sink) = TableBytes.Context("OS/2");

        var os2 = Os2Table.Parse(TableBytes.Os2(3, width: width), 0, null, diagnostics);

        Assert.AreEqual(expected, os2.WidthClass);
        Assert.AreEqual(faults, TableBytes.Faults(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-007")]
    [DataRow(false, false, 400, (ushort)0x0040)]
    [DataRow(true, false, 700, (ushort)0x0020)]
    [DataRow(false, true, 400, (ushort)0x0001)]
    [DataRow(true, true, 700, (ushort)0x0021)]
    public void Os2_CreateDefault_DerivesStyleAndMetricsFromHeadAndHhea(bool bold, bool italic, int weight, ushort selection)
    {
        (TableDiagnostics hheaDiagnostics, _) = TableBytes.Context("hhea");
        HheaTable hhea = HheaTable.Parse(TableBytes.Hhea(ascender: 1900, descender: -500, lineGap: 90), hheaDiagnostics)!;
        ushort macStyle = (ushort)((bold ? 1 : 0) | (italic ? 2 : 0));

        var os2 = Os2Table.CreateDefault(macStyle, hhea);

        Assert.IsTrue(os2.IsSynthesized);
        Assert.AreEqual(weight, os2.WeightClass);
        Assert.AreEqual(5, os2.WidthClass);
        Assert.AreEqual((ushort)0, os2.FsType);
        Assert.AreEqual(selection, os2.FsSelection);
        Assert.AreEqual((short)1900, os2.TypoAscender);
        Assert.AreEqual((short)-500, os2.TypoDescender);
        Assert.AreEqual((short)90, os2.TypoLineGap);
        Assert.AreEqual(1900, os2.WinAscent);
        Assert.AreEqual(500, os2.WinDescent);
        Assert.IsFalse(os2.HasHeights);
        Assert.AreEqual((short)0, os2.StrikeoutPosition);
        Assert.AreEqual(10, os2.Panose.Length);
    }

    [TestMethod]
    [Requirement("FR-LYT-007")]
    public void Os2_CreateDefault_WithoutHhea_HasZeroMetrics()
    {
        var os2 = Os2Table.CreateDefault(0, null);

        Assert.IsFalse(os2.HasVerticalMetrics);
        Assert.AreEqual((short)0, os2.TypoAscender);
        Assert.AreEqual(0, os2.WinAscent);
        Assert.AreEqual(0, os2.WinDescent);
    }

    [TestMethod]
    [Requirement("FR-LYT-007")]
    [Requirement("FR-LYT-024")]
    public void Os2_ShorterThanTheCommonFields_FallsBackToTheDefaultsWithPS1202()
    {
        (TableDiagnostics diagnostics, CollectingDiagnosticsSink sink) = TableBytes.Context("OS/2");

        var os2 = Os2Table.Parse(TableBytes.Os2(4).AsSpan(0, 67), 0x0001, null, diagnostics);

        Assert.IsTrue(os2.IsSynthesized);
        Assert.AreEqual(700, os2.WeightClass);
        Assert.AreEqual(1, TableBytes.Faults(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-007")]
    public void Os2_Load_ReadsTheTableOrTheDefaultsOfAFontWithoutOne()
    {
        (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = SfntTestFonts.NewReporter();
        byte[] with = SfntTestFonts.Font(SfntTestFonts.TrueType, [("OS/2", TableBytes.Os2(3)), ("head", TableBytes.Head()), ("hhea", TableBytes.Hhea())]);
        byte[] without = SfntTestFonts.Font(SfntTestFonts.TrueType, [("head", TableBytes.Head(macStyle: 1)), ("hhea", TableBytes.Hhea(ascender: 1234))]);

        var directory = SfntDirectory.Open(TableSource.FromMemory(with, reporter, "a.ttf"), 0, reporter);
        var missing = SfntDirectory.Open(TableSource.FromMemory(without, reporter, "b.ttf"), 0, reporter);
        var real = Os2Table.Load(directory, reporter, HeadTable.Load(directory, reporter)!, HheaTable.Load(directory, reporter));
        var defaults = Os2Table.Load(missing, reporter, HeadTable.Load(missing, reporter)!, HheaTable.Load(missing, reporter));

        Assert.AreEqual(700, real.WeightClass);
        Assert.IsFalse(real.IsSynthesized);
        Assert.IsTrue(defaults.IsSynthesized);
        Assert.AreEqual(700, defaults.WeightClass);
        Assert.AreEqual((short)1234, defaults.TypoAscender);
        Assert.AreEqual(0, sink.Diagnostics.Count);
    }

    // ---- post ----

    [TestMethod]
    [Requirement("FR-LYT-009")]
    public void Post_Version3_HasMetricsAndNoNames()
    {
        (TableDiagnostics diagnostics, CollectingDiagnosticsSink sink) = TableBytes.Context("post");

        PostTable post = PostTable.Parse(TableBytes.PostHeader(0x00030000, fixedPitch: 1).ToArray(), diagnostics)!;

        Assert.AreEqual(0x00030000u, post.Version);
        Assert.AreEqual(-688128, post.ItalicAngleFixed);
        Assert.AreEqual(-10.5, post.ItalicAngle);
        Assert.AreEqual((short)-150, post.UnderlinePosition);
        Assert.AreEqual((short)75, post.UnderlineThickness);
        Assert.IsTrue(post.IsFixedPitch);
        Assert.IsFalse(post.HasGlyphNames);
        Assert.IsFalse(post.TryGetGlyphName(0, out string? name));
        Assert.IsNull(name);
        Assert.IsFalse(post.TryGetGlyphId(".notdef", out _));
        Assert.AreEqual(0, TableBytes.Faults(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-009")]
    public void Post_Version1_NamesTheStandardGlyphs()
    {
        (TableDiagnostics diagnostics, CollectingDiagnosticsSink sink) = TableBytes.Context("post");

        PostTable post = PostTable.Parse(TableBytes.PostHeader(0x00010000, italicAngle: 0).ToArray(), diagnostics)!;

        Assert.IsTrue(post.HasGlyphNames);
        Assert.AreEqual(258, post.GlyphNameCount);
        Assert.IsTrue(post.TryGetGlyphName(0, out string? notdef));
        Assert.AreEqual(".notdef", notdef);
        Assert.IsTrue(post.TryGetGlyphName(36, out string? a));
        Assert.AreEqual("A", a);
        Assert.IsFalse(post.TryGetGlyphName(258, out _));
        Assert.IsTrue(post.TryGetGlyphId("space", out ushort space));
        Assert.AreEqual(3, space);
        Assert.IsFalse(post.TryGetGlyphId("nosuchglyph", out _));
        Assert.AreEqual(0, post.ItalicAngle);
        Assert.AreEqual(0, TableBytes.Faults(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-009")]
    public void Post_Version2_MixesStandardAndCustomNames()
    {
        (TableDiagnostics diagnostics, CollectingDiagnosticsSink sink) = TableBytes.Context("post");
        byte[] bytes = TableBytes.PostHeader(0x00020000)
            .U16(5).U16(0).U16(36).U16(258).U16(259).U16(258)
            .Bytes(TableBytes.Pascal("f_f"))
            .Bytes(TableBytes.Pascal("uni0627.fina"))
            .ToArray();

        PostTable post = PostTable.Parse(bytes, diagnostics)!;

        Assert.AreEqual(5, post.GlyphNameCount);
        string?[] names = new string?[6];
        for (int i = 0; i < 6; i++)
        {
            post.TryGetGlyphName(i, out names[i]);
        }

        CollectionAssert.AreEqual(new[] { ".notdef", "A", "f_f", "uni0627.fina", "f_f", null }, names);
        Assert.IsTrue(post.TryGetGlyphId("f_f", out ushort id));
        Assert.AreEqual(2, id, "A name used twice maps to the lowest glyph.");
        Assert.IsTrue(post.TryGetGlyphId("uni0627.fina", out id));
        Assert.AreEqual(3, id);
        Assert.IsTrue(post.TryGetGlyphId("A", out id));
        Assert.AreEqual(1, id);
        Assert.AreEqual(0, TableBytes.Faults(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-009")]
    public void Post_Version25_UsesOffsetsIntoTheStandardOrdering()
    {
        (TableDiagnostics diagnostics, CollectingDiagnosticsSink sink) = TableBytes.Context("post");
        byte[] bytes = TableBytes.PostHeader(0x00025000).U16(4).U8(0).U8(35).U8(unchecked((byte)-1)).U8(unchecked((byte)-100)).ToArray();

        PostTable post = PostTable.Parse(bytes, diagnostics)!;

        Assert.IsTrue(post.TryGetGlyphName(0, out string? first));
        Assert.AreEqual(".notdef", first);
        Assert.IsTrue(post.TryGetGlyphName(1, out string? second));
        Assert.AreEqual("A", second);
        Assert.IsTrue(post.TryGetGlyphName(2, out string? third));
        Assert.AreEqual(".null", third, "Glyph 2 with offset -1 is standard glyph 1.");
        Assert.IsFalse(post.TryGetGlyphName(3, out _), "An offset that leaves the standard ordering gives no name.");
        Assert.AreEqual(0, TableBytes.Faults(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-009")]
    [Requirement("FR-LYT-024")]
    public void Post_Version2_CutOffNames_LeaveGlyphsWithoutAName()
    {
        (TableDiagnostics diagnostics, CollectingDiagnosticsSink sink) = TableBytes.Context("post");

        // Glyph 1 refers to a second string that does not exist, and the first string is complete.
        byte[] bytes = TableBytes.PostHeader(0x00020000).U16(3).U16(258).U16(259).U16(36).Bytes(TableBytes.Pascal("one")).ToArray();
        PostTable post = PostTable.Parse(bytes, diagnostics)!;

        Assert.IsTrue(post.TryGetGlyphName(0, out string? first));
        Assert.AreEqual("one", first);
        Assert.IsFalse(post.TryGetGlyphName(1, out _));
        Assert.IsTrue(post.TryGetGlyphName(2, out string? third));
        Assert.AreEqual("A", third);
        Assert.AreEqual(1, TableBytes.Faults(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-024")]
    public void Post_Version2_StringCutInTheMiddle_EndsTheList()
    {
        (TableDiagnostics diagnostics, CollectingDiagnosticsSink sink) = TableBytes.Context("post");
        byte[] bytes = TableBytes.PostHeader(0x00020000).U16(2).U16(258).U16(259).Bytes(TableBytes.Pascal("abc")).U8(9).U8(65).ToArray();

        PostTable post = PostTable.Parse(bytes, diagnostics)!;

        Assert.IsTrue(post.TryGetGlyphName(0, out _));
        Assert.IsFalse(post.TryGetGlyphName(1, out _));
        Assert.AreEqual(1, TableBytes.Faults(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-024")]
    public void Post_Version2_MoreGlyphsThanIndexesFit_CutsTheCount()
    {
        (TableDiagnostics diagnostics, CollectingDiagnosticsSink sink) = TableBytes.Context("post");
        byte[] bytes = TableBytes.PostHeader(0x00020000).U16(60000).U16(3).U16(36).ToArray();

        PostTable post = PostTable.Parse(bytes, diagnostics)!;

        Assert.AreEqual(2, post.GlyphNameCount);
        Assert.IsTrue(post.TryGetGlyphName(1, out string? name));
        Assert.AreEqual("A", name);
        Assert.AreEqual(1, TableBytes.Faults(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-024")]
    public void Post_Version2WithoutTheGlyphCount_AndUnknownVersions_HaveNoNames()
    {
        (TableDiagnostics diagnostics, CollectingDiagnosticsSink sink) = TableBytes.Context("post");

        PostTable cut = PostTable.Parse(TableBytes.PostHeader(0x00020000).ToArray(), diagnostics)!;
        PostTable cut25 = PostTable.Parse(TableBytes.PostHeader(0x00025000).U8(0).ToArray(), diagnostics)!;
        PostTable unknown = PostTable.Parse(TableBytes.PostHeader(0x00040000).U16(1).U16(5).ToArray(), diagnostics)!;

        Assert.AreEqual(0, cut.GlyphNameCount);
        Assert.AreEqual(0, cut25.GlyphNameCount);
        Assert.IsFalse(unknown.HasGlyphNames);
        Assert.AreEqual(3, TableBytes.Faults(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-024")]
    public void Post_ShorterThanTheHeader_IsIgnored()
    {
        (TableDiagnostics diagnostics, CollectingDiagnosticsSink sink) = TableBytes.Context("post");

        Assert.IsNull(PostTable.Parse(TableBytes.PostHeader(0x00030000).ToArray().AsMemory(0, 31), diagnostics));

        Assert.AreEqual(1, TableBytes.Faults(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-009")]
    public void Post_StandardNames_AreTheMacintoshOrdering()
    {
        Assert.AreEqual(258, PostTable.StandardNameCount);
        Assert.AreEqual(".notdef", PostTable.GetStandardName(0));
        Assert.AreEqual(".null", PostTable.GetStandardName(1));
        Assert.AreEqual("nonmarkingreturn", PostTable.GetStandardName(2));
        Assert.AreEqual("space", PostTable.GetStandardName(3));
        Assert.AreEqual("zero", PostTable.GetStandardName(19));
        Assert.AreEqual("A", PostTable.GetStandardName(36));
        Assert.AreEqual("Z", PostTable.GetStandardName(61));
        Assert.AreEqual("a", PostTable.GetStandardName(68));
        Assert.AreEqual("z", PostTable.GetStandardName(93));
        Assert.AreEqual("asciitilde", PostTable.GetStandardName(97));
        Assert.AreEqual("Adieresis", PostTable.GetStandardName(98));
        Assert.AreEqual("udieresis", PostTable.GetStandardName(129));
        Assert.AreEqual("trademark", PostTable.GetStandardName(140));
        Assert.AreEqual("Omega", PostTable.GetStandardName(159));
        Assert.AreEqual("nonbreakingspace", PostTable.GetStandardName(172));
        Assert.AreEqual("apple", PostTable.GetStandardName(210));
        Assert.AreEqual("caron", PostTable.GetStandardName(225));
        Assert.AreEqual("zcaron", PostTable.GetStandardName(231));
        Assert.AreEqual("minus", PostTable.GetStandardName(239));
        Assert.AreEqual("dcroat", PostTable.GetStandardName(257));
        Assert.IsNull(PostTable.GetStandardName(258));
        Assert.IsNull(PostTable.GetStandardName(-1));
    }

    [TestMethod]
    [Requirement("FR-LYT-009")]
    public void Post_Load_ReadsTheTableOfAFace()
    {
        (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = SfntTestFonts.NewReporter();
        byte[] font = SfntTestFonts.Font(SfntTestFonts.TrueType, [("post", TableBytes.PostHeader(0x00030000).ToArray())]);
        var directory = SfntDirectory.Open(TableSource.FromMemory(font, reporter, "p.ttf"), 0, reporter);

        Assert.AreEqual((short)-150, PostTable.Load(directory, reporter)!.UnderlinePosition);
        Assert.AreEqual(0, sink.Diagnostics.Count);
    }
}
