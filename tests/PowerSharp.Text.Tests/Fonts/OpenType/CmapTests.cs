// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;
using PowerSharp.Text.Fonts.OpenType;
using PowerSharp.Text.Fonts.OpenType.Tables;

namespace PowerSharp.Text.Tests.Fonts.OpenType;

/// <summary>The <c>cmap</c> table: formats 0, 4, 6, 10, 12, 13 and 14, the subtable preference order and symbol fonts (T12.01.03, FR-LYT-010, FR-LYT-011, FR-LYT-024, chapter 12 section 6.1.2).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class CmapTests
{
    private const int Glyphs = 1000;

    private static readonly (uint Start, int Additional)[] s_noDefaults = [];
    private static readonly (uint CodePoint, int Glyph)[] s_noMappings = [];

    private static CmapSubtable? Subtable(byte[] bytes, out CollectingDiagnosticsSink sink, int glyphCount = Glyphs)
    {
        (TableDiagnostics diagnostics, sink) = TableBytes.Context("cmap");
        return CmapSubtable.Parse(bytes, 0, glyphCount, diagnostics);
    }

    private static CmapTable Table(byte[] bytes, out CollectingDiagnosticsSink sink, int glyphCount = Glyphs)
    {
        (TableDiagnostics diagnostics, sink) = TableBytes.Context("cmap");
        return CmapTable.Parse(bytes, glyphCount, diagnostics);
    }

    private static int Glyph(CmapSubtable subtable, uint code)
    {
        return subtable.TryGetGlyph(code, out ushort glyph) ? glyph : -1;
    }

    private static int Glyph(CmapTable table, int codePoint)
    {
        return table.TryGetGlyph(codePoint, out ushort glyph) ? glyph : -1;
    }

    private static byte[] Single(int glyph, int code = 0x41)
    {
        return TableBytes.CmapFormat6(code, glyph);
    }

    // ---- format 0 ----

    [TestMethod]
    [Requirement("FR-LYT-010")]
    public void Format0_MapsBytes()
    {
        CmapSubtable subtable = Subtable(TableBytes.CmapFormat0(new Dictionary<int, int> { [0x41] = 5, [0xFF] = 7, [0x00] = 2 }), out CollectingDiagnosticsSink sink)!;

        Assert.AreEqual(0, subtable.Format);
        Assert.AreEqual(5, Glyph(subtable, 0x41));
        Assert.AreEqual(7, Glyph(subtable, 0xFF));
        Assert.AreEqual(2, Glyph(subtable, 0));
        Assert.AreEqual(-1, Glyph(subtable, 0x42), "Glyph 0 is not a mapping.");
        Assert.AreEqual(-1, Glyph(subtable, 0x100));
        Assert.AreEqual(0, TableBytes.Faults(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-024")]
    public void Format0_TooShort_IsSkipped()
    {
        byte[] bytes = TableBytes.CmapFormat0(new Dictionary<int, int>())[..261];

        Assert.IsNull(Subtable(bytes, out CollectingDiagnosticsSink sink));

        Assert.AreEqual(1, TableBytes.Faults(sink));
    }

    // ---- format 4 ----

    private static readonly TableBytes.Segment[] s_format4Segments =
    [
        new(0x20, 0x7E, 3 - 0x20),
        new(0xA0, 0xA2, 0, [50, 0, 52]),
        new(0x4E00, 0x4E02, 100, [10, 0, 12]),
        new(0xFF00, 0xFF02, 0x0200),
        new(0xFFFF, 0xFFFF, 1),
    ];

    [TestMethod]
    [Requirement("FR-LYT-010")]
    public void Format4_MapsDeltaSegmentsAndGlyphArrays()
    {
        CmapSubtable subtable = Subtable(TableBytes.CmapFormat4(s_format4Segments), out CollectingDiagnosticsSink sink)!;

        Assert.AreEqual(4, subtable.Format);
        Assert.AreEqual(3, Glyph(subtable, 0x20));
        Assert.AreEqual(0x41 - 0x20 + 3, Glyph(subtable, 0x41));
        Assert.AreEqual(0x7E - 0x20 + 3, Glyph(subtable, 0x7E));
        Assert.AreEqual(-1, Glyph(subtable, 0x1F));
        Assert.AreEqual(-1, Glyph(subtable, 0x7F));
        Assert.AreEqual(50, Glyph(subtable, 0xA0));
        Assert.AreEqual(-1, Glyph(subtable, 0xA1), "A glyph array entry of 0 stays unmapped; the delta is not added.");
        Assert.AreEqual(52, Glyph(subtable, 0xA2));
        Assert.AreEqual(110, Glyph(subtable, 0x4E00));
        Assert.AreEqual(-1, Glyph(subtable, 0x4E01));
        Assert.AreEqual(112, Glyph(subtable, 0x4E02));
        Assert.AreEqual(-1, Glyph(subtable, 0x4E03));
        Assert.AreEqual(0x0100 + 2, Glyph(subtable, 0xFF02), "The delta wraps around at 65,536.");
        Assert.AreEqual(-1, Glyph(subtable, 0xFFFF), "The terminating segment maps to glyph 0.");
        Assert.AreEqual(-1, Glyph(subtable, 0x10000));
        Assert.AreEqual(-1, Glyph(subtable, 0x1F600));
        Assert.AreEqual(0, TableBytes.Faults(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-010")]
    public void Format4_GlyphAtOrAboveTheGlyphCount_IsNotMapped()
    {
        CmapSubtable subtable = Subtable(TableBytes.CmapFormat4([new(0x20, 0x7E, 900)]), out _, glyphCount: 1000)!;

        Assert.AreEqual(0x20 + 900, Glyph(subtable, 0x20));
        Assert.AreEqual(999, Glyph(subtable, 0x63));
        Assert.AreEqual(-1, Glyph(subtable, 0x64));
        Assert.AreEqual(-1, Glyph(subtable, 0x7E));
    }

    [TestMethod]
    [Requirement("FR-LYT-024")]
    public void Format4_UnorderedAndReversedSegments_AreSkippedWithOnePS1202()
    {
        TableBytes.Segment[] segments =
        [
            new(0x20, 0x30, 0),
            new(0x10, 0x18, 0),
            new(0x50, 0x40, 0),
            new(0x28, 0x35, 0),
            new(0x60, 0x70, 0),
            new(0xFFFF, 0xFFFF, 1),
        ];

        CmapSubtable subtable = Subtable(TableBytes.CmapFormat4(segments), out CollectingDiagnosticsSink sink)!;

        Assert.AreEqual(0x25, Glyph(subtable, 0x25));
        Assert.AreEqual(-1, Glyph(subtable, 0x12), "A segment that starts before the end of the previous one is skipped.");
        Assert.AreEqual(-1, Glyph(subtable, 0x45), "A reversed segment is skipped.");
        Assert.AreEqual(-1, Glyph(subtable, 0x33), "An overlapping segment is skipped.");
        Assert.AreEqual(0x65, Glyph(subtable, 0x65));
        Assert.AreEqual(1, TableBytes.Faults(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-024")]
    public void Format4_GlyphArrayOutsideTheSubtable_SkipsOnlyThatSegment()
    {
        byte[] bytes = TableBytes.CmapFormat4(s_format4Segments);
        int offsetsAt = 16 + (6 * s_format4Segments.Length);

        // Segment 1: an idRangeOffset beyond the end of the subtable; segment 2: an odd one.
        bytes[offsetsAt + 2] = 0xFF;
        bytes[offsetsAt + 3] = 0xF0;
        bytes[offsetsAt + 5] |= 1;
        CmapSubtable subtable = Subtable(bytes, out CollectingDiagnosticsSink sink)!;

        Assert.AreEqual(-1, Glyph(subtable, 0xA0));
        Assert.AreEqual(-1, Glyph(subtable, 0x4E00));
        Assert.AreEqual(0x41 - 0x20 + 3, Glyph(subtable, 0x41), "The other segments still work.");
        Assert.AreEqual(0x0100, Glyph(subtable, 0xFF00));
        Assert.AreEqual(1, TableBytes.Faults(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-024")]
    public void Format4_GlyphArrayCutOffInTheMiddle_MapsWhatFits()
    {
        byte[] bytes = TableBytes.CmapFormat4([new(0x41, 0x44, 0, [5, 6, 7, 8])]);
        byte[] cut = bytes[..^4];
        cut[2] = 0;
        cut[3] = (byte)cut.Length;

        CmapSubtable subtable = Subtable(cut, out _)!;

        Assert.AreEqual(5, Glyph(subtable, 0x41));
        Assert.AreEqual(6, Glyph(subtable, 0x42));
        Assert.AreEqual(-1, Glyph(subtable, 0x43), "The glyph array is cut off.");
        Assert.AreEqual(-1, Glyph(subtable, 0x44));
    }

    [TestMethod]
    [Requirement("FR-LYT-024")]
    public void Format4_WrongLengthField_IsRepairedByReadingToTheEndOfTheTable()
    {
        CmapSubtable small = Subtable(TableBytes.CmapFormat4(s_format4Segments, declaredLength: 20), out CollectingDiagnosticsSink smallSink)!;
        CmapSubtable zero = Subtable(TableBytes.CmapFormat4(s_format4Segments, declaredLength: 0), out _)!;
        CmapSubtable huge = Subtable(TableBytes.CmapFormat4(s_format4Segments, declaredLength: 65535), out CollectingDiagnosticsSink hugeSink)!;

        Assert.AreEqual(50, Glyph(small, 0xA0));
        Assert.AreEqual(50, Glyph(zero, 0xA0));
        Assert.AreEqual(50, Glyph(huge, 0xA0));
        Assert.AreEqual(1, TableBytes.Faults(smallSink));
        Assert.AreEqual(1, TableBytes.Faults(hugeSink));
    }

    [TestMethod]
    [Requirement("FR-LYT-024")]
    public void Format4_BrokenHeader_IsSkipped()
    {
        byte[] noSegments = TableBytes.CmapFormat4(s_format4Segments, segCountX2Override: 0);
        byte[] oddCount = TableBytes.CmapFormat4(s_format4Segments, segCountX2Override: 9);
        byte[] tooMany = TableBytes.CmapFormat4(s_format4Segments, segCountX2Override: 2000);
        byte[] cut = TableBytes.CmapFormat4(s_format4Segments)[..15];

        foreach (byte[] bytes in new[] { noSegments, oddCount, tooMany, cut })
        {
            Assert.IsNull(Subtable(bytes, out CollectingDiagnosticsSink sink));
            Assert.AreEqual(1, TableBytes.Faults(sink));
        }
    }

    [TestMethod]
    [Requirement("FR-LYT-010")]
    public void Format4_ManySegments_AreFoundByBinarySearch()
    {
        var segments = new List<TableBytes.Segment>();
        for (int i = 0; i < 8000; i++)
        {
            segments.Add(new TableBytes.Segment(i * 8, (i * 8) + 5, 1));
        }

        CmapSubtable subtable = Subtable(TableBytes.CmapFormat4(segments), out CollectingDiagnosticsSink sink, glyphCount: 65535)!;

        for (int i = 0; i < 8000; i++)
        {
            Assert.AreEqual((i * 8) + 1, Glyph(subtable, (uint)(i * 8)));
            Assert.AreEqual((i * 8) + 6, Glyph(subtable, (uint)((i * 8) + 5)));
            Assert.AreEqual(-1, Glyph(subtable, (uint)((i * 8) + 6)));
            Assert.AreEqual(-1, Glyph(subtable, (uint)((i * 8) + 7)));
        }

        Assert.AreEqual(0, TableBytes.Faults(sink));
    }

    // ---- format 6 and 10 ----

    [TestMethod]
    [Requirement("FR-LYT-010")]
    public void Format6_MapsADenseRange()
    {
        CmapSubtable subtable = Subtable(TableBytes.CmapFormat6(0x41, 7, 0, 9), out CollectingDiagnosticsSink sink)!;

        Assert.AreEqual(6, subtable.Format);
        Assert.AreEqual(-1, Glyph(subtable, 0x40));
        Assert.AreEqual(7, Glyph(subtable, 0x41));
        Assert.AreEqual(-1, Glyph(subtable, 0x42));
        Assert.AreEqual(9, Glyph(subtable, 0x43));
        Assert.AreEqual(-1, Glyph(subtable, 0x44));
        Assert.AreEqual(-1, Glyph(subtable, 0x10041));
        Assert.AreEqual(0, TableBytes.Faults(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-024")]
    public void Format6_CountThatDoesNotFit_KeepsTheEntriesThatFit()
    {
        byte[] bytes = TableBytes.CmapFormat6(0x41, 7, 8, 9);
        bytes[8] = 0;
        bytes[9] = 50;

        CmapSubtable subtable = Subtable(bytes, out CollectingDiagnosticsSink sink)!;

        Assert.AreEqual(9, Glyph(subtable, 0x43));
        Assert.AreEqual(-1, Glyph(subtable, 0x44));
        Assert.AreEqual(1, TableBytes.Faults(sink));
        Assert.IsNull(Subtable(bytes[..9], out CollectingDiagnosticsSink cutSink));
        Assert.AreEqual(1, TableBytes.Faults(cutSink));
    }

    [TestMethod]
    [Requirement("FR-LYT-010")]
    public void Format10_MapsA32BitRange()
    {
        CmapSubtable subtable = Subtable(TableBytes.CmapFormat10(0x1F600, 3, 4), out CollectingDiagnosticsSink sink)!;

        Assert.AreEqual(10, subtable.Format);
        Assert.AreEqual(3, Glyph(subtable, 0x1F600));
        Assert.AreEqual(4, Glyph(subtable, 0x1F601));
        Assert.AreEqual(-1, Glyph(subtable, 0x1F602));
        Assert.AreEqual(-1, Glyph(subtable, 0x1F5FF));
        Assert.AreEqual(-1, Glyph(subtable, 0xFFFFFFFF));
        Assert.AreEqual(0, TableBytes.Faults(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-024")]
    public void Format10_CountThatDoesNotFit_AndCutHeader()
    {
        byte[] bytes = TableBytes.CmapFormat10(0x100, 1, 2);
        bytes[16] = 0xFF;
        bytes[17] = 0xFF;
        bytes[18] = 0xFF;
        bytes[19] = 0xFF;

        CmapSubtable subtable = Subtable(bytes, out CollectingDiagnosticsSink sink)!;

        Assert.AreEqual(2, Glyph(subtable, 0x101));
        Assert.AreEqual(-1, Glyph(subtable, 0x102));
        Assert.AreEqual(1, TableBytes.Faults(sink));
        Assert.IsNull(Subtable(bytes[..19], out _));
    }

    // ---- formats 12 and 13 ----

    [TestMethod]
    [Requirement("FR-LYT-010")]
    public void Format12_MapsGroupsWithConsecutiveGlyphs()
    {
        (uint, uint, uint)[] groups = [(0x20, 0x7E, 3), (0x4E00, 0x9FFF, 500), (0x1F600, 0x1F64F, 900)];

        CmapSubtable subtable = Subtable(TableBytes.CmapFormat12(12, groups), out CollectingDiagnosticsSink sink, glyphCount: 30000)!;

        Assert.AreEqual(12, subtable.Format);
        Assert.AreEqual(3, Glyph(subtable, 0x20));
        Assert.AreEqual(3 + 0x7E - 0x20, Glyph(subtable, 0x7E));
        Assert.AreEqual(-1, Glyph(subtable, 0x7F));
        Assert.AreEqual(-1, Glyph(subtable, 0x1F));
        Assert.AreEqual(500, Glyph(subtable, 0x4E00));
        Assert.AreEqual(500 + 0x51FF, Glyph(subtable, 0x9FFF));
        Assert.AreEqual(-1, Glyph(subtable, 0xA000));
        Assert.AreEqual(900 + 0x4F, Glyph(subtable, 0x1F64F));
        Assert.AreEqual(-1, Glyph(subtable, 0x1F650));
        Assert.AreEqual(-1, Glyph(subtable, 0x110000));
        Assert.AreEqual(-1, Glyph(subtable, uint.MaxValue));
        Assert.AreEqual(0, TableBytes.Faults(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-010")]
    public void Format13_MapsEveryCodeOfAGroupToOneGlyph()
    {
        (uint, uint, uint)[] groups = [(0x3400, 0x4DBF, 77), (0x20000, 0x2A6DF, 78)];

        CmapSubtable subtable = Subtable(TableBytes.CmapFormat12(13, groups), out CollectingDiagnosticsSink sink)!;

        Assert.AreEqual(13, subtable.Format);
        Assert.AreEqual(77, Glyph(subtable, 0x3400));
        Assert.AreEqual(77, Glyph(subtable, 0x4000));
        Assert.AreEqual(77, Glyph(subtable, 0x4DBF));
        Assert.AreEqual(-1, Glyph(subtable, 0x4DC0));
        Assert.AreEqual(78, Glyph(subtable, 0x2A000));
        Assert.AreEqual(0, TableBytes.Faults(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-024")]
    public void Format12_InvalidGroups_AreSkippedWithOnePS1202()
    {
        (uint, uint, uint)[] groups =
        [
            (0x20, 0x30, 10),
            (0x50, 0x40, 20),
            (0x25, 0x38, 30),
            (0x10, 0x18, 40),
            (0x100, 0x110000, 50),
            (0x200, 0x2FF, 65500),
            (0x400, 0x4FF, 60),
        ];

        CmapSubtable subtable = Subtable(TableBytes.CmapFormat12(12, groups), out CollectingDiagnosticsSink sink, glyphCount: 65535)!;

        Assert.AreEqual(15, Glyph(subtable, 0x25));
        Assert.AreEqual(-1, Glyph(subtable, 0x45), "A reversed group is skipped.");
        Assert.AreEqual(-1, Glyph(subtable, 0x33), "A group that overlaps an earlier one is skipped.");
        Assert.AreEqual(-1, Glyph(subtable, 0x12), "An unordered group is skipped.");
        Assert.AreEqual(-1, Glyph(subtable, 0x105), "A group past U+10FFFF is skipped.");
        Assert.AreEqual(-1, Glyph(subtable, 0x205), "A group whose glyph IDs pass 65,535 is skipped.");
        Assert.AreEqual(60 + 5, Glyph(subtable, 0x405));
        Assert.AreEqual(1, TableBytes.Faults(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-024")]
    public void Format12_GroupCountThatDoesNotFit_KeepsTheGroupsThatFit()
    {
        byte[] bytes = TableBytes.CmapFormat12(12, [(0x20, 0x30, 3), (0x40, 0x50, 30)], groupCountOverride: 100000);

        CmapSubtable subtable = Subtable(bytes, out CollectingDiagnosticsSink sink)!;

        Assert.AreEqual(30 + 2, Glyph(subtable, 0x42));
        Assert.AreEqual(1, TableBytes.Faults(sink));
        Assert.IsNull(Subtable(bytes[..15], out _));
    }

    [TestMethod]
    [Requirement("FR-LYT-010")]
    public void Format12_ManyGroups_AreFoundByBinarySearch()
    {
        var groups = new List<(uint Start, uint End, uint Glyph)>();
        for (uint i = 0; i < 60000; i++)
        {
            groups.Add((i * 4, (i * 4) + 2, (i % 30000) + 1));
        }

        CmapSubtable subtable = Subtable(TableBytes.CmapFormat12(12, groups), out CollectingDiagnosticsSink sink, glyphCount: 65535)!;

        for (uint i = 0; i < 60000; i++)
        {
            uint glyph = (i % 30000) + 1;
            Assert.AreEqual((int)glyph, Glyph(subtable, i * 4));
            Assert.AreEqual((int)glyph + 2, Glyph(subtable, (i * 4) + 2));
            Assert.AreEqual(-1, Glyph(subtable, (i * 4) + 3));
        }

        Assert.AreEqual(0, TableBytes.Faults(sink));
    }

    // ---- format 14 ----

    private static byte[] Format14()
    {
        return TableBytes.CmapFormat14(
        [
            (0xFE00, new (uint, int)[] { (0x4E00, 2), (0x5000, 0) }, new (uint, int)[] { (0x4E10, 300), (0x4E11, 301) }),
            (0xFE0F, new (uint, int)[] { (0x23, 0), (0xA9, 0) }, s_noMappings),
            (0xE0100, s_noDefaults, new (uint, int)[] { (0x5000, 400), (0x9FFF, 2000) }),
        ]);
    }

    [TestMethod]
    [Requirement("FR-LYT-010")]
    public void Format14_DistinguishesDefaultAndNonDefaultSequences()
    {
        (TableDiagnostics diagnostics, CollectingDiagnosticsSink sink) = TableBytes.Context("cmap");
        CmapVariationSubtable subtable = CmapVariationSubtable.Parse(Format14(), 0, Glyphs, diagnostics)!;

        Assert.AreEqual(3, subtable.SelectorCount);
        Assert.AreEqual(CmapVariationResult.UseDefaultGlyph, subtable.Lookup(0x4E00, 0xFE00, out ushort glyph));
        Assert.AreEqual(0, glyph);
        Assert.AreEqual(CmapVariationResult.UseDefaultGlyph, subtable.Lookup(0x4E02, 0xFE00, out _));
        Assert.AreEqual(CmapVariationResult.NotFound, subtable.Lookup(0x4E03, 0xFE00, out _));
        Assert.AreEqual(CmapVariationResult.UseDefaultGlyph, subtable.Lookup(0x5000, 0xFE00, out _));
        Assert.AreEqual(CmapVariationResult.Glyph, subtable.Lookup(0x4E10, 0xFE00, out glyph));
        Assert.AreEqual(300, glyph);
        Assert.AreEqual(CmapVariationResult.Glyph, subtable.Lookup(0x4E11, 0xFE00, out glyph));
        Assert.AreEqual(301, glyph);
        Assert.AreEqual(CmapVariationResult.NotFound, subtable.Lookup(0x4E12, 0xFE00, out _));
        Assert.AreEqual(CmapVariationResult.UseDefaultGlyph, subtable.Lookup(0xA9, 0xFE0F, out _));
        Assert.AreEqual(CmapVariationResult.NotFound, subtable.Lookup(0xAA, 0xFE0F, out _));
        Assert.AreEqual(CmapVariationResult.Glyph, subtable.Lookup(0x5000, 0xE0100, out glyph));
        Assert.AreEqual(400, glyph);
        Assert.AreEqual(CmapVariationResult.NotFound, subtable.Lookup(0x9FFF, 0xE0100, out glyph), "A glyph ID at or above the glyph count is not a mapping.");
        Assert.AreEqual(0, glyph);
        Assert.AreEqual(CmapVariationResult.NotFound, subtable.Lookup(0x4E00, 0xFE01, out _));
        Assert.AreEqual(CmapVariationResult.NotFound, subtable.Lookup(-1, 0xFE00, out _));
        Assert.AreEqual(CmapVariationResult.NotFound, subtable.Lookup(0x4E00, -1, out _));
        Assert.AreEqual(0, TableBytes.Faults(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-024")]
    public void Format14_UnsortedRecordsAndLists_AreSkippedWithPS1202()
    {
        byte[] bytes = TableBytes.CmapFormat14(
        [
            (0xFE01, s_noDefaults, new (uint, int)[] { (0x100, 1), (0x200, 2) }),
            (0xFE00, s_noDefaults, new (uint, int)[] { (0x100, 3) }),
            (0xFE02, new (uint, int)[] { (0x300, 5), (0x310, 0) }, new (uint, int)[] { (0x500, 7), (0x400, 8) }),
        ]);
        (TableDiagnostics diagnostics, CollectingDiagnosticsSink sink) = TableBytes.Context("cmap");

        CmapVariationSubtable subtable = CmapVariationSubtable.Parse(bytes, 0, Glyphs, diagnostics)!;

        Assert.AreEqual(2, subtable.SelectorCount);
        Assert.AreEqual(CmapVariationResult.Glyph, subtable.Lookup(0x100, 0xFE01, out ushort glyph));
        Assert.AreEqual(1, glyph);
        Assert.AreEqual(CmapVariationResult.NotFound, subtable.Lookup(0x100, 0xFE00, out _), "The unordered selector record is skipped.");
        Assert.AreEqual(CmapVariationResult.NotFound, subtable.Lookup(0x500, 0xFE02, out _), "The unsorted mapping list is skipped.");
        Assert.AreEqual(CmapVariationResult.UseDefaultGlyph, subtable.Lookup(0x300, 0xFE02, out _));
        Assert.AreEqual(1, TableBytes.Faults(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-024")]
    public void Format14_WrongFormatOrCutHeader_IsSkipped()
    {
        (TableDiagnostics diagnostics, CollectingDiagnosticsSink sink) = TableBytes.Context("cmap");
        (TableDiagnostics cutDiagnostics, CollectingDiagnosticsSink cutSink) = TableBytes.Context("cmap");

        Assert.IsNull(CmapVariationSubtable.Parse(TableBytes.CmapFormat6(0x41, 1), 0, Glyphs, diagnostics));
        Assert.IsNull(CmapVariationSubtable.Parse(Format14().AsMemory(0, 9), 0, Glyphs, cutDiagnostics));

        Assert.AreEqual(1, TableBytes.Faults(sink));
        Assert.AreEqual(1, TableBytes.Faults(cutSink));
    }

    [TestMethod]
    [Requirement("FR-LYT-024")]
    public void Format14_ListOffsetOutsideTheSubtable_IsSkipped()
    {
        byte[] bytes = Format14();
        bytes[10 + 3] = 0x7F;
        (TableDiagnostics diagnostics, CollectingDiagnosticsSink sink) = TableBytes.Context("cmap");

        CmapVariationSubtable subtable = CmapVariationSubtable.Parse(bytes, 0, Glyphs, diagnostics)!;

        Assert.AreEqual(CmapVariationResult.NotFound, subtable.Lookup(0x4E00, 0xFE00, out _));
        Assert.AreEqual(CmapVariationResult.Glyph, subtable.Lookup(0x4E10, 0xFE00, out _));
        Assert.AreEqual(1, TableBytes.Faults(sink));
    }

    // ---- the table ----

    [TestMethod]
    [Requirement("FR-LYT-010")]
    public void Table_SubtablePreference_FollowsChapter12Section612()
    {
        (int Platform, int Encoding)[] order = [(3, 10), (0, 6), (0, 4), (3, 1), (0, 3), (0, 1), (0, 0), (3, 0), (1, 0)];

        for (int winner = 0; winner < order.Length; winner++)
        {
            // Offer the subtables from the winner down, last first, each mapping 'A' to a glyph that names the subtable.
            var offered = new List<(int Platform, int Encoding, byte[] Subtable)>();
            for (int i = order.Length - 1; i >= winner; i--)
            {
                offered.Add((order[i].Platform, order[i].Encoding, Single(10 + i, order[i].Platform == 3 && order[i].Encoding == 0 ? 0xF041 : 0x41)));
            }

            CmapTable table = Table(TableBytes.Cmap([.. offered]), out CollectingDiagnosticsSink sink);

            Assert.AreEqual(10 + winner, Glyph(table, 0x41), "Winner " + order[winner]);
            Assert.AreEqual((ushort)order[winner].Platform, table.SelectedRecord!.Value.PlatformId);
            Assert.AreEqual((ushort)order[winner].Encoding, table.SelectedRecord!.Value.EncodingId);
            Assert.AreEqual(6, table.SelectedFormat);
            Assert.AreEqual(0, TableBytes.Faults(sink));
        }
    }

    [TestMethod]
    [Requirement("FR-LYT-010")]
    public void Table_SubtablesWithOtherPlatformsOrEncodings_AreNotSelected()
    {
        byte[] bytes = TableBytes.Cmap((3, 2, Single(1)), (1, 1, Single(2)), (2, 0, Single(3)), (0, 5, TableBytes.CmapFormat14([(0xFE00, s_noDefaults, s_noMappings)])), (3, 1, Single(4)));

        CmapTable table = Table(bytes, out CollectingDiagnosticsSink sink);

        Assert.AreEqual(4, Glyph(table, 0x41));
        Assert.HasCount(5, table.Records);
        Assert.AreEqual(0, TableBytes.Faults(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-010")]
    [Requirement("FR-LYT-024")]
    public void Table_UnreadableSubtable_FallsBackToTheNextInTheOrderWithPS1202()
    {
        byte[] broken = TableBytes.CmapFormat12(12, [(0x20, 0x30, 3)])[..10];
        byte[] bytes = TableBytes.Cmap((3, 1, Single(5)), (3, 10, broken));

        CmapTable table = Table(bytes, out CollectingDiagnosticsSink sink);

        Assert.AreEqual(5, Glyph(table, 0x41));
        Assert.AreEqual(1, TableBytes.Faults(sink));
        Assert.AreEqual((ushort)1, table.SelectedRecord!.Value.EncodingId);
    }

    [TestMethod]
    [Requirement("FR-LYT-010")]
    public void Table_Format13_IsOnlyTheLastResort()
    {
        byte[] lastResort = TableBytes.CmapFormat12(13, [(0x20, 0x7E, 99), (0x4E00, 0x9FFF, 9)]);
        byte[] bmp = TableBytes.CmapFormat4([new(0x41, 0x41, 5 - 0x41), new(0xFFFF, 0xFFFF, 1)]);

        CmapTable table = Table(TableBytes.Cmap((3, 10, lastResort), (0, 6, lastResort), (3, 1, bmp)), out CollectingDiagnosticsSink sink);

        Assert.AreEqual(5, Glyph(table, 0x41), "The format 4 subtable wins even though platform 3 encoding 10 comes first.");
        Assert.AreEqual(99, Glyph(table, 0x42), "A code point that nothing else maps uses the format 13 subtable.");
        Assert.AreEqual(9, Glyph(table, 0x5000));
        Assert.AreEqual(-1, Glyph(table, 0x1F600));
        Assert.AreEqual(2, table.ManyToOneSubtableCount);
        Assert.AreEqual(4, table.SelectedFormat);
        Assert.AreEqual(0, TableBytes.Faults(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-010")]
    public void Table_OnlyAFormat13Subtable_MapsThroughIt()
    {
        byte[] lastResort = TableBytes.CmapFormat12(13, [(0x20, 0x7E, 99)]);

        CmapTable table = Table(TableBytes.Cmap((0, 6, lastResort)), out _);

        Assert.AreEqual(99, Glyph(table, 0x41));
        Assert.IsNull(table.SelectedRecord);
        Assert.AreEqual(-1, table.SelectedFormat);
    }

    [TestMethod]
    [Requirement("FR-LYT-010")]
    public void Table_MacRomanSubtable_IsLookedUpThroughTheMacRomanMapping()
    {
        byte[] mac = TableBytes.CmapFormat0(new Dictionary<int, int> { [0x41] = 5, [0x8E] = 20, [0xDB] = 21, [0xF0] = 22, [0xCA] = 23 });

        CmapTable table = Table(TableBytes.Cmap((1, 0, mac)), out CollectingDiagnosticsSink sink);

        Assert.AreEqual(5, Glyph(table, 0x41));
        Assert.AreEqual(20, Glyph(table, 0xE9), "U+00E9 is Mac OS Roman 0x8E.");
        Assert.AreEqual(21, Glyph(table, 0x20AC), "U+20AC is Mac OS Roman 0xDB.");
        Assert.AreEqual(22, Glyph(table, 0xF8FF));
        Assert.AreEqual(23, Glyph(table, 0xA0));
        Assert.AreEqual(-1, Glyph(table, 0x3042), "A character that Mac OS Roman does not have is not mapped.");
        Assert.AreEqual(-1, Glyph(table, 0x8E), "The byte value itself is not a code point of the font.");
        Assert.AreEqual(0, TableBytes.Faults(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-011")]
    public void Table_SymbolFont_MapsU0020ToU00FFThroughU0020PlusF000()
    {
        byte[] symbol = TableBytes.CmapFormat4([new(0xF020, 0xF0FF, 1 - 0xF020), new(0xFFFF, 0xFFFF, 1)]);

        CmapTable table = Table(TableBytes.Cmap((3, 0, symbol)), out CollectingDiagnosticsSink sink);

        Assert.IsTrue(table.HasSymbolSubtable);
        Assert.IsTrue(table.UsesSymbolMapping);
        Assert.AreEqual(0x41 - 0x20 + 1, Glyph(table, 0x41));
        Assert.AreEqual(1, Glyph(table, 0x20));
        Assert.AreEqual(0xFF - 0x20 + 1, Glyph(table, 0xFF));
        Assert.AreEqual(0x41 - 0x20 + 1, Glyph(table, 0xF041), "The shifted code point works as it is.");
        Assert.AreEqual(-1, Glyph(table, 0x1F));
        Assert.AreEqual(-1, Glyph(table, 0x100));
        Assert.AreEqual(0, TableBytes.Faults(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-011")]
    public void Table_SymbolFontThatMapsU0020Directly_StillWorks()
    {
        byte[] symbol = TableBytes.CmapFormat4([new(0x20, 0x7E, 3 - 0x20), new(0xFFFF, 0xFFFF, 1)]);

        CmapTable table = Table(TableBytes.Cmap((3, 0, symbol)), out _);

        Assert.AreEqual(0x41 - 0x20 + 3, Glyph(table, 0x41));
    }

    [TestMethod]
    [Requirement("FR-LYT-011")]
    public void Table_SymbolSubtableBesideAUnicodeSubtable_IsAvailableForTheSymbolSlot()
    {
        byte[] symbol = TableBytes.CmapFormat4([new(0xF041, 0xF041, 40 - 0xF041), new(0xFFFF, 0xFFFF, 1)]);
        byte[] unicode = Single(7);

        CmapTable table = Table(TableBytes.Cmap((3, 1, unicode), (3, 0, symbol)), out _);

        Assert.IsTrue(table.HasSymbolSubtable);
        Assert.IsFalse(table.UsesSymbolMapping);
        Assert.AreEqual(7, Glyph(table, 0x41));
        Assert.IsTrue(table.TryGetSymbolGlyph(0x41, out ushort glyph));
        Assert.AreEqual(40, glyph);
        Assert.IsFalse(table.TryGetSymbolGlyph(0x42, out _));
        Assert.IsFalse(Table(TableBytes.Cmap((3, 1, unicode)), out _).TryGetSymbolGlyph(0x41, out _));
    }

    [TestMethod]
    [Requirement("FR-LYT-010")]
    public void Table_VariationSequences_ComeFromTheFormat14Subtable()
    {
        byte[] bytes = TableBytes.Cmap(
            (0, 4, TableBytes.CmapFormat12(12, [(0x4E00, 0x4E20, 100)])),
            (0, 5, Format14()));

        CmapTable table = Table(bytes, out CollectingDiagnosticsSink sink);

        Assert.IsTrue(table.HasVariationSequences);
        Assert.IsTrue(table.TryGetGlyph(0x4E00, 0xFE00, out ushort glyph));
        Assert.AreEqual(100, glyph, "A default sequence uses the glyph of the base character.");
        Assert.IsTrue(table.TryGetGlyph(0x4E10, 0xFE00, out glyph));
        Assert.AreEqual(300, glyph);
        Assert.IsFalse(table.TryGetGlyph(0x4E00, 0xFE05, out glyph));
        Assert.AreEqual(0, glyph);
        Assert.IsFalse(table.TryGetGlyph(0x4E1F, 0xFE00, out _));
        Assert.AreEqual(CmapVariationResult.UseDefaultGlyph, table.TryGetVariation(0x4E01, 0xFE00, out _));
        Assert.AreEqual(CmapVariationResult.Glyph, table.TryGetVariation(0x5000, 0xE0100, out glyph));
        Assert.AreEqual(400, glyph);
        Assert.AreEqual(0, TableBytes.Faults(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-010")]
    public void Table_Format14UnderAnotherEncoding_IsUsedWhenThereIsNoPlatform0Encoding5()
    {
        byte[] bytes = TableBytes.Cmap((3, 1, Single(7)), (3, 3, Format14()));

        CmapTable table = Table(bytes, out _);

        Assert.IsTrue(table.HasVariationSequences);
        Assert.AreEqual(CmapVariationResult.Glyph, table.TryGetVariation(0x4E10, 0xFE00, out _));
    }

    [TestMethod]
    [Requirement("FR-LYT-010")]
    public void Table_WithoutFormat14_HasNoVariationSequences()
    {
        CmapTable table = Table(TableBytes.Cmap((3, 1, Single(7))), out _);

        Assert.IsFalse(table.HasVariationSequences);
        Assert.AreEqual(CmapVariationResult.NotFound, table.TryGetVariation(0x41, 0xFE00, out ushort glyph));
        Assert.AreEqual(0, glyph);
        Assert.IsFalse(table.TryGetGlyph(0x41, 0xFE00, out _));
    }

    [TestMethod]
    [Requirement("FR-LYT-010")]
    public void Table_CodePointsOutsideUnicode_AreNotMapped()
    {
        CmapTable table = Table(TableBytes.Cmap((0, 6, TableBytes.CmapFormat12(13, [(0, 0x10FFFF, 7)]))), out _);

        Assert.AreEqual(7, Glyph(table, 0));
        Assert.AreEqual(7, Glyph(table, 0x10FFFF));
        Assert.AreEqual(-1, Glyph(table, 0x110000));
        Assert.AreEqual(-1, Glyph(table, -1));
    }

    [TestMethod]
    [Requirement("FR-LYT-024")]
    public void Table_RecordsOutsideTheTable_AreSkipped()
    {
        byte[] bytes = new FontTableWriter().U16(0).U16(3)
            .U16(3).U16(1).U32(1000)
            .U16(3).U16(10).U32(2)
            .U16(0).U16(3).U32(28)
            .Bytes(Single(8))
            .ToArray();

        CmapTable table = Table(bytes, out CollectingDiagnosticsSink sink);

        Assert.HasCount(1, table.Records);
        Assert.AreEqual(8, Glyph(table, 0x41));
        Assert.AreEqual(1, TableBytes.Faults(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-024")]
    public void Table_RecordCountThatDoesNotFit_AndANonZeroVersion_AreRepaired()
    {
        byte[] bytes = TableBytes.Cmap((3, 1, Single(8)));
        bytes[1] = 1;
        bytes[3] = 9;

        CmapTable table = Table(bytes, out CollectingDiagnosticsSink sink);

        Assert.IsGreaterThanOrEqualTo(2, TableBytes.Faults(sink));
        Assert.IsGreaterThanOrEqualTo(1, table.Records.Count);
    }

    [TestMethod]
    [Requirement("FR-LYT-010")]
    public void Table_WithoutRecords_OrOnlyUnselectableOnes_MapsNothing()
    {
        CmapTable empty = Table(TableBytes.Cmap(), out CollectingDiagnosticsSink sink);
        CmapTable other = Table(TableBytes.Cmap((3, 3, Single(1)), (1, 1, Single(1))), out _);

        Assert.AreEqual(-1, Glyph(empty, 0x41));
        Assert.AreEqual(-1, Glyph(other, 0x41));
        Assert.IsFalse(empty.HasSymbolSubtable);
        Assert.AreEqual(0, TableBytes.Faults(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-010")]
    [Requirement("FR-LYT-024")]
    public void Table_ShorterThanItsHeader_OrWithNoReadableSubtable_IsUnusable()
    {
        byte[] unreadable = TableBytes.Cmap((3, 1, TableBytes.CmapFormat4(s_format4Segments, segCountX2Override: 0)), (1, 0, new FontTableWriter().U16(2).U16(8).U16(0).ToArray()));
        byte[] unsupported = TableBytes.Cmap((3, 1, new FontTableWriter().U16(2).U16(8).U16(0).ToArray()));

        foreach (byte[] bytes in new[] { new byte[3], unreadable, unsupported })
        {
            (TableDiagnostics diagnostics, CollectingDiagnosticsSink sink) = TableBytes.Context("cmap");

            CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(() => CmapTable.Parse(bytes, Glyphs, diagnostics));

            Assert.AreEqual("PS1201", exception.Code.Value);
            Assert.HasCount(1, SfntTestFonts.Of(sink, "PS1201"));
        }
    }

    [TestMethod]
    [Requirement("FR-LYT-010")]
    public void Load_ReadsTheCmapOfAFace()
    {
        (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = SfntTestFonts.NewReporter();
        byte[] font = SfntTestFonts.Font(SfntTestFonts.TrueType, [("cmap", TableBytes.Cmap((3, 1, Single(9))))]);
        byte[] without = SfntTestFonts.Font(SfntTestFonts.TrueType, [("head", TableBytes.Head())]);
        var directory = SfntDirectory.Open(TableSource.FromMemory(font, reporter, "c.ttf"), 0, reporter);
        var missing = SfntDirectory.Open(TableSource.FromMemory(without, reporter, "d.ttf"), 0, reporter);

        var table = CmapTable.Load(directory, reporter, Glyphs);

        Assert.IsNotNull(table);
        Assert.AreEqual(9, Glyph(table, 0x41));
        Assert.IsNull(CmapTable.Load(missing, reporter, Glyphs));
        Assert.AreEqual(0, sink.Diagnostics.Count);
    }

    [TestMethod]
    [Requirement("FR-LYT-024")]
    public void Table_AnyTruncationOrByteFlip_OnlyEverThrowsCorruptDocument()
    {
        byte[] valid = TableBytes.Cmap(
            (3, 10, TableBytes.CmapFormat12(12, [(0x20, 0x7E, 3), (0x4E00, 0x4E20, 100), (0x1F600, 0x1F60F, 200)])),
            (3, 1, TableBytes.CmapFormat4(s_format4Segments)),
            (0, 5, Format14()),
            (3, 0, TableBytes.CmapFormat6(0xF020, 1, 2, 3)),
            (1, 0, TableBytes.CmapFormat0(new Dictionary<int, int> { [0x41] = 5 })),
            (0, 6, TableBytes.CmapFormat10(0x20, 1, 2, 3)),
            (0, 4, TableBytes.CmapFormat12(13, [(0x20, 0x7E, 3)])));
        var random = new Random(4711);
        int[] probes = [0, 0x20, 0x41, 0xA1, 0xE9, 0xFF, 0x4E00, 0x4E01, 0xF041, 0xFFFF, 0x1F600, 0x10FFFF];

        void Exercise(byte[] bytes)
        {
            (TableDiagnostics diagnostics, _) = TableBytes.Context("cmap");
            try
            {
                var table = CmapTable.Parse(bytes, Glyphs, diagnostics);
                foreach (int probe in probes)
                {
                    _ = table.TryGetGlyph(probe, out _);
                    _ = table.TryGetGlyph(probe, 0xFE00, out _);
                    _ = table.TryGetSymbolGlyph(probe, out _);
                }
            }
            catch (CorruptDocumentException)
            {
            }
        }

        for (int length = 0; length <= valid.Length; length++)
        {
            Exercise(valid[..length]);
        }

        for (int round = 0; round < 4000; round++)
        {
            byte[] mutated = (byte[])valid.Clone();
            for (int flips = random.Next(1, 5); flips > 0; flips--)
            {
                mutated[random.Next(mutated.Length)] = (byte)random.Next(256);
            }

            Exercise(mutated);
        }
    }
}
