// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Text;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Fonts.OpenType.Layout;
using PowerSharp.Text.Shaping;
using PowerSharp.Text.Tests.Fonts.OpenType;

namespace PowerSharp.Text.Tests.Shaping;

/// <summary>
/// GSUB lookups (T12.04.03, FR-LYT-142): lookup types 1 to 8 with every lookup flag and mark filtering sets, nested contextual lookups
/// up to <c>Shaping.MaxNestingLevel</c>, and the ligature components recorded for mark attachment.
/// </summary>
/// <remarks>
/// Every test writes its own GSUB (and GDEF) table byte by byte, so the expected glyph sequence is the one the OpenType 1.9.1 rules give
/// for the table the test wrote; the glyph IDs are arbitrary numbers. Glyphs <see cref="A"/> to <see cref="D"/> and <see cref="X"/> to
/// <see cref="W"/> are bases, <see cref="Lig"/> is a ligature glyph and <see cref="M1"/> to <see cref="M3"/> are marks wherever a GDEF
/// is given.
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class GsubTests
{
    private const int A = 1;
    private const int B = 2;
    private const int C = 3;
    private const int D = 4;
    private const int X = 10;
    private const int Y = 11;
    private const int Z = 12;
    private const int W = 13;
    private const int M1 = 20;
    private const int M2 = 21;
    private const int M3 = 22;
    private const int Lig = 30;
    private const int Vs16 = 40;
    private const int Zwj = 41;
    private const int Zwnj = 42;
    private const int Cgj = 43;

    private static readonly Dictionary<int, int> s_ignorables = new()
    {
        [Vs16] = 0xFE0F,
        [Zwj] = 0x200D,
        [Zwnj] = 0x200C,
        [Cgj] = 0x034F,
    };

    [TestMethod]
    [Requirement("FR-LYT-142")]
    public void Single_Format1_AddsTheDeltaModulo65536()
    {
        byte[] gsub = Gsub(LayoutTestData.Lookup(1, 0, Single1([A, B], -2)));
        ShapingBuffer buffer = Buffer(null, A, C, B);

        Apply(buffer, gsub);

        AssertGlyphs(buffer, 65535, C, 0);
        Assert.AreEqual(GlyphProperties.Substituted, buffer.Info[0].Properties & GlyphProperties.Substituted);
        Assert.AreEqual(GlyphProperties.None, buffer.Info[1].Properties & GlyphProperties.Substituted);
    }

    [TestMethod]
    [Requirement("FR-LYT-142")]
    public void Single_Format2_TakesTheSubstituteOfTheCoverageIndex_AndItsGdefClass()
    {
        byte[] gsub = Gsub(LayoutTestData.Lookup(1, 0, Single2([A, C], [X, M1])));
        GdefTable gdef = Gdef([(A, 1), (C, 1), (X, 1), (M1, 3)]);
        ShapingBuffer buffer = Buffer(gdef, A, B, C);

        Apply(buffer, gsub, gdef);

        AssertGlyphs(buffer, X, B, M1);
        Assert.AreEqual(GlyphClass.Mark, buffer.Info[2].Class);
        Assert.AreEqual(GlyphProperties.Mark, buffer.Info[2].Properties & GlyphProperties.Mark, "the mark property follows the new class");
    }

    [TestMethod]
    [Requirement("FR-LYT-142")]
    public void Multiple_ReplacesWithTheSequence_SharingTheCluster()
    {
        byte[] gsub = Gsub(LayoutTestData.Lookup(2, 0, Sequences([A, B, C], [X, Y, Z], [W], [])));
        ShapingBuffer buffer = Buffer(null, A, B, C, D);

        Apply(buffer, gsub);

        // A becomes X Y Z in cluster 0; B becomes W (one for one, not multiplied); C is deleted and its text joins W's cluster range.
        AssertGlyphs(buffer, X, Y, Z, W, D);
        AssertClusters(buffer, 0, 0, 0, 1, 3);
        int[] components = [0, 1, 2, 0, 0];
        CollectionAssert.AreEqual(components, buffer.Info.ToArray().Select(static g => g.LigatureComponent).ToArray());
        Assert.IsTrue(buffer.Info[..3].ToArray().All(static g => (g.Properties & GlyphProperties.Multiplied) != 0));
        Assert.AreEqual(GlyphProperties.None, buffer.Info[3].Properties & GlyphProperties.Multiplied);
    }

    [TestMethod]
    [Requirement("FR-LYT-142")]
    public void Multiple_EmptySequenceAtTheStart_JoinsTheClusterToTheNextGlyph()
    {
        byte[] gsub = Gsub(LayoutTestData.Lookup(2, 0, Sequences([C], Array.Empty<int>())));
        ShapingBuffer buffer = Buffer(null, C, A);

        Apply(buffer, gsub);

        AssertGlyphs(buffer, A);
        AssertClusters(buffer, 0);
    }

    [TestMethod]
    [Requirement("FR-LYT-142")]
    public void Alternate_TakesTheFirstAlternate()
    {
        byte[] gsub = Gsub(LayoutTestData.Lookup(3, 0, Sequences([A], [Y, Z])));
        ShapingBuffer buffer = Buffer(null, A, B);

        Apply(buffer, gsub);

        AssertGlyphs(buffer, Y, B);
    }

    [TestMethod]
    [Requirement("FR-LYT-142")]
    public void Ligature_FirstMatchingLigatureOfTheSetWins_AndMergesClusters()
    {
        byte[] gsub = Gsub(LayoutTestData.Lookup(4, 0, Ligatures((A, X, [B, C]), (A, Y, [B]), (B, Z, [C]))));
        ShapingBuffer buffer = Buffer(null, A, B, C, A, B, B, C);

        Apply(buffer, gsub);

        AssertGlyphs(buffer, X, Y, Z);
        AssertClusters(buffer, 0, 3, 5);
        int[] components = [3, 2, 2];
        CollectionAssert.AreEqual(components, buffer.Info.ToArray().Select(static g => g.Components).ToArray());
        Assert.IsTrue(buffer.Info.ToArray().All(static g => g.Class == GlyphClass.Ligature && (g.Properties & GlyphProperties.Ligature) != 0));
        Assert.AreEqual(3, buffer.Info.ToArray().Select(static g => g.LigatureId).Distinct().Count(), "every ligature has its own ID");
    }

    [TestMethod]
    [Requirement("FR-LYT-142")]
    public void Ligature_IgnoringMarks_RecordsTheComponentEachMarkFollows()
    {
        // A M1 B M2 C M3 with the ligature A B C ignoring marks: M1 follows component 1, M2 component 2; M3 follows the last component,
        // which was no ligature, so it records nothing (positioning attaches it to the last component).
        byte[] gsub = Gsub(LayoutTestData.Lookup(4, 8, Ligatures((A, X, [B, C]))));
        GdefTable gdef = Gdef(Marks((X, 2)));
        ShapingBuffer buffer = Buffer(gdef, A, M1, B, M2, C, M3);

        Apply(buffer, gsub, gdef);

        AssertGlyphs(buffer, X, M1, M2, M3);
        AssertClusters(buffer, 0, 0, 0, 5);
        GlyphInfo[] info = buffer.Info.ToArray();
        Assert.AreEqual(3, info[0].ComponentCount);
        Assert.AreNotEqual(0, info[0].LigatureId);
        Assert.AreEqual((info[0].LigatureId, 1), (info[1].LigatureId, info[1].LigatureComponent));
        Assert.AreEqual((info[0].LigatureId, 2), (info[2].LigatureId, info[2].LigatureComponent));
        Assert.AreEqual((0, 0), (info[3].LigatureId, info[3].LigatureComponent));
    }

    [TestMethod]
    [Requirement("FR-LYT-142")]
    public void Ligature_AbsorbingALigature_RenumbersItsMarks()
    {
        // B M1 C forms Lig (2 components) with M1 on component 1; then A Lig forms W of 3 components, and M1, which followed the
        // absorbed ligature's component 1, follows W's component 2.
        byte[] gsub = Gsub(
            LayoutTestData.Lookup(4, 8, Ligatures((B, Lig, [C]))),
            LayoutTestData.Lookup(4, 8, Ligatures((A, W, [Lig]))));
        GdefTable gdef = Gdef(Marks((Lig, 2), (W, 2)));
        ShapingBuffer buffer = Buffer(gdef, A, B, M1, C);

        Apply(buffer, gsub, gdef, 0);
        Apply(buffer, gsub, gdef, 1);

        AssertGlyphs(buffer, W, M1);
        GlyphInfo[] info = buffer.Info.ToArray();
        Assert.AreEqual(3, info[0].Components);
        Assert.AreEqual((info[0].LigatureId, 2), (info[1].LigatureId, info[1].LigatureComponent));
    }

    [TestMethod]
    [Requirement("FR-LYT-142")]
    public void Ligature_OfABaseAndMarks_StaysABase_AndOfMarksOnly_StaysAMark()
    {
        // No GDEF: the classes come from the mark property the mapping stage sets.
        byte[] gsub = Gsub(LayoutTestData.Lookup(4, 0, Ligatures((A, X, [M1]), (M1, M3, [M2]))));
        ShapingBuffer buffer = Buffer(null, A, M1, M2, M1, M2);
        foreach (ref GlyphInfo glyph in buffer.Info[1..])
        {
            glyph.Properties |= GlyphProperties.Mark;
        }

        GsubApplier.SetGlyphClasses(buffer, null);

        Apply(buffer, gsub);

        AssertGlyphs(buffer, X, M2, M3);
        GlyphInfo[] info = buffer.Info.ToArray();
        Assert.AreEqual((GlyphClass.Base, 0, 1), (info[0].Class, info[0].LigatureId, info[0].Components));
        Assert.AreEqual(GlyphClass.Mark, info[2].Class);
        Assert.AreEqual(GlyphProperties.Ligature, info[2].Properties & GlyphProperties.Ligature);
    }

    [TestMethod]
    [Requirement("FR-LYT-142")]
    public void Ligature_OfMarksOnDifferentComponents_FormsOnlyWhenTheLigatureIsIgnored()
    {
        // A M1 B M2 C forms Lig with M1 on component 1 and M2 on component 2; M1 M2 may then ligate only for a lookup that ignores Lig.
        byte[] gsub = Gsub(
            LayoutTestData.Lookup(4, 8, Ligatures((A, Lig, [B, C]))),
            LayoutTestData.Lookup(4, 0, Ligatures((M1, M3, [M2]))),
            LayoutTestData.Lookup(4, 4, Ligatures((M1, M3, [M2]))));
        GdefTable gdef = Gdef(Marks((Lig, 2)));
        ShapingBuffer blocked = Buffer(gdef, A, M1, B, M2, C);
        ShapingBuffer allowed = Buffer(gdef, A, M1, B, M2, C);

        Apply(blocked, gsub, gdef, 0);
        Apply(blocked, gsub, gdef, 1);
        Apply(allowed, gsub, gdef, 0);
        Apply(allowed, gsub, gdef, 2);

        AssertGlyphs(blocked, Lig, M1, M2);
        AssertGlyphs(allowed, Lig, M3);
    }

    [TestMethod]
    [Requirement("FR-LYT-142")]
    public void Flags_IgnoreBaseGlyphs()
    {
        byte[] gsub = Gsub(LayoutTestData.Lookup(4, 2, Ligatures((M1, M3, [M2]))), LayoutTestData.Lookup(4, 0, Ligatures((M1, M3, [M2]))));
        GdefTable gdef = Gdef(Marks());

        ShapingBuffer ignoring = Buffer(gdef, M1, A, M2);
        ShapingBuffer plain = Buffer(gdef, M1, A, M2);
        Apply(ignoring, gsub, gdef, 0);
        Apply(plain, gsub, gdef, 1);

        AssertGlyphs(ignoring, M3, A);
        AssertGlyphs(plain, M1, A, M2);
    }

    [TestMethod]
    [Requirement("FR-LYT-142")]
    public void Flags_IgnoreLigatures()
    {
        byte[] gsub = Gsub(LayoutTestData.Lookup(4, 4, Ligatures((A, X, [B]))), LayoutTestData.Lookup(4, 0, Ligatures((A, X, [B]))));
        GdefTable gdef = Gdef(Marks((Lig, 2)));

        ShapingBuffer ignoring = Buffer(gdef, A, Lig, B);
        ShapingBuffer plain = Buffer(gdef, A, Lig, B);
        Apply(ignoring, gsub, gdef, 0);
        Apply(plain, gsub, gdef, 1);

        AssertGlyphs(ignoring, X, Lig);
        AssertGlyphs(plain, A, Lig, B);
    }

    [TestMethod]
    [Requirement("FR-LYT-142")]
    public void Flags_IgnoreMarks_AlsoKeepTheLookupOffMarks()
    {
        byte[] gsub = Gsub(LayoutTestData.Lookup(1, 8, Single2([A, M1], [X, M2])));
        GdefTable gdef = Gdef(Marks());
        ShapingBuffer buffer = Buffer(gdef, A, M1);

        Apply(buffer, gsub, gdef);

        AssertGlyphs(buffer, X, M1);
    }

    [TestMethod]
    [Requirement("FR-LYT-142")]
    public void Flags_MarkAttachmentClass_SkipsMarksOfOtherClasses()
    {
        // The high byte 2: marks of attachment class 2 take part, others are passed over.
        byte[] gsub = Gsub(LayoutTestData.Lookup(4, 0x0200, Ligatures((A, X, [B]))));
        GdefTable gdef = Gdef(Marks(), attachment: [(M1, 1), (M2, 2)]);

        ShapingBuffer otherClass = Buffer(gdef, A, M1, B);
        ShapingBuffer sameClass = Buffer(gdef, A, M2, B);
        Apply(otherClass, gsub, gdef);
        Apply(sameClass, gsub, gdef);

        AssertGlyphs(otherClass, X, M1);
        AssertGlyphs(sameClass, A, M2, B);
    }

    [TestMethod]
    [Requirement("FR-LYT-142")]
    public void Flags_MarkFilteringSet_SkipsMarksOutsideTheSet()
    {
        byte[] gsub = Gsub(
            LayoutTestData.Lookup(4, 0x10, 0, Ligatures((A, X, [B]))),
            LayoutTestData.Lookup(4, 0x10, 5, Ligatures((A, X, [B]))));
        GdefTable gdef = Gdef(Marks(), markSets: [[M1]]);

        ShapingBuffer outside = Buffer(gdef, A, M2, B);
        ShapingBuffer inside = Buffer(gdef, A, M1, B);
        ShapingBuffer missingSet = Buffer(gdef, A, M1, B);
        Apply(outside, gsub, gdef, 0);
        Apply(inside, gsub, gdef, 0);
        Apply(missingSet, gsub, gdef, 1);

        AssertGlyphs(outside, X, M2);
        AssertGlyphs(inside, A, M1, B);
        AssertGlyphs(missingSet, X, M1, "a set the face lacks covers no mark");
    }

    [TestMethod]
    [Requirement("FR-LYT-142")]
    [Requirement("FR-LYT-145")]
    public void Mask_LookupAppliesOnlyToGlyphsWithItsMask()
    {
        byte[] gsub = Gsub(LayoutTestData.Lookup(1, 0, Single1([A], 9)), LayoutTestData.Lookup(4, 0, Ligatures((A, X, [B]))));
        ShapingBuffer single = Buffer(null, A, A);
        ShapingBuffer ligature = Buffer(null, A, B);
        single.Info[1].Mask = 2;
        ligature.Info[1].Mask = 2;

        Apply(single, gsub, null, 0);
        Apply(ligature, gsub, null, 1);
        ShapingBuffer masked = Buffer(null, A, A);
        masked.Info[0].Mask = 2;
        Apply(masked, gsub, null, 0, 2);

        AssertGlyphs(single, A + 9, A);
        AssertGlyphs(ligature, A, B, "a component without the mask blocks the ligature");
        AssertGlyphs(masked, A + 9, A);
    }

    [TestMethod]
    [Requirement("FR-LYT-142")]
    public void DefaultIgnorables_AreSkippedUnlessMatched_ButZwnjAndCgjBlockLigatures()
    {
        byte[] plain = Gsub(LayoutTestData.Lookup(4, 0, Ligatures((A, X, [B]))));
        byte[] listed = Gsub(LayoutTestData.Lookup(4, 0, Ligatures((A, Y, [Zwj, B]))));

        ShapingBuffer selector = Buffer(null, A, Vs16, B);
        ShapingBuffer joiner = Buffer(null, A, Zwj, B);
        ShapingBuffer listedJoiner = Buffer(null, A, Zwj, B, A, Zwj, Zwj, B);
        ShapingBuffer nonJoiner = Buffer(null, A, Zwnj, B);
        ShapingBuffer graphemeJoiner = Buffer(null, A, Cgj, B);
        foreach (ShapingBuffer buffer in new[] { selector, joiner, nonJoiner, graphemeJoiner })
        {
            Apply(buffer, plain);
        }

        Apply(listedJoiner, listed);

        AssertGlyphs(selector, X, Vs16);
        AssertGlyphs(joiner, X, Zwj);
        AssertGlyphs(listedJoiner, Y, Y, Zwj, "a ligature that lists the joiner matches it, and passes over a second one");
        AssertGlyphs(nonJoiner, A, Zwnj, B);
        AssertGlyphs(graphemeJoiner, A, Cgj, B);
    }

    [TestMethod]
    [Requirement("FR-LYT-142")]
    public void DefaultIgnorables_ZwnjIsPassedOverInLookahead()
    {
        byte[] gsub = Gsub(
            LayoutTestData.Lookup(6, 0, Chained3([], [[A]], [[B]], (0, 1))),
            LayoutTestData.Lookup(1, 0, Single2([A], [X])));
        ShapingBuffer buffer = Buffer(null, A, Zwnj, B);

        Apply(buffer, gsub);

        AssertGlyphs(buffer, X, Zwnj, B);
    }

    [TestMethod]
    [Requirement("FR-LYT-142")]
    public void Context_Format1_MatchesGlyphSequences()
    {
        byte[] gsub = Gsub(
            LayoutTestData.Lookup(5, 0, Context1(false, (A, [new Rule([C], [(1, 1)]), new Rule([B], [(1, 1)])]))),
            LayoutTestData.Lookup(1, 0, Single2([B, C], [Y, Z])));
        ShapingBuffer buffer = Buffer(null, A, B, A, D, A, C);

        Apply(buffer, gsub);

        AssertGlyphs(buffer, A, Y, A, D, A, Z);
    }

    [TestMethod]
    [Requirement("FR-LYT-142")]
    public void Context_Format2_MatchesClassSequences()
    {
        // A and C are class 1, B class 2; the rule set of class 1 has the rule "1 2".
        byte[] gsub = Gsub(
            LayoutTestData.Lookup(5, 0, Context2(false, [A, C], null, [(A, A, 1), (B, B, 2), (C, C, 1)], null, [null, [new Rule([2], [(0, 1)])]])),
            LayoutTestData.Lookup(1, 0, Single2([A, C], [X, Z])));
        ShapingBuffer buffer = Buffer(null, A, B, C, B, C, A);

        Apply(buffer, gsub);

        AssertGlyphs(buffer, X, B, Z, B, C, A);
    }

    [TestMethod]
    [Requirement("FR-LYT-142")]
    public void Context_Format3_MatchesCoverageSequences()
    {
        byte[] gsub = Gsub(
            LayoutTestData.Lookup(5, 0, Context3([[A], [B, C]], (1, 1))),
            LayoutTestData.Lookup(1, 0, Single2([B, C], [Y, Z])));
        ShapingBuffer buffer = Buffer(null, A, C, B, A, A, B);

        Apply(buffer, gsub);

        AssertGlyphs(buffer, A, Z, B, A, A, Y);
    }

    [TestMethod]
    [Requirement("FR-LYT-142")]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    public void ChainedContext_AllFormats_MatchBacktrackAndLookahead(int format)
    {
        // B becomes Y after A and before C.
        Action<TableWriter> subtable = format switch
        {
            1 => Context1(true, (B, [new Rule([], [(0, 1)], [A], [C])])),
            2 => Context2(true, [B], [(A, A, 1)], [(B, B, 1)], [(C, C, 1)], [null, [new Rule([], [(0, 1)], [1], [1])]]),
            _ => Chained3([[A]], [[B]], [[C]], (0, 1)),
        };
        byte[] gsub = Gsub(LayoutTestData.Lookup(6, 0, subtable), LayoutTestData.Lookup(1, 0, Single2([B], [Y])));
        ShapingBuffer buffer = Buffer(null, A, B, C, B, B, C, A, B, D);

        Apply(buffer, gsub);

        AssertGlyphs(buffer, A, Y, C, B, B, C, A, B, D);
    }

    [TestMethod]
    [Requirement("FR-LYT-142")]
    public void ChainedContext_BacktrackMatchesTheOutputOfThePass()
    {
        // Subtable 1 turns B into X; subtable 0 turns A into X after an X. The second A sees the first one's result.
        byte[] gsub = Gsub(
            LayoutTestData.Lookup(6, 0, Chained3([[X]], [[A]], [], (0, 1)), Chained3([], [[B]], [], (0, 1))),
            LayoutTestData.Lookup(1, 0, Single2([A, B], [X, X])));
        ShapingBuffer buffer = Buffer(null, B, A, A, C, A);

        Apply(buffer, gsub);

        AssertGlyphs(buffer, X, X, X, C, A);
    }

    [TestMethod]
    [Requirement("FR-LYT-142")]
    public void Context_NestedLookupAddingGlyphs_LaterRecordsFollowThem()
    {
        // Input A B C: record (1, B -> X Y), then (2, Y -> Z, C -> W): index 2 is now the inserted Y, not C.
        byte[] gsub = Gsub(
            LayoutTestData.Lookup(5, 0, Context3([[A], [B], [C]], (1, 1), (2, 2))),
            LayoutTestData.Lookup(2, 0, Sequences([B], [X, Y])),
            LayoutTestData.Lookup(1, 0, Single2([C, Y], [W, Z])));
        ShapingBuffer buffer = Buffer(null, A, B, C, D);

        Apply(buffer, gsub);

        AssertGlyphs(buffer, A, X, Z, C, D);
    }

    [TestMethod]
    [Requirement("FR-LYT-142")]
    public void Context_RecordsOutsideTheInputOrLookupList_HaveNoEffect()
    {
        // Record (2, ...) names no position of the two-glyph input, record (0, 9) no lookup; the parser reports both (PS1202), and the
        // other records still apply. A record past the matched input stays without effect even after a nested lookup adds glyphs.
        byte[] gsub = Gsub(
            LayoutTestData.Lookup(5, 0, Context3([[A], [B]], (2, 1), (0, 9), (0, 2), (2, 1), (1, 1))),
            LayoutTestData.Lookup(1, 0, Single2([A, B, C], [X, Y, Z])),
            LayoutTestData.Lookup(2, 0, Sequences([A], [A, C])));
        (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = SfntTestFonts.NewReporter();
        var table = GsubTable.Parse(gsub, reporter);
        Assert.IsNotNull(table);
        ShapingBuffer buffer = Buffer(null, A, B);

        new GsubApplier(buffer, table, null).ApplyLookup(0, FeaturePlan.GlobalMask);

        // (0, 2) turns A into A C; the second (2, 1) would now hit B but names no position of the input as matched; (1, 1) hits C.
        AssertGlyphs(buffer, A, Z, B);
        Assert.HasCount(3, LayoutTestData.Faults(sink), LayoutTestData.Describe(sink));
    }

    [TestMethod]
    [Requirement("FR-LYT-142")]
    public void Context_NestedLigature_LaterRecordsFollowTheShorterSequence()
    {
        // Input A B C: record (0, A B -> W), then (1, C -> Z): index 1 is C after the ligature.
        byte[] gsub = Gsub(
            LayoutTestData.Lookup(5, 0, Context3([[A], [B], [C]], (0, 1), (1, 2))),
            LayoutTestData.Lookup(4, 0, Ligatures((A, W, [B]))),
            LayoutTestData.Lookup(1, 0, Single2([C], [Z])));
        ShapingBuffer buffer = Buffer(null, A, B, C, D);

        Apply(buffer, gsub);

        AssertGlyphs(buffer, W, Z, D);
        AssertClusters(buffer, 0, 2, 3);
    }

    [TestMethod]
    [Requirement("FR-LYT-142")]
    public void Context_RecordAtAnEarlierPosition_RewindsTheCursor()
    {
        // Record (1, B -> X Y Z) grows the output past the cursor; record (0, A -> W) then applies before it.
        byte[] gsub = Gsub(
            LayoutTestData.Lookup(5, 0, Context3([[A], [B]], (1, 1), (0, 2))),
            LayoutTestData.Lookup(2, 0, Sequences([B], [X, Y, Z])),
            LayoutTestData.Lookup(1, 0, Single2([A], [W])));
        ShapingBuffer buffer = Buffer(null, A, B, D);

        Apply(buffer, gsub);

        AssertGlyphs(buffer, W, X, Y, Z, D);
        AssertClusters(buffer, 0, 1, 1, 1, 2);
    }

    [TestMethod]
    [Requirement("FR-LYT-142")]
    public void ReverseChain_RunsFromTheLastGlyph()
    {
        // A becomes C before B or C: from the end, each substitution makes the lookahead of the previous A match.
        byte[] gsub = Gsub(LayoutTestData.Lookup(8, 0, Reverse([A], [], [[B, C]], [C])));
        ShapingBuffer buffer = Buffer(null, A, A, A, B, A);

        Apply(buffer, gsub);

        AssertGlyphs(buffer, C, C, C, B, A);
    }

    [TestMethod]
    [Requirement("FR-LYT-142")]
    public void ReverseChain_MatchesBacktrack_AndIsNeverNested()
    {
        byte[] gsub = Gsub(
            LayoutTestData.Lookup(8, 0, Reverse([A], [[D]], [], [C])),
            LayoutTestData.Lookup(5, 0, Context3([[A]], (0, 0))));
        ShapingBuffer direct = Buffer(null, D, A, A);
        ShapingBuffer nested = Buffer(null, D, A, A);

        Apply(direct, gsub, null, 0);
        Apply(nested, gsub, null, 1);

        AssertGlyphs(direct, D, C, A);
        AssertGlyphs(nested, D, A, A);
    }

    [TestMethod]
    [Requirement("FR-LYT-142")]
    public void Extension_AppliesItsTarget()
    {
        byte[] gsub = Gsub(
            LayoutTestData.Lookup(7, 0, LayoutTestData.Extension(1, Single1([A], 1))),
            LayoutTestData.Lookup(7, 0, LayoutTestData.Extension(4, Ligatures((B, X, [C])))));
        ShapingBuffer buffer = Buffer(null, A, B, C);

        Apply(buffer, gsub, null, 0);
        Apply(buffer, gsub, null, 1);

        AssertGlyphs(buffer, B, X);
    }

    [TestMethod]
    [Requirement("FR-LYT-142")]
    [Requirement("FR-LYT-153")]
    [DataRow(64, true)]
    [DataRow(65, false)]
    public void Nesting_StopsAtMaxNestingLevel(int depth, bool applied)
    {
        // Lookups 0 to depth - 1 each call the next on A; lookup 'depth' turns A into B.
        var lookups = new List<Action<TableWriter, int>>();
        for (int i = 0; i < depth; i++)
        {
            lookups.Add(LayoutTestData.Lookup(5, 0, Context3([[A]], (0, i + 1))));
        }

        lookups.Add(LayoutTestData.Lookup(1, 0, Single1([A], 1)));
        byte[] gsub = Gsub([.. lookups]);
        ShapingBuffer buffer = Buffer(null, A);

        Apply(buffer, gsub);

        Assert.AreEqual(64, ContextMatcher.MaxNestingLevel);
        AssertGlyphs(buffer, applied ? B : A);
        Assert.IsFalse(buffer.LimitExceeded);
    }

    [TestMethod]
    [Requirement("FR-LYT-153")]
    public void RecursiveLookups_StopAtTheOperationLimit()
    {
        // A context lookup that calls itself twice at every level would run 2^64 times without the limit.
        byte[] gsub = Gsub(LayoutTestData.Lookup(5, 0, Context3([[A]], (0, 0), (0, 0))));
        ShapingBuffer buffer = Buffer(null, A, B);

        Apply(buffer, gsub);

        Assert.IsTrue(buffer.OperationLimitExceeded);
        Assert.IsFalse(buffer.BufferLimitExceeded);
        Assert.AreEqual(16_384L, buffer.MaxOperations);
        Assert.AreEqual(buffer.MaxOperations + 1, buffer.Operations, "counting stops at the first operation past the limit");
        AssertGlyphs(buffer, A, B);
    }

    [TestMethod]
    [Requirement("FR-LYT-153")]
    public void Multiple_BeyondMaxBufferFactor_StopsWithTheGlyphKept()
    {
        int[] sequence = [.. Enumerable.Range(100, ShapingBuffer.MaxBufferFactor + 1)];
        int[] fits = [.. Enumerable.Range(100, ShapingBuffer.MaxBufferFactor)];
        byte[] tooLong = Gsub(LayoutTestData.Lookup(2, 0, Sequences([A], sequence)));
        byte[] longest = Gsub(LayoutTestData.Lookup(2, 0, Sequences([A], fits)));
        ShapingBuffer stopped = Buffer(null, A);
        ShapingBuffer grown = Buffer(null, A);

        Apply(stopped, gsub: tooLong);
        Apply(grown, gsub: longest);

        Assert.IsTrue(stopped.BufferLimitExceeded);
        AssertGlyphs(stopped, A);
        Assert.IsFalse(grown.LimitExceeded);
        AssertGlyphs(grown, fits);
    }

    [TestMethod]
    [Requirement("FR-LYT-141")]
    [Requirement("FR-LYT-142")]
    [Requirement("FR-LYT-149")]
    public void TextShaper_AppliesTheGsubFeatures()
    {
        // liga: f i -> Lig ignoring marks; the GDEF says U+0301's glyph is a mark. 'latn' has only 'TRK ', so the item is Turkish.
        byte[] gsub = LayoutTestData.LayoutTable([("liga", [0])], [LayoutTestData.Lookup(4, 8, Ligatures((A, Lig, [B])))]);
        byte[] gdef = GdefBytes(Marks((Lig, 2)), null, null);
        FontFace face = Face(new Dictionary<int, int> { ['f'] = A, ['i'] = B, [0x0301] = M1 }, gsub, gdef);
        var request = new ShapingRequest(face, 12, TextDirection.LeftToRight, ScriptTag.Unspecified, LanguageSystemTag.FromLanguage("tr"), false);

        ShapedText plain = TextShaper.Shared.Shape("fi", 0, 2, request);
        ShapedText withMark = TextShaper.Shared.Shape("f\u0301i", 0, 3, request);
        ShapedText rightToLeft = TextShaper.Shared.Shape("f\u0301i", 0, 3, request with { Direction = TextDirection.RightToLeft });

        CollectionAssert.AreEqual(new ushort[] { Lig }, plain.GlyphIds.ToArray());
        int[] oneCluster = [0];
        int[] twoGlyphsOneCluster = [0, 0];
        CollectionAssert.AreEqual(oneCluster, plain.Clusters.ToArray());
        CollectionAssert.AreEqual(new[] { GlyphFlags.Ligature }, plain.Flags.ToArray());
        Assert.AreEqual(new Range(0, 2), plain.GetClusterRange(0));
        CollectionAssert.AreEqual(new ushort[] { Lig, M1 }, withMark.GlyphIds.ToArray());
        CollectionAssert.AreEqual(twoGlyphsOneCluster, withMark.Clusters.ToArray());
        CollectionAssert.AreEqual(new[] { GlyphFlags.Ligature, GlyphFlags.Mark }, withMark.Flags.ToArray());
        CollectionAssert.AreEqual(new ushort[] { M1, Lig }, rightToLeft.GlyphIds.ToArray(), "visual order");
    }

    private static Action<TableWriter> Single1(int[] coverage, int delta)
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

    private static Action<TableWriter> Single2(int[] coverage, int[] substitutes)
    {
        return w =>
        {
            int subtable = w.Position;
            w.U16(2);
            int field = w.Offset16();
            w.U16(substitutes.Length).U16(substitutes);
            w.Here16(field, subtable);
            w.Coverage1(coverage);
        };
    }

    /// <summary>A multiple (type 2) or alternate (type 3) substitution subtable: one sequence per covered glyph.</summary>
    private static Action<TableWriter> Sequences(int[] coverage, params int[][] sequences)
    {
        return w =>
        {
            int subtable = w.Position;
            w.U16(1);
            int field = w.Offset16();
            w.U16(sequences.Length);
            int[] fields = [.. sequences.Select(_ => w.Offset16())];
            w.Here16(field, subtable);
            w.Coverage1(coverage);
            for (int i = 0; i < sequences.Length; i++)
            {
                w.Here16(fields[i], subtable);
                w.U16(sequences[i].Length).U16(sequences[i]);
            }
        };
    }

    /// <summary>A ligature substitution subtable; the ligatures of one first glyph keep the order given.</summary>
    private static Action<TableWriter> Ligatures(params (int First, int Glyph, int[] Others)[] ligatures)
    {
        return w =>
        {
            int[] firsts = [.. ligatures.Select(static l => l.First).Distinct().Order()];
            int subtable = w.Position;
            w.U16(1);
            int field = w.Offset16();
            w.U16(firsts.Length);
            int[] fields = [.. firsts.Select(_ => w.Offset16())];
            w.Here16(field, subtable);
            w.Coverage1(firsts);
            for (int i = 0; i < firsts.Length; i++)
            {
                (int First, int Glyph, int[] Others)[] set = [.. ligatures.Where(l => l.First == firsts[i])];
                w.Here16(fields[i], subtable);
                int setPosition = w.Position;
                w.U16(set.Length);
                int[] ligatureFields = [.. set.Select(_ => w.Offset16())];
                for (int k = 0; k < set.Length; k++)
                {
                    w.Here16(ligatureFields[k], setPosition);
                    w.U16(set[k].Glyph, set[k].Others.Length + 1).U16(set[k].Others);
                }
            }
        };
    }

    /// <summary>A (chained) sequence context subtable of format 1: rule sets by first glyph, sorted by the caller.</summary>
    private static Action<TableWriter> Context1(bool chained, params (int First, Rule[] Rules)[] sets)
    {
        return w =>
        {
            int subtable = w.Position;
            w.U16(1);
            int field = w.Offset16();
            w.U16(sets.Length);
            int[] fields = [.. sets.Select(_ => w.Offset16())];
            w.Here16(field, subtable);
            w.Coverage1([.. sets.Select(static s => s.First)]);
            for (int i = 0; i < sets.Length; i++)
            {
                w.Here16(fields[i], subtable);
                RuleSet(w, sets[i].Rules, chained);
            }
        };
    }

    /// <summary>A (chained) sequence context subtable of format 2: rule sets by class of the first glyph, <see langword="null"/> for none.</summary>
    private static Action<TableWriter> Context2(
        bool chained,
        int[] coverage,
        (int Start, int End, int Class)[]? backtrackClasses,
        (int Start, int End, int Class)[] inputClasses,
        (int Start, int End, int Class)[]? lookaheadClasses,
        Rule[]?[] sets)
    {
        return w =>
        {
            int subtable = w.Position;
            w.U16(2);
            int coverageField = w.Offset16();
            int[] classFields = chained ? [w.Offset16(), w.Offset16(), w.Offset16()] : [w.Offset16()];
            w.U16(sets.Length);
            int[] fields = [.. sets.Select(_ => w.Offset16())];
            w.Here16(coverageField, subtable);
            w.Coverage1(coverage);
            (int, int, int)[]?[] definitions = chained ? [backtrackClasses, inputClasses, lookaheadClasses] : [inputClasses];
            for (int i = 0; i < classFields.Length; i++)
            {
                if (definitions[i] is { } ranges)
                {
                    w.Here16(classFields[i], subtable);
                    w.ClassDef2(ranges);
                }
            }

            for (int i = 0; i < sets.Length; i++)
            {
                if (sets[i] is { } rules)
                {
                    w.Here16(fields[i], subtable);
                    RuleSet(w, rules, chained);
                }
            }
        };
    }

    /// <summary>A sequence context subtable of format 3.</summary>
    private static Action<TableWriter> Context3(int[][] input, params (int Sequence, int Lookup)[] records)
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

    /// <summary>A chained sequence context subtable of format 3; the backtrack is nearest glyph first.</summary>
    private static Action<TableWriter> Chained3(int[][] backtrack, int[][] input, int[][] lookahead, params (int Sequence, int Lookup)[] records)
    {
        return w =>
        {
            int subtable = w.Position;
            w.U16(3);
            var fields = new List<(int Field, int[] Glyphs)>();
            foreach (int[][] part in new[] { backtrack, input, lookahead })
            {
                w.U16(part.Length);
                fields.AddRange(part.Select(glyphs => (w.Offset16(), glyphs)));
            }

            w.U16(records.Length);
            foreach ((int sequence, int lookup) in records)
            {
                w.U16(sequence, lookup);
            }

            foreach ((int field, int[] glyphs) in fields)
            {
                w.Here16(field, subtable);
                w.Coverage1(glyphs);
            }
        };
    }

    /// <summary>A reverse chained single substitution subtable.</summary>
    private static Action<TableWriter> Reverse(int[] coverage, int[][] backtrack, int[][] lookahead, int[] substitutes)
    {
        return w =>
        {
            int subtable = w.Position;
            w.U16(1);
            int coverageField = w.Offset16();
            var fields = new List<(int Field, int[] Glyphs)>();
            foreach (int[][] part in new[] { backtrack, lookahead })
            {
                w.U16(part.Length);
                fields.AddRange(part.Select(glyphs => (w.Offset16(), glyphs)));
            }

            w.U16(substitutes.Length).U16(substitutes);
            w.Here16(coverageField, subtable);
            w.Coverage1(coverage);
            foreach ((int field, int[] glyphs) in fields)
            {
                w.Here16(field, subtable);
                w.Coverage1(glyphs);
            }
        };
    }

    private static void RuleSet(TableWriter w, Rule[] rules, bool chained)
    {
        int set = w.Position;
        w.U16(rules.Length);
        int[] fields = [.. rules.Select(_ => w.Offset16())];
        for (int r = 0; r < rules.Length; r++)
        {
            w.Here16(fields[r], set);
            Rule rule = rules[r];
            if (chained)
            {
                w.U16(rule.Backtrack.Length).U16(rule.Backtrack);
                w.U16(rule.Input.Length + 1).U16(rule.Input);
                w.U16(rule.Lookahead.Length).U16(rule.Lookahead);
                w.U16(rule.Records.Length);
            }
            else
            {
                w.U16(rule.Input.Length + 1, rule.Records.Length).U16(rule.Input);
            }

            foreach ((int sequence, int lookup) in rule.Records)
            {
                w.U16(sequence, lookup);
            }
        }
    }

    /// <summary>A GSUB with the given lookups (and one feature naming lookup 0); every structure must parse without a fault.</summary>
    private static byte[] Gsub(params Action<TableWriter, int>[] lookups)
    {
        return LayoutTestData.LayoutTable([("test", [0])], lookups);
    }

    /// <summary>The GDEF glyph classes: A to D and X to W bases, M1 to M3 marks, and the extra classes given.</summary>
    private static (int Glyph, int Class)[] Marks(params (int Glyph, int Class)[] extra)
    {
        (int, int)[] classes = [(A, 1), (B, 1), (C, 1), (D, 1), (X, 1), (Y, 1), (Z, 1), (W, 1), (M1, 3), (M2, 3), (M3, 3)];
        return [.. classes.Where(c => extra.All(e => e.Glyph != c.Item1)).Concat(extra).OrderBy(static c => c.Item1)];
    }

    private static GdefTable Gdef((int Glyph, int Class)[] classes, (int Glyph, int Class)[]? attachment = null, int[][]? markSets = null)
    {
        (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = SfntTestFonts.NewReporter();
        var gdef = GdefTable.Parse(GdefBytes(classes, attachment, markSets), reporter);
        Assert.IsNotNull(gdef);
        Assert.IsEmpty(LayoutTestData.Faults(sink), LayoutTestData.Describe(sink));
        return gdef;
    }

    /// <summary>A GDEF of version 1.2: glyph classes, mark attachment classes and mark glyph sets.</summary>
    private static byte[] GdefBytes((int Glyph, int Class)[] classes, (int Glyph, int Class)[]? attachment, int[][]? markSets)
    {
        var w = new TableWriter();
        w.U16(1, 2);
        int classField = w.Offset16();
        w.U16(0, 0);
        int attachmentField = w.Offset16();
        int setsField = w.Offset16();
        w.Here16(classField, 0);
        w.ClassDef2([.. classes.OrderBy(static c => c.Glyph).Select(static c => (c.Glyph, c.Glyph, c.Class))]);
        if (attachment is not null)
        {
            w.Here16(attachmentField, 0);
            w.ClassDef2([.. attachment.OrderBy(static c => c.Glyph).Select(static c => (c.Glyph, c.Glyph, c.Class))]);
        }

        if (markSets is not null)
        {
            w.Here16(setsField, 0);
            int sets = w.Position;
            w.U16(1, markSets.Length);
            int[] fields = [.. markSets.Select(_ => w.Offset32())];
            for (int i = 0; i < markSets.Length; i++)
            {
                w.Here32(fields[i], sets);
                w.Coverage1([.. markSets[i].Order()]);
            }
        }

        return w.ToArray();
    }

    /// <summary>A buffer of glyphs, one character and cluster each, with the global mask and the classes of the GDEF.</summary>
    private static ShapingBuffer Buffer(GdefTable? gdef, params int[] glyphs)
    {
        var buffer = new ShapingBuffer(0, glyphs.Length, TextDirection.LeftToRight, false);
        for (int i = 0; i < glyphs.Length; i++)
        {
            int codePoint = s_ignorables.TryGetValue(glyphs[i], out int ignorable) ? ignorable : 'x';
            Assert.IsTrue(buffer.TryAdd(codePoint, i));
            ref GlyphInfo info = ref buffer.Info[i];
            info.GlyphId = (ushort)glyphs[i];
            info.Mask = FeaturePlan.GlobalMask;
            if (codePoint != 'x')
            {
                info.Properties |= GlyphProperties.DefaultIgnorable;
            }
        }

        GsubApplier.SetGlyphClasses(buffer, gdef);
        return buffer;
    }

    private static void Apply(ShapingBuffer buffer, byte[] gsub, GdefTable? gdef = null, int lookup = 0, uint mask = FeaturePlan.GlobalMask)
    {
        (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = SfntTestFonts.NewReporter();
        var table = GsubTable.Parse(gsub, reporter);
        Assert.IsNotNull(table);
        LayoutValidationSummary summary = table.Validate();
        Assert.AreEqual(0, summary.InvalidLookupCount + summary.InvalidSubtableCount, LayoutTestData.Describe(sink));
        Assert.IsEmpty(LayoutTestData.Faults(sink), LayoutTestData.Describe(sink));
        new GsubApplier(buffer, table, gdef).ApplyLookup(lookup, mask);
    }

    private static void AssertGlyphs(ShapingBuffer buffer, params int[] expected)
    {
        CollectionAssert.AreEqual(expected, buffer.Info.ToArray().Select(static g => (int)g.GlyphId).ToArray());
    }

    private static void AssertGlyphs(ShapingBuffer buffer, int first, int second, string message)
    {
        CollectionAssert.AreEqual(new[] { first, second }, buffer.Info.ToArray().Select(static g => (int)g.GlyphId).ToArray(), message);
    }

    private static void AssertGlyphs(ShapingBuffer buffer, int first, int second, int third, string message)
    {
        CollectionAssert.AreEqual(new[] { first, second, third }, buffer.Info.ToArray().Select(static g => (int)g.GlyphId).ToArray(), message);
    }

    private static void AssertGlyphs(ShapingBuffer buffer, int first, int second, int third, int fourth, string message)
    {
        CollectionAssert.AreEqual(new[] { first, second, third, fourth }, buffer.Info.ToArray().Select(static g => (int)g.GlyphId).ToArray(), message);
    }

    private static void AssertClusters(ShapingBuffer buffer, params int[] expected)
    {
        CollectionAssert.AreEqual(expected, buffer.Info.ToArray().Select(static g => g.Cluster).ToArray());
    }

    /// <summary>A face with the tables of the bundled Noto Sans Hebrew but its own <c>cmap</c>, <c>GSUB</c> and <c>GDEF</c>.</summary>
    private static FontFace Face(Dictionary<int, int> map, byte[] gsub, byte[] gdef)
    {
        byte[] font = TestFontFiles.Get("Noto Sans Hebrew").ReadAllBytes();
        int count = BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(4));
        var tables = new List<(string Tag, byte[] Data)>(count + 3);
        for (int i = 0; i < count; i++)
        {
            int record = 12 + (16 * i);
            string tag = Encoding.ASCII.GetString(font, record, 4);
            int offset = (int)BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(record + 8));
            int length = (int)BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(record + 12));
            if (tag is not ("cmap" or "GSUB" or "GPOS" or "GDEF"))
            {
                tables.Add((tag, font.AsSpan(offset, length).ToArray()));
            }
        }

        List<(uint Start, uint End, uint Glyph)> groups = [.. map.OrderBy(static p => p.Key).Select(static p => ((uint)p.Key, (uint)p.Key, (uint)p.Value))];
        tables.Add(("cmap", TableBytes.Cmap((3, 10, TableBytes.CmapFormat12(12, groups)))));
        tables.Add(("GSUB", gsub));
        tables.Add(("GDEF", gdef));
        var sink = new CollectingDiagnosticsSink();
        IReadOnlyList<FontFace> faces = FontFace.Load(SfntTestFonts.Font(SfntTestFonts.TrueType, tables), new FontLoadOptions { Diagnostics = sink });
        Assert.HasCount(1, faces, string.Join("; ", sink.Diagnostics.Select(static d => d.Code.Value + " " + d.Message)));
        Assert.IsGreaterThan(Lig, faces[0].GlyphCount);
        return faces[0];
    }

    /// <summary>A rule of a format 1 or 2 context subtable: the input after the first glyph (or class), the records, the backtrack (nearest first) and the lookahead.</summary>
    private sealed record Rule(int[] Input, (int Sequence, int Lookup)[] Records, int[] Backtrack, int[] Lookahead)
    {
        public Rule(int[] input, (int Sequence, int Lookup)[] records)
            : this(input, records, [], [])
        {
        }
    }
}
