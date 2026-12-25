// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Lint.Rules;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Accessibility;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Agent.Refs;

namespace PowerSharp.Tests.Agent.Lint;

/// <summary>
/// PSL3811, the reading order rule (T38.04.04), run through <see cref="DeckLinter"/> with a module of its own, so that the tests do not depend
/// on which rules the core module registers. Slide IDs of the fixtures start at 256. Positions are in EMU and small, to keep the arithmetic
/// that the expectations rest on in the head: rectangles are written as x, y, width, height.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIX-050")]
public sealed class ReadingOrderRuleTests
{
    // The message template of the code registry.
    private const string Template = "Reading order differs from visual order by more than a threshold (WCAG 1.3.2).";

    private static readonly LintRuleRegistry s_registry = new LintRuleRegistryBuilder().Add(new ReadingOrderModule()).Build();

    // ---- What the rule declares ----

    [TestMethod]
    public void Descriptor_DeclaresTheRuleAndItsThresholds()
    {
        LintRuleDescriptor descriptor = ReadingOrderRule.All.Single().Descriptor;

        Assert.AreEqual("PSL3811", descriptor.Id);
        Assert.AreEqual(LintRuleTarget.Slide, descriptor.Target);
        Assert.AreEqual(DiagnosticSeverity.Warning, descriptor.DefaultSeverity);
        Assert.IsFalse(descriptor.RequiresLayout);
        Assert.IsTrue(descriptor.EnabledByDefault);
        CollectionAssert.AreEqual(
            new[] { ("maxMisorderedPercent", 10.0, 0.0, 100.0), ("rowOverlapPercent", 50.0, 1.0, 100.0) },
            descriptor.Thresholds.Select(static threshold => (threshold.Name, threshold.DefaultValue, threshold.Minimum, threshold.Maximum)).ToArray());
    }

    // ---- Reporting ----

    [TestMethod]
    public void Slide_ReadInVisualOrder_HasNoFinding()
    {
        using Presentation presentation = NewDeck(out Slide slide);
        _ = AddText(slide.Shapes.Shapes, "title", 0, 0, 1000, 100);
        _ = AddText(slide.Shapes.Shapes, "left", 0, 200, 500, 100);
        _ = AddText(slide.Shapes.Shapes, "right", 600, 200, 400, 100);

        Assert.IsEmpty(Run(presentation));
    }

    [TestMethod]
    public void Slide_WithTheTitleReadLast_IsReportedWithTheMeasuredValuesAndTheSuggestedOrder()
    {
        using Presentation presentation = NewDeck(out Slide slide);
        RefFixtures.TextShape body = AddText(slide.Shapes.Shapes, "body", 0, 400, 1000, 100);
        RefFixtures.TextShape subtitle = AddText(slide.Shapes.Shapes, "subtitle", 0, 200, 1000, 100);
        RefFixtures.TextShape title = AddText(slide.Shapes.Shapes, "title", 0, 0, 1000, 100);

        LintFinding finding = Run(presentation).Single();

        // Three shapes in three rows, read from the bottom to the top: every one of the 3 pairs is the wrong way round.
        string order = Id(title) + " " + Id(subtitle) + " " + Id(body);
        Assert.AreEqual("PSL3811", finding.RuleId);
        Assert.AreEqual(DiagnosticSeverity.Warning, finding.Severity);
        Assert.AreEqual("slide:256", finding.Ref.ToString());
        Assert.AreEqual(
            Template
            + " Read in the order of the shape tree, 3 of 3 pairs of the 3 shapes are out of visual order (100%, limit 10%). "
            + "Visual order is rows from top to bottom, each from left to right. Suggested reading order, as shape IDs: " + order + ".",
            finding.Message);
        CollectionAssert.AreEqual(
            new[] { "shapes=3", "comparablePairs=3", "misorderedPairs=3", "misorderedPercent=100", "direction=left to right", "suggestedOrder=" + order },
            finding.Values.Select(static value => value.Name + "=" + value).ToArray());
        Assert.AreEqual("maxMisorderedPercent=10 rowOverlapPercent=50", string.Join(' ', finding.Thresholds.Select(static value => value.Name + "=" + value)));
        var fix = (FixReadingOrderOperation)finding.SuggestedOps.Single();
        Assert.AreEqual("slide:256", fix.Targets!.Single());
        Assert.AreEqual(ApplyStatus.Applied, presentation.Apply(finding.SuggestedOps).Status);
        Assert.IsEmpty(Run(presentation));
    }

    // Moving a shape before the one that it covers would hide it, so nothing is suggested that does not help.
    [TestMethod]
    [Requirement("FR-ENH-221")]
    public void Slide_WhoseShapesOverlap_IsReportedWithoutAnOperation()
    {
        using Presentation presentation = NewDeck(out Slide slide);
        _ = AddText(slide.Shapes.Shapes, "panel", 0, 100, 1000, 500);
        _ = AddText(slide.Shapes.Shapes, "label", 0, 0, 1000, 200);

        Assert.IsEmpty(Run(presentation).Single().SuggestedOps);
    }

    // The layout Picture with Caption: the picture is left of the title, and the caption is below the title.
    [TestMethod]
    [Requirement("FR-ENH-221")]
    [DataRow(PlaceholderType.Title, "title picture caption", false)]
    [DataRow(PlaceholderType.CenteredTitle, "title picture caption", false)]
    [DataRow(PlaceholderType.Title, "picture title caption", true)]
    [DataRow(PlaceholderType.Title, "title caption picture", true)]
    [DataRow(PlaceholderType.Body, "title picture caption", true)]
    public void TitlePlaceholder_ComesFirstWhereverItIs(PlaceholderType type, string tree, bool isReported)
    {
        using Presentation presentation = NewDeck(out Slide slide);
        foreach (string name in tree.Split(' '))
        {
            RefFixtures.TextShape shape = name switch
            {
                "picture" => AddText(slide.Shapes.Shapes, name, 0, 0, 500, 400),
                "title" => AddText(slide.Shapes.Shapes, name, 600, 0, 200, 100),
                _ => AddText(slide.Shapes.Shapes, name, 600, 200, 200, 200),
            };
            if (name == "title")
            {
                shape.Placeholder = new Placeholder(type);
            }
        }

        Assert.HasCount(isReported ? 1 : 0, Run(presentation));
    }

    [TestMethod]
    public void Threshold_IsReportedOnlyAboveTheMaximum()
    {
        // Five rows read as 1, 0, 2, 3, 4: one pair of the 10 is the wrong way round, which is exactly 10%.
        using Presentation presentation = NewDeck(out Slide slide);
        long[] rows = [1, 0, 2, 3, 4];
        foreach (long row in rows)
        {
            _ = AddText(slide.Shapes.Shapes, "row" + row.ToString(CultureInfo.InvariantCulture), 0, row * 200, 1000, 100);
        }

        Assert.IsEmpty(Run(presentation), "10% is not more than 10%");
        LintFinding above = Run(presentation, WithThresholds(("maxMisorderedPercent", 9.99))).Single();
        Assert.AreEqual("1", Value(above, "misorderedPairs"));
        Assert.AreEqual("10", Value(above, "comparablePairs"));
        Assert.AreEqual("10", Value(above, "misorderedPercent"));
        Assert.AreEqual("9.99", Value(above, "maxMisorderedPercent", fromThresholds: true));
        Assert.HasCount(1, Run(presentation, WithThresholds(("maxMisorderedPercent", 0))));
    }

    // ---- Rows ----

    [TestMethod]
    [DataRow(0L, true)]
    [DataRow(50L, true)]
    [DataRow(51L, false)]
    [DataRow(99L, false)]
    [DataRow(100L, false)]
    public void Rows_JoinAtHalfTheSmallerHeight(long lowerShapeTop, bool isReported)
    {
        // First in the tree is shape A at the right, 100 high, from 0 to 100. Second is shape B at the left, 100 high, from lowerShapeTop to
        // lowerShapeTop + 100. They overlap by 100 - lowerShapeTop, and the rows join at 50, half of the smaller height. In one row B is
        // visually first and the tree reads A first, so the pair is wrong; in two rows A is the upper one, as the tree reads it.
        using Presentation presentation = NewDeck(out Slide slide);
        _ = AddText(slide.Shapes.Shapes, "A", 300, 0, 100, 100);
        _ = AddText(slide.Shapes.Shapes, "B", 100, lowerShapeTop, 100, 100);

        Assert.AreEqual(isReported ? 1 : 0, Run(presentation).Length);
    }

    [TestMethod]
    public void RowOverlapThreshold_MovesTheBoundary()
    {
        using Presentation presentation = NewDeck(out Slide slide);
        _ = AddText(slide.Shapes.Shapes, "A", 300, 0, 100, 100);
        _ = AddText(slide.Shapes.Shapes, "B", 100, 51, 100, 100);

        Assert.IsEmpty(Run(presentation));
        Assert.HasCount(1, Run(presentation, WithThresholds(("rowOverlapPercent", 49))));
        Assert.IsEmpty(Run(presentation, WithThresholds(("rowOverlapPercent", 49.5))));
    }

    [TestMethod]
    public void VisualOrder_ForRowsThatOverlapOnlyInAChain_DoesNotDependOnTheOrderInTheTree()
    {
        // P at 0 to 100, Q at 50 to 150 (50 overlap with P: the same row), R at 100 to 200: it overlaps Q by 50, which would join it to Q's row if
        // the tolerance were a comparison of neighbours, but it does not overlap P at all and P starts the row. So the rows are {P, Q} and {R},
        // and the visual order is P (left 0), Q (left 200), R, whatever the order of the tree.
        (string Name, long X, long Y)[] shapes = [("P", 0, 0), ("Q", 200, 50), ("R", 100, 100)];
        string[] expectedOrder = ["P", "Q", "R"];
        int[][] permutations = [[0, 1, 2], [0, 2, 1], [1, 0, 2], [1, 2, 0], [2, 0, 1], [2, 1, 0]];
        foreach (int[] permutation in permutations)
        {
            using Presentation presentation = NewDeck(out Slide slide);
            var names = new Dictionary<string, string>();
            foreach (int index in permutation)
            {
                RefFixtures.TextShape shape = AddText(slide.Shapes.Shapes, shapes[index].Name, shapes[index].X, shapes[index].Y, 100, 100);
                names[Id(shape)] = shapes[index].Name;
            }

            LintFinding[] findings = Run(presentation);
            string label = string.Join(' ', permutation.Select(index => shapes[index].Name));

            // The pairs the wrong way round in the tree order, counted by hand from the permutation: positions of P, Q and R are 0, 1, 2.
            long inversions = 0;
            for (int i = 0; i < permutation.Length; i++)
            {
                for (int j = i + 1; j < permutation.Length; j++)
                {
                    inversions += permutation[i] > permutation[j] ? 1 : 0;
                }
            }

            if (inversions == 0)
            {
                Assert.IsEmpty(findings, label);
                continue;
            }

            LintFinding finding = findings.Single();
            Assert.AreEqual(inversions.ToString(CultureInfo.InvariantCulture), Value(finding, "misorderedPairs"), label);
            Assert.AreEqual("3", Value(finding, "comparablePairs"), label);
            string[] suggested = [.. Value(finding, "suggestedOrder").Split(' ').Select(id => names[id])];
            CollectionAssert.AreEqual(expectedOrder, suggested, label);
        }
    }

    [TestMethod]
    public void VisualOrder_WithinARow_GoesByLeftEdgeThenTop()
    {
        // Two shapes at the same left edge in one row: the upper one is first. The tree reads the lower one first.
        using Presentation presentation = NewDeck(out Slide slide);
        RefFixtures.TextShape lower = AddText(slide.Shapes.Shapes, "lower", 0, 30, 100, 100);
        RefFixtures.TextShape upper = AddText(slide.Shapes.Shapes, "upper", 0, 0, 100, 100);

        LintFinding finding = Run(presentation).Single();

        Assert.AreEqual(Id(upper) + " " + Id(lower), Value(finding, "suggestedOrder"));
    }

    [TestMethod]
    public void RightToLeftDeck_GoesFromTheRightEdge()
    {
        // The tree reads the right shape first and then the left one, which is the visual order of a right-to-left deck and not of a left-to-right one.
        using Presentation rightToLeft = NewDeck(out Slide slide);
        rightToLeft.Settings.RightToLeft = true;
        _ = AddText(slide.Shapes.Shapes, "right", 600, 0, 400, 100);
        _ = AddText(slide.Shapes.Shapes, "left", 0, 0, 500, 100);
        Assert.IsEmpty(Run(rightToLeft));

        using Presentation leftToRight = NewDeck(out Slide other);
        RefFixtures.TextShape right = AddText(other.Shapes.Shapes, "right", 600, 0, 400, 100);
        RefFixtures.TextShape left = AddText(other.Shapes.Shapes, "left", 0, 0, 500, 100);
        LintFinding finding = Run(leftToRight).Single();
        Assert.AreEqual("left to right", Value(finding, "direction"));
        Assert.AreEqual(Id(left) + " " + Id(right), Value(finding, "suggestedOrder"));
    }

    [TestMethod]
    public void RightToLeftDeck_ReportsTheLeftToRightTree()
    {
        using Presentation presentation = NewDeck(out Slide slide);
        presentation.Settings.RightToLeft = true;
        RefFixtures.TextShape left = AddText(slide.Shapes.Shapes, "left", 0, 0, 500, 100);
        RefFixtures.TextShape right = AddText(slide.Shapes.Shapes, "right", 600, 0, 400, 100);

        LintFinding finding = Run(presentation).Single();

        Assert.AreEqual("right to left", Value(finding, "direction"));
        Assert.AreEqual(Id(right) + " " + Id(left), Value(finding, "suggestedOrder"));
        Assert.Contains("each from right to left.", finding.Message);
    }

    [TestMethod]
    public void IdenticalRectangles_AreNotWrongInAnyOrder()
    {
        using Presentation presentation = NewDeck(out Slide slide);
        _ = AddText(slide.Shapes.Shapes, "first", 0, 0, 100, 100);
        _ = AddText(slide.Shapes.Shapes, "second", 0, 0, 100, 100);
        _ = AddText(slide.Shapes.Shapes, "third", 0, 0, 100, 100);

        Assert.IsEmpty(Run(presentation));
    }

    [TestMethod]
    public void IdenticalRectangles_AreOneVisualPlaceInTheCount()
    {
        // X1 and X2 are one place below Y, and the tree reads them before Y: pairs (X1, Y) and (X2, Y) are wrong, the pair (X1, X2) is not counted.
        using Presentation presentation = NewDeck(out Slide slide);
        RefFixtures.TextShape x1 = AddText(slide.Shapes.Shapes, "X1", 0, 500, 100, 100);
        RefFixtures.TextShape x2 = AddText(slide.Shapes.Shapes, "X2", 0, 500, 100, 100);
        RefFixtures.TextShape y = AddText(slide.Shapes.Shapes, "Y", 0, 0, 100, 100);

        LintFinding finding = Run(presentation).Single();

        Assert.AreEqual("2", Value(finding, "misorderedPairs"));
        Assert.AreEqual("2", Value(finding, "comparablePairs"));
        Assert.AreEqual("100", Value(finding, "misorderedPercent"));
        Assert.AreEqual(Id(y) + " " + Id(x1) + " " + Id(x2), Value(finding, "suggestedOrder"), "Shapes in one place keep the order of the tree");
    }

    // ---- Positions ----

    [TestMethod]
    public void Positions_OfShapesInGroups_AreThoseOnTheSlide()
    {
        // The group is twice as large as its child space, so the child at local y = 100 is at y = 200 on the slide, below S at y = 150. In the child
        // space it would be above S. The tree reads S first, which is the visual order.
        using Presentation presentation = NewDeck(out Slide slide);
        _ = AddText(slide.Shapes.Shapes, "S", 0, 150, 100, 100);
        GroupShape group = NewGroup(0, 0, 2000, 2000, 0, 0, 1000, 1000);
        slide.Shapes.Shapes.Add(group);
        _ = AddText(group.Shapes, "C", 0, 100, 50, 50);

        Assert.IsEmpty(Run(presentation));
    }

    [TestMethod]
    public void Groups_TakeNoPartAndTheirShapesFollowThemInTheTree()
    {
        // The tree reads the shape C of the group first and then S, and on the slide S (y = 150) is above C (y = 200): both shapes count, the group does not.
        using Presentation presentation = NewDeck(out Slide slide);
        GroupShape group = NewGroup(0, 0, 2000, 2000, 0, 0, 1000, 1000);
        slide.Shapes.Shapes.Add(group);
        RefFixtures.TextShape c = AddText(group.Shapes, "C", 0, 100, 50, 50);
        RefFixtures.TextShape s = AddText(slide.Shapes.Shapes, "S", 0, 150, 100, 100);

        LintFinding finding = Run(presentation).Single();

        Assert.AreEqual("2", Value(finding, "shapes"));
        Assert.AreEqual("1", Value(finding, "comparablePairs"));
        Assert.AreEqual(Id(s) + " " + Id(c), Value(finding, "suggestedOrder"));
    }

    [TestMethod]
    public void Positions_OfRotatedShapes_AreTheirRotatedBounds()
    {
        // R is 400 wide and 100 high at (0, 300), turned by 90 degrees about its center (200, 350): its bounds are x 150 to 250 and y 150 to 550. S is at
        // (500, 200), 100 by 100, and the tree reads it first. By its bounds R is the left shape of the row of S (the overlap of 100 is all of S's
        // height); by its frame, y 300, it would be a row below S, which is the order of the tree.
        using Presentation presentation = NewDeck(out Slide slide);
        RefFixtures.TextShape s = AddText(slide.Shapes.Shapes, "S", 500, 200, 100, 100);
        RefFixtures.TextShape r = AddText(slide.Shapes.Shapes, "R", 0, 300, 400, 100);
        r.DeclaredTransform = r.DeclaredTransform! with { Rotation = new Angle(90 * 60_000) };

        LintFinding finding = Run(presentation).Single();

        Assert.AreEqual(Id(r) + " " + Id(s), Value(finding, "suggestedOrder"));
    }

    // ---- What takes part ----

    [TestMethod]
    [DataRow("control", true)]
    [DataRow("hidden", false)]
    [DataRow("hiddenGroup", false)]
    [DataRow("nestedHiddenGroup", false)]
    [DataRow("decorative", false)]
    [DataRow("connector", false)]
    [DataRow("ink", false)]
    [DataRow("inkActions", false)]
    [DataRow("noWidth", false)]
    [DataRow("noHeight", false)]
    [DataRow("noFrame", false)]
    [DataRow("dateTime", false)]
    [DataRow("slideNumber", false)]
    [DataRow("footer", false)]
    [DataRow("header", false)]
    [DataRow("emptyPlaceholder", false)]
    [DataRow("blankPlaceholder", false)]
    [DataRow("filledPlaceholder", true)]
    [DataRow("emptyTextBox", false)]
    [DataRow("emptyTextBoxWithAltText", true)]
    [DataRow("emptyTextBoxWithAltTextTitle", true)]
    [DataRow("emptyTextBoxWithBlankAltText", false)]
    [DataRow("fieldWithText", true)]
    [DataRow("fieldWithoutText", false)]
    [DataRow("picture", true)]
    [DataRow("table", true)]
    [DataRow("chart", true)]
    [DataRow("groupedText", true)]
    public void Participation_OfAShapeThatTheTreeReadsAfterTheOneBelowIt(string variant, bool takesPart)
    {
        // "lower" is first in the tree and below; the variant is second in the tree and above. If it takes part, the pair is the wrong way round.
        using Presentation presentation = NewDeck(out Slide slide);
        _ = AddText(slide.Shapes.Shapes, "lower", 0, 500, 1000, 100);

        AddUpper(slide, variant);

        Assert.AreEqual(takesPart ? 1 : 0, Run(presentation).Length, variant);
    }

    [TestMethod]
    public void Participation_OfAShapeAfterAHiddenGroupLeavesTheOthersCounted()
    {
        // The hidden group has a shape above "lower", and "visible" is above it too: only "visible" and "lower" take part.
        using Presentation presentation = NewDeck(out Slide slide);
        _ = AddText(slide.Shapes.Shapes, "lower", 0, 500, 1000, 100);
        GroupShape group = NewGroup(0, 0, 1000, 1000, 0, 0, 1000, 1000);
        group.IsHidden = true;
        slide.Shapes.Shapes.Add(group);
        _ = AddText(group.Shapes, "inGroup", 0, 0, 100, 100);
        RefFixtures.TextShape visible = AddText(slide.Shapes.Shapes, "visible", 0, 100, 100, 100);

        LintFinding finding = Run(presentation).Single();

        Assert.AreEqual("2", Value(finding, "shapes"));
        Assert.StartsWith(Id(visible) + " ", Value(finding, "suggestedOrder"));
    }

    [TestMethod]
    public void Slide_WithFewerThanTwoShapes_HasNoFinding()
    {
        using Presentation presentation = NewDeck(out _);
        Slide one = RefFixtures.AddSlide(presentation);
        _ = AddText(one.Shapes.Shapes, "only", 0, 0, 100, 100);

        Assert.IsEmpty(Run(presentation));
    }

    // ---- Options ----

    [TestMethod]
    public void Scope_LimitsTheFindingsToTheSlidesInIt()
    {
        using Presentation presentation = NewDeck(out Slide first);
        Slide second = RefFixtures.AddSlide(presentation);
        foreach (Slide slide in new[] { first, second })
        {
            _ = AddText(slide.Shapes.Shapes, "lower", 0, 500, 1000, 100);
            _ = AddText(slide.Shapes.Shapes, "upper", 0, 0, 1000, 100);
        }

        Assert.AreEqual("slide:256 slide:257", string.Join(' ', Run(presentation).Select(static finding => finding.Ref.ToString())));
        LintFinding scoped = Run(presentation, new LintOptions { Scope = [ElementRef.Parse("slide:257")] }).Single();
        Assert.AreEqual("slide:257", scoped.Ref.ToString());
    }

    // ---- Larger slides ----

    [TestMethod]
    public void LargeSlide_ReadFromTheBottomToTheTop_IsEveryPairWrong()
    {
        const int Count = 3000;
        using Presentation presentation = NewDeck(out Slide slide);
        for (int i = Count - 1; i >= 0; i--)
        {
            _ = AddText(slide.Shapes.Shapes, "s" + i.ToString(CultureInfo.InvariantCulture), 0, i * 200L, 1000, 100);
        }

        LintFinding finding = Run(presentation).Single();

        // 3000 · 2999 / 2 pairs.
        Assert.AreEqual("4498500", Value(finding, "misorderedPairs"));
        Assert.AreEqual("4498500", Value(finding, "comparablePairs"));
        Assert.AreEqual("100", Value(finding, "misorderedPercent"));
        Assert.AreEqual(Count.ToString(CultureInfo.InvariantCulture), Value(finding, "shapes"));
    }

    [TestMethod]
    public void RandomOrder_CountsTheSamePairsAsAPairByPairCheck()
    {
        const int Count = 300;
        var random = new Random(20261218);
        int[] positions = [.. Enumerable.Range(0, Count).OrderBy(_ => random.Next())];
        using Presentation presentation = NewDeck(out Slide slide);
        foreach (int position in positions)
        {
            _ = AddText(slide.Shapes.Shapes, "s" + position.ToString(CultureInfo.InvariantCulture), (position % 7) * 10L, position * 200L, 100, 100);
        }

        long inversions = 0;
        for (int i = 0; i < Count; i++)
        {
            for (int j = i + 1; j < Count; j++)
            {
                inversions += positions[i] > positions[j] ? 1 : 0;
            }
        }

        LintFinding finding = Run(presentation).Single();

        Assert.AreEqual(inversions.ToString(CultureInfo.InvariantCulture), Value(finding, "misorderedPairs"));
        Assert.AreEqual(((long)Count * (Count - 1) / 2).ToString(CultureInfo.InvariantCulture), Value(finding, "comparablePairs"));
    }

    [TestMethod]
    public void SuggestedOrder_OfALongList_IsCutLikeEveryTextValue()
    {
        using Presentation presentation = NewDeck(out Slide slide);
        for (int i = 29; i >= 0; i--)
        {
            _ = AddText(slide.Shapes.Shapes, "s" + i.ToString(CultureInfo.InvariantCulture), 0, i * 200L, 1000, 100);
        }

        string order = Value(Run(presentation).Single(), "suggestedOrder");

        Assert.AreEqual(MessageText.MaxValueLength + MessageText.Ellipsis.Length, order.Length);
        Assert.IsTrue(order.EndsWith(MessageText.Ellipsis, StringComparison.Ordinal));
    }

    // ---- Visual order on raw rectangles ----

    [TestMethod]
    public void VisualReadingOrder_OfNothingAndOfOneRectangle()
    {
        var none = VisualReadingOrder.Arrange([], false, 50, CancellationToken.None);
        Assert.IsEmpty(none.Sequence);
        Assert.AreEqual(0, none.RankCount);
        Assert.AreEqual((0L, 0L), none.CountMisorderedPairs(CancellationToken.None));

        var one = VisualReadingOrder.Arrange([new ReadingBox(0, 0, 10, 10)], false, 50, CancellationToken.None);
        Assert.AreEqual(0, one.Sequence.Single());
        Assert.AreEqual((0L, 0L), one.CountMisorderedPairs(CancellationToken.None));
    }

    [TestMethod]
    public void VisualReadingOrder_IsTheSameForEveryOrderOfTheInput()
    {
        // A 2 × 2 grid with the right column a little lower than the left: a is 0 to 100 and c is 5 to 105 (95 overlap: one row), b is 120 to
        // 220 and does not overlap a (a second row, with d at 125 to 225). Visual order is a, c, b, d.
        ReadingBox a = new(0, 0, 100, 100);
        ReadingBox b = new(0, 120, 100, 220);
        ReadingBox c = new(200, 5, 300, 105);
        ReadingBox d = new(200, 125, 300, 225);
        ReadingBox[] all = [a, b, c, d];
        ReadingBox[] expected = [a, c, b, d];
        int[][] permutations = Permutations(4);
        foreach (int[] permutation in permutations)
        {
            ReadingBox[] input = [.. permutation.Select(index => all[index])];
            var order = VisualReadingOrder.Arrange(input, false, 50, CancellationToken.None);
            CollectionAssert.AreEqual(expected, order.Sequence.Select(index => input[index]).ToArray(), string.Join(' ', permutation));
        }
    }

    [TestMethod]
    public void VisualReadingOrder_StopsWhenCancelled()
    {
        using var source = new CancellationTokenSource();
        source.Cancel();
        ReadingBox[] boxes = [.. Enumerable.Range(0, 10).Select(static i => new ReadingBox(0, i * 200L, 100, (i * 200L) + 100))];

        _ = Assert.ThrowsExactly<OperationCanceledException>(() => VisualReadingOrder.Arrange(boxes, false, 50, source.Token));
        var order = VisualReadingOrder.Arrange(boxes, false, 50, CancellationToken.None);
        _ = Assert.ThrowsExactly<OperationCanceledException>(() => order.CountMisorderedPairs(source.Token));
    }

    // ---- Helpers ----

    private static void AddUpper(Slide slide, string variant)
    {
        ShapeCollection shapes = slide.Shapes.Shapes;
        switch (variant)
        {
            case "control":
                _ = AddText(shapes, "upper", 0, 0, 1000, 100);
                break;
            case "hidden":
                AddText(shapes, "upper", 0, 0, 1000, 100).IsHidden = true;
                break;
            case "hiddenGroup":
                {
                    GroupShape group = NewGroup(0, 0, 1000, 1000, 0, 0, 1000, 1000);
                    group.IsHidden = true;
                    shapes.Add(group);
                    _ = AddText(group.Shapes, "upper", 0, 0, 1000, 100);
                    break;
                }

            case "nestedHiddenGroup":
                {
                    GroupShape outer = NewGroup(0, 0, 1000, 1000, 0, 0, 1000, 1000);
                    outer.IsHidden = true;
                    shapes.Add(outer);
                    GroupShape inner = NewGroup(0, 0, 1000, 1000, 0, 0, 1000, 1000);
                    outer.Shapes.Add(inner);
                    _ = AddText(inner.Shapes, "upper", 0, 0, 1000, 100);
                    break;
                }

            case "groupedText":
                {
                    GroupShape group = NewGroup(0, 0, 1000, 1000, 0, 0, 1000, 1000);
                    shapes.Add(group);
                    _ = AddText(group.Shapes, "upper", 0, 0, 1000, 100);
                    break;
                }

            case "decorative":
                AddText(shapes, "upper", 0, 0, 1000, 100).IsDecorative = true;
                break;
            case "connector":
                AddKind(shapes, ShapeKind.Connector, 0, 0, 1000, 100);
                break;
            case "ink":
                AddKind(shapes, ShapeKind.Ink, 0, 0, 1000, 100);
                break;
            case "inkActions":
                AddKind(shapes, ShapeKind.InkActions, 0, 0, 1000, 100);
                break;
            case "picture":
                AddKind(shapes, ShapeKind.Picture, 0, 0, 1000, 100);
                break;
            case "table":
                AddKind(shapes, ShapeKind.Table, 0, 0, 1000, 100);
                break;
            case "chart":
                AddKind(shapes, ShapeKind.Chart, 0, 0, 1000, 100);
                break;
            case "noWidth":
                _ = AddText(shapes, "upper", 0, 0, 0, 100);
                break;
            case "noHeight":
                _ = AddText(shapes, "upper", 0, 0, 1000, 0);
                break;
            case "noFrame":
                shapes.Add(NewText("upper", "text"));
                break;
            case "dateTime":
                AddPlaceholder(shapes, PlaceholderType.DateTime, "12/18/2026");
                break;
            case "slideNumber":
                AddPlaceholder(shapes, PlaceholderType.SlideNumber, "7");
                break;
            case "footer":
                AddPlaceholder(shapes, PlaceholderType.Footer, "Confidential");
                break;
            case "header":
                AddPlaceholder(shapes, PlaceholderType.Header, "Header");
                break;
            case "emptyPlaceholder":
                AddPlaceholder(shapes, PlaceholderType.Body, null);
                break;
            case "blankPlaceholder":
                AddPlaceholder(shapes, PlaceholderType.Body, " \u200B\u2060\uFEFF\t");
                break;
            case "filledPlaceholder":
                AddPlaceholder(shapes, PlaceholderType.Body, "Text");
                break;
            case "emptyTextBox":
                _ = AddText(shapes, "upper", 0, 0, 1000, 100, text: null);
                break;
            case "emptyTextBoxWithAltText":
                AddText(shapes, "upper", 0, 0, 1000, 100, text: null).AltText = "A diagram";
                break;
            case "emptyTextBoxWithAltTextTitle":
                AddText(shapes, "upper", 0, 0, 1000, 100, text: null).AltTextTitle = "Diagram";
                break;
            case "emptyTextBoxWithBlankAltText":
                {
                    RefFixtures.TextShape shape = AddText(shapes, "upper", 0, 0, 1000, 100, text: null);
                    shape.AltText = "  ";
                    shape.AltTextTitle = string.Empty;
                    break;
                }

            case "fieldWithText":
            case "fieldWithoutText":
                {
                    RefFixtures.TextShape shape = AddText(shapes, "upper", 0, 0, 1000, 100, text: null);
                    TextField field = shape.EnsureTextBody().Paragraphs[0].AppendField(FieldType.SlideNumber);
                    field.CachedText = variant == "fieldWithText" ? "7" : string.Empty;
                    break;
                }

            default:
                throw new ArgumentOutOfRangeException(nameof(variant), variant, "Unknown variant.");
        }
    }

    private static Presentation NewDeck(out Slide slide)
    {
        Presentation presentation = RefFixtures.NewPresentation();
        slide = RefFixtures.AddSlide(presentation);
        return presentation;
    }

    private static RefFixtures.TextShape NewText(string name, string? text)
    {
        var shape = new RefFixtures.TextShape { Name = name };
        if (text is not null)
        {
            _ = shape.EnsureTextBody().Paragraphs[0].AppendRun(text);
        }

        return shape;
    }

    private static RefFixtures.TextShape AddText(ShapeCollection shapes, string name, long x, long y, long width, long height, string? text = "text")
    {
        RefFixtures.TextShape shape = NewText(name, text);
        shape.DeclaredTransform = new DeclaredTransform(new Point2D(new Length(x), new Length(y)), new Size2D(new Length(width), new Length(height)), null, null, null);
        shapes.Add(shape);
        return shape;
    }

    private static void AddKind(ShapeCollection shapes, ShapeKind kind, long x, long y, long width, long height)
    {
        var shape = new KindShape(kind)
        {
            DeclaredTransform = new DeclaredTransform(new Point2D(new Length(x), new Length(y)), new Size2D(new Length(width), new Length(height)), null, null, null),
        };
        shapes.Add(shape);
    }

    private static void AddPlaceholder(ShapeCollection shapes, PlaceholderType type, string? text)
    {
        RefFixtures.TextShape shape = AddText(shapes, "placeholder", 0, 0, 1000, 100, text);
        shape.Placeholder = new Placeholder(type, 1);
    }

    private static GroupShape NewGroup(long x, long y, long width, long height, long childX, long childY, long childWidth, long childHeight)
    {
        return new GroupShape
        {
            DeclaredGroupTransform = new DeclaredGroupTransform(
                new Point2D(new Length(x), new Length(y)),
                new Size2D(new Length(width), new Length(height)),
                new Point2D(new Length(childX), new Length(childY)),
                new Size2D(new Length(childWidth), new Length(childHeight)),
                null,
                null,
                null),
        };
    }

    private static LintFinding[] Run(Presentation presentation, LintOptions? options = null)
    {
        LintReport report = new DeckLinter(s_registry).Lint(presentation, options);
        Assert.IsEmpty(report.Notes);
        return [.. report.Findings];
    }

    private static LintOptions WithThresholds(params (string Name, double Value)[] values)
    {
        return new LintOptions().WithRule("PSL3811", new LintRuleSettings { Thresholds = values.ToDictionary(static item => item.Name, static item => item.Value) });
    }

    private static string Value(LintFinding finding, string name, bool fromThresholds = false)
    {
        return (fromThresholds ? finding.Thresholds : finding.Values).Single(value => value.Name == name).ToString();
    }

    private static string Id(Shape shape)
    {
        return shape.Id.ToString(CultureInfo.InvariantCulture);
    }

    private static int[][] Permutations(int count)
    {
        var result = new List<int[]>();
        Permute([.. Enumerable.Range(0, count)], 0, result);
        return [.. result];
    }

    private static void Permute(int[] items, int start, List<int[]> result)
    {
        if (start == items.Length)
        {
            result.Add([.. items]);
            return;
        }

        for (int i = start; i < items.Length; i++)
        {
            (items[start], items[i]) = (items[i], items[start]);
            Permute(items, start + 1, result);
            (items[start], items[i]) = (items[i], items[start]);
        }
    }

    private sealed class ReadingOrderModule : ILintRuleModule
    {
        public string Name => "ReadingOrderTests";

        public IReadOnlyList<ILintRule> Rules => ReadingOrderRule.All;
    }

    /// <summary>A shape of another kind than text, such as a picture or a table frame of the chapters that are not modeled yet.</summary>
    private sealed class KindShape(ShapeKind kind) : Shape
    {
        public override ShapeKind Kind => kind;
    }
}
