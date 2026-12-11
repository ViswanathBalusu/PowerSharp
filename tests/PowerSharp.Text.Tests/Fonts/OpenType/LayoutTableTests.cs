// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;
using PowerSharp.Text.Fonts.OpenType;
using PowerSharp.Text.Fonts.OpenType.Layout;

namespace PowerSharp.Text.Tests.Fonts.OpenType;

/// <summary>
/// The common layout structures and the GSUB and GPOS readers (T12.01.07, FR-LYT-019, chapter 12 section 6.1.1): every structure is
/// built in code, then broken field by field.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class LayoutTableTests
{
    // ------------------------------------------------------------------ coverage, class definitions, device tables

    [TestMethod]
    [Requirement("FR-LYT-019")]
    public void Coverage_Format1_FindsIndexesByBinarySearch()
    {
        var w = new TableWriter();
        w.Coverage1(3, 7, 9, 200, 4000);
        (LayoutContext context, CollectingDiagnosticsSink sink) = LayoutTestData.Context(w.ToArray());

        CoverageTable coverage = CoverageTable.Parse(context, 0, "Test")!;

        Assert.AreEqual(1, coverage.Format);
        Assert.AreEqual(5, coverage.GlyphCount);
        Assert.AreEqual(0, coverage.IndexOf(3));
        Assert.AreEqual(3, coverage.IndexOf(200));
        Assert.AreEqual(4, coverage.IndexOf(4000));
        Assert.AreEqual(-1, coverage.IndexOf(8));
        Assert.AreEqual(-1, coverage.IndexOf(0));
        Assert.AreEqual(-1, coverage.IndexOf(65535));
        CollectionAssert.AreEqual(new ushort[] { 3, 7, 9, 200, 4000 }, coverage.GetGlyphs());
        Assert.IsFalse(coverage.IsRepaired);
        Assert.IsEmpty(LayoutTestData.Faults(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-019")]
    public void Coverage_Format2_MapsRangesToStartIndexes()
    {
        var w = new TableWriter();
        w.Coverage2((10, 12, 0), (20, 20, 3), (30, 34, 4));
        (LayoutContext context, CollectingDiagnosticsSink sink) = LayoutTestData.Context(w.ToArray());

        CoverageTable coverage = CoverageTable.Parse(context, 0, "Test")!;

        Assert.AreEqual(9, coverage.GlyphCount);
        Assert.AreEqual(2, coverage.IndexOf(12));
        Assert.AreEqual(3, coverage.IndexOf(20));
        Assert.AreEqual(8, coverage.IndexOf(34));
        Assert.AreEqual(-1, coverage.IndexOf(13));
        Assert.AreEqual(-1, coverage.IndexOf(35));
        CollectionAssert.AreEqual(new ushort[] { 10, 11, 12, 20, 30, 31, 32, 33, 34 }, coverage.GetGlyphs());
        Assert.IsEmpty(LayoutTestData.Faults(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-024")]
    public void Coverage_UnsortedFormat1_IsSortedWithPS1202AndKeepsFirstDuplicate()
    {
        var w = new TableWriter();
        w.Coverage1(9, 3, 7, 3);
        (LayoutContext context, CollectingDiagnosticsSink sink) = LayoutTestData.Context(w.ToArray());

        CoverageTable coverage = CoverageTable.Parse(context, 0, "Test")!;

        Assert.IsTrue(coverage.IsRepaired);
        Assert.AreEqual(0, coverage.IndexOf(9));
        Assert.AreEqual(1, coverage.IndexOf(3), "The first of two entries for a glyph wins.");
        Assert.AreEqual(2, coverage.IndexOf(7));
        Assert.AreEqual(3, coverage.GlyphCount);
        Assert.HasCount(1, LayoutTestData.Faults(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-024")]
    public void Coverage_OverlappingOrReversedRanges_AreDroppedWithPS1202()
    {
        var w = new TableWriter();
        w.Coverage2((30, 34, 4), (10, 12, 0), (11, 15, 9), (50, 40, 20));
        (LayoutContext context, CollectingDiagnosticsSink sink) = LayoutTestData.Context(w.ToArray());

        CoverageTable coverage = CoverageTable.Parse(context, 0, "Test")!;

        Assert.IsTrue(coverage.IsRepaired);
        Assert.AreEqual(1, coverage.IndexOf(11));
        Assert.AreEqual(-1, coverage.IndexOf(14), "The overlapping range is dropped.");
        Assert.AreEqual(-1, coverage.IndexOf(45), "The reversed range is dropped.");
        Assert.AreEqual(5, coverage.IndexOf(31));
        Assert.AreEqual(8, coverage.GlyphCount);
        Assert.HasCount(1, LayoutTestData.Faults(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-019")]
    public void Coverage_TruncatedMissingOrUnknown_IsRejectedWithPS1202()
    {
        byte[] truncated = new TableWriter().U16(1, 100, 5, 6).ToArray();
        byte[] unknown = new TableWriter().U16(3, 0).ToArray();
        (LayoutContext context, CollectingDiagnosticsSink sink) = LayoutTestData.Context(truncated);
        (LayoutContext unknownContext, CollectingDiagnosticsSink unknownSink) = LayoutTestData.Context(unknown);

        Assert.IsNull(CoverageTable.Parse(context, 0, "Test"));
        Assert.IsNull(CoverageTable.Parse(context, 6, "Test"), "Outside the data.");
        Assert.IsNull(CoverageTable.Parse(context, LayoutData.None, "Test"), "A required coverage with a null offset.");
        Assert.IsNull(CoverageTable.Parse(unknownContext, 0, "Test"));
        Assert.HasCount(3, LayoutTestData.Faults(sink));
        Diagnostic fault = LayoutTestData.Faults(unknownSink).Single();
        Assert.AreEqual(1000, fault.Location!.ByteOffset, "The file offset is the table offset plus the position.");
        Assert.AreEqual("TEST/Test/Coverage", fault.Location.RecordPath);
    }

    [TestMethod]
    [Requirement("FR-LYT-019")]
    public void ClassDefinition_BothFormats_GiveClassesAndZeroOutside()
    {
        var w = new TableWriter();
        int format1 = w.ClassDef1(100, 1, 2, 0, 3);
        int format2 = w.ClassDef2((10, 19, 4), (30, 30, 7), (40, 50, 2));
        (LayoutContext context, CollectingDiagnosticsSink sink) = LayoutTestData.Context(w.ToArray());

        ClassDefinition first = ClassDefinition.Parse(context, format1, "Test")!;
        ClassDefinition second = ClassDefinition.Parse(context, format2, "Test")!;

        Assert.AreEqual(0, first.GetClass(99));
        Assert.AreEqual(1, first.GetClass(100));
        Assert.AreEqual(3, first.GetClass(103));
        Assert.AreEqual(0, first.GetClass(104));
        Assert.AreEqual(3, first.MaxClass);
        Assert.AreEqual(4, second.GetClass(15));
        Assert.AreEqual(7, second.GetClass(30));
        Assert.AreEqual(2, second.GetClass(50));
        Assert.AreEqual(0, second.GetClass(20));
        Assert.AreEqual(7, second.MaxClass);
        Assert.AreSame(ClassDefinition.Empty, ClassDefinition.Parse(context, LayoutData.None, "Test"));
        Assert.AreEqual(0, ClassDefinition.Empty.GetClass(5));
        Assert.IsEmpty(LayoutTestData.Faults(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-024")]
    public void ClassDefinition_UnorderedRanges_AreRepairedWithPS1202()
    {
        var w = new TableWriter();
        w.ClassDef2((40, 50, 2), (10, 19, 4), (15, 25, 9));
        (LayoutContext context, CollectingDiagnosticsSink sink) = LayoutTestData.Context(w.ToArray());

        ClassDefinition classes = ClassDefinition.Parse(context, 0, "Test")!;

        Assert.IsTrue(classes.IsRepaired);
        Assert.AreEqual(4, classes.GetClass(15));
        Assert.AreEqual(0, classes.GetClass(22), "The overlapping range is dropped.");
        Assert.AreEqual(2, classes.GetClass(45));
        Assert.AreEqual(4, classes.MaxClass);
        Assert.HasCount(1, LayoutTestData.Faults(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-019")]
    public void DeviceTable_DeltaFormatsAndVariationIndex_AreRead()
    {
        var w = new TableWriter();
        int twoBit = w.Position;
        w.U16(10, 13, 1, 0x7800);                    // deltas 1, -1, -2, 0
        int fourBit = w.Position;
        w.U16(12, 14, 2, 0x1F70);                    // deltas 1, -1, 7
        int eightBit = w.Position;
        w.U16(9, 10, 3, 0x80FF);                     // deltas -128, -1
        int variation = w.Position;
        w.U16(3, 4, 0x8000);
        int reserved = w.Position;
        w.U16(1, 2, 0x0004);
        byte[] data = w.ToArray();

        var device2 = DeviceTable.Read(data, twoBit);
        var device4 = DeviceTable.Read(data, fourBit);
        var device8 = DeviceTable.Read(data, eightBit);
        var index = DeviceTable.Read(data, variation);

        Assert.AreEqual(DeviceTableKind.Device, device2.Kind);
        CollectionAssert.AreEqual(new[] { 0, 1, -1, -2, 0, 0 }, Enumerable.Range(9, 6).Select(device2.GetDelta).ToArray());
        CollectionAssert.AreEqual(new[] { 1, -1, 7 }, Enumerable.Range(12, 3).Select(device4.GetDelta).ToArray());
        CollectionAssert.AreEqual(new[] { -128, -1 }, Enumerable.Range(9, 2).Select(device8.GetDelta).ToArray());
        Assert.AreEqual(DeviceTableKind.VariationIndex, index.Kind);
        Assert.AreEqual(3, index.OuterIndex);
        Assert.AreEqual(4, index.InnerIndex);
        Assert.AreEqual(0, index.GetDelta(3));
        Assert.AreEqual(DeviceTableKind.None, DeviceTable.Read(data, reserved).Kind);
        Assert.IsNotNull(DeviceTable.Validate(data, reserved));
        Assert.IsNotNull(DeviceTable.Validate(data, data.Length - 2), "A truncated table.");
        Assert.IsNull(DeviceTable.Validate(data, LayoutData.None));
        Assert.AreEqual(DeviceTableKind.None, DeviceTable.Read(data, LayoutData.None).Kind);
    }

    // ------------------------------------------------------------------ GSUB

    [TestMethod]
    [Requirement("FR-LYT-019")]
    public void Gsub_ListsAndEveryLookupType_ParseWithoutFaults()
    {
        (GsubTable gsub, CollectingDiagnosticsSink sink) = ParseGsub(SampleGsub());

        LayoutValidationSummary summary = gsub.Validate();

        Assert.AreEqual(new LayoutValidationSummary(2, 3, 0, 8, 0, 10, 0), summary);
        Assert.IsEmpty(LayoutTestData.Faults(sink), LayoutTestData.Describe(sink));
        Assert.AreEqual(1, gsub.MajorVersion);
        Assert.AreEqual(0, gsub.MinorVersion);

        ScriptTable dflt = gsub.Scripts.Find(SfntTestFonts.Tag("DFLT"))!;
        Assert.AreEqual(-1, dflt.DefaultLanguage!.RequiredFeatureIndex);
        CollectionAssert.AreEqual(new ushort[] { 0, 1, 2 }, dflt.DefaultLanguage.FeatureIndices.ToArray());
        ScriptTable latn = gsub.Scripts.Find(SfntTestFonts.Tag("latn"))!;
        Assert.IsNull(latn.DefaultLanguage);
        Assert.AreEqual(0, latn.FindLanguage(SfntTestFonts.Tag("TRK "))!.RequiredFeatureIndex);
        Assert.IsNull(latn.FindLanguage(SfntTestFonts.Tag("DEU ")));
        Assert.IsNull(gsub.Scripts.Find(SfntTestFonts.Tag("cyrl")));

        Assert.AreEqual(SfntTestFonts.Tag("liga"), gsub.Features.GetTag(0));
        CollectionAssert.AreEqual(new ushort[] { 4, 5, 6 }, gsub.Features.GetFeature(2)!.LookupIndices.ToArray());
    }

    [TestMethod]
    [Requirement("FR-LYT-019")]
    public void Gsub_SubstitutionSubtables_GiveTheirGlyphs()
    {
        (GsubTable gsub, _) = ParseGsub(SampleGsub());

        LayoutLookup single = gsub.GetLookup(0)!;
        var delta = (SingleSubstitutionSubtable)single.GetSubtable(0)!;
        var array = (SingleSubstitutionSubtable)single.GetSubtable(1)!;
        Assert.IsTrue(delta.TrySubstitute(10, out ushort substitute));
        Assert.AreEqual(15, substitute);
        Assert.IsFalse(delta.TrySubstitute(11, out _));
        Assert.IsTrue(array.TrySubstitute(21, out substitute));
        Assert.AreEqual(101, substitute);
        Assert.IsFalse(array.TrySubstitute(23, out _));

        LayoutLookup ligatures = gsub.GetLookup(1)!;
        Assert.AreEqual(LayoutLookupFlags.IgnoreMarks, ligatures.Flags);
        var ligature = (LigatureSubstitutionSubtable)ligatures.GetSubtable(0)!;
        int index = ligature.Coverage.IndexOf(30);
        Assert.AreEqual(2, ligature.GetLigatureCount(index));
        LigatureRecord ffi = ligature.GetLigature(index, 0);
        Assert.AreEqual(200, ffi.Glyph);
        Assert.AreEqual(3, ffi.ComponentCount);
        CollectionAssert.AreEqual(new ushort[] { 30, 31 }, ffi.Components.ToArray());
        Assert.AreEqual(201, ligature.GetLigature(index, 1).Glyph);
        Assert.Throws<ArgumentOutOfRangeException>(() => ligature.GetLigature(index, 2));

        LayoutLookup multiple = gsub.GetLookup(2)!;
        Assert.IsTrue(multiple.IsExtension);
        Assert.AreEqual((int)GsubLookupType.Multiple, multiple.LookupType);
        var sequence = (SequenceSubstitutionSubtable)multiple.GetSubtable(0)!;
        Assert.IsTrue(sequence.TryGetGlyphs(50, out UInt16Array glyphs));
        CollectionAssert.AreEqual(new ushort[] { 40, 41 }, glyphs.ToArray());
        var deletion = (SequenceSubstitutionSubtable)multiple.GetSubtable(1)!;
        Assert.IsTrue(deletion.TryGetGlyphs(51, out glyphs));
        Assert.AreEqual(0, glyphs.Count, "An empty sequence deletes the glyph.");

        LayoutLookup alternates = gsub.GetLookup(3)!;
        Assert.AreEqual(2, alternates.MarkFilteringSet);
        Assert.AreEqual(LayoutLookupFlags.UseMarkFilteringSet | (LayoutLookupFlags)0x0300, alternates.Flags);
        Assert.AreEqual(3, alternates.MarkAttachmentClass);
        Assert.IsTrue(((SequenceSubstitutionSubtable)alternates.GetSubtable(0)!).TryGetGlyphs(60, out glyphs));
        CollectionAssert.AreEqual(new ushort[] { 61, 62, 63 }, glyphs.ToArray());

        var reverse = (ReverseChainSubstitutionSubtable)gsub.GetLookup(7)!.GetSubtable(0)!;
        Assert.HasCount(1, reverse.BacktrackCoverages);
        Assert.IsTrue(reverse.BacktrackCoverages[0].Contains(94));
        Assert.IsEmpty(reverse.LookaheadCoverages);
        Assert.AreEqual(196, reverse.Substitutes[reverse.Coverage.IndexOf(96)]);
    }

    [TestMethod]
    [Requirement("FR-LYT-019")]
    public void Gsub_ContextSubtables_ExposeRulesInEveryFormat()
    {
        (GsubTable gsub, _) = ParseGsub(SampleGsub());

        var coverages = (SequenceContextSubtable)gsub.GetLookup(4)!.GetSubtable(0)!;
        Assert.IsTrue(coverages.IsChained);
        Assert.AreEqual(SequenceContextFormat.Coverages, coverages.ContextFormat);
        Assert.HasCount(1, coverages.BacktrackCoverages);
        Assert.HasCount(2, coverages.InputCoverages);
        Assert.AreSame(coverages.InputCoverages[0], coverages.Coverage);
        Assert.IsTrue(coverages.InputCoverages[1].Contains(72));
        Assert.AreEqual(new SequenceLookupRecord(1, 0), coverages.LookupRecords[0]);

        var classes = (SequenceContextSubtable)gsub.GetLookup(5)!.GetSubtable(0)!;
        Assert.IsFalse(classes.IsChained);
        Assert.AreEqual(SequenceContextFormat.Classes, classes.ContextFormat);
        Assert.AreEqual(3, classes.RuleSetCount);
        Assert.AreEqual(0, classes.GetRuleCount(0), "A null rule set has no rules.");
        Assert.AreEqual(1, classes.GetRuleCount(1));
        Assert.AreEqual(2, classes.InputClasses.GetClass(81));
        SequenceRule classRule = classes.GetRule(1, 0);
        Assert.AreEqual(2, classRule.InputLength);
        Assert.AreEqual(2, classRule.Input[0]);
        Assert.AreEqual(new SequenceLookupRecord(0, 1), classRule.LookupRecords[0]);

        var glyphs = (SequenceContextSubtable)gsub.GetLookup(6)!.GetSubtable(0)!;
        Assert.AreEqual(SequenceContextFormat.Glyphs, glyphs.ContextFormat);
        SequenceRule rule = glyphs.GetRule(glyphs.Coverage.IndexOf(90), 0);
        CollectionAssert.AreEqual(new ushort[] { 89 }, rule.Backtrack.ToArray());
        CollectionAssert.AreEqual(new ushort[] { 91 }, rule.Input.ToArray());
        CollectionAssert.AreEqual(new ushort[] { 92 }, rule.Lookahead.ToArray());
        Assert.AreEqual(1, rule.LookupRecords.Count);
        Assert.Throws<ArgumentOutOfRangeException>(() => glyphs.GetRule(5, 0));
    }

    [TestMethod]
    [Requirement("FR-LYT-003")]
    public void Gsub_ParsesLookupsOnFirstUseAndKeepsThem()
    {
        (GsubTable gsub, _) = ParseGsub(SampleGsub());

        LayoutLookup first = gsub.GetLookup(1)!;
        LookupSubtable subtable = first.GetSubtable(0)!;

        Assert.AreSame(first, gsub.GetLookup(1));
        Assert.AreSame(subtable, first.GetSubtable(0));
        Assert.IsNull(gsub.GetLookup(-1));
        Assert.IsNull(gsub.GetLookup(8));
        Assert.IsNull(first.GetSubtable(1));
    }

    [TestMethod]
    [Requirement("FR-LYT-022")]
    public void Gsub_ParallelFirstUse_GivesOneInstancePerLookupAndSubtable()
    {
        (GsubTable gsub, _) = ParseGsub(SampleGsub());
        var lookups = new LayoutLookup?[16];
        var subtables = new LookupSubtable?[16];

        Parallel.For(0, 16, i =>
        {
            lookups[i] = gsub.GetLookup(4);
            subtables[i] = lookups[i]!.GetSubtable(0);
        });

        Assert.IsTrue(lookups.All(lookup => ReferenceEquals(lookup, lookups[0])));
        Assert.IsTrue(subtables.All(subtable => ReferenceEquals(subtable, subtables[0])));
        Assert.IsNotNull(subtables[0]);
    }

    [TestMethod]
    [Requirement("FR-LYT-019")]
    public void Header_TruncatedOrWrongMajorVersion_DisablesTheTableWithPS1202()
    {
        (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = SfntTestFonts.NewReporter();

        Assert.IsNull(GsubTable.Parse(new byte[] { 0, 1, 0, 0, 0, 10 }, reporter));
        Assert.IsNull(GposTable.Parse(new TableWriter().U16(2, 0, 0, 0, 0).ToArray(), reporter));

        Assert.HasCount(2, LayoutTestData.Faults(sink));
        Assert.AreEqual("GPOS", LayoutTestData.Faults(sink)[1].Location!.RecordPath);
    }

    [TestMethod]
    [Requirement("FR-LYT-019")]
    public void Header_ListOffsetOutsideTheTable_EmptiesOnlyThatList()
    {
        byte[] data = SampleGsub();
        data[4] = 0xFF;                                   // the script list offset now points past the end
        data[5] = 0xF0;
        (GsubTable gsub, CollectingDiagnosticsSink sink) = ParseGsub(data);

        Assert.AreEqual(0, gsub.Scripts.Count);
        Assert.AreEqual(3, gsub.Features.Count);
        Assert.AreEqual(0, gsub.Validate().InvalidLookupCount);
        Assert.IsTrue(LayoutTestData.Faults(sink).Any(static d => d.Location!.RecordPath == "GSUB/ScriptList"));
    }

    [TestMethod]
    [Requirement("FR-LYT-019")]
    public void Lookup_OffsetOutsideTheTableOrUnknownType_IgnoresOnlyThatLookup()
    {
        var lookups = new List<Action<TableWriter, int>>
        {
            LayoutTestData.Lookup(1, 0, SingleDelta(10, 1)),
            LayoutTestData.Lookup(9, 0, SingleDelta(10, 1)),
            LayoutTestData.Lookup(1, 0, SingleDelta(11, 2)),
        };
        byte[] data = LayoutTestData.LayoutTable([("test", [0, 1, 2])], lookups);
        int lookupList = LayoutTestData.U16(data, 8);
        data[lookupList + 2 + 4] = 0xFF;                  // lookup 2 points past the end
        data[lookupList + 2 + 5] = 0xF0;
        (GsubTable gsub, CollectingDiagnosticsSink sink) = ParseGsub(data);

        LayoutValidationSummary summary = gsub.Validate();

        Assert.AreEqual(3, summary.LookupCount);
        Assert.AreEqual(2, summary.InvalidLookupCount);
        Assert.IsNotNull(gsub.GetLookup(0)!.GetSubtable(0));
        Assert.IsNull(gsub.GetLookup(1));
        Assert.IsNull(gsub.GetLookup(2));
        Assert.IsTrue(LayoutTestData.Faults(sink).Any(static d => d.Location!.RecordPath == "GSUB/LookupList/Lookup[1]" && LayoutTestData.Fault(d).Contains("type 9", StringComparison.Ordinal)));
        Assert.IsTrue(LayoutTestData.Faults(sink).Any(static d => d.Location!.RecordPath == "GSUB/LookupList/Lookup[2]"));
    }

    [TestMethod]
    [Requirement("FR-LYT-024")]
    public void Subtable_CoverageOutsideTheTable_IgnoresOnlyThatSubtable()
    {
        Action<TableWriter> broken = w =>
        {
            w.U16(1);
            w.U16(0xFFF0);                                // coverage offset past the end
            w.U16(1);
        };
        byte[] data = LayoutTestData.LayoutTable([("test", [0])], [LayoutTestData.Lookup(1, 0, broken, SingleDelta(10, 1))]);
        (GsubTable gsub, CollectingDiagnosticsSink sink) = ParseGsub(data);

        LayoutLookup lookup = gsub.GetLookup(0)!;

        Assert.IsNull(lookup.GetSubtable(0));
        Assert.IsNotNull(lookup.GetSubtable(1));
        Assert.AreEqual(1, gsub.Validate().InvalidSubtableCount);
        Diagnostic fault = LayoutTestData.Faults(sink).Single();
        Assert.AreEqual("GSUB/LookupList/Lookup[0]/Subtable[0]/Coverage", fault.Location!.RecordPath);
    }

    [TestMethod]
    [Requirement("FR-LYT-024")]
    public void Subtable_TruncatedLigature_IgnoresTheSubtable()
    {
        Action<TableWriter> ligature = w =>
        {
            int s = w.Position;
            w.U16(1);
            int coverage = w.Offset16();
            w.U16(1);
            int set = w.Offset16();
            w.Here16(set, s);
            int setStart = w.Position;
            w.U16(1);
            int lig = w.Offset16();
            w.Here16(lig, setStart);
            w.U16(200, 0);                                // a ligature with no components
            w.Here16(coverage, s);
            w.Coverage1(30);
        };
        byte[] data = LayoutTestData.LayoutTable([("liga", [0])], [LayoutTestData.Lookup(4, 0, ligature)]);
        (GsubTable gsub, CollectingDiagnosticsSink sink) = ParseGsub(data);

        Assert.IsNull(gsub.GetLookup(0)!.GetSubtable(0));
        Assert.HasCount(1, LayoutTestData.Faults(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-019")]
    public void Extension_ThatPointsAtAnotherExtension_IsIgnoredSoNoChainIsFollowed()
    {
        Action<TableWriter> nested = LayoutTestData.Extension(7, LayoutTestData.Extension(1, SingleDelta(10, 1)));
        byte[] data = LayoutTestData.LayoutTable([("test", [0])], [LayoutTestData.Lookup(7, 0, nested, LayoutTestData.Extension(1, SingleDelta(11, 1)))]);
        (GsubTable gsub, CollectingDiagnosticsSink sink) = ParseGsub(data);

        LayoutLookup lookup = gsub.GetLookup(0)!;

        Assert.AreEqual(1, lookup.LookupType, "The type comes from the first usable extension subtable.");
        Assert.IsNull(lookup.GetSubtable(0));
        Assert.IsInstanceOfType<SingleSubstitutionSubtable>(lookup.GetSubtable(1));
        Assert.IsTrue(LayoutTestData.Fault(LayoutTestData.Faults(sink).Single()).Contains("extension cannot hold", StringComparison.Ordinal));
    }

    [TestMethod]
    [Requirement("FR-LYT-019")]
    public void Extension_WithAnotherTypeOrOffsetOutsideTheTable_IsIgnored()
    {
        Action<TableWriter> outside = w =>
        {
            w.U16(1, 1);
            w.U32(0x00FFFFFF);
        };
        byte[] data = LayoutTestData.LayoutTable(
            [("test", [0])],
            [LayoutTestData.Lookup(9, 0, LayoutTestData.Extension(1, SinglePosition(10, 5)), LayoutTestData.Extension(2, SinglePosition(11, 5)), outside)]);
        (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = SfntTestFonts.NewReporter();
        GposTable gpos = GposTable.Parse(data, reporter)!;

        LayoutLookup lookup = gpos.GetLookup(0)!;

        Assert.AreEqual((int)GposLookupType.Single, lookup.LookupType);
        Assert.IsNotNull(lookup.GetSubtable(0));
        Assert.IsNull(lookup.GetSubtable(1));
        Assert.IsNull(lookup.GetSubtable(2));
        Assert.HasCount(2, LayoutTestData.Faults(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-019")]
    public void ContextLookup_ThatNamesItselfOrAMissingLookup_ParsesWithoutFollowingIt()
    {
        Action<TableWriter> context = w =>
        {
            int s = w.Position;
            w.U16(3, 1, 2);                                // format 3, one input glyph, two records
            int coverage = w.Offset16();
            w.U16(0, 0);                                   // the lookup itself
            w.U16(0, 40);                                  // a lookup beyond the list
            w.Here16(coverage, s);
            w.Coverage1(10);
        };
        byte[] data = LayoutTestData.LayoutTable([("test", [0])], [LayoutTestData.Lookup(5, 0, context)]);
        (GsubTable gsub, CollectingDiagnosticsSink sink) = ParseGsub(data);

        var subtable = (SequenceContextSubtable)gsub.GetLookup(0)!.GetSubtable(0)!;

        Assert.AreEqual(2, subtable.LookupRecords.Count);
        Assert.AreEqual(0, subtable.LookupRecords[0].LookupListIndex);
        Assert.HasCount(1, LayoutTestData.Faults(sink), "The record that names a missing lookup is reported; it has no effect.");
    }

    [TestMethod]
    [Requirement("FR-LYT-024")]
    public void IndexesBeyondTheirLists_AreDroppedWithPS1202()
    {
        byte[] data = LayoutTestData.LayoutTable([("test", [0, 7])], [LayoutTestData.Lookup(1, 0, SingleDelta(10, 1))]);
        (GsubTable gsub, CollectingDiagnosticsSink sink) = ParseGsub(data);

        CollectionAssert.AreEqual(new ushort[] { 0 }, gsub.Features.GetFeature(0)!.LookupIndices.ToArray());
        Assert.HasCount(1, LayoutTestData.Faults(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-019")]
    public void FeatureVariations_ParseAndSelectTheFirstMatchingRecord()
    {
        Action<TableWriter, int> variations = (w, start) =>
        {
            w.U16(1, 0);
            w.U32(2);
            int conditionSet0 = w.Offset32();
            int substitution0 = w.Offset32();
            int conditionSet1 = w.Offset32();
            int substitution1 = w.Offset32();
            w.Here32(conditionSet0, start);
            int set = w.Position;
            w.U16(1);
            int condition = w.Offset32();
            w.Here32(condition, set);
            w.U16(1, 0, 0x2000, 0x4000);                    // axis 0 in [0.5, 1.0]
            w.Here32(substitution0, start);
            int table = w.Position;
            w.U16(1, 0, 1, 0);
            int alternate = w.Offset32();
            w.Here32(alternate, table);
            w.U16(0, 1, 1);                                // the feature with lookup 1
            w.Here32(conditionSet1, start);
            int unknown = w.Position;
            w.U16(1);
            int unknownCondition = w.Offset32();
            w.Here32(unknownCondition, unknown);
            w.U16(5, 0);                                   // a condition format this version does not know
            w.Set32(substitution1, 0);
        };
        byte[] data = LayoutTestData.LayoutTable(
            [("rvrn", [0])],
            [LayoutTestData.Lookup(1, 0, SingleDelta(10, 1)), LayoutTestData.Lookup(1, 0, SingleDelta(10, 2))],
            variations);
        (GsubTable gsub, CollectingDiagnosticsSink sink) = ParseGsub(data);

        FeatureVariations table = gsub.FeatureVariations;

        Assert.AreEqual(1, gsub.MinorVersion);
        Assert.AreEqual(2, table.Count);
        Assert.AreEqual(new FeatureCondition(1, 0, 0x2000, 0x4000), table.GetRecord(0).Conditions[0]);
        FeatureSubstitution substitution = table.GetRecord(0).Substitutions.Single();
        Assert.AreEqual(0, substitution.FeatureIndex);
        CollectionAssert.AreEqual(new ushort[] { 1 }, substitution.Feature.LookupIndices.ToArray());
        Assert.AreEqual(0, table.FindMatch([0x3000]));
        Assert.AreEqual(-1, table.FindMatch([0x1000]), "Outside the range; the record with an unknown condition never matches.");
        Assert.AreEqual(-1, table.FindMatch([]), "A missing coordinate is the default, 0.");
        Assert.AreEqual(2, gsub.Validate().FeatureVariationCount);
        Assert.IsEmpty(LayoutTestData.Faults(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-430")]
    public void ValidationBudget_SharedSubtables_StopWithPS1202InsteadOfQuadraticWork()
    {
        // 2,000 lookups that all point at one lookup of 2,000 subtables that all point at one subtable with a coverage of 2,000
        // glyphs: 8e9 steps if every path were walked, in about 12 KB.
        var w = new TableWriter();
        w.U16(1, 0, 0, 0);
        int lookupListField = w.Offset16();
        w.Here16(lookupListField, 0);
        int lookupList = w.Position;
        const int Count = 2000;
        w.U16(Count);
        int firstLookupField = w.Position;
        for (int i = 0; i < Count; i++)
        {
            w.U16(0);
        }

        int lookup = w.Position;
        w.U16(1, 0, Count);
        int firstSubtableField = w.Position;
        for (int i = 0; i < Count; i++)
        {
            w.U16(0);
        }

        int subtable = w.Position;
        w.U16(1, 6, 1);
        w.Coverage1([.. Enumerable.Range(1, Count)]);
        for (int i = 0; i < Count; i++)
        {
            w.Set16(firstLookupField + (i * 2), lookup - lookupList);
            w.Set16(firstSubtableField + (i * 2), subtable - lookup);
        }

        (GsubTable gsub, CollectingDiagnosticsSink sink) = ParseGsub(w.ToArray());

        LayoutValidationSummary summary = gsub.Validate();

        Assert.IsTrue(gsub.Context.IsBudgetSpent);
        Assert.IsGreaterThan(0, summary.InvalidLookupCount + summary.InvalidSubtableCount);
        Assert.IsTrue(LayoutTestData.Faults(sink).Any(static d => LayoutTestData.Fault(d).Contains("validation budget", StringComparison.Ordinal)));
    }

    [TestMethod]
    [Requirement("FR-LYT-435")]
    public void MutatedTables_NeverThrowAndAlwaysValidate()
    {
        Random random = TestRandom.Create();
        byte[][] samples = [SampleGsub(), SampleGpos()];
        for (int iteration = 0; iteration < 400; iteration++)
        {
            byte[] data = (byte[])samples[iteration % 2].Clone();
            int flips = random.Next(1, 8);
            for (int i = 0; i < flips; i++)
            {
                data[random.Next(data.Length)] = (byte)random.Next(256);
            }

            if (random.Next(4) == 0)
            {
                Array.Resize(ref data, random.Next(data.Length));
            }

            (DiagnosticsReporter reporter, _) = SfntTestFonts.NewReporter();
            OpenTypeLayoutTable? table = iteration % 2 == 0 ? GsubTable.Parse(data, reporter) : GposTable.Parse(data, reporter);
            if (table is not null)
            {
                LayoutValidationSummary summary = table.Validate();
                Assert.IsLessThanOrEqualTo(summary.SubtableCount, summary.InvalidSubtableCount);
                ExerciseAccessors(table);
            }
        }
    }

    [TestMethod]
    [Requirement("FR-LYT-003")]
    public void Load_ReadsTheTablesOfAFaceAndNamesTheFaceInDiagnostics()
    {
        byte[] gsub = SampleGsub();
        gsub[4] = 0xFF;
        gsub[5] = 0xF0;
        byte[] font = SfntTestFonts.Font(SfntTestFonts.TrueType, [("head", new byte[54]), ("GSUB", gsub), ("GPOS", SampleGpos())]);
        (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = SfntTestFonts.NewReporter();
        var directory = SfntDirectory.Open(TableSource.FromMemory(font, reporter, "sample.ttf"), 0, reporter);

        GsubTable loaded = GsubTable.Load(directory, reporter)!;
        GposTable positions = GposTable.Load(directory, reporter)!;

        Assert.AreEqual(8, loaded.LookupCount);
        Assert.AreEqual(8, positions.LookupCount);
        Assert.IsNull(GdefTable.Load(directory, reporter));
        Assert.AreEqual(0, loaded.Scripts.Count);
        Diagnostic fault = LayoutTestData.Faults(sink).Single();
        Assert.AreEqual("face 0/GSUB/ScriptList", fault.Location!.RecordPath);
        Assert.AreEqual("sample.ttf", fault.Location.PartName);
        Assert.IsTrue(directory.TryGetRecord(SfntTag.Gsub, out SfntTableRecord record));
        Assert.AreEqual(record.Offset + 0xFFF0L, fault.Location.ByteOffset);
    }

    // ------------------------------------------------------------------ GPOS

    [TestMethod]
    [Requirement("FR-LYT-019")]
    public void Gpos_EveryLookupType_ParsesWithoutFaults()
    {
        (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = SfntTestFonts.NewReporter();
        GposTable gpos = GposTable.Parse(SampleGpos(), reporter)!;

        LayoutValidationSummary summary = gpos.Validate();

        Assert.AreEqual(8, summary.LookupCount);
        Assert.AreEqual(0, summary.InvalidLookupCount);
        Assert.AreEqual(0, summary.InvalidSubtableCount);
        Assert.AreEqual(10, summary.SubtableCount);
        Assert.IsEmpty(LayoutTestData.Faults(sink), LayoutTestData.Describe(sink));
        Assert.AreEqual((int)GposLookupType.Single, gpos.GetLookup(7)!.LookupType);
        Assert.IsTrue(gpos.GetLookup(7)!.IsExtension);
    }

    [TestMethod]
    [Requirement("FR-LYT-019")]
    public void Gpos_SingleAndPairAdjustments_GiveValueRecordsWithDevices()
    {
        (DiagnosticsReporter reporter, _) = SfntTestFonts.NewReporter();
        GposTable gpos = GposTable.Parse(SampleGpos(), reporter)!;

        LayoutLookup single = gpos.GetLookup(0)!;
        var one = (SinglePositioningSubtable)single.GetSubtable(0)!;
        Assert.IsTrue(one.TryGetValue(10, out ValueRecord value));
        Assert.AreEqual(5, value.XPlacement);
        Assert.AreEqual(50, value.XAdvance);
        Assert.AreEqual(0, value.YPlacement);
        Assert.AreEqual(DeviceTableKind.Device, value.XAdvanceDevice.Kind);
        Assert.AreEqual(-1, value.XAdvanceDevice.GetDelta(13));
        Assert.AreEqual(DeviceTableKind.None, value.XPlacementDevice.Kind);
        var many = (SinglePositioningSubtable)single.GetSubtable(1)!;
        Assert.IsTrue(many.TryGetValue(12, out value));
        Assert.AreEqual(30, value.XAdvance);
        Assert.IsFalse(many.TryGetValue(13, out _));

        LayoutLookup pairs = gpos.GetLookup(1)!;
        var byGlyph = (PairPositioningSubtable)pairs.GetSubtable(0)!;
        Assert.IsTrue(byGlyph.TryGetPair(20, 31, out ValueRecord first, out ValueRecord second));
        Assert.AreEqual(-50, first.XAdvance);
        Assert.AreEqual(ValueFormat.None, second.Format);
        Assert.IsTrue(byGlyph.TryGetPair(21, 30, out first, out _));
        Assert.AreEqual(-10, first.XAdvance);
        Assert.IsFalse(byGlyph.TryGetPair(21, 31, out _, out _));
        Assert.IsFalse(byGlyph.TryGetPair(22, 30, out _, out _));

        var byClass = (PairPositioningSubtable)pairs.GetSubtable(1)!;
        Assert.AreEqual(2, byClass.Class1Count);
        Assert.AreEqual(3, byClass.Class2Count);
        Assert.IsTrue(byClass.TryGetPair(22, 42, out first, out second));
        Assert.AreEqual(-12, first.XAdvance);
        Assert.AreEqual(6, second.XPlacement);
        Assert.IsTrue(byClass.TryGetPair(22, 99, out first, out _));
        Assert.AreEqual(-10, first.XAdvance, "A glyph outside the second class definition is in class 0.");
    }

    [TestMethod]
    [Requirement("FR-LYT-024")]
    public void Gpos_UnsortedPairSet_IsSearchedLinearlyWithPS1202()
    {
        Action<TableWriter> pairs = w =>
        {
            int s = w.Position;
            w.U16(1);
            int coverage = w.Offset16();
            w.U16(4, 0, 1);
            int set = w.Offset16();
            w.Here16(set, s);
            w.U16(3, 31, -50, 30, -40, 29, -30);
            w.Here16(coverage, s);
            w.Coverage1(20);
        };
        byte[] data = LayoutTestData.LayoutTable([("kern", [0])], [LayoutTestData.Lookup(2, 0, pairs)]);
        (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = SfntTestFonts.NewReporter();
        GposTable gpos = GposTable.Parse(data, reporter)!;

        var subtable = (PairPositioningSubtable)gpos.GetLookup(0)!.GetSubtable(0)!;

        Assert.IsTrue(subtable.TryGetPair(20, 29, out ValueRecord value, out _));
        Assert.AreEqual(-30, value.XAdvance);
        Assert.IsTrue(subtable.TryGetPair(20, 31, out value, out _));
        Assert.AreEqual(-50, value.XAdvance);
        Assert.HasCount(1, LayoutTestData.Faults(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-019")]
    public void Gpos_CursiveAndMarkAttachment_GiveAnchors()
    {
        (DiagnosticsReporter reporter, _) = SfntTestFonts.NewReporter();
        GposTable gpos = GposTable.Parse(SampleGpos(), reporter)!;

        var cursive = (CursivePositioningSubtable)gpos.GetLookup(2)!.GetSubtable(0)!;
        Assert.IsTrue(cursive.TryGetAnchors(50, out AnchorTable entry, out AnchorTable exit));
        Assert.AreEqual(1, entry.Format);
        Assert.AreEqual(100, entry.Y);
        Assert.AreEqual(2, exit.Format);
        Assert.AreEqual(500, exit.X);
        Assert.AreEqual(3, exit.AnchorPoint);
        Assert.IsTrue(cursive.TryGetAnchors(51, out entry, out exit));
        Assert.IsFalse(entry.IsPresent);
        Assert.AreEqual(3, exit.Format);
        Assert.AreEqual(DeviceTableKind.VariationIndex, exit.XDevice.Kind);
        Assert.AreEqual(DeviceTableKind.None, exit.YDevice.Kind);

        var markBase = (MarkAttachmentSubtable)gpos.GetLookup(3)!.GetSubtable(0)!;
        Assert.AreEqual(2, markBase.MarkClassCount);
        Assert.IsTrue(markBase.Marks.TryGetMark(markBase.Coverage.IndexOf(61), out int markClass, out AnchorTable markAnchor));
        Assert.AreEqual(1, markClass);
        Assert.AreEqual(-10, markAnchor.Y);
        AnchorTable baseAnchor = markBase.Bases.GetAnchor(markBase.BaseCoverage.IndexOf(70), 0);
        Assert.AreEqual(250, baseAnchor.X);
        Assert.AreEqual(600, baseAnchor.Y);
        Assert.IsFalse(markBase.Bases.GetAnchor(0, 1).IsPresent, "A null anchor offset.");
        Assert.IsFalse(markBase.Bases.GetAnchor(1, 0).IsPresent, "Outside the matrix.");

        var markLigature = (MarkLigatureSubtable)gpos.GetLookup(4)!.GetSubtable(0)!;
        AnchorMatrix components = markLigature.GetLigatureAnchors(markLigature.LigatureCoverage.IndexOf(80));
        Assert.AreEqual(2, components.Rows);
        Assert.AreEqual(400, components.GetAnchor(1, 0).X);
        Assert.AreEqual(0, markLigature.GetLigatureAnchors(3).Rows);

        var markMark = (MarkAttachmentSubtable)gpos.GetLookup(5)!.GetSubtable(0)!;
        Assert.AreEqual((int)GposLookupType.MarkToMark, markMark.LookupType);
        Assert.AreEqual(700, markMark.Bases.GetAnchor(0, 0).Y);

        var chained = (SequenceContextSubtable)gpos.GetLookup(6)!.GetSubtable(0)!;
        Assert.AreEqual(SequenceContextFormat.Classes, chained.ContextFormat);
        Assert.AreEqual(2, chained.InputClasses.GetClass(30));
        Assert.AreSame(ClassDefinition.Empty, chained.BacktrackClasses);
        Assert.AreEqual(new SequenceLookupRecord(0, 1), chained.GetRule(1, 0).LookupRecords[0]);
    }

    [TestMethod]
    [Requirement("FR-LYT-024")]
    public void Gpos_FaultyAnchorAndDevice_AreIgnoredWithPS1202AndTheSubtableIsKept()
    {
        Action<TableWriter> cursive = w =>
        {
            int s = w.Position;
            w.U16(1);
            int coverage = w.Offset16();
            w.U16(1);
            int entryField = w.Offset16();
            w.U16(0xFFF0);                                  // exit anchor outside the table
            w.Here16(entryField, s);
            int anchor = w.Position;
            w.U16(3, 1, 2);
            int device = w.Offset16();
            w.U16(0);
            w.Here16(device, anchor);
            w.U16(1, 2, 0x0007);                            // reserved delta format
            w.Here16(coverage, s);
            w.Coverage1(50);
        };
        byte[] data = LayoutTestData.LayoutTable([("curs", [0])], [LayoutTestData.Lookup(3, 0, cursive)]);
        (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = SfntTestFonts.NewReporter();
        GposTable gpos = GposTable.Parse(data, reporter)!;

        var subtable = (CursivePositioningSubtable)gpos.GetLookup(0)!.GetSubtable(0)!;

        Assert.IsTrue(subtable.TryGetAnchors(50, out AnchorTable entry, out AnchorTable exit));
        Assert.AreEqual(3, entry.Format);
        Assert.AreEqual(DeviceTableKind.None, entry.XDevice.Kind);
        Assert.IsFalse(exit.IsPresent);
        Assert.HasCount(2, LayoutTestData.Faults(sink));
    }

    // ------------------------------------------------------------------ helpers

    private static (GsubTable Table, CollectingDiagnosticsSink Sink) ParseGsub(byte[] data)
    {
        (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = SfntTestFonts.NewReporter();
        var table = GsubTable.Parse(data, reporter);
        Assert.IsNotNull(table, LayoutTestData.Describe(sink));
        return (table, sink);
    }

    private static void ExerciseAccessors(OpenTypeLayoutTable table)
    {
        for (int i = 0; i < table.Scripts.Count; i++)
        {
            _ = table.Scripts.GetScript(i)?.DefaultLanguage?.FeatureIndices.Count;
        }

        for (int i = 0; i < table.LookupCount; i++)
        {
            LayoutLookup? lookup = table.GetLookup(i);
            for (int s = 0; s < (lookup?.SubtableCount ?? 0); s++)
            {
                switch (lookup!.GetSubtable(s))
                {
                    case SingleSubstitutionSubtable single:
                        single.TrySubstitute(10, out _);
                        break;
                    case LigatureSubstitutionSubtable ligature:
                        for (int k = 0; k < ligature.GetLigatureCount(0); k++)
                        {
                            _ = ligature.GetLigature(0, k).Components.ToArray();
                        }

                        break;
                    case SequenceContextSubtable context:
                        for (int k = 0; k < context.GetRuleCount(0); k++)
                        {
                            _ = context.GetRule(0, k).Lookahead.ToArray();
                        }

                        break;
                    case PairPositioningSubtable pair:
                        pair.TryGetPair(20, 30, out _, out _);
                        pair.TryGetPair(22, 42, out _, out _);
                        break;
                    case MarkAttachmentSubtable mark:
                        mark.Marks.TryGetMark(0, out _, out _);
                        _ = mark.Bases.GetAnchor(0, 0);
                        break;
                    case MarkLigatureSubtable ligature:
                        _ = ligature.GetLigatureAnchors(0).GetAnchor(1, 0);
                        break;
                    case CursivePositioningSubtable cursive:
                        cursive.TryGetAnchors(50, out _, out _);
                        break;
                }
            }
        }
    }

    private static Action<TableWriter> SingleDelta(int glyph, int delta)
    {
        return w =>
        {
            int s = w.Position;
            w.U16(1);
            int coverage = w.Offset16();
            w.U16(delta);
            w.Here16(coverage, s);
            w.Coverage1(glyph);
        };
    }

    private static Action<TableWriter> SinglePosition(int glyph, int xAdvance)
    {
        return w =>
        {
            int s = w.Position;
            w.U16(1);
            int coverage = w.Offset16();
            w.U16(4, xAdvance);
            w.Here16(coverage, s);
            w.Coverage1(glyph);
        };
    }

    /// <summary>A GSUB table with one or more subtables of every lookup type.</summary>
    internal static byte[] SampleGsub()
    {
        Action<TableWriter> singleArray = w =>
        {
            int s = w.Position;
            w.U16(2);
            int coverage = w.Offset16();
            w.U16(3, 100, 101, 102);
            w.Here16(coverage, s);
            w.Coverage2((20, 22, 0));
        };
        Action<TableWriter> ligature = w =>
        {
            int s = w.Position;
            w.U16(1);
            int coverage = w.Offset16();
            w.U16(1);
            int set = w.Offset16();
            w.Here16(set, s);
            int setStart = w.Position;
            w.U16(2);
            int first = w.Offset16();
            int second = w.Offset16();
            w.Here16(first, setStart);
            w.U16(200, 3, 30, 31);
            w.Here16(second, setStart);
            w.U16(201, 2, 31);
            w.Here16(coverage, s);
            w.Coverage1(30);
        };
        Action<TableWriter> Sequences(int glyph, params int[] sequence)
        {
            return w =>
            {
                int s = w.Position;
                w.U16(1);
                int coverage = w.Offset16();
                w.U16(1);
                int field = w.Offset16();
                w.Here16(field, s);
                w.U16(sequence.Length).U16(sequence);
                w.Here16(coverage, s);
                w.Coverage1(glyph);
            };
        }

        Action<TableWriter> chainedCoverages = w =>
        {
            int s = w.Position;
            w.U16(3, 1);
            int backtrack = w.Offset16();
            w.U16(2);
            int input0 = w.Offset16();
            int input1 = w.Offset16();
            w.U16(0, 1, 1, 0);
            w.Here16(backtrack, s);
            w.Coverage1(70);
            w.Here16(input0, s);
            w.Coverage1(71);
            w.Here16(input1, s);
            w.Coverage1(72);
        };
        Action<TableWriter> contextClasses = w =>
        {
            int s = w.Position;
            w.U16(2);
            int coverage = w.Offset16();
            int classes = w.Offset16();
            w.U16(3);
            w.Offset16();
            int set1 = w.Offset16();
            w.Offset16();
            w.Here16(set1, s);
            int setStart = w.Position;
            w.U16(1);
            int rule = w.Offset16();
            w.Here16(rule, setStart);
            w.U16(2, 1, 2, 0, 1);
            w.Here16(coverage, s);
            w.Coverage1(80, 81);
            w.Here16(classes, s);
            w.ClassDef1(80, 1, 2);
        };
        Action<TableWriter> chainedGlyphs = w =>
        {
            int s = w.Position;
            w.U16(1);
            int coverage = w.Offset16();
            w.U16(1);
            int set = w.Offset16();
            w.Here16(set, s);
            int setStart = w.Position;
            w.U16(1);
            int rule = w.Offset16();
            w.Here16(rule, setStart);
            w.U16(1, 89, 2, 91, 1, 92, 1, 0, 0);
            w.Here16(coverage, s);
            w.Coverage1(90);
        };
        Action<TableWriter> reverse = w =>
        {
            int s = w.Position;
            w.U16(1);
            int coverage = w.Offset16();
            w.U16(1);
            int backtrack = w.Offset16();
            w.U16(0, 2, 195, 196);
            w.Here16(coverage, s);
            w.Coverage1(95, 96);
            w.Here16(backtrack, s);
            w.Coverage1(94);
        };

        return LayoutTestData.LayoutTable(
            [("liga", [1]), ("ss01", [3]), ("calt", [4, 5, 6])],
            [
                LayoutTestData.Lookup(1, 0, SingleDelta(10, 5), singleArray),
                LayoutTestData.Lookup(4, (int)LayoutLookupFlags.IgnoreMarks, ligature),
                LayoutTestData.Lookup(7, 0, LayoutTestData.Extension(2, Sequences(50, 40, 41)), LayoutTestData.Extension(2, Sequences(51))),
                LayoutTestData.Lookup(3, 0x0310, 2, Sequences(60, 61, 62, 63)),
                LayoutTestData.Lookup(6, 0, chainedCoverages),
                LayoutTestData.Lookup(5, 0, contextClasses),
                LayoutTestData.Lookup(6, 0, chainedGlyphs),
                LayoutTestData.Lookup(8, 0, reverse),
            ]);
    }

    /// <summary>A GPOS table with one or more subtables of every lookup type.</summary>
    internal static byte[] SampleGpos()
    {
        Action<TableWriter> singleWithDevice = w =>
        {
            int s = w.Position;
            w.U16(1);
            int coverage = w.Offset16();
            w.U16(0x0045, 5, 50);
            int device = w.Offset16();
            w.Here16(device, s);
            w.U16(12, 14, 2, 0x1F70);
            w.Here16(coverage, s);
            w.Coverage1(10);
        };
        Action<TableWriter> singleArray = w =>
        {
            int s = w.Position;
            w.U16(2);
            int coverage = w.Offset16();
            w.U16(4, 2, -20, 30);
            w.Here16(coverage, s);
            w.Coverage1(11, 12);
        };
        Action<TableWriter> pairGlyphs = w =>
        {
            int s = w.Position;
            w.U16(1);
            int coverage = w.Offset16();
            w.U16(4, 0, 2);
            int set0 = w.Offset16();
            int set1 = w.Offset16();
            w.Here16(set0, s);
            w.U16(2, 30, -40, 31, -50);
            w.Here16(set1, s);
            w.U16(1, 30, -10);
            w.Here16(coverage, s);
            w.Coverage1(20, 21);
        };
        Action<TableWriter> pairClasses = w =>
        {
            int s = w.Position;
            w.U16(2);
            int coverage = w.Offset16();
            w.U16(4, 1);
            int classes1 = w.Offset16();
            int classes2 = w.Offset16();
            w.U16(2, 3);
            w.U16(0, 0, 0, 0, 0, 0);
            w.U16(-10, 1, -11, 2, -12, 6);
            w.Here16(coverage, s);
            w.Coverage1(22);
            w.Here16(classes1, s);
            w.ClassDef1(22, 1);
            w.Here16(classes2, s);
            w.ClassDef2((40, 41, 1), (42, 42, 2));
        };
        Action<TableWriter> cursive = w =>
        {
            int s = w.Position;
            w.U16(1);
            int coverage = w.Offset16();
            w.U16(2);
            int entry0 = w.Offset16();
            int exit0 = w.Offset16();
            w.Offset16();
            int exit1 = w.Offset16();
            w.Here16(entry0, s);
            w.U16(1, 0, 100);
            w.Here16(exit0, s);
            w.U16(2, 500, 100, 3);
            w.Here16(exit1, s);
            int anchor = w.Position;
            w.U16(3, 600, 120);
            int xDevice = w.Offset16();
            w.Offset16();
            w.Here16(xDevice, anchor);
            w.U16(1, 2, 0x8000);
            w.Here16(coverage, s);
            w.Coverage1(50, 51);
        };
        Action<TableWriter> markBase = w =>
        {
            int s = w.Position;
            w.U16(1);
            int marks = w.Offset16();
            int bases = w.Offset16();
            w.U16(2);
            int markArray = w.Offset16();
            int baseArray = w.Offset16();
            w.Here16(markArray, s);
            int ma = w.Position;
            w.U16(2, 0);
            int anchor0 = w.Offset16();
            w.U16(1);
            int anchor1 = w.Offset16();
            w.Here16(anchor0, ma);
            w.U16(1, 10, 500);
            w.Here16(anchor1, ma);
            w.U16(1, 20, -10);
            w.Here16(baseArray, s);
            int ba = w.Position;
            w.U16(1);
            int baseAnchor = w.Offset16();
            w.Offset16();
            w.Here16(baseAnchor, ba);
            w.U16(1, 250, 600);
            w.Here16(marks, s);
            w.Coverage1(60, 61);
            w.Here16(bases, s);
            w.Coverage1(70);
        };
        Action<TableWriter> markLigature = w =>
        {
            int s = w.Position;
            w.U16(1);
            int marks = w.Offset16();
            int ligatures = w.Offset16();
            w.U16(1);
            int markArray = w.Offset16();
            int ligatureArray = w.Offset16();
            w.Here16(markArray, s);
            int ma = w.Position;
            w.U16(1, 0);
            int anchor = w.Offset16();
            w.Here16(anchor, ma);
            w.U16(1, 10, 500);
            w.Here16(ligatureArray, s);
            int la = w.Position;
            w.U16(1);
            int attach = w.Offset16();
            w.Here16(attach, la);
            int at = w.Position;
            w.U16(2);
            int component0 = w.Offset16();
            int component1 = w.Offset16();
            w.Here16(component0, at);
            w.U16(1, 100, 600);
            w.Here16(component1, at);
            w.U16(1, 400, 600);
            w.Here16(marks, s);
            w.Coverage1(60);
            w.Here16(ligatures, s);
            w.Coverage1(80);
        };
        Action<TableWriter> markMark = w =>
        {
            int s = w.Position;
            w.U16(1);
            int marks1 = w.Offset16();
            int marks2 = w.Offset16();
            w.U16(1);
            int mark1Array = w.Offset16();
            int mark2Array = w.Offset16();
            w.Here16(mark1Array, s);
            int ma = w.Position;
            w.U16(1, 0);
            int anchor = w.Offset16();
            w.Here16(anchor, ma);
            w.U16(1, 10, 500);
            w.Here16(mark2Array, s);
            int m2 = w.Position;
            w.U16(1);
            int anchor2 = w.Offset16();
            w.Here16(anchor2, m2);
            w.U16(1, 10, 700);
            w.Here16(marks1, s);
            w.Coverage1(61);
            w.Here16(marks2, s);
            w.Coverage1(60);
        };
        Action<TableWriter> chainedClasses = w =>
        {
            int s = w.Position;
            w.U16(2);
            int coverage = w.Offset16();
            w.Offset16();
            int input = w.Offset16();
            w.Offset16();
            w.U16(2);
            w.Offset16();
            int set1 = w.Offset16();
            w.Here16(set1, s);
            int setStart = w.Position;
            w.U16(1);
            int rule = w.Offset16();
            w.Here16(rule, setStart);
            w.U16(0, 2, 2, 0, 1, 0, 1);
            w.Here16(coverage, s);
            w.Coverage1(20);
            w.Here16(input, s);
            w.ClassDef2((20, 20, 1), (30, 30, 2));
        };

        return LayoutTestData.LayoutTable(
            [("kern", [1]), ("mark", [3, 4]), ("mkmk", [5])],
            [
                LayoutTestData.Lookup(1, 0, singleWithDevice, singleArray),
                LayoutTestData.Lookup(2, 0, pairGlyphs, pairClasses),
                LayoutTestData.Lookup(3, (int)LayoutLookupFlags.RightToLeft, cursive),
                LayoutTestData.Lookup(4, 0, markBase),
                LayoutTestData.Lookup(5, 0, markLigature),
                LayoutTestData.Lookup(6, 0, markMark),
                LayoutTestData.Lookup(8, 0, chainedClasses),
                LayoutTestData.Lookup(9, 0, LayoutTestData.Extension(1, SinglePosition(13, -7))),
            ]);
    }
}
