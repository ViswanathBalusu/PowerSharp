// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Shapes;

/// <summary>
/// Tests of the bounds of a shape on the slide (T09.06.04, spec 09 section 6.3, FR-SHP-056): the three kinds against positions worked out by hand,
/// for shapes that are rotated or flipped inside groups that are rotated, flipped, scaled and nested, and the visual extents of fake providers.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SHP-056")]
public sealed class ShapeBoundsTests
{
    private static Rect2D Rect(long x, long y, long width, long height)
    {
        return new Rect2D(new Length(x), new Length(y), new Length(width), new Length(height));
    }

    private static AutoShape Leaf(long x, long y, long width, long height, int degrees = 0, bool flipH = false, bool flipV = false)
    {
        return new AutoShape
        {
            DeclaredTransform = new DeclaredTransform(
                new Point2D(new Length(x), new Length(y)), new Size2D(new Length(width), new Length(height)), new Angle(degrees * 60_000), flipH, flipV),
        };
    }

    private static GroupShape Group(Rect2D frame, Rect2D childSpace, int degrees, bool flipH, bool flipV, params Shape[] children)
    {
        var group = new GroupShape
        {
            DeclaredGroupTransform = new DeclaredGroupTransform(
                frame.Location, frame.Size, childSpace.Location, childSpace.Size, new Angle(degrees * 60_000), flipH, flipV),
        };
        foreach (Shape child in children)
        {
            group.Shapes.Add(child);
        }

        return group;
    }

    private static void AssertBounds(Rect2D frame, Rect2D rotated, Shape shape)
    {
        Assert.AreEqual(frame, shape.GetSlideBounds(BoundsKind.Frame), "Frame");
        Assert.AreEqual(rotated, shape.GetSlideBounds(BoundsKind.RotatedFrame), "RotatedFrame");
        Assert.AreEqual(rotated, shape.GetSlideBounds(BoundsKind.Visual), "Visual without a provider");
        Assert.AreEqual(rotated, shape.GetSlideBounds(), "The default kind");
    }

    private static (Presentation Presentation, AutoShape Shape) OnSlide(AutoShape shape)
    {
        var presentation = Presentation.Create();
        var slide = new Slide(presentation);
        presentation.PageIds.AssignNewId(slide);
        presentation.Slides.AttachLast(slide);
        slide.Shapes.Shapes.Add(shape);
        return (presentation, shape);
    }

    // ---- Shapes on the page ----

    [TestMethod]
    public void TopLevel_Unrotated_AllKindsAreTheFrame()
    {
        AssertBounds(Rect(100, 200, 41, 21), Rect(100, 200, 41, 21), Leaf(100, 200, 41, 21));
        AssertBounds(Rect(100, 200, 41, 21), Rect(100, 200, 41, 21), Leaf(100, 200, 41, 21, 0, true, true));
        AssertBounds(Rect(-7, -9, 0, 5), Rect(-7, -9, 0, 5), Leaf(-7, -9, 0, 5));
    }

    [TestMethod]
    public void TopLevel_QuarterTurn_SwapsTheSidesAboutTheCenter()
    {
        // The center is (120, 210).
        AssertBounds(Rect(100, 200, 40, 20), Rect(110, 190, 20, 40), Leaf(100, 200, 40, 20, 90));
        AssertBounds(Rect(100, 200, 40, 20), Rect(110, 190, 20, 40), Leaf(100, 200, 40, 20, 270, true));
    }

    [TestMethod]
    public void TopLevel_DiagonalTurn_RoundsEachEdgeToTheNearestEmu()
    {
        // The half diagonal of the square is 50·√2 = 70.71: the edges are −20.71 and 120.71.
        AssertBounds(Rect(0, 0, 100, 100), Rect(-21, -21, 142, 142), Leaf(0, 0, 100, 100, 45));
    }

    [TestMethod]
    public void TopLevel_AgreesWithShapeFrame()
    {
        for (int degrees = 0; degrees < 360; degrees += 7)
        {
            AutoShape shape = Leaf(123_457, -98_765, 7_654_321, 1_234_567, degrees, degrees % 2 == 1);
            ShapeFrame frame = shape.GetEffectiveFrame().Value;
            AssertBounds(frame.Bounds, frame.RotatedBounds, shape);
        }
    }

    // ---- Shapes in groups ----

    [TestMethod]
    public void RotatedShapes_InARotatedGroup_AreWherePowerPointShowsThem()
    {
        // A group at (100, 100) of 180 × 120 turned by 90° about (190, 160): (x, y) → (350 − y, x − 30). PowerPoint shows the first child at
        // left 200, top 80 and the second at left 110, top 190, both with their unrotated size.
        AutoShape first = Leaf(100, 100, 60, 40, 90);
        AutoShape second = Leaf(200, 180, 80, 40);
        _ = Group(Rect(100, 100, 180, 120), Rect(100, 100, 180, 120), 90, false, false, first, second);

        AssertBounds(Rect(200, 80, 60, 40), Rect(200, 80, 60, 40), first);
        AssertBounds(Rect(110, 190, 80, 40), Rect(130, 170, 40, 80), second);
    }

    [TestMethod]
    public void RotatedShape_InAFlippedAndScaledGroup()
    {
        // Scales 2 and 0.5: the center of the child becomes (50, 20), which the flip about x = 200 moves to (350, 20). The child lies on its side, so that
        // its width takes the vertical scale and its height the horizontal one: 15 × 80. The edges at a half are rounded away from zero.
        AutoShape child = Leaf(10, 20, 30, 40, 90);
        _ = Group(Rect(0, 0, 400, 100), Rect(0, 0, 200, 200), 0, true, false, child);

        AssertBounds(Rect(343, -20, 15, 80), Rect(310, 13, 80, 15), child);
    }

    [TestMethod]
    public void RotatedShape_InAFlippedAndRotatedGroup()
    {
        // The group center is (100, 50). The child center (30, 20) is flipped vertically to (30, 80) and then turned by 90°: the offset (−70, 30)
        // becomes (−30, −70), so the center is (70, −20). The child's own 90° runs against the flip: −90° + 90° leaves it upright, mirrored.
        AutoShape child = Leaf(10, 10, 40, 20, 90);
        _ = Group(Rect(0, 0, 200, 100), Rect(0, 0, 200, 100), 90, false, true, child);

        AssertBounds(Rect(50, -30, 40, 20), Rect(50, -30, 40, 20), child);
    }

    [TestMethod]
    public void NestedRotatedGroups_AreExactToOneEmu()
    {
        // In units of 100,000 EMU: the outer group is 200 × 100 at the origin, turned by 30°; the inner one is at (20, 20), 100 × 60, turned by
        // 60°; the child is at (20, 20), 40 × 20. Together they turn by 90°. The child center is (−30, −20) from the inner center, which is
        // (−30, 0) from the outer one: R90(−30, −20) + R30(−30, 0) = (20, −30) + (−15·√3, −15) = (−5.98076211, −45), so the center on the slide
        // is (94.01923789, 5).
        const long Unit = 100_000;
        AutoShape child = Leaf(20 * Unit, 20 * Unit, 40 * Unit, 20 * Unit);
        Rect2D innerFrame = Rect(20 * Unit, 20 * Unit, 100 * Unit, 60 * Unit);
        Rect2D outerFrame = Rect(0, 0, 200 * Unit, 100 * Unit);
        GroupShape inner = Group(innerFrame, innerFrame, 60, false, false, child);
        _ = Group(outerFrame, outerFrame, 30, false, false, inner);

        AssertBounds(Rect(7_401_924, -500_000, 4_000_000, 2_000_000), Rect(8_401_924, -1_500_000, 2_000_000, 4_000_000), child);

        // The inner group itself turns by 90° too; its center is (100 − 15·√3, 50 − 15) = (74.01923789, 35).
        AssertBounds(Rect(2_401_924, 500_000, 10_000_000, 6_000_000), Rect(4_401_924, -1_500_000, 6_000_000, 10_000_000), inner);
    }

    [TestMethod]
    public void BoundsFollowTheModel()
    {
        AutoShape child = Leaf(0, 0, 10, 10);
        GroupShape group = Group(Rect(100, 100, 50, 50), Rect(0, 0, 50, 50), 0, false, false, child);
        (Presentation presentation, _) = OnSlide(Leaf(0, 0, 1, 1));
        presentation.Slides[0].Shapes.Shapes.Add(group);
        Assert.AreEqual(Rect(100, 100, 10, 10), child.GetSlideBounds());

        // A half turn about (125, 125) puts the child in the opposite corner.
        DeclaredGroupTransform before = group.DeclaredGroupTransform!;
        group.DeclaredGroupTransform = new DeclaredGroupTransform(
            before.Offset, before.Extent, before.ChildOffset, before.ChildExtent, new Angle(180 * 60_000), null, null);
        Assert.AreEqual(Rect(140, 140, 10, 10), child.GetSlideBounds());
    }

    [TestMethod]
    public void DamagedNesting_ThatScalesBeyondTheNumberRange_DoesNotThrow()
    {
        // Near the limit of ST_Coordinate: each level scales by 2⁴⁴, so the outermost scales are beyond double precision.
        const long Huge = 1L << 44;
        AutoShape child = Leaf(Huge, -Huge, Huge, Huge, 33);
        Shape top = child;
        for (int i = 0; i < 30; i++)
        {
            top = Group(Rect(Huge, -Huge, Huge, Huge), Rect(0, 0, 1, 1), i * 13, i % 2 == 0, false, top);
        }

        foreach (BoundsKind kind in Enum.GetValues<BoundsKind>())
        {
            Rect2D bounds = child.GetSlideBounds(kind);
            Assert.IsGreaterThanOrEqualTo(0L, bounds.Width.Emu);
            Assert.IsGreaterThanOrEqualTo(0L, bounds.Height.Emu);
        }
    }

    [TestMethod]
    public void UndefinedKind_Throws()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Leaf(0, 0, 1, 1).GetSlideBounds((BoundsKind)3));
        Assert.ThrowsExactly<ArgumentNullException>(() => ShapeBounds.Get(null!, BoundsKind.Frame));
    }

    // ---- Visual extents ----

    [TestMethod]
    public void Visual_LocalExtents_TurnWithTheShape()
    {
        (Presentation presentation, AutoShape shape) = OnSlide(Leaf(100, 200, 40, 20, 90));

        // A line of half width 5 on every side: the 50 × 30 box about (120, 210), turned.
        var line = new FakeProvider(extents => extents.IncludeLocal(new EvaluatedRect(-5, -5, 45, 25)));
        presentation.RegisterVisualExtentProvider(line);

        Assert.AreEqual(Rect(105, 185, 30, 50), shape.GetSlideBounds(BoundsKind.Visual));
        Assert.AreEqual(Rect(110, 190, 20, 40), shape.GetSlideBounds(BoundsKind.RotatedFrame));
        Assert.AreEqual(Rect(100, 200, 40, 20), shape.GetSlideBounds(BoundsKind.Frame));
        Assert.AreSame(shape, line.LastShape);
    }

    [TestMethod]
    public void Visual_ArrowheadOnOneSide_ExtendsTheSideItTurnsTo()
    {
        // 10 beyond the left end, which points up after a quarter turn clockwise.
        (Presentation presentation, AutoShape shape) = OnSlide(Leaf(100, 200, 40, 20, 90));
        presentation.RegisterVisualExtentProvider(new FakeProvider(extents => extents.IncludeLocal(new EvaluatedRect(-10, 5, 0, 15))));

        Assert.AreEqual(Rect(110, 180, 20, 50), shape.GetSlideBounds(BoundsKind.Visual));

        // In a mirrored group the left end points to the right: the child (10, 10, 40, 20) lies at (150, 10) in a group of 200.
        AutoShape child = Leaf(10, 10, 40, 20);
        presentation.Slides[0].Shapes.Shapes.Add(Group(Rect(0, 0, 200, 100), Rect(0, 0, 200, 100), 0, true, false, child));
        Assert.AreEqual(Rect(150, 10, 50, 20), child.GetSlideBounds(BoundsKind.Visual));
    }

    [TestMethod]
    public void Visual_LaterProvider_MeasuresWhatTheEarlierOnesIncluded()
    {
        (Presentation presentation, AutoShape shape) = OnSlide(Leaf(100, 200, 40, 20, 90));
        presentation.RegisterVisualExtentProvider(new FakeProvider(extents => extents.IncludeLocal(new EvaluatedRect(-10, 5, 0, 15))));
        presentation.RegisterVisualExtentProvider(new FakeProvider(extents =>
        {
            // The arrowhead as in the test above, with a shadow 8 to the right and 6 down that does not turn with the shape.
            EvaluatedRect drawn = extents.SlideBounds;
            Assert.AreEqual(110, drawn.Left, 1e-6);
            Assert.AreEqual(180, drawn.Top, 1e-6);
            Assert.AreEqual(130, drawn.Right, 1e-6);
            Assert.AreEqual(230, drawn.Bottom, 1e-6);
            extents.IncludeSlide(new EvaluatedRect(drawn.Left + 8, drawn.Top + 6, drawn.Right + 8, drawn.Bottom + 6));
        }));

        Assert.AreEqual(Rect(110, 180, 28, 56), shape.GetSlideBounds(BoundsKind.Visual));
    }

    [TestMethod]
    public void Visual_ExtentsOnlyGrow_AndInvalidOnesAreIgnored()
    {
        (Presentation presentation, AutoShape shape) = OnSlide(Leaf(0, 0, 100, 100));
        presentation.RegisterVisualExtentProvider(new FakeProvider(extents =>
        {
            extents.IncludeLocal(new EvaluatedRect(40, 40, 60, 60));
            extents.IncludeLocal(new EvaluatedRect(double.NaN, 0, 500, 500));
            extents.IncludeLocal(new EvaluatedRect(0, 0, double.PositiveInfinity, 500));
            extents.IncludeSlide(new EvaluatedRect(500, 0, -500, 10));
            extents.IncludeSlide(new EvaluatedRect(10, 10, 20, 20));
        }));

        Assert.AreEqual(Rect(0, 0, 100, 100), shape.GetSlideBounds(BoundsKind.Visual));
    }

    [TestMethod]
    public void Registration_KeepsTheOrder_OncePerInstance_WithoutAMutation()
    {
        (Presentation presentation, AutoShape shape) = OnSlide(Leaf(0, 0, 100, 100));
        long version = presentation.Version;
        var first = new FakeProvider(static _ => { });
        var second = new FakeProvider(static _ => { });

        Assert.IsEmpty(presentation.VisualExtentProviders);
        presentation.RegisterVisualExtentProvider(first);
        presentation.RegisterVisualExtentProvider(second);
        presentation.RegisterVisualExtentProvider(first);

        Assert.HasCount(2, presentation.VisualExtentProviders);
        Assert.AreSame(first, presentation.VisualExtentProviders[0]);
        Assert.AreSame(second, presentation.VisualExtentProviders[1]);
        Assert.AreEqual(version, presentation.Version);
        Assert.AreEqual(Rect(0, 0, 100, 100), shape.GetSlideBounds(BoundsKind.Visual));
        Assert.ThrowsExactly<ArgumentNullException>(() => presentation.RegisterVisualExtentProvider(null!));
    }

    private sealed class FakeProvider(Action<VisualExtents> add) : IVisualExtentProvider
    {
        public Shape? LastShape { get; private set; }

        public void AddExtents(Shape shape, VisualExtents extents)
        {
            LastShape = shape;
            add(extents);
        }
    }
}
