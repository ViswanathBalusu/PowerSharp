// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Arrangement;
using PowerSharp.Testing;
using static PowerSharp.Tests.Shapes.ShapeDeck;

namespace PowerSharp.Tests.Shapes.Arrangement;

/// <summary>Snapping a move and a resize (FR-SHP-237, T09.20.02). The other shape covers x 1000 to 1400 and y 2000 to 2200.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SHP-237")]
public sealed class SnapSolverTests
{
    [TestMethod]
    public void AMove_SnapsEachAxisToItsNearestLine_AndNamesThePartner()
    {
        var deck = new ShapeDeck();
        AutoShape other = Add(deck.Slide, new AutoShape(), transform: Full(1000, 2000, 400, 200));

        // The left edge is 7 from the other one; the middle of y is 3 above the bottom edge.
        SnapResult result = SnapSolver.Move(Guides(deck), new GuideRect(1007, 2147, 90, 100), tolerance: 10);

        Assert.AreEqual(new GuideRect(1000, 2150, 90, 100), result.Bounds);
        // The slide, 1000 wide, has an edge on the same line as the left edge of the other shape.
        GuideLine[] edges = [.. result.Guides.Where(static guide => guide.Kind == GuideKind.Edge)];
        Assert.HasCount(2, edges);
        Assert.IsTrue(edges.All(guide => ReferenceEquals(other, guide.Refs.Single())));
    }

    [TestMethod]
    public void BeyondTheTolerance_NothingMoves()
    {
        var deck = new ShapeDeck();
        _ = Add(deck.Slide, new AutoShape(), transform: Full(1000, 2000, 400, 200));

        SnapResult result = SnapSolver.Move(Guides(deck), new GuideRect(1011, 2500, 50, 50), tolerance: 10);

        Assert.AreEqual(new GuideRect(1011, 2500, 50, 50), result.Bounds);
        Assert.IsEmpty(result.Guides);
    }

    [TestMethod]
    public void TheDefaultTolerance_IsFourPoints()
    {
        long tolerance = SnapSolver.DefaultTolerance;

        Assert.AreEqual(50_800L, tolerance);
    }

    [TestMethod]
    public void TheSlideMiddle_IsALine()
    {
        var deck = new ShapeDeck();

        SnapResult result = SnapSolver.Move(Guides(deck), new GuideRect(498, 100, 100, 20), tolerance: 5, y: false);

        // The near edge, 498, is 2 from the slide middle at 500.
        Assert.AreEqual(500, result.Bounds.X);
        Assert.AreEqual(GuideKind.SlideCenter, result.Guides.Single().Kind);
    }

    [TestMethod]
    public void AResize_SnapsOnlyTheMovingEdges()
    {
        var deck = new ShapeDeck();
        _ = Add(deck.Slide, new AutoShape(), transform: Full(1000, 2000, 400, 200));

        // The left edge is 3 from the other one and stays; the right edge 1396 snaps to 1400.
        SnapResult result = SnapSolver.Resize(Guides(deck), new GuideRect(1003, 3000, 393, 100), GuideLines.High, GuideLines.None, tolerance: 10);

        Assert.AreEqual(new GuideRect(1003, 3000, 397, 100), result.Bounds);
    }

    [TestMethod]
    public void AResizeAboutTheMiddle_MovesBothEdges()
    {
        var deck = new ShapeDeck();
        _ = Add(deck.Slide, new AutoShape(), transform: Full(1000, 2000, 400, 200));

        SnapResult result = SnapSolver.Resize(Guides(deck), new GuideRect(1004, 3000, 390, 100), GuideLines.Low | GuideLines.High, GuideLines.None, aboutCenter: true, tolerance: 10);

        Assert.AreEqual(new GuideRect(1000, 3000, 398, 100), result.Bounds);
    }

    private static SmartGuides Guides(ShapeDeck deck)
    {
        return SmartGuides.Collect(deck.Slide.Shapes.Shapes, [], new Size2D(new Length(1000), new Length(8000)));
    }
}
