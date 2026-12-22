// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using static PowerSharp.Tests.Shapes.ShapeDeck;

namespace PowerSharp.Tests.Shapes.Arrangement;

/// <summary>Tests of alignment (T09.12.02, FR-SHP-230..232, FR-SHP-236) with offsets worked out by hand.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SHP-230")]
[Requirement("FR-SHP-231")]
[Requirement("IR-SHP-010")]
public sealed class AlignerTests
{
    // A: (100, 200) 400 x 100. B: (1000, 500) 200 x 300. Their union is (100, 200) to (1200, 800).
    private static (ShapeDeck Deck, AutoShape A, AutoShape B) NewPair()
    {
        var deck = new ShapeDeck();
        AutoShape a = Add(deck.Slide, new AutoShape(), transform: Full(100, 200, 400, 100));
        AutoShape b = Add(deck.Slide, new AutoShape(), transform: Full(1000, 500, 200, 300));
        return (deck, a, b);
    }

    // The slide is 12,192,000 x 6,858,000.
    [TestMethod]
    [DataRow(ShapeAlignment.Left, AlignReference.Selection, 100, 200, 100, 500)]
    [DataRow(ShapeAlignment.Center, AlignReference.Selection, 450, 200, 550, 500)]
    [DataRow(ShapeAlignment.Right, AlignReference.Selection, 800, 200, 1000, 500)]
    [DataRow(ShapeAlignment.Top, AlignReference.Selection, 100, 200, 1000, 200)]
    [DataRow(ShapeAlignment.Middle, AlignReference.Selection, 100, 450, 1000, 350)]
    [DataRow(ShapeAlignment.Bottom, AlignReference.Selection, 100, 700, 1000, 500)]
    [DataRow(ShapeAlignment.Left, AlignReference.Slide, 0, 200, 0, 500)]
    [DataRow(ShapeAlignment.Center, AlignReference.Slide, 6095800, 200, 6095900, 500)]
    [DataRow(ShapeAlignment.Right, AlignReference.Slide, 12191600, 200, 12191800, 500)]
    [DataRow(ShapeAlignment.Top, AlignReference.Slide, 100, 0, 1000, 0)]
    [DataRow(ShapeAlignment.Middle, AlignReference.Slide, 100, 3428950, 1000, 3428850)]
    [DataRow(ShapeAlignment.Bottom, AlignReference.Slide, 100, 6857900, 1000, 6857700)]
    public void Align_MovesTheShapes(ShapeAlignment alignment, AlignReference reference, int ax, int ay, int bx, int by)
    {
        (ShapeDeck deck, AutoShape a, AutoShape b) = NewPair();

        deck.Slide.Shapes.Align([a, b], alignment, new AlignOptions { RelativeTo = reference });

        Assert.AreEqual(Box(ax, ay, 400, 100), a.GetSlideBounds());
        Assert.AreEqual(Box(bx, by, 200, 300), b.GetSlideBounds());
    }

    [TestMethod]
    public void Align_IsOneVersionAndOneUndoStep_AndACommandWithoutEffectRecordsNothing()
    {
        (ShapeDeck deck, AutoShape a, AutoShape b) = NewPair();
        AutoShape c = Add(deck.Slide, new AutoShape(), transform: Full(2000, 900, 100, 100));
        long version = deck.Presentation.Version;

        deck.Slide.Shapes.Align([a, b, c], ShapeAlignment.Left);

        Assert.AreEqual(version + 1, deck.Presentation.Version);
        deck.Slide.Shapes.Align([a, b, c], ShapeAlignment.Left);
        deck.Slide.Shapes.Align([a], ShapeAlignment.Right);
        deck.Slide.Shapes.Align([], ShapeAlignment.Right);
        Assert.AreEqual(version + 1, deck.Presentation.Version);

        Assert.IsNotNull(deck.Presentation.History!.Undo());
        Assert.AreEqual(Box(1000, 500, 200, 300), b.GetSlideBounds());
        Assert.AreEqual(Box(2000, 900, 100, 100), c.GetSlideBounds());
    }

    [TestMethod]
    [Requirement("FR-SHP-232")]
    public void Align_UsesTheRotatedFrame_UnlessAnotherKindIsAsked()
    {
        var deck = new ShapeDeck();
        // Turned by 90 degrees about (300, 250) it covers x 250 to 350.
        AutoShape turned = Add(deck.Slide, new AutoShape(), transform: Full(100, 200, 400, 100, degrees: 90));
        AutoShape other = Add(deck.Slide, new AutoShape(), transform: Full(1000, 0, 100, 100));

        deck.Slide.Shapes.Align([turned, other], ShapeAlignment.Left);
        Assert.AreEqual(Box(250, 0, 100, 100), other.GetSlideBounds());

        deck.Slide.Shapes.Align([turned, other], ShapeAlignment.Left, new AlignOptions { Bounds = BoundsKind.Frame });
        Assert.AreEqual(Box(100, 0, 100, 100), other.GetSlideBounds());
        Assert.AreEqual(Degrees(90), turned.GetEffectiveFrame().Value.Rotation);
    }

    [TestMethod]
    [Requirement("FR-SHP-236")]
    public void Align_InsideAGroup_WorksInItsChildSpace()
    {
        var deck = new ShapeDeck();
        // Child space (0, 0) 200 x 200 on (1000, 1000) 400 x 400, turned by a quarter.
        var group = new GroupShape
        {
            DeclaredGroupTransform = new DeclaredGroupTransform(At(1000, 1000), Sized(400, 400), At(0, 0), Sized(200, 200), Degrees(90), false, false),
        };
        deck.Slide.Shapes.Shapes.Add(group);
        var a = new AutoShape { DeclaredTransform = Full(10, 20, 50, 40) };
        var b = new AutoShape { DeclaredTransform = Full(100, 90, 20, 20) };
        group.Shapes.Add(a);
        group.Shapes.Add(b);

        deck.Slide.Shapes.Align([a, b], ShapeAlignment.Left);

        Assert.AreEqual(At(10, 20), a.Transform!.Offset);
        Assert.AreEqual(At(10, 90), b.Transform!.Offset);

        // The slide in the child space: a slide point (x, y) is, turned back about (1200, 1200) and halved, ((y - 1000) / 2, (1400 - x) / 2).
        // The left edge of that rectangle is -500, its top (1400 - 12,192,000) / 2.
        deck.Slide.Shapes.Align([a, b], ShapeAlignment.Left, new AlignOptions { RelativeTo = AlignReference.Slide });
        deck.Slide.Shapes.Align([a], ShapeAlignment.Top, new AlignOptions { RelativeTo = AlignReference.Slide });

        Assert.AreEqual(At(-500, -6095300), a.Transform!.Offset);
        Assert.AreEqual(At(-500, 90), b.Transform!.Offset);
    }

    [TestMethod]
    [Requirement("FR-SHP-236")]
    public void Align_RejectsOtherParentsForeignShapesAndRepeats_AndChangesNothing()
    {
        (ShapeDeck deck, AutoShape a, AutoShape b) = NewPair();
        var group = new GroupShape();
        deck.Slide.Shapes.Shapes.Add(group);
        var child = new AutoShape { DeclaredTransform = Full(0, 0, 10, 10) };
        group.Shapes.Add(child);
        long version = deck.Presentation.Version;
        ShapeTree tree = deck.Slide.Shapes;

        Assert.ThrowsExactly<ArgumentException>(() => tree.Align([a, child], ShapeAlignment.Left));
        Assert.ThrowsExactly<ArgumentException>(() => tree.Align([a, new AutoShape()], ShapeAlignment.Left));
        Assert.ThrowsExactly<ArgumentException>(() => tree.Align([b, b], ShapeAlignment.Left));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => tree.Align([a, b], (ShapeAlignment)99));
        Assert.AreEqual(version, deck.Presentation.Version);
    }
}
