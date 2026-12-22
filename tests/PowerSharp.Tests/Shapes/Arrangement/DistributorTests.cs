// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Shapes;
using PowerSharp.Testing;
using static PowerSharp.Tests.Shapes.ShapeDeck;

namespace PowerSharp.Tests.Shapes.Arrangement;

/// <summary>Tests of distribution (T09.12.04, FR-SHP-233, FR-SHP-234) with positions worked out by hand, along both axes.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SHP-233")]
[Requirement("FR-SHP-234")]
public sealed class DistributorTests
{
    // Shapes with the given leading edges and lengths along the axis, 10 across it.
    private static (ShapeDeck Deck, AutoShape[] Shapes) Row(DistributeDirection direction, params (int Lead, int Length)[] spans)
    {
        var deck = new ShapeDeck();
        var shapes = new AutoShape[spans.Length];
        for (int i = 0; i < spans.Length; i++)
        {
            (int lead, int length) = spans[i];
            shapes[i] = Add(
                deck.Slide,
                new AutoShape(),
                transform: direction == DistributeDirection.Horizontal ? Full(lead, 5, length, 10) : Full(5, lead, 10, length));
        }

        return (deck, shapes);
    }

    private static void AssertLeads(DistributeDirection direction, AutoShape[] shapes, params long[] expected)
    {
        for (int i = 0; i < shapes.Length; i++)
        {
            PowerSharp.Primitives.Geometry.Rect2D bounds = shapes[i].GetSlideBounds();
            bool horizontal = direction == DistributeDirection.Horizontal;
            Assert.AreEqual(expected[i], horizontal ? bounds.Left.Emu : bounds.Top.Emu, "Shape " + i);
            Assert.AreEqual(5, horizontal ? bounds.Top.Emu : bounds.Left.Emu, "Shape " + i + " across the axis");
        }
    }

    [TestMethod]
    [DataRow(DistributeDirection.Horizontal)]
    [DataRow(DistributeDirection.Vertical)]
    public void ThreeShapes_GetEqualGaps(DistributeDirection direction)
    {
        // 700 long, 300 of it shapes: two gaps of 200. Listed out of order.
        (ShapeDeck deck, AutoShape[] shapes) = Row(direction, (600, 100), (0, 100), (150, 100));
        long version = deck.Presentation.Version;

        deck.Slide.Shapes.Distribute(shapes, direction);

        AssertLeads(direction, shapes, 600, 0, 300);
        Assert.AreEqual(version + 1, deck.Presentation.Version);
    }

    [TestMethod]
    [DataRow(DistributeDirection.Horizontal)]
    [DataRow(DistributeDirection.Vertical)]
    public void FiveShapes_GetEqualGaps_AsOneUndoStep(DistributeDirection direction)
    {
        // 1000 long, 550 of it shapes: four gaps of 112.5, so the leads are 0, 212.5, 525, 737.5 and 900.
        (ShapeDeck deck, AutoShape[] shapes) = Row(direction, (0, 100), (50, 200), (60, 100), (500, 50), (900, 100));
        long version = deck.Presentation.Version;

        deck.Slide.Shapes.Distribute(shapes, direction);

        AssertLeads(direction, shapes, 0, 213, 525, 738, 900);
        Assert.AreEqual(version + 1, deck.Presentation.Version);
        Assert.IsNotNull(deck.Presentation.History!.Undo());
        AssertLeads(direction, shapes, 0, 50, 60, 500, 900);
    }

    [TestMethod]
    [DataRow(DistributeDirection.Horizontal)]
    [DataRow(DistributeDirection.Vertical)]
    public void OverlappingShapes_GetEqualNegativeGaps_AndTiesGoByZOrder(DistributeDirection direction)
    {
        // 500 long, 900 of shapes: two gaps of -200.
        (ShapeDeck deck, AutoShape[] shapes) = Row(direction, (0, 300), (50, 300), (200, 300));
        deck.Slide.Shapes.Distribute(shapes, direction);
        AssertLeads(direction, shapes, 0, 100, 200);

        // Equal leads: the one behind comes first, so the second of the list, 100 long, is in the middle. Span 0 to 600, gaps of 100.
        (deck, shapes) = Row(direction, (0, 100), (0, 100), (400, 200));
        deck.Slide.Shapes.Distribute([shapes[2], shapes[1], shapes[0]], direction);
        AssertLeads(direction, shapes, 0, 200, 400);
    }

    [TestMethod]
    [DataRow(DistributeDirection.Horizontal, 12_192_000)]
    [DataRow(DistributeDirection.Vertical, 6_858_000)]
    public void RelativeToTheSlide_TheOuterShapesGoToItsEdges_AndASingleShapeIsCentred(DistributeDirection direction, int page)
    {
        var options = new DistributeOptions { RelativeTo = AlignReference.Slide };
        (ShapeDeck deck, AutoShape[] shapes) = Row(direction, (300, 100), (500, 200), (900, 100));

        deck.Slide.Shapes.Distribute(shapes, direction, options);

        long gap = (page - 400) / 2;
        AssertLeads(direction, shapes, 0, 100 + gap, page - 100);

        (deck, shapes) = Row(direction, (300, 100));
        deck.Slide.Shapes.Distribute(shapes, direction, options);
        AssertLeads(direction, shapes, (page - 100) / 2);
    }

    [TestMethod]
    public void FewerThanThreeShapes_StayRelativeToTheSelection()
    {
        (ShapeDeck deck, AutoShape[] shapes) = Row(DistributeDirection.Horizontal, (0, 100), (500, 100));
        long version = deck.Presentation.Version;

        deck.Slide.Shapes.Distribute(shapes, DistributeDirection.Horizontal);
        deck.Slide.Shapes.Distribute([], DistributeDirection.Horizontal);

        Assert.AreEqual(version, deck.Presentation.Version);
    }
}
