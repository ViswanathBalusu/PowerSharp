// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using static PowerSharp.Tests.Shapes.ShapeDeck;

namespace PowerSharp.Tests.Shapes.Arrangement;

/// <summary>Tests of alignment to a key shape (T09.12.03, FR-SHP-231).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SHP-231")]
public sealed class KeyShapeAlignTests
{
    [TestMethod]
    public void TheKeyShapeStays_AndTheOthersAlignToIt()
    {
        var deck = new ShapeDeck();
        AutoShape a = Add(deck.Slide, new AutoShape(), transform: Full(0, 0, 100, 100));
        AutoShape key = Add(deck.Slide, new AutoShape(), transform: Full(500, 300, 200, 200));
        AutoShape c = Add(deck.Slide, new AutoShape(), transform: Full(900, 900, 50, 50));
        var options = new AlignOptions { RelativeTo = AlignReference.KeyShape, KeyShape = key };

        deck.Slide.Shapes.Align([a, key, c], ShapeAlignment.Center, options);
        deck.Slide.Shapes.Align([a, key, c], ShapeAlignment.Bottom, options);

        Assert.AreEqual(Box(550, 400, 100, 100), a.GetSlideBounds());
        Assert.AreEqual(Box(500, 300, 200, 200), key.GetSlideBounds());
        Assert.AreEqual(Box(575, 450, 50, 50), c.GetSlideBounds());
    }

    [TestMethod]
    public void AKeyShapeThatIsMissingOrNotArranged_IsRejected()
    {
        var deck = new ShapeDeck();
        AutoShape a = Add(deck.Slide, new AutoShape(), transform: Full(0, 0, 100, 100));
        AutoShape b = Add(deck.Slide, new AutoShape(), transform: Full(500, 300, 200, 200));
        AutoShape outside = Add(deck.Slide, new AutoShape(), transform: Full(9, 9, 9, 9));
        ShapeTree tree = deck.Slide.Shapes;

        Assert.ThrowsExactly<ArgumentException>(() => tree.Align([a, b], ShapeAlignment.Left, new AlignOptions { RelativeTo = AlignReference.KeyShape }));
        Assert.ThrowsExactly<ArgumentException>(
            () => tree.Align([a, b], ShapeAlignment.Left, new AlignOptions { RelativeTo = AlignReference.KeyShape, KeyShape = outside }));
        Assert.ThrowsExactly<ArgumentException>(
            () => tree.Distribute([a, b, outside], DistributeDirection.Horizontal, new DistributeOptions { RelativeTo = AlignReference.KeyShape }));
        Assert.AreEqual(Box(500, 300, 200, 200), b.GetSlideBounds());
    }
}
