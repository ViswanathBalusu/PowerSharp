// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Arrangement;
using PowerSharp.Testing;
using static PowerSharp.Tests.Shapes.ShapeDeck;

namespace PowerSharp.Tests.Shapes.Arrangement;

/// <summary>Positions that make gaps equal (FR-SHP-237, T09.20.03). The shapes of the row are 100 wide.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SHP-237")]
public sealed class EqualSpacingTests
{
    [TestMethod]
    public void BetweenTwoNeighbours_TheGapsBecomeEqual()
    {
        var deck = new ShapeDeck();
        _ = Add(deck.Slide, new AutoShape(), transform: Full(1000, 1000, 100, 100));
        _ = Add(deck.Slide, new AutoShape(), transform: Full(1700, 1000, 100, 100));

        // 1100 to 1700 leaves 500 beside a shape of 100: it starts at 1350.
        SnapResult result = SnapSolver.Move(Guides(deck), new GuideRect(1355, 1010, 100, 50), tolerance: 8, y: false);

        Assert.AreEqual(1350, result.Bounds.X);
        GuideLine guide = result.Guides.Single();
        Assert.AreEqual(GuideKind.EqualSpacing, guide.Kind);
        Assert.HasCount(2, guide.Refs);
    }

    [TestMethod]
    public void AfterAndBeforeAPair_TheirGapIsRepeated()
    {
        var deck = new ShapeDeck();
        _ = Add(deck.Slide, new AutoShape(), transform: Full(1000, 1000, 100, 100));
        _ = Add(deck.Slide, new AutoShape(), transform: Full(1130, 1000, 100, 100));

        // The gap is 30: the next shape starts at 1260, one before the pair ends at 970.
        Assert.AreEqual(1260, SnapSolver.Move(Guides(deck), new GuideRect(1257, 1000, 100, 100), tolerance: 8, y: false).Bounds.X);
        Assert.AreEqual(870, SnapSolver.Move(Guides(deck), new GuideRect(874, 1000, 100, 100), tolerance: 8, y: false).Bounds.X);
    }

    [TestMethod]
    public void ShapesOfAnotherRow_GiveNoSpacing()
    {
        var deck = new ShapeDeck();
        _ = Add(deck.Slide, new AutoShape(), transform: Full(1000, 1000, 100, 100));
        _ = Add(deck.Slide, new AutoShape(), transform: Full(1130, 1000, 100, 100));

        SnapResult result = SnapSolver.Move(Guides(deck), new GuideRect(1257, 5000, 100, 100), tolerance: 8, y: false);

        Assert.AreEqual(1257, result.Bounds.X);
    }

    private static SmartGuides Guides(ShapeDeck deck)
    {
        return SmartGuides.Collect(deck.Slide.Shapes.Shapes, [], page: null);
    }
}
