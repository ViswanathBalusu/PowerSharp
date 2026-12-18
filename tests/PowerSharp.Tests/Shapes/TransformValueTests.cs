// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Shapes;

/// <summary>
/// Tests of the transform value types: the nullable declared transforms, the validated effective frame and its rotated bounds
/// (T09.02.01, IR-SHP-003, IR-SHP-006, FR-SHP-050, FR-SHP-052, IR-SHP-011).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("IR-SHP-003")]
[Requirement("IR-SHP-006")]
[Requirement("FR-SHP-050")]
[Requirement("FR-SHP-052")]
[Requirement("IR-SHP-011")]
public sealed class TransformValueTests
{
    private const long FullTurn = 21_600_000;

    private static Point2D Point(long x, long y)
    {
        return new(new Length(x), new Length(y));
    }

    private static Size2D Size(long width, long height)
    {
        return new(new Length(width), new Length(height));
    }

    private static ShapeFrame Frame(long x, long y, long width, long height, int rotation = 0, bool flipH = false, bool flipV = false)
    {
        return new ShapeFrame(new Length(x), new Length(y), new Length(width), new Length(height), new Angle(rotation), flipH, flipV);
    }

    // ---- DeclaredTransform ----

    [TestMethod]
    public void DeclaredTransform_KeepsEveryComponentNullable()
    {
        var empty = new DeclaredTransform(null, null, null, null, null);

        Assert.IsTrue(empty.IsEmpty);
        Assert.IsNull(empty.Offset);
        Assert.IsNull(empty.Extent);
        Assert.IsNull(empty.Rotation);
        Assert.IsNull(empty.FlipHorizontal);
        Assert.IsNull(empty.FlipVertical);
    }

    [TestMethod]
    public void DeclaredTransform_PartialDeclarationKeepsOnlyWhatWasGiven()
    {
        var onlyOffset = new DeclaredTransform(Point(10, 20), null, null, null, null);
        var onlyExtent = new DeclaredTransform(null, Size(30, 40), null, null, null);
        var onlyFlipFalse = new DeclaredTransform(null, null, null, false, null);

        Assert.AreEqual(Point(10, 20), onlyOffset.Offset);
        Assert.IsNull(onlyOffset.Extent);
        Assert.IsFalse(onlyOffset.IsEmpty);
        Assert.IsNull(onlyExtent.Offset);
        Assert.AreEqual(Size(30, 40), onlyExtent.Extent);
        Assert.AreEqual(false, onlyFlipFalse.FlipHorizontal, "An explicit flipH=0 is a declaration, not an absence.");
        Assert.IsNull(onlyFlipFalse.FlipVertical);
        Assert.IsFalse(onlyFlipFalse.IsEmpty);
    }

    [TestMethod]
    [DataRow(-5_400_000)]
    [DataRow(-1)]
    [DataRow(0)]
    [DataRow(21_600_000)]
    [DataRow(43_200_001)]
    [DataRow(int.MaxValue)]
    [DataRow(int.MinValue)]
    public void DeclaredTransform_KeepsTheRotationAsRead(int units)
    {
        var transform = new DeclaredTransform(null, null, new Angle(units), null, null);

        Assert.AreEqual(units, transform.Rotation!.Value.Units);
    }

    [TestMethod]
    public void DeclaredTransform_WithChangesOneComponentAndKeepsTheOthers()
    {
        var transform = new DeclaredTransform(Point(1, 2), Size(3, 4), new Angle(5), true, false);

        DeclaredTransform changed = transform with { Extent = Size(9, 8) };

        Assert.AreEqual(Point(1, 2), changed.Offset);
        Assert.AreEqual(Size(9, 8), changed.Extent);
        Assert.AreEqual(5, changed.Rotation!.Value.Units);
        Assert.AreEqual(true, changed.FlipHorizontal);
        Assert.AreEqual(false, changed.FlipVertical);
        Assert.AreEqual(Size(3, 4), transform.Extent, "The original record is immutable.");
    }

    [TestMethod]
    public void DeclaredTransform_EqualityIsByValue()
    {
        var first = new DeclaredTransform(Point(1, 2), Size(3, 4), new Angle(5), true, null);
        var second = new DeclaredTransform(Point(1, 2), Size(3, 4), new Angle(5), true, null);
        var other = new DeclaredTransform(Point(1, 2), Size(3, 4), new Angle(5), null, true);

        Assert.AreEqual(first, second);
        Assert.AreEqual(first.GetHashCode(), second.GetHashCode());
        Assert.AreNotEqual(first, other);
    }

    [TestMethod]
    public void DeclaredTransform_AcceptsTheLimitsOfTheCoordinateTypes()
    {
        var transform = new DeclaredTransform(
            new Point2D(Length.MinCoordinate, Length.MaxCoordinate),
            new Size2D(Length.Zero, Length.MaxCoordinate),
            null,
            null,
            null);

        Assert.AreEqual(-27_273_042_329_600, transform.Offset!.Value.X.Emu);
        Assert.AreEqual(27_273_042_316_900, transform.Offset.Value.Y.Emu);
        Assert.AreEqual(27_273_042_316_900, transform.Extent!.Value.Height.Emu);
    }

    [TestMethod]
    public void DeclaredTransform_RejectsOffsetsOutsideStCoordinateWithTheParameterName()
    {
        ArgumentOutOfRangeException tooLarge = Assert.ThrowsExactly<ArgumentOutOfRangeException>(
            () => _ = new DeclaredTransform(Point(27_273_042_316_901, 0), null, null, null, null));
        ArgumentOutOfRangeException tooSmall = Assert.ThrowsExactly<ArgumentOutOfRangeException>(
            () => _ = new DeclaredTransform(Point(0, -27_273_042_329_601), null, null, null, null));

        Assert.AreEqual("offset", tooLarge.ParamName);
        Assert.AreEqual("offset", tooSmall.ParamName);
    }

    [TestMethod]
    public void DeclaredTransform_RejectsNegativeAndOversizedExtentsWithTheParameterName()
    {
        ArgumentOutOfRangeException negative = Assert.ThrowsExactly<ArgumentOutOfRangeException>(
            () => _ = new DeclaredTransform(null, Size(-1, 0), null, null, null));
        ArgumentOutOfRangeException oversized = Assert.ThrowsExactly<ArgumentOutOfRangeException>(
            () => _ = new DeclaredTransform(null, Size(0, 27_273_042_316_901), null, null, null));

        Assert.AreEqual("extent", negative.ParamName);
        Assert.AreEqual("extent", oversized.ParamName);
    }

    [TestMethod]
    public void DeclaredTransform_InitSettersValidateWithThePropertyName()
    {
        var transform = new DeclaredTransform(null, null, null, null, null);

        ArgumentOutOfRangeException offset = Assert.ThrowsExactly<ArgumentOutOfRangeException>(
            () => _ = transform with { Offset = Point(long.MaxValue, 0) });
        ArgumentOutOfRangeException extent = Assert.ThrowsExactly<ArgumentOutOfRangeException>(
            () => _ = transform with { Extent = Size(0, -2) });

        Assert.AreEqual("Offset", offset.ParamName);
        Assert.AreEqual("Extent", extent.ParamName);
    }

    // ---- DeclaredGroupTransform ----

    [TestMethod]
    public void DeclaredGroupTransform_KeepsEveryComponentNullable()
    {
        var empty = new DeclaredGroupTransform(null, null, null, null, null, null, null);
        var partial = new DeclaredGroupTransform(null, null, Point(5, 6), null, null, true, null);

        Assert.IsTrue(empty.IsEmpty);
        Assert.IsNull(empty.ChildOffset);
        Assert.IsNull(empty.ChildExtent);
        Assert.IsFalse(partial.IsEmpty);
        Assert.AreEqual(Point(5, 6), partial.ChildOffset);
        Assert.IsNull(partial.ChildExtent);
        Assert.IsNull(partial.Offset);
        Assert.AreEqual(true, partial.FlipHorizontal);
        Assert.IsNull(partial.FlipVertical);
    }

    [TestMethod]
    public void DeclaredGroupTransform_KeepsTheRotationAsRead()
    {
        var group = new DeclaredGroupTransform(Point(1, 1), Size(2, 2), Point(0, 0), Size(0, 0), new Angle(-60_000), null, null);

        Assert.AreEqual(-60_000, group.Rotation!.Value.Units);
        Assert.AreEqual(Size(0, 0), group.ChildExtent, "A zero child extent is valid here; the repair is part of the child transform.");
    }

    [TestMethod]
    public void DeclaredGroupTransform_ValidatesAllFourGeometricComponents()
    {
        ArgumentOutOfRangeException offset = Assert.ThrowsExactly<ArgumentOutOfRangeException>(
            () => _ = new DeclaredGroupTransform(Point(long.MinValue, 0), null, null, null, null, null, null));
        ArgumentOutOfRangeException extent = Assert.ThrowsExactly<ArgumentOutOfRangeException>(
            () => _ = new DeclaredGroupTransform(null, Size(-1, 1), null, null, null, null, null));
        ArgumentOutOfRangeException childOffset = Assert.ThrowsExactly<ArgumentOutOfRangeException>(
            () => _ = new DeclaredGroupTransform(null, null, Point(0, 27_273_042_316_901), null, null, null, null));
        ArgumentOutOfRangeException childExtent = Assert.ThrowsExactly<ArgumentOutOfRangeException>(
            () => _ = new DeclaredGroupTransform(null, null, null, Size(1, -1), null, null, null));

        Assert.AreEqual("offset", offset.ParamName);
        Assert.AreEqual("extent", extent.ParamName);
        Assert.AreEqual("childOffset", childOffset.ParamName);
        Assert.AreEqual("childExtent", childExtent.ParamName);
    }

    [TestMethod]
    public void DeclaredGroupTransform_InitSettersValidateAndWithKeepsTheRest()
    {
        var group = new DeclaredGroupTransform(Point(1, 2), Size(3, 4), Point(5, 6), Size(7, 8), new Angle(9), false, true);

        DeclaredGroupTransform changed = group with { ChildExtent = Size(70, 80) };
        ArgumentOutOfRangeException invalid = Assert.ThrowsExactly<ArgumentOutOfRangeException>(
            () => _ = group with { ChildOffset = Point(long.MaxValue, 0) });

        Assert.AreEqual(Size(70, 80), changed.ChildExtent);
        Assert.AreEqual(Point(5, 6), changed.ChildOffset);
        Assert.AreEqual(false, changed.FlipHorizontal);
        Assert.AreEqual(true, changed.FlipVertical);
        Assert.AreEqual("ChildOffset", invalid.ParamName);
    }

    // ---- ShapeFrame: values and validation ----

    [TestMethod]
    public void ShapeFrame_ExposesOffsetExtentAndBounds()
    {
        ShapeFrame frame = Frame(100, 200, 300, 400, 0, flipH: true, flipV: false);

        Assert.AreEqual(Point(100, 200), frame.Offset);
        Assert.AreEqual(Size(300, 400), frame.Extent);
        Assert.AreEqual(new Rect2D(new Length(100), new Length(200), new Length(300), new Length(400)), frame.Bounds);
        Assert.IsTrue(frame.FlipHorizontal);
        Assert.IsFalse(frame.FlipVertical);
    }

    [TestMethod]
    public void ShapeFrame_DefaultIsAZeroFrameAtTheOrigin()
    {
        ShapeFrame frame = default;

        Assert.AreEqual(Point(0, 0), frame.Center);
        Assert.AreEqual(0, frame.Rotation.Units);
        Assert.AreEqual(frame.Bounds, frame.RotatedBounds);
    }

    [TestMethod]
    public void ShapeFrame_CenterRoundsHalfEmuAwayFromZero()
    {
        Assert.AreEqual(Point(2, 3), Frame(0, 0, 3, 5).Center, "1.5 and 2.5 round up.");
        Assert.AreEqual(Point(-2, -3), Frame(-3, -5, 3, 5).Center, "-1.5 and -2.5 round away from zero.");
        Assert.AreEqual(Point(150, 400), Frame(100, 200, 100, 400).Center);
    }

    [TestMethod]
    [DataRow(0, 0)]
    [DataRow(60_000, 60_000)]
    [DataRow(-60_000, 21_540_000)]
    [DataRow(-5_400_000, 16_200_000)]
    [DataRow(-21_600_000, 0)]
    [DataRow(-21_600_001, 21_599_999)]
    [DataRow(21_599_999, 21_599_999)]
    [DataRow(21_600_000, 0)]
    [DataRow(21_600_001, 1)]
    [DataRow(43_200_000, 0)]
    [DataRow(64_800_000 + 5_400_000, 5_400_000)]
    [DataRow(int.MaxValue, 9_083_647)]
    [DataRow(int.MinValue, 12_516_352)]
    public void ShapeFrame_NormalizesTheRotationIntoOneTurn(int declared, int expected)
    {
        ShapeFrame frame = Frame(0, 0, 10, 10, declared);

        Assert.AreEqual(expected, frame.Rotation.Units);
        Assert.IsTrue(frame.Rotation.Units >= 0 && frame.Rotation.Units < FullTurn);
    }

    [TestMethod]
    public void ShapeFrame_NormalizationLeavesTheDeclaredTransformUntouched()
    {
        var declared = new DeclaredTransform(null, null, new Angle(-5_400_000), null, null);

        ShapeFrame effective = Frame(0, 0, 10, 10, declared.Rotation!.Value.Units);

        Assert.AreEqual(-5_400_000, declared.Rotation.Value.Units);
        Assert.AreEqual(16_200_000, effective.Rotation.Units);
    }

    [TestMethod]
    public void ShapeFrame_AcceptsTheLimitsAndRejectsAnythingBeyondWithTheParameterName()
    {
        _ = new ShapeFrame(Length.MinCoordinate, Length.MaxCoordinate, Length.Zero, Length.MaxCoordinate, Angle.Zero, false, false);

        ArgumentOutOfRangeException x = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = Frame(27_273_042_316_901, 0, 1, 1));
        ArgumentOutOfRangeException y = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = Frame(0, -27_273_042_329_601, 1, 1));
        ArgumentOutOfRangeException width = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = Frame(0, 0, -1, 1));
        ArgumentOutOfRangeException height = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = Frame(0, 0, 1, 27_273_042_316_901));

        Assert.AreEqual("x", x.ParamName);
        Assert.AreEqual("y", y.ParamName);
        Assert.AreEqual("width", width.ParamName);
        Assert.AreEqual("height", height.ParamName);
    }

    [TestMethod]
    public void ShapeFrame_EqualityAndDeconstructionUseAllComponents()
    {
        ShapeFrame frame = Frame(1, 2, 3, 4, -60_000, true, false);
        ShapeFrame same = Frame(1, 2, 3, 4, 21_540_000, true, false);
        ShapeFrame flipped = Frame(1, 2, 3, 4, -60_000, true, true);

        (Length x, Length y, Length width, Length height, Angle rotation, bool flipH, bool flipV) = frame;

        Assert.AreEqual(frame, same, "Frames compare by their effective, normalized values.");
        Assert.AreNotEqual(frame, flipped);
        Assert.AreEqual((1L, 2L, 3L, 4L, 21_540_000, true, false), (x.Emu, y.Emu, width.Emu, height.Emu, rotation.Units, flipH, flipV));
    }

    // ---- ShapeFrame: rotated bounds (hand-computed expectations) ----

    [TestMethod]
    public void RotatedBounds_At0DegreesIsTheFrame()
    {
        ShapeFrame frame = Frame(100, 50, 1000, 400);

        Assert.AreEqual(new Rect2D(new Length(100), new Length(50), new Length(1000), new Length(400)), frame.RotatedBounds);
    }

    [TestMethod]
    public void RotatedBounds_At30DegreesWidensTheBoxAroundTheCenter()
    {
        // 1000 x 400 at the origin: center (500, 200), half extents 500 and 200, sin 30 = 0.5, cos 30 = 0.8660254.
        // Reach x = 500 * 0.8660254 + 200 * 0.5 = 533.0127; reach y = 500 * 0.5 + 200 * 0.8660254 = 423.2051.
        // Edges: left 500 - 533.0127 = -33.0127 -> -33; right 1033.0127 -> 1033; top 200 - 423.2051 = -223.2051 -> -223; bottom 623.2051 -> 623.
        ShapeFrame frame = Frame(0, 0, 1000, 400, 1_800_000);

        Rect2D bounds = frame.RotatedBounds;

        Assert.AreEqual(-33, bounds.Left.Emu);
        Assert.AreEqual(-223, bounds.Top.Emu);
        Assert.AreEqual(1033, bounds.Right.Emu);
        Assert.AreEqual(623, bounds.Bottom.Emu);
        Assert.AreEqual(1066, bounds.Width.Emu);
        Assert.AreEqual(846, bounds.Height.Emu);
        Assert.AreEqual(frame.Center, bounds.Center, "The box is symmetric about the center of the frame.");
    }

    [TestMethod]
    public void RotatedBounds_At90DegreesSwapsTheExtentsAboutTheSameCenter()
    {
        // Center (500, 200); the box becomes 400 wide and 1000 high: left 300, right 700, top -300, bottom 700.
        ShapeFrame frame = Frame(0, 0, 1000, 400, 5_400_000);

        Assert.AreEqual(new Rect2D(new Length(300), new Length(-300), new Length(400), new Length(1000)), frame.RotatedBounds);
    }

    [TestMethod]
    public void RotatedBounds_At90DegreesWithOddExtentsIsExact()
    {
        // 3 x 5 at (10, 20): center (11.5, 22.5); rotated half extents 2.5 and 1.5: left 9, right 14, top 21, bottom 24.
        ShapeFrame frame = Frame(10, 20, 3, 5, 5_400_000);

        Assert.AreEqual(new Rect2D(new Length(9), new Length(21), new Length(5), new Length(3)), frame.RotatedBounds);
    }

    [TestMethod]
    public void RotatedBounds_At135DegreesUsesTheSymmetricReach()
    {
        // Center (500, 200); sin 135 = 0.7071068, |cos 135| = 0.7071068; both reaches are (500 + 200) * 0.7071068 = 494.9747.
        // Edges: left 5.0253 -> 5; right 994.9747 -> 995; top -294.9747 -> -295; bottom 694.9747 -> 695.
        ShapeFrame frame = Frame(0, 0, 1000, 400, 8_100_000);

        Rect2D bounds = frame.RotatedBounds;

        Assert.AreEqual(5, bounds.Left.Emu);
        Assert.AreEqual(-295, bounds.Top.Emu);
        Assert.AreEqual(995, bounds.Right.Emu);
        Assert.AreEqual(695, bounds.Bottom.Emu);
    }

    [TestMethod]
    public void RotatedBounds_At180And270DegreesFollowTheQuarterTurns()
    {
        ShapeFrame half = Frame(100, 50, 1000, 400, 10_800_000);
        ShapeFrame threeQuarters = Frame(0, 0, 1000, 400, 16_200_000);

        Assert.AreEqual(half.Bounds, half.RotatedBounds);
        Assert.AreEqual(new Rect2D(new Length(300), new Length(-300), new Length(400), new Length(1000)), threeQuarters.RotatedBounds);
    }

    [TestMethod]
    public void RotatedBounds_NegativeAndLargeDeclaredAnglesGiveTheBoundsOfTheirNormalizedAngle()
    {
        Rect2D at30 = Frame(0, 0, 1000, 400, 1_800_000).RotatedBounds;

        Assert.AreEqual(at30, Frame(0, 0, 1000, 400, 1_800_000 - (3 * 21_600_000)).RotatedBounds);
        Assert.AreEqual(at30, Frame(0, 0, 1000, 400, 1_800_000 + (2 * 21_600_000)).RotatedBounds);
        Assert.AreEqual(Frame(0, 0, 1000, 400, 5_400_000).RotatedBounds, Frame(0, 0, 1000, 400, -16_200_000).RotatedBounds);
    }

    [TestMethod]
    public void RotatedBounds_IgnoresFlips()
    {
        Rect2D plain = Frame(0, 0, 1000, 400, 1_800_000).RotatedBounds;

        Assert.AreEqual(plain, Frame(0, 0, 1000, 400, 1_800_000, flipH: true, flipV: true).RotatedBounds);
    }

    [TestMethod]
    public void RotatedBounds_OfALineWithoutExtentIsTheRotatedSegment()
    {
        // A horizontal line 1000 long at (0, 0), height 0, turned by 90 degrees: a vertical segment through its center (500, 0).
        ShapeFrame frame = Frame(0, 0, 1000, 0, 5_400_000);

        Assert.AreEqual(new Rect2D(new Length(500), new Length(-500), Length.Zero, new Length(1000)), frame.RotatedBounds);
    }

    [TestMethod]
    public void RotatedBounds_WorksAtTheCoordinateLimitsWithoutOverflow()
    {
        ShapeFrame frame = new(Length.MaxCoordinate - new Length(1_000), Length.Zero, new Length(1_000), new Length(1_000), new Angle(2_700_000), false, false);

        Rect2D bounds = frame.RotatedBounds;

        Assert.IsTrue(bounds.Width.Emu > 1_000 && bounds.Width.Emu < 1_415);
    }
}
