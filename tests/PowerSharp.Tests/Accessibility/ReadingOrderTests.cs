// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Accessibility;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using static PowerSharp.Tests.Accessibility.Fixtures.AccessibilityDeckBuilder;

namespace PowerSharp.Tests.Accessibility;

/// <summary>The visual reading order (T40.28.01) and how the shape tree gets it without another look.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-221")]
public sealed class ReadingOrderTests
{
    [TestMethod]
    public void TwoColumns_AreReadRowByRow()
    {
        using Presentation deck = NewDeck(out Slide slide);
        ShapeCollection shapes = slide.Shapes.Shapes;
        _ = AddText(shapes, "right2", 400, 205);
        _ = AddText(shapes, "left1", 50, 100);
        _ = AddText(shapes, "left2", 50, 200);
        _ = AddText(shapes, "right1", 400, 110);

        Assert.AreEqual("Title left1 right1 left2 right2", Computed(slide));
    }

    [TestMethod]
    public void TheTitle_IsFirstWhereverItIsInTheTreeAndOnTheSlide()
    {
        using Presentation deck = NewDeck(out Slide slide);
        ShapeCollection shapes = slide.Shapes.Shapes;
        _ = AddText(shapes, "above", 50, 0, height: 15);
        _ = AddText(shapes, "below", 50, 100);
        shapes.BringToFront(shapes[0]);

        Assert.AreEqual("Title above below", Computed(slide));
    }

    [TestMethod]
    [DataRow("שלום עולם", "right left")]
    [DataRow("مرحبا بالعالم", "right left")]
    [DataRow("Hello", "left right")]
    [DataRow("123", "left right")]
    public void ARow_GoesInTheDirectionOfTheLettersOfTheSlide(string text, string expected)
    {
        using Presentation deck = NewDeck(out Slide slide, text);
        AddText(slide.Shapes.Shapes, text, 50, 100).Name = "left";
        AddText(slide.Shapes.Shapes, text, 400, 100).Name = "right";

        Assert.AreEqual("Title " + expected, Computed(slide));
    }

    [TestMethod]
    public void ARow_OfARightToLeftDeck_GoesFromTheRightInEveryLanguage()
    {
        using Presentation deck = NewDeck(out Slide slide);
        deck.Settings.RightToLeft = true;
        _ = AddText(slide.Shapes.Shapes, "left", 50, 100);
        _ = AddText(slide.Shapes.Shapes, "right", 400, 100);

        Assert.AreEqual("Title right left", Computed(slide));
    }

    [TestMethod]
    public void Groups_AreReadAsAWholeAndOrderedInside()
    {
        using Presentation deck = NewDeck(out Slide slide);
        ShapeCollection shapes = slide.Shapes.Shapes;
        AutoShape last = AddText(shapes, "last", 50, 400);
        AutoShape inner2 = AddText(shapes, "inner2", 200, 200);
        AutoShape inner1 = AddText(shapes, "inner1", 50, 200);
        AutoShape outer1 = AddText(shapes, "outer1", 50, 100);
        GroupShape inner = slide.Shapes.Group([inner2, inner1]);
        _ = slide.Shapes.Group([inner, outer1]);
        shapes.SendToBack(last);

        Assert.AreEqual("Title outer1 inner1 inner2 last", Computed(slide));
    }

    [TestMethod]
    public void ShapesThatNobodyReads_TakeNoPart()
    {
        using Presentation deck = NewDeck(out Slide slide);
        ShapeCollection shapes = slide.Shapes.Shapes;
        _ = shapes.AddAutoShape(PresetShape.Rectangle, Points(50, 100, 50, 50));
        _ = shapes.AddLine(new Point2D(default, default), new Point2D(Primitives.Length.FromPoints(50), default));
        AddText(shapes, "hidden", 50, 200).IsHidden = true;
        AddText(shapes, "decorative", 50, 300).IsDecorative = true;
        _ = AddText(shapes, "read", 50, 400);

        Assert.AreEqual("Title read", Computed(slide));
    }

    // A box over a panel stays over it, and the line that follows a shape in the tree goes with it.
    [TestMethod]
    public void Plan_KeepsWhatIsInFrontInFront()
    {
        using Presentation deck = NewDeck(out Slide slide);
        ShapeCollection shapes = slide.Shapes.Shapes;
        AutoShape panel = AddText(shapes, "panel", 50, 160, 300, 200);
        AutoShape label = AddText(shapes, "label", 60, 100, 100, 100);
        _ = AddText(shapes, "first", 400, 50);

        ReadingOrderPlan plan = ReadingOrder.Plan(slide);
        plan.Apply();

        Assert.AreEqual("Title first panel label", Order(shapes), "label should be read before the panel that it covers, and cannot.");
        Assert.AreEqual(new BlockedShape(label, panel), plan.Blocked.Single());
        Assert.IsLessThan(plan.MisorderedPercentBefore, plan.MisorderedPercentAfter);
    }

    [TestMethod]
    public void Plan_MovesAsFewShapesAsPossible()
    {
        using Presentation deck = NewDeck(out Slide slide);
        ShapeCollection shapes = slide.Shapes.Shapes;
        for (int i = 6; i >= 0; i--)
        {
            _ = AddText(shapes, "row" + ((i + 1) % 7), 50, 100 + (((i + 1) % 7) * 50));
        }

        shapes.Move(1, 7);
        shapes.Move(1, 7);
        ReadingOrderPlan plan = ReadingOrder.Plan(slide);
        int moved = plan.Moved().Count;
        plan.Apply();

        Assert.AreEqual("Title row0 row1 row2 row3 row4 row5 row6", Order(shapes));
        Assert.IsLessThan(7, moved);
        Assert.IsEmpty(ReadingOrder.Plan(slide).Changes);
    }

    // For slides at random: nothing is lost, no shape passes one that it overlaps, the measure of the plan is that of the slide afterwards, and it never gets worse on slides without overlaps.
    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void Plan_OfRandomSlides_NeverChangesTheLook()
    {
        var random = new Random(4028);
        for (int round = 0; round < 60; round++)
        {
            using Presentation deck = NewDeck(out Slide slide);
            ShapeCollection shapes = slide.Shapes.Shapes;
            int count = random.Next(2, 14);
            for (int i = 0; i < count; i++)
            {
                (double x, double y, double width, double height) = (random.Next(0, 600), random.Next(80, 450), random.Next(20, 200), random.Next(20, 120));
                if (random.Next(4) == 0)
                {
                    _ = shapes.AddAutoShape(PresetShape.Rectangle, Points(x, y, width, height));
                }
                else
                {
                    _ = AddText(shapes, "t" + i, x, y, width, height);
                }
            }

            shapes.Move(0, random.Next(shapes.Count));
            Shape[] before = [.. shapes];
            ReadingOrderPlan plan = ReadingOrder.Plan(slide);
            plan.Apply();
            Shape[] after = [.. shapes];

            CollectionAssert.AreEquivalent(before, after);
            for (int i = 0; i < before.Length; i++)
            {
                for (int j = i + 1; j < before.Length; j++)
                {
                    if (ShapeCollection.Overlaps(before[i].GetSlideBounds(), before[j].GetSlideBounds()))
                    {
                        Assert.IsLessThan(Array.IndexOf(after, before[j]), Array.IndexOf(after, before[i]), "Round " + round);
                    }
                }
            }

            ReadingOrderPlan again = ReadingOrder.Plan(slide);
            Assert.AreEqual(plan.MisorderedPercentAfter, again.MisorderedPercentBefore, 1e-9);
            if (plan.Blocked.Count == 0)
            {
                Assert.AreEqual(0, plan.MisorderedPercentAfter);
            }
        }
    }

    private static string Computed(Slide slide)
    {
        IReadOnlyList<Shape> order = ReadingOrder.Compute(slide);
        return string.Join(' ', order.Select(static shape => shape.Name));
    }
}
