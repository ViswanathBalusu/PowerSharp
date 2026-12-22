// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using static PowerSharp.Tests.Shapes.ShapeDeck;

namespace PowerSharp.Tests.Shapes.Arrangement;

/// <summary>Tests of arrangement in the child space of a scaled group (T09.12.06, FR-SHP-236).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SHP-236")]
public sealed class GroupArrangementTests
{
    [TestMethod]
    public void ScaledGroup_AlignsInTheChildSpace_AndMapsTheSlideIntoIt()
    {
        var deck = new ShapeDeck();
        (AutoShape a, AutoShape b) = Children(deck);

        deck.Slide.Shapes.Align([a, b], ShapeAlignment.Left);
        Assert.AreEqual(At(10, 20), a.Transform!.Offset);
        Assert.AreEqual(At(10, 90), b.Transform!.Offset);

        // Child (x, y) is slide (1000 + 4x, 2000 + 2y), so the left edge of the slide is -250.
        deck.Slide.Shapes.Align([a, b], ShapeAlignment.Left, new AlignOptions { RelativeTo = AlignReference.Slide });
        deck.Slide.Shapes.Align([a], ShapeAlignment.Right, new AlignOptions { RelativeTo = AlignReference.Slide });

        // The right edge is (12,192,000 - 1000) / 4 = 3,047,750; A is 50 wide.
        Assert.AreEqual(At(3047700, 20), a.Transform!.Offset);
        Assert.AreEqual(At(-250, 90), b.Transform!.Offset);
    }

    [TestMethod]
    public void OtherParents_AreRejected()
    {
        var deck = new ShapeDeck();
        (AutoShape a, _) = Children(deck);
        AutoShape outside = Add(deck.Slide, new AutoShape(), transform: Full(0, 0, 10, 10));

        Assert.ThrowsExactly<ArgumentException>(() => deck.Slide.Shapes.Align([a, outside], ShapeAlignment.Left));
        Assert.ThrowsExactly<ArgumentException>(() => deck.Slide.Shapes.Distribute([outside, a], DistributeDirection.Vertical));
    }

    // Child space (0, 0) 200 x 200 on (1000, 2000) 800 x 400.
    private static (AutoShape A, AutoShape B) Children(ShapeDeck deck)
    {
        var group = new GroupShape
        {
            DeclaredGroupTransform = new DeclaredGroupTransform(At(1000, 2000), Sized(800, 400), At(0, 0), Sized(200, 200), Degrees(0), false, false),
        };
        deck.Slide.Shapes.Shapes.Add(group);
        var a = new AutoShape { DeclaredTransform = Full(10, 20, 50, 40) };
        var b = new AutoShape { DeclaredTransform = Full(100, 90, 20, 20) };
        group.Shapes.Add(a);
        group.Shapes.Add(b);
        return (a, b);
    }
}
