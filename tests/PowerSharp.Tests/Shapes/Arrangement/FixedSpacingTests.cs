// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using static PowerSharp.Tests.Shapes.ShapeDeck;

namespace PowerSharp.Tests.Shapes.Arrangement;

/// <summary>Tests of distribution with a fixed gap (T09.12.05, FR-SHP-235). The slide is 12,192,000 x 6,858,000.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SHP-235")]
public sealed class FixedSpacingTests
{
    // Given out of order: B (600, 0) 200 x 300 comes after A (100, 50) 400 x 100.
    [TestMethod]
    [DataRow(AlignReference.Selection, 30, 100, 530)]
    [DataRow(AlignReference.Selection, -100, 100, 400)]
    [DataRow(AlignReference.Slide, 100, 6095650, 6096150)]
    public void Horizontal(AlignReference reference, int spacing, int ax, int bx)
    {
        var deck = new ShapeDeck();
        AutoShape b = Add(deck.Slide, new AutoShape(), transform: Full(600, 0, 200, 300));
        AutoShape a = Add(deck.Slide, new AutoShape(), transform: Full(100, 50, 400, 100));

        deck.Slide.Shapes.Distribute([b, a], DistributeDirection.Horizontal, new DistributeOptions { RelativeTo = reference, Spacing = new Length(spacing) });

        Assert.AreEqual(Box(ax, 50, 400, 100), a.GetSlideBounds());
        Assert.AreEqual(Box(bx, 0, 200, 300), b.GetSlideBounds());
    }

    [TestMethod]
    public void Vertical_OneShapeOnTheSlideIsCentred_AndWithTheSelectionStays()
    {
        var deck = new ShapeDeck();
        AutoShape a = Add(deck.Slide, new AutoShape(), transform: Full(100, 50, 400, 100));
        var options = new DistributeOptions { Spacing = new Length(10) };

        deck.Slide.Shapes.Distribute([a], DistributeDirection.Vertical, options);
        Assert.AreEqual(Box(100, 50, 400, 100), a.GetSlideBounds());

        deck.Slide.Shapes.Distribute([a], DistributeDirection.Vertical, options with { RelativeTo = AlignReference.Slide });
        Assert.AreEqual(Box(100, 3428950, 400, 100), a.GetSlideBounds());
    }
}
