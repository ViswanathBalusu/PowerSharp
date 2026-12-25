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
/// GPOS lookups (T12.04.04, FR-LYT-143): lookup types 1 to 9 with their flags, device tables ignored and variation-index deltas applied,
/// the attachment of marks and cursive chains, and the GPOS stage of <see cref="TextShaper"/>.
/// </summary>
/// <remarks>
/// Every test writes its own GPOS (and GDEF) table byte by byte, so the expected positions follow from the anchors and values the test
/// wrote by the OpenType 1.9.1 rules; where an expectation is a geometric fact (an anchor lands on another anchor), it is checked on the
/// pen positions a renderer computes from the advances and offsets, independently of how the applier got them. Glyphs <see cref="A"/> to
/// <see cref="Z"/> are bases with an advance of 500, <see cref="Lig"/> a ligature of advance 600 and <see cref="M1"/> to <see cref="M3"/>
/// marks of advance 200 (zeroed when positioning finishes).
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class GposTests
{
    private const int A = 1;
    private const int B = 2;
    private const int C = 3;
    private const int X = 10;
    private const int Y = 11;
    private const int Z = 12;
    private const int M1 = 20;
    private const int M2 = 21;
    private const int M3 = 22;
    private const int Lig = 30;
    private const int BaseAdvance = 500;
    private const int MarkAdvance = 200;
    private const int LigatureAdvance = 600;

    // ------------------------------------------------------------------ type 1

    [TestMethod]
    [Requirement("FR-LYT-143")]
    public void Single_Format1_AddsTheValueToEveryCoveredGlyph()
    {
        // Value format: x placement, y placement, x advance.
        byte[] gpos = Gpos(LayoutTestData.Lookup(1, 0, Single1(0x0007, [10, 20, 30], [A, C])));
        ShapingBuffer buffer = Buffer(null, A, B, C);

        Finish(Apply(buffer, gpos), buffer);

        AssertPositions(buffer, new(530, 0, 10, 20), new(500, 0, 0, 0), new(530, 0, 10, 20));
    }

    [TestMethod]
    [Requirement("FR-LYT-143")]
    public void Single_Format2_TakesTheValueOfTheCoverageIndex()
    {
        byte[] gpos = Gpos(LayoutTestData.Lookup(1, 0, Single2(0x0004, [[-20], [40]], [A, B])));
        ShapingBuffer buffer = Buffer(null, A, B, C);

        Finish(Apply(buffer, gpos), buffer);

        AssertPositions(buffer, new(480, 0, 0, 0), new(540, 0, 0, 0), new(500, 0, 0, 0));
    }

    [TestMethod]
    [Requirement("FR-LYT-143")]
    public void Single_VerticalText_AdjustsTheYAdvanceDownwards()
    {
        // x placement and y advance: a positive y advance lengthens the advance of vertical text, which points down.
        byte[] gpos = Gpos(LayoutTestData.Lookup(1, 0, Single1(0x0009, [7, 50], [A])));
        ShapingBuffer buffer = Buffer(null, TextDirection.LeftToRight, true, A);

        Finish(Apply(buffer, gpos), buffer);

        AssertPositions(buffer, new GlyphPosition(0, -550, 7, 0));
    }

    // ------------------------------------------------------------------ type 2

    [TestMethod]
    [Requirement("FR-LYT-143")]
    public void Pair_Format1_WithASecondValue_ContinuesAfterTheSecondGlyph()
    {
        // (A, B): A -50 advance, B +7 placement; (B, C) is not reached because B was the second glyph of a pair with a value.
        byte[] gpos = Gpos(LayoutTestData.Lookup(2, 0, Pair1(0x0004, 0x0001, (A, [(B, [-50], [7])]), (B, [(C, [-30], [0])]))));
        ShapingBuffer buffer = Buffer(null, A, B, C);

        Finish(Apply(buffer, gpos), buffer);

        AssertPositions(buffer, new(450, 0, 0, 0), new(500, 0, 7, 0), new(500, 0, 0, 0));
    }

    [TestMethod]
    [Requirement("FR-LYT-143")]
    public void Pair_Format1_WithoutASecondValue_TheSecondGlyphStartsTheNextPair()
    {
        byte[] gpos = Gpos(LayoutTestData.Lookup(2, 0, Pair1(0x0004, 0, (A, [(B, [-50], [])]), (B, [(C, [-30], [])]))));
        ShapingBuffer buffer = Buffer(null, A, B, C);

        Finish(Apply(buffer, gpos), buffer);

        AssertPositions(buffer, new(450, 0, 0, 0), new(470, 0, 0, 0), new(500, 0, 0, 0));
    }

    [TestMethod]
    [Requirement("FR-LYT-143")]
    public void Pair_IgnoringMarks_PairsAcrossAMark_OtherwiseTheMarkBlocks()
    {
        Action<TableWriter> pairs = Pair1(0x0004, 0, (A, [(B, [-50], [])]));
        byte[] gpos = Gpos(LayoutTestData.Lookup(2, 8, pairs), LayoutTestData.Lookup(2, 0, pairs));
        GdefTable gdef = Gdef(Classes());
        ShapingBuffer ignoring = Buffer(gdef, A, M1, B);
        ShapingBuffer plain = Buffer(gdef, A, M1, B);

        Apply(ignoring, gpos, gdef, 0);
        Apply(plain, gpos, gdef, 1);

        Assert.AreEqual(450, ignoring.Positions[0].XAdvance);
        Assert.AreEqual(500, plain.Positions[0].XAdvance);
    }

    [TestMethod]
    [Requirement("FR-LYT-143")]
    public void Pair_Format2_TakesTheValuesOfTheClassPair()
    {
        // First classes: A 1, B 0 (by default); second classes: B 1, C 2. Records [class1][class2] of (v1 x advance, v2 x placement).
        byte[] gpos = Gpos(LayoutTestData.Lookup(2, 0, Pair2(
            0x0004,
            0x0001,
            [A, B],
            [(A, A, 1)],
            [(B, B, 1), (C, C, 2)],
            2,
            3,
            [[0, 0], [-1, 1], [-2, 2], [-10, 0], [-20, 3], [-30, 4]])));
        ShapingBuffer buffer = Buffer(null, A, C, B, B);

        Finish(Apply(buffer, gpos), buffer);

        // (A, C) is class pair (1, 2): A -30, C +4; the pass goes on after C: (B, B) is (0, 1): B -1, B +1.
        AssertPositions(buffer, new(470, 0, 0, 0), new(500, 0, 4, 0), new(499, 0, 0, 0), new(500, 0, 1, 0));
    }

    [TestMethod]
    [Requirement("FR-LYT-143")]
    public void Pair_AnUnlistedPair_LetsTheNextSubtableApply()
    {
        byte[] gpos = Gpos(LayoutTestData.Lookup(
            2,
            0,
            Pair1(0x0004, 0, (A, [(C, [-90], [])])),
            Pair2(0x0004, 0, [A], [(A, A, 1)], [(B, B, 1)], 2, 2, [[0], [0], [0], [-15]])));
        ShapingBuffer buffer = Buffer(null, A, B);

        Finish(Apply(buffer, gpos), buffer);

        Assert.AreEqual(485, buffer.Positions[0].XAdvance);
    }

    // ------------------------------------------------------------------ type 3

    [TestMethod]
    [Requirement("FR-LYT-143")]
    public void Cursive_LeftToRight_JoinsTheExitToTheEntry_FirstGlyphOnTheBaseline()
    {
        byte[] gpos = Gpos(LayoutTestData.Lookup(3, 0, Cursive((X, null, new Anchor(400, 100)), (Y, new Anchor(50, 20), null))));
        ShapingBuffer buffer = Buffer(null, X, Y);

        Finish(Apply(buffer, gpos), buffer);

        // X ends at its exit (400); Y starts 50 before the pen so that its entry is there, and rises by 100 - 20.
        AssertPositions(buffer, new(400, 0, 0, 0), new(450, 0, -50, 80));
        AssertJoined(buffer, 0, new Anchor(400, 100), 1, new Anchor(50, 20));
    }

    [TestMethod]
    [Requirement("FR-LYT-143")]
    [DataRow(true)]
    [DataRow(false)]
    public void Cursive_RightToLeftChain_JoinsEveryPair_AndTheRootStaysOnTheBaseline(bool rightToLeftFlag)
    {
        // Three glyphs of a right-to-left script: each exit is on the glyph's left, each entry on its right.
        Anchor entry = new(480, 40);
        Anchor exit = new(10, 90);
        byte[] gpos = Gpos(LayoutTestData.Lookup(3, rightToLeftFlag ? 1 : 0, Cursive((X, entry, exit), (Y, entry, exit), (Z, entry, exit))));
        ShapingBuffer buffer = Buffer(null, TextDirection.RightToLeft, false, X, Y, Z);

        Finish(Apply(buffer, gpos), buffer);

        AssertJoined(buffer, 0, exit, 1, entry);
        AssertJoined(buffer, 1, exit, 2, entry);

        // With the RightToLeft flag the last glyph of the chain is the root, otherwise the first.
        Assert.AreEqual(0, buffer.Positions[rightToLeftFlag ? 2 : 0].YOffset);
        Assert.AreEqual(rightToLeftFlag ? -100 : 100, buffer.Positions[rightToLeftFlag ? 0 : 2].YOffset);
    }

    [TestMethod]
    [Requirement("FR-LYT-143")]
    public void Cursive_AttachingAParentToItsChild_SeparatesTheOldLink()
    {
        // Lookup 0 hangs Y from X; lookup 1 (RightToLeft flag) hangs X from Y: Y is then the root, on the baseline.
        Action<TableWriter> cursive = Cursive((X, null, new Anchor(400, 100)), (Y, new Anchor(50, 20), null));
        byte[] gpos = Gpos(LayoutTestData.Lookup(3, 0, cursive), LayoutTestData.Lookup(3, 1, cursive));
        ShapingBuffer buffer = Buffer(null, X, Y);

        GposApplier applier = Apply(buffer, gpos, null, 0, 1);
        Finish(applier, buffer);

        AssertPositions(buffer, new(400, 0, 0, -80), new(450, 0, -50, 0));
        AssertJoined(buffer, 0, new Anchor(400, 100), 1, new Anchor(50, 20));
        Assert.AreEqual(GlyphAttachment.Cursive, applier.GetAttachment(0));
        Assert.IsFalse(applier.IsAttached(1));
    }

    [TestMethod]
    [Requirement("FR-LYT-143")]
    public void Cursive_WithoutAnEntryOrAnExit_DoesNotJoin()
    {
        byte[] gpos = Gpos(LayoutTestData.Lookup(3, 0, Cursive((X, new Anchor(0, 0), null), (Y, null, new Anchor(400, 0)))));
        ShapingBuffer buffer = Buffer(null, X, Y);

        GposApplier applier = Apply(buffer, gpos);
        Finish(applier, buffer);

        AssertPositions(buffer, new(500, 0, 0, 0), new(500, 0, 0, 0));
        Assert.IsFalse(applier.IsAttached(0) || applier.IsAttached(1));
    }

    // ------------------------------------------------------------------ type 4

    [TestMethod]
    [Requirement("FR-LYT-143")]
    public void MarkToBase_PutsTheMarkAnchorOnTheBaseAnchor_AndZeroesTheMarkAdvance()
    {
        byte[] gpos = Gpos(LayoutTestData.Lookup(4, 0, MarkBase(4, 1, [(M1, 0, new Anchor(100, -10))], [(A, [new Anchor(300, 600)])])));
        GdefTable gdef = Gdef(Classes());
        ShapingBuffer buffer = Buffer(gdef, A, M1, B);

        GposApplier applier = Apply(buffer, gpos, gdef);
        Finish(applier, buffer);

        // The mark's pen is at 500; its origin must be at 300 - 100 = 200 across and 600 + 10 up.
        AssertPositions(buffer, new(500, 0, 0, 0), new(0, 0, -300, 610), new(500, 0, 0, 0));
        AssertJoined(buffer, 1, new Anchor(100, -10), 0, new Anchor(300, 600));
        Assert.AreEqual(GlyphAttachment.Mark, applier.GetAttachment(1));
    }

    [TestMethod]
    [Requirement("FR-LYT-143")]
    public void MarkToBase_RightToLeft_AttachesInVisualOrder()
    {
        byte[] gpos = Gpos(LayoutTestData.Lookup(4, 0, MarkBase(4, 1, [(M1, 0, new Anchor(100, -10)), (M2, 0, new Anchor(60, 0))], [(A, [new Anchor(300, 600)])])));
        GdefTable gdef = Gdef(Classes());
        ShapingBuffer buffer = Buffer(gdef, TextDirection.RightToLeft, false, B, A, M1, M2);

        Finish(Apply(buffer, gpos, gdef), buffer);

        AssertJoined(buffer, 2, new Anchor(100, -10), 1, new Anchor(300, 600));
        AssertJoined(buffer, 3, new Anchor(60, 0), 1, new Anchor(300, 600));
    }

    [TestMethod]
    [Requirement("FR-LYT-143")]
    public void MarkToBase_PassesOverOtherMarks_AndStopsAtTheFirstBase()
    {
        // M2 has no anchor in this subtable; M1 still finds A behind it. M3 finds B, which the subtable does not cover: no attachment.
        byte[] gpos = Gpos(LayoutTestData.Lookup(4, 0, MarkBase(4, 1, [(M1, 0, new Anchor(0, 0)), (M3, 0, new Anchor(0, 0))], [(A, [new Anchor(250, 700)])])));
        GdefTable gdef = Gdef(Classes());
        ShapingBuffer buffer = Buffer(gdef, A, M2, M1, B, M3);

        GposApplier applier = Apply(buffer, gpos, gdef);
        Finish(applier, buffer);

        AssertJoined(buffer, 2, new Anchor(0, 0), 0, new Anchor(250, 700));
        Assert.AreEqual(new GlyphPosition(0, 0, 250 - 500, 700), buffer.Positions[2], "the zero advance of M2 lies between");
        Assert.IsFalse(applier.IsAttached(1));
        Assert.IsFalse(applier.IsAttached(4));
    }

    [TestMethod]
    [Requirement("FR-LYT-143")]
    [DataRow(false, 0)]
    [DataRow(true, 1)]
    public void MarkToBase_OnAMultipleSubstitution_AttachesToItsFirstGlyph_UnlessTheBaseCoverageListsTheOther(bool coverSecond, int expectedBase)
    {
        (int, Anchor?[])[] bases = coverSecond ? [(X, [new Anchor(100, 500)]), (Y, [new Anchor(200, 500)])] : [(X, [new Anchor(100, 500)])];
        byte[] gpos = Gpos(LayoutTestData.Lookup(4, 0, MarkBase(4, 1, [(M1, 0, new Anchor(0, 0))], bases)));
        GdefTable gdef = Gdef(Classes());
        ShapingBuffer buffer = Buffer(gdef, X, Y, M1);
        for (int i = 0; i < 2; i++)
        {
            buffer.Info[i].Properties |= GlyphProperties.Multiplied;
            buffer.Info[i].LigatureComponent = i;
        }

        GposApplier applier = Apply(buffer, gpos, gdef);
        Finish(applier, buffer);

        Assert.IsTrue(applier.IsAttached(2));
        AssertJoined(buffer, 2, new Anchor(0, 0), expectedBase, new Anchor(expectedBase == 0 ? 100 : 200, 500));
    }

    // ------------------------------------------------------------------ type 5

    [TestMethod]
    [Requirement("FR-LYT-143")]
    public void MarkToLigature_AttachesEachMarkToTheComponentItFollows()
    {
        // As GSUB leaves A M1 B M2 C M3 ligated ignoring marks: Lig M1 (component 1) M2 (component 2) M3 (after the last component).
        Anchor[][] components = [[new Anchor(100, 700)], [new Anchor(300, 710)], [new Anchor(500, 720)]];
        byte[] gpos = Gpos(LayoutTestData.Lookup(5, 0, MarkLigature(1, [(M1, 0, new Anchor(0, 0)), (M2, 0, new Anchor(0, 0)), (M3, 0, new Anchor(0, 0))], [(Lig, components)])));
        GdefTable gdef = Gdef(Classes());
        ShapingBuffer buffer = Buffer(gdef, Lig, M1, M2, M3);
        buffer.Info[0].LigatureId = 7;
        buffer.Info[0].ComponentCount = 3;
        (buffer.Info[1].LigatureId, buffer.Info[1].LigatureComponent) = (7, 1);
        (buffer.Info[2].LigatureId, buffer.Info[2].LigatureComponent) = (7, 2);

        Finish(Apply(buffer, gpos, gdef), buffer);

        AssertPositions(buffer, new(600, 0, 0, 0), new(0, 0, 100 - 600, 700), new(0, 0, 300 - 600, 710), new(0, 0, 500 - 600, 720));
    }

    [TestMethod]
    [Requirement("FR-LYT-143")]
    public void MarkToLigature_AMarkOfAnotherLigature_GoesToTheLastComponent()
    {
        Anchor[][] components = [[new Anchor(100, 700)], [new Anchor(300, 710)]];
        byte[] gpos = Gpos(LayoutTestData.Lookup(5, 0, MarkLigature(1, [(M1, 0, new Anchor(0, 0))], [(Lig, components)])));
        GdefTable gdef = Gdef(Classes());
        ShapingBuffer buffer = Buffer(gdef, Lig, M1);
        buffer.Info[0].LigatureId = 7;
        (buffer.Info[1].LigatureId, buffer.Info[1].LigatureComponent) = (8, 1);

        Finish(Apply(buffer, gpos, gdef), buffer);

        Assert.AreEqual(new GlyphPosition(0, 0, 300 - 600, 710), buffer.Positions[1]);
    }

    // ------------------------------------------------------------------ type 6

    [TestMethod]
    [Requirement("FR-LYT-143")]
    public void MarkToMark_StacksOnTheMarkBelow_WhichCarriesItsBaseOffset()
    {
        byte[] gpos = Gpos(
            LayoutTestData.Lookup(4, 0, MarkBase(4, 1, [(M1, 0, new Anchor(100, 0))], [(A, [new Anchor(300, 600)])])),
            LayoutTestData.Lookup(6, 0, MarkBase(6, 1, [(M2, 0, new Anchor(50, 0))], [(M1, [new Anchor(100, 300)])])));
        GdefTable gdef = Gdef(Classes());
        ShapingBuffer buffer = Buffer(gdef, A, M1, M2);

        GposApplier applier = Apply(buffer, gpos, gdef, 0, 1);
        Finish(applier, buffer);

        AssertPositions(buffer, new(500, 0, 0, 0), new(0, 0, -300, 600), new(0, 0, -250, 900));
        AssertJoined(buffer, 2, new Anchor(50, 0), 1, new Anchor(100, 300));
    }

    [TestMethod]
    [Requirement("FR-LYT-143")]
    public void MarkToMark_MarksOfDifferentLigatureComponents_DoNotStack()
    {
        byte[] gpos = Gpos(LayoutTestData.Lookup(6, 0, MarkBase(6, 1, [(M2, 0, new Anchor(0, 0))], [(M1, [new Anchor(0, 300)])])));
        GdefTable gdef = Gdef(Classes());
        ShapingBuffer sameComponent = Buffer(gdef, Lig, M1, M2);
        ShapingBuffer otherComponent = Buffer(gdef, Lig, M1, M2);
        foreach (ShapingBuffer buffer in new[] { sameComponent, otherComponent })
        {
            buffer.Info[0].LigatureId = 3;
            (buffer.Info[1].LigatureId, buffer.Info[1].LigatureComponent) = (3, 1);
            (buffer.Info[2].LigatureId, buffer.Info[2].LigatureComponent) = (3, buffer == sameComponent ? 1 : 2);
        }

        GposApplier same = Apply(sameComponent, gpos, gdef);
        GposApplier other = Apply(otherComponent, gpos, gdef);

        Assert.IsTrue(same.IsAttached(2));
        Assert.IsFalse(other.IsAttached(2));
    }

    [TestMethod]
    [Requirement("FR-LYT-143")]
    public void MarkToMark_MarkAttachmentClass_PassesOverMarksOfOtherClasses_AndABaseStopsTheSearch()
    {
        // Flags 0x0100: only marks of attachment class 1 (M1, M2) take part; M3 (class 2) is passed over.
        byte[] gpos = Gpos(LayoutTestData.Lookup(6, 0x0100, MarkBase(6, 1, [(M2, 0, new Anchor(0, 0))], [(M1, [new Anchor(0, 300)])])));
        GdefTable gdef = Gdef(Classes(), attachment: [(M1, 1), (M2, 1), (M3, 2)]);
        ShapingBuffer skipping = Buffer(gdef, A, M1, M3, M2);
        ShapingBuffer blocked = Buffer(gdef, M1, A, M2);

        GposApplier applier = Apply(skipping, gpos, gdef);
        GposApplier stopped = Apply(blocked, gpos, gdef);
        Finish(applier, skipping);

        AssertJoined(skipping, 3, new Anchor(0, 0), 1, new Anchor(0, 300));
        Assert.IsFalse(stopped.IsAttached(2));
    }

    // ------------------------------------------------------------------ flags and masks

    [TestMethod]
    [Requirement("FR-LYT-143")]
    public void Flags_IgnoreMarks_KeepTheLookupOffMarks_AndTheMaskSelectsGlyphs()
    {
        byte[] gpos = Gpos(LayoutTestData.Lookup(1, 8, Single1(0x0004, [10], [A, M1])), LayoutTestData.Lookup(1, 0, Single1(0x0004, [10], [A])));
        GdefTable gdef = Gdef(Classes());
        ShapingBuffer flags = Buffer(gdef, A, M1);
        ShapingBuffer masked = Buffer(gdef, A, A);
        masked.Info[1].Mask = 2;

        Apply(flags, gpos, gdef, 0);
        Apply(masked, gpos, gdef, 1);

        Assert.AreEqual((510, MarkAdvance), (flags.Positions[0].XAdvance, flags.Positions[1].XAdvance));
        Assert.AreEqual((510, 500), (masked.Positions[0].XAdvance, masked.Positions[1].XAdvance));
    }

    // ------------------------------------------------------------------ types 7, 8 and 9

    [TestMethod]
    [Requirement("FR-LYT-143")]
    public void Context_Format3_PositionsTheGlyphsOfItsRecords()
    {
        // B after A gets +10; C (index 1 of the input A C) +10 by the same record pattern.
        byte[] gpos = Gpos(
            LayoutTestData.Lookup(7, 0, Context3([[A], [B, C]], (1, 1))),
            LayoutTestData.Lookup(1, 0, Single1(0x0004, [10], [B, C])));
        ShapingBuffer buffer = Buffer(null, B, A, B, A, C, C);

        Finish(Apply(buffer, gpos), buffer);

        int[] advances = [500, 500, 510, 500, 510, 500];
        CollectionAssert.AreEqual(advances, buffer.Positions.ToArray().Select(static p => p.XAdvance).ToArray());
    }

    [TestMethod]
    [Requirement("FR-LYT-143")]
    public void ChainedContext_Format3_MatchesBacktrackAndLookahead_AndNestsAPair()
    {
        // A between C and B is kerned against the next glyph by the nested pair lookup.
        byte[] gpos = Gpos(
            LayoutTestData.Lookup(8, 0, Chained3([[C]], [[A]], [[B]], (0, 1))),
            LayoutTestData.Lookup(2, 0, Pair1(0x0004, 0, (A, [(B, [-40], [])]))));
        ShapingBuffer buffer = Buffer(null, C, A, B, A, B);

        Finish(Apply(buffer, gpos), buffer);

        int[] advances = [500, 460, 500, 500, 500];
        CollectionAssert.AreEqual(advances, buffer.Positions.ToArray().Select(static p => p.XAdvance).ToArray());
    }

    [TestMethod]
    [Requirement("FR-LYT-143")]
    public void Extension_AppliesItsTarget()
    {
        byte[] gpos = Gpos(
            LayoutTestData.Lookup(9, 0, LayoutTestData.Extension(1, Single1(0x0004, [25], [A]))),
            LayoutTestData.Lookup(9, 0, LayoutTestData.Extension(4, MarkBase(4, 1, [(M1, 0, new Anchor(0, 0))], [(A, [new Anchor(200, 400)])]))));
        GdefTable gdef = Gdef(Classes());
        ShapingBuffer buffer = Buffer(gdef, A, M1);

        Finish(Apply(buffer, gpos, gdef, 0, 1), buffer);

        AssertPositions(buffer, new(525, 0, 0, 0), new(0, 0, 200 - 525, 400));
    }

    [TestMethod]
    [Requirement("FR-LYT-143")]
    [Requirement("FR-LYT-153")]
    public void RecursiveContexts_StopAtTheOperationLimit()
    {
        byte[] gpos = Gpos(LayoutTestData.Lookup(7, 0, Context3([[A]], (0, 0), (0, 0))));
        ShapingBuffer buffer = Buffer(null, A, B);

        Finish(Apply(buffer, gpos), buffer);

        Assert.IsTrue(buffer.OperationLimitExceeded);
        AssertPositions(buffer, new(500, 0, 0, 0), new(500, 0, 0, 0));
    }

    // ------------------------------------------------------------------ device and variation-index tables

    [TestMethod]
    [Requirement("FR-LYT-143")]
    public void DeviceTables_AreIgnored()
    {
        // x advance 30 with a device table of +1 pixel at 12 ppem: positions are in font units, the pixel delta does not apply.
        byte[] gpos = Gpos(LayoutTestData.Lookup(1, 0, SingleWithDevice(A, 30, 12, 12, 1, 0x4000)));
        ShapingBuffer buffer = Buffer(null, A);

        Finish(Apply(buffer, gpos), buffer);

        Assert.AreEqual(530, buffer.Positions[0].XAdvance);
    }

    [TestMethod]
    [Requirement("FR-LYT-143")]
    [DataRow(0, 30)]
    [DataRow(8192, 80)]
    [DataRow(16384, 130)]
    [DataRow(-8192, 30)]
    public void VariationIndex_AddsTheDeltaOfTheInstance_ToValueRecords(int coordinate, int expectedAdjustment)
    {
        // Delta set (0, 0) is 100 at the peak of the region 0..1 of the only axis: half of it at 0.5, none at the default or below 0.
        byte[] gpos = Gpos(LayoutTestData.Lookup(1, 0, SingleWithDevice(A, 30, 0, 0, 0x8000, null)));
        GdefTable gdef = Gdef(Classes(), store: VariationStore());
        ShapingBuffer buffer = Buffer(gdef, A);

        Finish(Apply(buffer, gpos, gdef, coordinates: [coordinate]), buffer);

        Assert.AreEqual(BaseAdvance + expectedAdjustment, buffer.Positions[0].XAdvance);
    }

    [TestMethod]
    [Requirement("FR-LYT-143")]
    public void VariationIndex_AddsTheDeltaOfTheInstance_ToAnchors()
    {
        // The base anchor x has delta set (0, 1): -40 at the peak.
        byte[] gpos = Gpos(LayoutTestData.Lookup(4, 0, MarkBase(4, 1, [(M1, 0, new Anchor(0, 0))], [(A, [new Anchor(300, 600, 1)])])));
        GdefTable gdef = Gdef(Classes(), store: VariationStore());
        ShapingBuffer atDefault = Buffer(gdef, A, M1);
        ShapingBuffer atPeak = Buffer(gdef, A, M1);

        Finish(Apply(atDefault, gpos, gdef), atDefault);
        Finish(Apply(atPeak, gpos, gdef, coordinates: [16384]), atPeak);

        Assert.AreEqual(300 - 500, atDefault.Positions[1].XOffset);
        Assert.AreEqual(260 - 500, atPeak.Positions[1].XOffset);
    }

    [TestMethod]
    [Requirement("FR-LYT-143")]
    [DataRow(16384, 0, 100)]
    [DataRow(8192, 0, 50)]
    [DataRow(2048, 0, 13)]
    [DataRow(-4096, 0, -5)]
    [DataRow(-2048, 0, -3)]
    [DataRow(0, 0, 0)]
    [DataRow(16384, 5, 0)]
    [DataRow(0xFFFF, 0xFFFF, 0)]
    public void ItemVariationDeltas_ScaleWordAndByteDeltasByTheRegionScalars(int coordinate, int inner, int expected)
    {
        // Row 0 of data 0: 100 (word) for the region 0..1 and -20 (byte) for the region -1..0; halves round away from zero.
        GdefTable gdef = Gdef(Classes(), store: MixedVariationStore());
        int outer = inner == 0xFFFF ? 0xFFFF : 0;

        var deltas = ItemVariationDeltas.Create(gdef, [coordinate]);

        Assert.IsNotNull(deltas);
        Assert.AreEqual(expected, deltas.GetDelta(outer, inner));
    }

    [TestMethod]
    [Requirement("FR-LYT-143")]
    public void ItemVariationDeltas_DamagedRows_GiveNothing()
    {
        // The data subtable claims 50 rows; only one fits.
        GdefTable gdef = Gdef(Classes(), store: VariationStore(claimedRows: 50));

        ItemVariationDeltas deltas = ItemVariationDeltas.Create(gdef, [16384])!;

        Assert.AreEqual(0, deltas.GetDelta(0, 40));
        Assert.AreEqual(0, deltas.GetDelta(3, 0));
        Assert.IsNull(ItemVariationDeltas.Create(Gdef(Classes()), [16384]));
    }

    // ------------------------------------------------------------------ the shaper

    [TestMethod]
    [Requirement("FR-LYT-141")]
    [Requirement("FR-LYT-143")]
    public void TextShaper_AppliesKerningAndMarkPositioning()
    {
        // kern: (a, b) -30 ignoring marks; mark: U+0301 on a. 'latn' has only 'TRK ', so the item is Turkish.
        byte[] gpos = LayoutTestData.LayoutTable(
            [("kern", [0]), ("mark", [1])],
            [
                LayoutTestData.Lookup(2, 8, Pair1(0x0004, 0, (A, [(B, [-30], [])]))),
                LayoutTestData.Lookup(4, 0, MarkBase(4, 1, [(M1, 0, new Anchor(40, 0))], [(A, [new Anchor(250, 650)])])),
            ]);
        FontFace face = Face(new Dictionary<int, int> { ['a'] = A, ['b'] = B, [0x0301] = M1 }, gpos, GdefBytes(Classes(), null, null));
        var request = new ShapingRequest(face, 12, TextDirection.LeftToRight, ScriptTag.Unspecified, LanguageSystemTag.FromLanguage("tr"), false);
        int advanceA = face.GetGlyphMetrics(A).Advance;
        int advanceB = face.GetGlyphMetrics(B).Advance;

        ShapedText shaped = TextShaper.Shared.Shape("áb", 0, 3, request);
        ShapedText rightToLeft = TextShaper.Shared.Shape("áb", 0, 3, request with { Direction = TextDirection.RightToLeft });

        GlyphPosition[] expected = [new(advanceA - 30, 0, 0, 0), new(0, 0, 250 - 40 - (advanceA - 30), 650), new(advanceB, 0, 0, 0)];
        CollectionAssert.AreEqual(expected, shaped.Positions.ToArray());

        // Visual order B M1 A: the mark comes before its base, whose pen it shares.
        CollectionAssert.AreEqual(new ushort[] { B, M1, A }, rightToLeft.GlyphIds.ToArray());
        GlyphPosition[] visual = rightToLeft.Positions.ToArray();
        Assert.AreEqual(advanceB + visual[1].XOffset + 40, advanceB + visual[2].XOffset + 250, "the mark anchor lands on the base anchor");
        Assert.AreEqual((0, 650), (visual[1].XAdvance, visual[1].YOffset));
    }

    [TestMethod]
    [Requirement("FR-LYT-143")]
    public void TextShaper_VerticalText_AttachesMarksBetweenVerticalOrigins()
    {
        byte[] gpos = LayoutTestData.LayoutTable(
            [("mark", [0])],
            [LayoutTestData.Lookup(4, 0, MarkBase(4, 1, [(M1, 0, new Anchor(40, 10))], [(A, [new Anchor(250, 650)])]))]);
        FontFace face = Face(new Dictionary<int, int> { ['a'] = A, ['b'] = B, [0x0301] = M1 }, gpos, GdefBytes(Classes(), null, null));
        var request = new ShapingRequest(face, 12, TextDirection.LeftToRight, ScriptTag.Unspecified, LanguageSystemTag.FromLanguage("tr"), true);

        ShapedText shaped = TextShaper.Shared.Shape("áb", 0, 3, request);

        // A point (x, y) of a glyph's outline lies at pen + offset + (x, y) - vertical origin, the vertical origin being half the
        // horizontal advance across and OriginY up; the pen moves down by the advances.
        GlyphPosition[] p = shaped.Positions.ToArray();
        (int X, int Y) Origin(ushort glyph)
        {
            return (face.GetGlyphMetrics(glyph).Advance / 2, face.GetGlyphMetrics(glyph, vertical: true).OriginY);
        }

        (int ox, int oy) = Origin(A);
        (int mx, int my) = Origin(M1);
        int markPenY = p[0].YAdvance;
        Assert.AreEqual(p[0].XOffset + 250 - ox, p[1].XOffset + 40 - mx);
        Assert.AreEqual(p[0].YOffset + 650 - oy, markPenY + p[1].YOffset + 10 - my);
        Assert.AreEqual((0, 0), (p[1].XAdvance, p[1].YAdvance));
        Assert.AreEqual(new GlyphPosition(0, -face.GetGlyphMetrics(A, vertical: true).Advance, 0, 0), p[0], "an unattached glyph keeps its vertical origin");
        Assert.AreEqual(0, p[2].XOffset);
    }

    // ------------------------------------------------------------------ writers

    /// <summary>An anchor: format 1, or format 3 with a variation-index table for x (delta set (0, <paramref name="XVariation"/>)).</summary>
    private sealed record Anchor(int X, int Y, int XVariation = -1);

    private static void WriteAnchor(TableWriter w, Anchor anchor)
    {
        int at = w.Position;
        if (anchor.XVariation < 0)
        {
            w.U16(1, anchor.X, anchor.Y);
            return;
        }

        w.U16(3, anchor.X, anchor.Y);
        int device = w.Offset16();
        w.U16(0);
        w.Here16(device, at);
        w.U16(0, anchor.XVariation, 0x8000);
    }

    private static Action<TableWriter> Single1(int format, int[] values, int[] coverage)
    {
        return w =>
        {
            int s = w.Position;
            w.U16(1);
            int field = w.Offset16();
            w.U16(format).U16(values);
            w.Here16(field, s);
            w.Coverage1(coverage);
        };
    }

    private static Action<TableWriter> Single2(int format, int[][] values, int[] coverage)
    {
        return w =>
        {
            int s = w.Position;
            w.U16(2);
            int field = w.Offset16();
            w.U16(format, values.Length);
            foreach (int[] value in values)
            {
                w.U16(value);
            }

            w.Here16(field, s);
            w.Coverage1(coverage);
        };
    }

    /// <summary>A single adjustment of format 1 with an x advance and a device or variation-index table for it.</summary>
    private static Action<TableWriter> SingleWithDevice(int glyph, int xAdvance, int first, int second, int deltaFormat, int? deltas)
    {
        return w =>
        {
            int s = w.Position;
            w.U16(1);
            int coverage = w.Offset16();
            w.U16(0x0044, xAdvance);
            int device = w.Offset16();
            w.Here16(device, s);
            w.U16(first, second, deltaFormat);
            if (deltas is { } words)
            {
                w.U16(words);
            }

            w.Here16(coverage, s);
            w.Coverage1(glyph);
        };
    }

    private static Action<TableWriter> Pair1(int format1, int format2, params (int First, (int Second, int[] Value1, int[] Value2)[] Pairs)[] sets)
    {
        return w =>
        {
            int s = w.Position;
            w.U16(1);
            int coverage = w.Offset16();
            w.U16(format1, format2, sets.Length);
            int[] fields = [.. sets.Select(_ => w.Offset16())];
            for (int i = 0; i < sets.Length; i++)
            {
                w.Here16(fields[i], s);
                w.U16(sets[i].Pairs.Length);
                foreach ((int second, int[] first, int[] secondValue) in sets[i].Pairs)
                {
                    w.U16(second).U16(first).U16(secondValue);
                }
            }

            w.Here16(coverage, s);
            w.Coverage1([.. sets.Select(static set => set.First)]);
        };
    }

    private static Action<TableWriter> Pair2(
        int format1,
        int format2,
        int[] coverage,
        (int Start, int End, int Class)[] classes1,
        (int Start, int End, int Class)[] classes2,
        int class1Count,
        int class2Count,
        int[][] records)
    {
        return w =>
        {
            int s = w.Position;
            w.U16(2);
            int coverageField = w.Offset16();
            w.U16(format1, format2);
            int classes1Field = w.Offset16();
            int classes2Field = w.Offset16();
            w.U16(class1Count, class2Count);
            foreach (int[] record in records)
            {
                w.U16(record);
            }

            w.Here16(coverageField, s);
            w.Coverage1(coverage);
            w.Here16(classes1Field, s);
            w.ClassDef2(classes1);
            w.Here16(classes2Field, s);
            w.ClassDef2(classes2);
        };
    }

    private static Action<TableWriter> Cursive(params (int Glyph, Anchor? Entry, Anchor? Exit)[] records)
    {
        return w =>
        {
            int s = w.Position;
            w.U16(1);
            int coverage = w.Offset16();
            w.U16(records.Length);
            var anchors = new List<(int Field, Anchor Anchor)>();
            foreach ((int _, Anchor? entry, Anchor? exit) in records)
            {
                int entryField = w.Offset16();
                int exitField = w.Offset16();
                if (entry is not null)
                {
                    anchors.Add((entryField, entry));
                }

                if (exit is not null)
                {
                    anchors.Add((exitField, exit));
                }
            }

            foreach ((int field, Anchor anchor) in anchors)
            {
                w.Here16(field, s);
                WriteAnchor(w, anchor);
            }

            w.Here16(coverage, s);
            w.Coverage1([.. records.Select(static r => r.Glyph)]);
        };
    }

    /// <summary>A mark-to-base (type 4) or mark-to-mark (type 6) subtable; marks and bases are given in glyph order.</summary>
    private static Action<TableWriter> MarkBase(int type, int classCount, (int Glyph, int Class, Anchor Anchor)[] marks, (int Glyph, Anchor?[] Anchors)[] bases)
    {
        Assert.IsTrue(type is 4 or 6);
        return w =>
        {
            int s = w.Position;
            w.U16(1);
            int markCoverage = w.Offset16();
            int baseCoverage = w.Offset16();
            w.U16(classCount);
            int markArray = w.Offset16();
            int baseArray = w.Offset16();
            w.Here16(markArray, s);
            WriteMarkArray(w, marks);
            w.Here16(baseArray, s);
            WriteAnchorMatrix(w, [.. bases.Select(static b => b.Anchors)]);
            w.Here16(markCoverage, s);
            w.Coverage1([.. marks.Select(static m => m.Glyph)]);
            w.Here16(baseCoverage, s);
            w.Coverage1([.. bases.Select(static b => b.Glyph)]);
        };
    }

    private static Action<TableWriter> MarkLigature(int classCount, (int Glyph, int Class, Anchor Anchor)[] marks, (int Glyph, Anchor[][] Components)[] ligatures)
    {
        return w =>
        {
            int s = w.Position;
            w.U16(1);
            int markCoverage = w.Offset16();
            int ligatureCoverage = w.Offset16();
            w.U16(classCount);
            int markArray = w.Offset16();
            int ligatureArray = w.Offset16();
            w.Here16(markArray, s);
            WriteMarkArray(w, marks);
            w.Here16(ligatureArray, s);
            int array = w.Position;
            w.U16(ligatures.Length);
            int[] fields = [.. ligatures.Select(_ => w.Offset16())];
            for (int i = 0; i < ligatures.Length; i++)
            {
                w.Here16(fields[i], array);
                WriteAnchorMatrix(w, [.. ligatures[i].Components.Select(static c => c.Cast<Anchor?>().ToArray())]);
            }

            w.Here16(markCoverage, s);
            w.Coverage1([.. marks.Select(static m => m.Glyph)]);
            w.Here16(ligatureCoverage, s);
            w.Coverage1([.. ligatures.Select(static l => l.Glyph)]);
        };
    }

    private static void WriteMarkArray(TableWriter w, (int Glyph, int Class, Anchor Anchor)[] marks)
    {
        int array = w.Position;
        w.U16(marks.Length);
        var fields = new List<int>();
        foreach ((int _, int markClass, Anchor _) in marks)
        {
            w.U16(markClass);
            fields.Add(w.Offset16());
        }

        for (int i = 0; i < marks.Length; i++)
        {
            w.Here16(fields[i], array);
            WriteAnchor(w, marks[i].Anchor);
        }
    }

    /// <summary>A base array, mark-2 array or ligature attach table: one row of anchors (one per class, null for none) per record.</summary>
    private static void WriteAnchorMatrix(TableWriter w, Anchor?[][] rows)
    {
        int matrix = w.Position;
        w.U16(rows.Length);
        var anchors = new List<(int Field, Anchor Anchor)>();
        foreach (Anchor?[] row in rows)
        {
            foreach (Anchor? anchor in row)
            {
                int field = w.Offset16();
                if (anchor is not null)
                {
                    anchors.Add((field, anchor));
                }
            }
        }

        foreach ((int field, Anchor anchor) in anchors)
        {
            w.Here16(field, matrix);
            WriteAnchor(w, anchor);
        }
    }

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

    /// <summary>
    /// An item variation store with one axis, the region 0..1 (peak 1) and one data subtable of word deltas: row 0 is 100, row 1 is -40;
    /// <paramref name="claimedRows"/> overstates the row count to damage it.
    /// </summary>
    private static Action<TableWriter> VariationStore(int claimedRows = 2)
    {
        return w =>
        {
            int store = w.Position;
            w.U16(1);
            int regions = w.Offset32();
            w.U16(1);
            int data = w.Offset32();
            w.Here32(regions, store);
            w.U16(1, 1, 0, 16384, 16384);
            w.Here32(data, store);
            w.U16(claimedRows, 1, 1, 0);
            w.U16(100, -40);
        };
    }

    /// <summary>An item variation store with one axis, regions 0..1 (peak 1) and -1..0 (peak -1), and one row: 100 (word) and -20 (byte).</summary>
    private static Action<TableWriter> MixedVariationStore()
    {
        return w =>
        {
            int store = w.Position;
            w.U16(1);
            int regions = w.Offset32();
            w.U16(1);
            int data = w.Offset32();
            w.Here32(regions, store);
            w.U16(1, 2, 0, 16384, 16384, -16384, -16384, 0);
            w.Here32(data, store);
            w.U16(1, 1, 2, 0, 1);
            w.U16(100).Bytes(unchecked((byte)-20));
        };
    }

    // ------------------------------------------------------------------ helpers

    /// <summary>A GPOS with the given lookups (and one feature naming lookup 0); every structure must parse without a fault.</summary>
    private static byte[] Gpos(params Action<TableWriter, int>[] lookups)
    {
        return LayoutTestData.LayoutTable([("test", [0])], lookups);
    }

    /// <summary>The GDEF glyph classes: A to C and X to Z bases, Lig a ligature, M1 to M3 marks.</summary>
    private static (int Glyph, int Class)[] Classes()
    {
        return [(A, 1), (B, 1), (C, 1), (X, 1), (Y, 1), (Z, 1), (M1, 3), (M2, 3), (M3, 3), (Lig, 2)];
    }

    private static GdefTable Gdef((int Glyph, int Class)[] classes, (int Glyph, int Class)[]? attachment = null, Action<TableWriter>? store = null)
    {
        (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = SfntTestFonts.NewReporter();
        var gdef = GdefTable.Parse(GdefBytes(classes, attachment, store), reporter);
        Assert.IsNotNull(gdef);
        Assert.IsEmpty(LayoutTestData.Faults(sink), LayoutTestData.Describe(sink));
        return gdef;
    }

    /// <summary>A GDEF of version 1.3: glyph classes, mark attachment classes and an item variation store.</summary>
    private static byte[] GdefBytes((int Glyph, int Class)[] classes, (int Glyph, int Class)[]? attachment, Action<TableWriter>? store)
    {
        var w = new TableWriter();
        w.U16(1, 3);
        int classField = w.Offset16();
        w.U16(0, 0);
        int attachmentField = w.Offset16();
        w.U16(0);
        int storeField = w.Offset32();
        w.Here16(classField, 0);
        w.ClassDef2([.. classes.OrderBy(static c => c.Glyph).Select(static c => (c.Glyph, c.Glyph, c.Class))]);
        if (attachment is not null)
        {
            w.Here16(attachmentField, 0);
            w.ClassDef2([.. attachment.OrderBy(static c => c.Glyph).Select(static c => (c.Glyph, c.Glyph, c.Class))]);
        }

        if (store is not null)
        {
            w.Here32(storeField, 0);
            store(w);
        }

        return w.ToArray();
    }

    private static ShapingBuffer Buffer(GdefTable? gdef, params int[] glyphs)
    {
        return Buffer(gdef, TextDirection.LeftToRight, false, glyphs);
    }

    /// <summary>
    /// A buffer of glyphs, one character and cluster each, with the global mask, the classes of the GDEF (marks M1 to M3 without one) and
    /// the default advances: 500 for bases, 600 for <see cref="Lig"/>, 200 for marks; downwards for vertical text.
    /// </summary>
    private static ShapingBuffer Buffer(GdefTable? gdef, TextDirection direction, bool vertical, params int[] glyphs)
    {
        var buffer = new ShapingBuffer(0, glyphs.Length, direction, vertical);
        for (int i = 0; i < glyphs.Length; i++)
        {
            Assert.IsTrue(buffer.TryAdd('x', i));
            ref GlyphInfo info = ref buffer.Info[i];
            info.GlyphId = (ushort)glyphs[i];
            info.Mask = FeaturePlan.GlobalMask;
            if (glyphs[i] is M1 or M2 or M3)
            {
                info.Properties |= GlyphProperties.Mark;
            }
        }

        GsubApplier.SetGlyphClasses(buffer, gdef);
        for (int i = 0; i < glyphs.Length; i++)
        {
            int advance = glyphs[i] switch
            {
                M1 or M2 or M3 => MarkAdvance,
                Lig => LigatureAdvance,
                _ => BaseAdvance,
            };
            buffer.Positions[i] = vertical ? new GlyphPosition(0, -advance, 0, 0) : new GlyphPosition(advance, 0, 0, 0);
        }

        return buffer;
    }

    private static GposApplier Apply(ShapingBuffer buffer, byte[] gpos, GdefTable? gdef = null, params int[] lookups)
    {
        return Apply(buffer, gpos, gdef, null, lookups);
    }

    private static GposApplier Apply(ShapingBuffer buffer, byte[] gpos, GdefTable? gdef, int[]? coordinates, params int[] lookups)
    {
        (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = SfntTestFonts.NewReporter();
        var table = GposTable.Parse(gpos, reporter);
        Assert.IsNotNull(table);
        LayoutValidationSummary summary = table.Validate();
        Assert.AreEqual(0, summary.InvalidLookupCount + summary.InvalidSubtableCount, LayoutTestData.Describe(sink));
        Assert.IsEmpty(LayoutTestData.Faults(sink), LayoutTestData.Describe(sink));
        var applier = new GposApplier(buffer, table, gdef, coordinates ?? []);
        int[] applied = lookups.Length == 0 ? [0] : lookups;
        foreach (int lookup in applied)
        {
            applier.ApplyLookup(lookup, FeaturePlan.GlobalMask);
        }

        return applier;
    }

    /// <summary>Ends positioning as the shaper does for most scripts: the advances of marks become zero, then the attachments are resolved.</summary>
    private static void Finish(GposApplier applier, ShapingBuffer buffer)
    {
        GposApplier.ZeroMarkAdvances(buffer);
        applier.Finish();
    }

    private static void AssertPositions(ShapingBuffer buffer, params GlyphPosition[] expected)
    {
        CollectionAssert.AreEqual(expected, buffer.Positions.ToArray());
    }

    /// <summary>
    /// Asserts that a point of one glyph lands on a point of another where a renderer draws them: glyphs in visual order (reversed for a
    /// right-to-left buffer), each at the pen plus its offset, the pen moving by the advances.
    /// </summary>
    private static void AssertJoined(ShapingBuffer buffer, int first, Anchor firstPoint, int second, Anchor secondPoint)
    {
        GlyphPosition[] positions = buffer.Positions.ToArray();
        int count = positions.Length;
        int[] order = buffer.Direction == TextDirection.RightToLeft ? [.. Enumerable.Range(0, count).Reverse()] : [.. Enumerable.Range(0, count)];
        var origins = new (long X, long Y)[count];
        long penX = 0;
        long penY = 0;
        foreach (int i in order)
        {
            origins[i] = (penX + positions[i].XOffset, penY + positions[i].YOffset);
            penX += positions[i].XAdvance;
            penY += positions[i].YAdvance;
        }

        Assert.AreEqual(
            (origins[second].X + secondPoint.X, origins[second].Y + secondPoint.Y),
            (origins[first].X + firstPoint.X, origins[first].Y + firstPoint.Y),
            "glyph " + first + " and glyph " + second + " meet at their anchors");
    }

    /// <summary>A face with the tables of the bundled Noto Sans Hebrew but its own <c>cmap</c>, <c>GPOS</c> and <c>GDEF</c>, and no <c>GSUB</c>.</summary>
    private static FontFace Face(Dictionary<int, int> map, byte[] gpos, byte[] gdef)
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
        tables.Add(("GPOS", gpos));
        tables.Add(("GDEF", gdef));
        var sink = new CollectingDiagnosticsSink();
        IReadOnlyList<FontFace> faces = FontFace.Load(SfntTestFonts.Font(SfntTestFonts.TrueType, tables), new FontLoadOptions { Diagnostics = sink });
        Assert.HasCount(1, faces, string.Join("; ", sink.Diagnostics.Select(static d => d.Code.Value + " " + d.Message)));
        Assert.IsGreaterThan(Lig, faces[0].GlyphCount);
        return faces[0];
    }
}
