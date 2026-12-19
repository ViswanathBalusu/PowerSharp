// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Arrangement;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using static PowerSharp.Tests.Shapes.ShapeDeck;

namespace PowerSharp.Tests.Shapes.Arrangement;

/// <summary>
/// Tests of the rectangle that alignment and distribution measure (T09.12.01, FR-SHP-232): the rotated frame without a request, and the frame and the
/// visual bounds on request, each worked out by hand on a shape turned by a quarter turn.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SHP-232")]
public sealed class ArrangementBoundsTests
{
    // Reaches 10 EMU beyond the local box on every side, as a thick line or an arrowhead would.
    private sealed class Margin : IVisualExtentProvider
    {
        public void AddExtents(Shape shape, VisualExtents extents)
        {
            EvaluatedRect box = extents.LocalBounds;
            extents.IncludeLocal(new EvaluatedRect(box.Left - 10, box.Top - 10, box.Right + 10, box.Bottom + 10));
        }
    }

    // A 400 x 100 shape at (100, 200) turned by 90 degrees about its center (300, 250).
    private static (ShapeDeck Deck, AutoShape Shape) NewTurnedShape()
    {
        var deck = new ShapeDeck();
        AutoShape shape = Add(deck.Slide, new AutoShape(), transform: Full(100, 200, 400, 100, degrees: 90));
        return (deck, shape);
    }

    [TestMethod]
    public void WithoutARequest_ARotatedShapeIsMeasuredByItsRotatedFrame()
    {
        (_, AutoShape shape) = NewTurnedShape();

        Assert.AreEqual(BoundsKind.RotatedFrame, ArrangementBounds.Resolve(null));
        // 100 wide and 400 high about (300, 250).
        Assert.AreEqual(Box(250, 50, 100, 400), ArrangementBounds.Measure(shape));
        Assert.AreEqual(Box(250, 50, 100, 400), ArrangementBounds.Measure(shape, null));
    }

    [TestMethod]
    public void TheFrameKind_IsTheUnrotatedFrame()
    {
        (_, AutoShape shape) = NewTurnedShape();

        Assert.AreEqual(Box(100, 200, 400, 100), ArrangementBounds.Measure(shape, BoundsKind.Frame));
        Assert.AreEqual(BoundsKind.Frame, ArrangementBounds.Resolve(BoundsKind.Frame));
    }

    [TestMethod]
    public void TheVisualKind_IsTheRotatedFrameWithoutAProvider_AndIncludesWhatTheProvidersReport()
    {
        (ShapeDeck deck, AutoShape shape) = NewTurnedShape();

        Assert.AreEqual(Box(250, 50, 100, 400), ArrangementBounds.Measure(shape, BoundsKind.Visual));

        deck.Presentation.RegisterVisualExtentProvider(new Margin());

        // The local box 420 x 120 about (300, 250), turned by 90 degrees: 120 wide and 420 high.
        Assert.AreEqual(Box(240, 40, 120, 420), ArrangementBounds.Measure(shape, BoundsKind.Visual));
        Assert.AreEqual(Box(250, 50, 100, 400), ArrangementBounds.Measure(shape), "The default does not include the margin.");
    }

    [TestMethod]
    public void EveryKind_AgreesWithGetSlideBounds()
    {
        (_, AutoShape shape) = NewTurnedShape();

        foreach (BoundsKind kind in Enum.GetValues<BoundsKind>())
        {
            Assert.AreEqual(shape.GetSlideBounds(kind), ArrangementBounds.Measure(shape, kind), kind.ToString());
        }
    }

    [TestMethod]
    public void AShapeInARotatedGroup_IsMeasuredOnTheSlide()
    {
        var deck = new ShapeDeck();
        var group = new GroupShape
        {
            DeclaredGroupTransform = new DeclaredGroupTransform(At(0, 0), Sized(1_000, 1_000), At(0, 0), Sized(1_000, 1_000), Degrees(90), null, null),
        };
        deck.Slide.Shapes.Shapes.Add(group);
        var child = new AutoShape { DeclaredTransform = Full(100, 200, 300, 100) };
        group.Shapes.Add(child);

        // The child center (250, 250) turns about (500, 500) by 90 degrees to (750, 250); the frame stays 300 x 100 and the rotated frame becomes 100 x 300.
        Assert.AreEqual(Box(600, 200, 300, 100), ArrangementBounds.Measure(child, BoundsKind.Frame));
        Assert.AreEqual(Box(700, 100, 100, 300), ArrangementBounds.Measure(child));
    }

    [TestMethod]
    public void TheUnionOfShapes_IncludesShapesWithoutExtent_AndIsNullForNone()
    {
        var deck = new ShapeDeck();
        AutoShape turned = Add(deck.Slide, new AutoShape(), transform: Full(100, 200, 400, 100, degrees: 90));
        AutoShape line = Add(deck.Slide, new AutoShape(), transform: Full(600, 70, 100, 0));

        Assert.AreEqual(Box(250, 50, 450, 400), ArrangementBounds.MeasureUnion([turned, line]));
        Assert.AreEqual(Box(100, 70, 600, 230), ArrangementBounds.MeasureUnion([turned, line], BoundsKind.Frame));
        Assert.AreEqual(Box(600, 70, 100, 0), ArrangementBounds.MeasureUnion([line]));
        Assert.IsNull(ArrangementBounds.MeasureUnion([]));
    }

    [TestMethod]
    public void Arguments_AreChecked()
    {
        (_, AutoShape shape) = NewTurnedShape();

        Assert.ThrowsExactly<ArgumentNullException>(() => ArrangementBounds.Measure(null!));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ArrangementBounds.Measure(shape, (BoundsKind)9));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ArrangementBounds.Resolve((BoundsKind)(-1)));
        Assert.ThrowsExactly<ArgumentNullException>(() => ArrangementBounds.MeasureUnion(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => ArrangementBounds.MeasureUnion([shape, null!]));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ArrangementBounds.MeasureUnion([shape], (BoundsKind)9));
    }
}
