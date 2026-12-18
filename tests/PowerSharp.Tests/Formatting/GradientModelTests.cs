// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formatting;

/// <summary>
/// Tests of the gradient model of T10.01.02: <see cref="GradientFill"/> with its stops, <see cref="LinearShading"/> and
/// <see cref="PathShading"/>, the nullable flags, value equality, and the <see cref="GradientFocus"/> presets, whose expected
/// rectangles are the attribute values PowerPoint writes in <c>a:fillToRect</c> and <c>a:tileRect</c> for its direction presets.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-FMT-020")]
[Requirement("FR-FMT-021")]
[Requirement("FR-FMT-022")]
[Requirement("FR-FMT-023")]
[Requirement("FR-FMT-024")]
public sealed class GradientModelTests
{
    private static readonly string[] s_pathShadeKindNames = ["Circle", "Rectangle", "Shape", "Unknown"];

    private static GradientStop Stop(int position, byte red)
    {
        return new GradientStop(new Ratio(position), ColorSpec.FromSrgb(red, 0x00, 0x00));
    }

    private static int[] Units(RelativeRect rect)
    {
        return [rect.Left.Units, rect.Top.Units, rect.Right.Units, rect.Bottom.Units];
    }

    private static RelativeRect Rect(int l, int t, int r, int b)
    {
        return new RelativeRect(new Ratio(l), new Ratio(t), new Ratio(r), new Ratio(b));
    }

    // ---- Gradient fill ----

    [TestMethod]
    public void GradientFill_KeepsStopsInDocumentOrderWithDeclaredPositions()
    {
        // Document order is not sorted order (FR-FMT-021): a later stop may sit at a lower position.
        GradientStop[] input = [Stop(50_000, 1), Stop(0, 2), Stop(100_000, 3), Stop(50_000, 4)];

        var fill = new GradientFill(input, null, null, TileFlip.None, null);

        Assert.AreEqual(4, fill.Stops.Count);
        int[] positions = [50_000, 0, 100_000, 50_000];
        for (int i = 0; i < positions.Length; i++)
        {
            Assert.AreEqual(positions[i], fill.Stops[i].Position.Units, $"stop {i}");
            Assert.AreEqual(ColorSpec.FromSrgb((byte)(i + 1), 0x00, 0x00), fill.Stops[i].Color, $"stop {i}");
        }
    }

    [TestMethod]
    public void GradientFill_CopiesTheStopsItIsGiven()
    {
        var list = new List<GradientStop> { Stop(0, 1), Stop(100_000, 2) };
        var fill = new GradientFill(list, null, null, TileFlip.None, null);

        list.Clear();
        list.Add(Stop(10, 9));

        Assert.AreEqual(2, fill.Stops.Count);
        Assert.AreEqual(0, fill.Stops[0].Position.Units);
        Assert.AreEqual(100_000, fill.Stops[1].Position.Units);
    }

    [TestMethod]
    public void GradientFill_StopsAreReadOnly()
    {
        var fill = new GradientFill([Stop(0, 1), Stop(100_000, 2)], null, null, TileFlip.None, null);

        Assert.IsTrue(fill.Stops is not IList<GradientStop> list || list.IsReadOnly);
    }

    [TestMethod]
    public void GradientFill_NullableMembersStayNullAndFlagsKeepDeclaredValues()
    {
        var bare = new GradientFill([Stop(0, 1), Stop(100_000, 2)], null, null, TileFlip.None, null);

        Assert.IsNull(bare.Shading);
        Assert.IsNull(bare.TileRect);
        Assert.IsNull(bare.RotateWithShape);
        Assert.AreEqual(TileFlip.None, bare.Flip);

        GradientFill declared = bare with { RotateWithShape = false, Flip = TileFlip.XY, TileRect = Rect(0, 0, -100_000, -100_000) };

        Assert.AreEqual(false, declared.RotateWithShape);
        Assert.AreEqual(TileFlip.XY, declared.Flip);
        Assert.AreEqual(Rect(0, 0, -100_000, -100_000), declared.TileRect);
        Assert.AreEqual(2, declared.Stops.Count);
    }

    [TestMethod]
    public void GradientFill_AcceptsNoStopsAndOneStop()
    {
        // The model keeps what a file declares; PS1001 and the one-stop rule belong to the effective value (spec 10 section 6.7).
        Assert.AreEqual(0, new GradientFill([], null, null, TileFlip.None, null).Stops.Count);
        Assert.AreEqual(1, new GradientFill([Stop(0, 1)], null, null, TileFlip.None, null).Stops.Count);
    }

    [TestMethod]
    public void GradientFill_RejectsStopPositionsOutsideZeroToOneHundredThousand()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new GradientFill([Stop(-1, 1)], null, null, TileFlip.None, null));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new GradientFill([Stop(100_001, 1)], null, null, TileFlip.None, null));
        Assert.AreEqual(2, new GradientFill([Stop(0, 1), Stop(100_000, 1)], null, null, TileFlip.None, null).Stops.Count);
    }

    [TestMethod]
    public void GradientFill_RejectsNullStopsAndStopsWithoutColor()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => new GradientFill(null!, null, null, TileFlip.None, null));
        Assert.ThrowsExactly<ArgumentException>(() => new GradientFill([default], null, null, TileFlip.None, null));

        var fill = new GradientFill([Stop(0, 1), Stop(100_000, 2)], null, null, TileFlip.None, null);
        Assert.ThrowsExactly<ArgumentNullException>(() => fill with { Stops = null! });
    }

    [TestMethod]
    public void GradientFill_WithStops_ReplacesAndRevalidatesTheList()
    {
        var fill = new GradientFill([Stop(0, 1), Stop(100_000, 2)], null, null, TileFlip.None, null);

        GradientFill replaced = fill with { Stops = [Stop(0, 7), Stop(40_000, 8), Stop(100_000, 9)] };

        Assert.AreEqual(3, replaced.Stops.Count);
        Assert.AreEqual(2, fill.Stops.Count);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => fill with { Stops = [Stop(200_000, 1)] });
    }

    // ---- Equality ----

    [TestMethod]
    public void GradientFills_WithEqualMembers_AreEqualWithEqualHashCodes()
    {
        GradientFill a = Build();
        GradientFill b = Build();

        Assert.AreEqual(a, b);
        Assert.IsTrue(a == b);
        Assert.AreEqual(a.GetHashCode(), b.GetHashCode());
        Assert.IsFalse(ReferenceEquals(a, b));

        static GradientFill Build()
        {
            return new GradientFill(
                [Stop(0, 1), Stop(100_000, 2)],
                new LinearShading(Angle.FromDegrees(90), true),
                Rect(0, 0, -100_000, -100_000),
                TileFlip.X,
                false);
        }
    }

    [TestMethod]
    public void GradientFills_DifferingInAnyMember_AreNotEqual()
    {
        var baseline = new GradientFill([Stop(0, 1), Stop(100_000, 2)], new LinearShading(new Angle(5_400_000), false), null, TileFlip.None, null);

        Assert.AreNotEqual(baseline, baseline with { Stops = [Stop(0, 1), Stop(90_000, 2)] });
        Assert.AreNotEqual(baseline, baseline with { Stops = [Stop(100_000, 2), Stop(0, 1)] });
        Assert.AreNotEqual(baseline, baseline with { Stops = [Stop(0, 1)] });
        Assert.AreNotEqual(baseline, baseline with { Shading = new LinearShading(new Angle(5_400_000), true) });
        Assert.AreNotEqual(baseline, baseline with { Shading = new LinearShading(new Angle(5_400_001), false) });
        Assert.AreNotEqual(baseline, baseline with { Shading = null });
        Assert.AreNotEqual(baseline, baseline with { TileRect = RelativeRect.None });
        Assert.AreNotEqual(baseline, baseline with { Flip = TileFlip.Y });
        Assert.AreNotEqual(baseline, baseline with { RotateWithShape = true });
        Assert.AreNotEqual<Fill>(baseline, Fill.Solid(ColorSpec.FromSrgb(1, 0, 0)));
    }

    [TestMethod]
    public void GradientFill_DeclaredNullAndDeclaredFalse_AreDifferent()
    {
        // rotWithShape absent resolves to true, so null must stay distinct from both declared values (FR-FMT-025).
        var absent = new GradientFill([Stop(0, 1)], new LinearShading(Angle.Zero, null), null, TileFlip.None, null);

        Assert.AreNotEqual(absent, absent with { RotateWithShape = true });
        Assert.AreNotEqual(absent, absent with { RotateWithShape = false });
        Assert.AreNotEqual(absent, absent with { Shading = new LinearShading(Angle.Zero, false) });
    }

    // ---- Linear and path shading ----

    [TestMethod]
    public void LinearShading_HoldsAngleAndNullableScaled()
    {
        var unscaled = new LinearShading(new Angle(2_700_000), null);
        var scaled = new LinearShading(new Angle(2_700_000), true);

        Assert.AreEqual(45.0, unscaled.Angle.Degrees);
        Assert.IsNull(unscaled.Scaled);
        Assert.AreEqual(true, scaled.Scaled);
        Assert.AreNotEqual(unscaled, scaled);
        Assert.AreEqual(scaled, new LinearShading(Angle.FromDegrees(45), true));

        (Angle angle, bool? flag) = scaled;
        Assert.AreEqual(2_700_000, angle.Units);
        Assert.AreEqual(true, flag);
    }

    [TestMethod]
    public void LinearShading_AcceptsTheWholeSchemaAngleRangeAndNothingElse()
    {
        Assert.AreEqual(0, new LinearShading(new Angle(0), null).Angle.Units);
        Assert.AreEqual(21_599_999, new LinearShading(new Angle(21_599_999), null).Angle.Units);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new LinearShading(new Angle(-1), null));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new LinearShading(new Angle(21_600_000), null));

        var shading = new LinearShading(Angle.Zero, null);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => shading with { Angle = new Angle(Angle.FullCircleUnits) });
    }

    [TestMethod]
    public void PathShading_HoldsKindAndOptionalFocusRectangle()
    {
        var withFocus = new PathShading(PathShadeKind.Circle, Rect(50_000, 50_000, 50_000, 50_000));
        var noFocus = new PathShading(PathShadeKind.Shape, null);

        Assert.AreEqual(PathShadeKind.Circle, withFocus.Kind);
        Assert.AreEqual(Rect(50_000, 50_000, 50_000, 50_000), withFocus.FocusRect);
        Assert.IsNull(noFocus.FocusRect);
        Assert.AreEqual(new PathShading(PathShadeKind.Circle, Rect(50_000, 50_000, 50_000, 50_000)), withFocus);
        Assert.AreNotEqual(withFocus, noFocus);
        Assert.AreNotEqual<GradientShading>(withFocus, new LinearShading(Angle.Zero, null));
    }

    [TestMethod]
    public void PathShadeKind_HasTheThreeSchemaKindsAndUnknown()
    {
        CollectionAssert.AreEqual(s_pathShadeKindNames, Enum.GetNames<PathShadeKind>());
    }

    // ---- Direction presets ----

    [TestMethod]
    public void GradientFocus_Center_IsAPointInTheMiddleWithAnEmptyTileRectangle()
    {
        (RelativeRect focus, RelativeRect tile) = GradientFocus.Center;

        // PowerPoint: <a:fillToRect l="50000" t="50000" r="50000" b="50000"/> and <a:tileRect/>.
        Assert.AreEqual(Rect(50_000, 50_000, 50_000, 50_000), focus);
        Assert.AreEqual(Rect(0, 0, 0, 0), tile);
        Assert.IsTrue(tile.IsNone);
    }

    [TestMethod]
    [DataRow(RectCorner.TopLeft, 0, 0, 100_000, 100_000, 0, 0, -100_000, -100_000)]
    [DataRow(RectCorner.TopRight, 100_000, 0, 0, 100_000, -100_000, 0, 0, -100_000)]
    [DataRow(RectCorner.BottomLeft, 0, 100_000, 100_000, 0, 0, -100_000, -100_000, 0)]
    [DataRow(RectCorner.BottomRight, 100_000, 100_000, 0, 0, -100_000, -100_000, 0, 0)]
    public void GradientFocus_FromCorner_ReturnsTheRectanglesPowerPointWrites(
        RectCorner corner, int fl, int ft, int fr, int fb, int tl, int tt, int tr, int tb)
    {
        (RelativeRect focus, RelativeRect tile) = GradientFocus.FromCorner(corner);

        Assert.AreEqual(Rect(fl, ft, fr, fb), focus);
        Assert.AreEqual(Rect(tl, tt, tr, tb), tile);
    }

    [TestMethod]
    [DataRow(RectCorner.TopLeft, 0.0, 0.0)]
    [DataRow(RectCorner.TopRight, 1.0, 0.0)]
    [DataRow(RectCorner.BottomLeft, 0.0, 1.0)]
    [DataRow(RectCorner.BottomRight, 1.0, 1.0)]
    public void GradientFocus_FromCorner_FocusIsAPointAtThatCornerOfTheTileRectangle(RectCorner corner, double x, double y)
    {
        // Spec 10 section 6.5: F = [l, 1 - r] x [t, 1 - b] in unit tile coordinates.
        (RelativeRect focus, _) = GradientFocus.FromCorner(corner);

        double left = focus.Left.Units / 100_000.0;
        double right = 1.0 - (focus.Right.Units / 100_000.0);
        double top = focus.Top.Units / 100_000.0;
        double bottom = 1.0 - (focus.Bottom.Units / 100_000.0);

        Assert.AreEqual(x, left, 0.0);
        Assert.AreEqual(x, right, 0.0);
        Assert.AreEqual(y, top, 0.0);
        Assert.AreEqual(y, bottom, 0.0);
    }

    [TestMethod]
    public void GradientFocus_FromCorner_TileRectangleExtendsAwayFromTheCornerByTheWholeBox()
    {
        // The tile rectangle doubles the fill box on the two sides away from the corner and covers the box (spec 10 section 6.6).
        foreach (RectCorner corner in Enum.GetValues<RectCorner>())
        {
            (_, RelativeRect tile) = GradientFocus.FromCorner(corner);

            int outsets = 0;
            foreach (int units in Units(tile))
            {
                Assert.IsTrue(units == 0 || units == -100_000, $"{corner}: {units}");
                outsets += units == -100_000 ? 1 : 0;
            }

            Assert.AreEqual(2, outsets, corner.ToString());
        }
    }

    [TestMethod]
    public void GradientFocus_FromCorner_RejectsAnUndefinedCorner()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => GradientFocus.FromCorner((RectCorner)99));
    }

    // ---- Helpers on Fill ----

    [TestMethod]
    public void FillLinearGradient_BuildsLinearShadingWithNothingElseDeclared()
    {
        GradientFill fill = Fill.LinearGradient(Angle.FromDegrees(90), Stop(0, 1), Stop(100_000, 2));

        Assert.AreEqual(new LinearShading(new Angle(5_400_000), null), fill.Shading);
        Assert.AreEqual(2, fill.Stops.Count);
        Assert.IsNull(fill.TileRect);
        Assert.IsNull(fill.RotateWithShape);
        Assert.AreEqual(TileFlip.None, fill.Flip);
    }

    [TestMethod]
    public void FillLinearGradient_RejectsFewerThanTwoStopsAndBadAngles()
    {
        Assert.ThrowsExactly<ArgumentException>(() => Fill.LinearGradient(Angle.Zero, Stop(0, 1)));
        Assert.ThrowsExactly<ArgumentException>(() => Fill.LinearGradient(Angle.Zero));
        Assert.ThrowsExactly<ArgumentNullException>(() => Fill.LinearGradient(Angle.Zero, null!));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Fill.LinearGradient(new Angle(-5), Stop(0, 1), Stop(100_000, 2)));
    }

    [TestMethod]
    public void FillPathGradient_FromPreset_PutsFocusInTheShadingAndTileInTheFill()
    {
        GradientFill fill = Fill.PathGradient(PathShadeKind.Rectangle, GradientFocus.FromCorner(RectCorner.TopLeft), Stop(0, 1), Stop(100_000, 2));

        Assert.AreEqual(new PathShading(PathShadeKind.Rectangle, Rect(0, 0, 100_000, 100_000)), fill.Shading);
        Assert.AreEqual(Rect(0, 0, -100_000, -100_000), fill.TileRect);
    }

    [TestMethod]
    public void FillPathGradient_FromFocusRectangle_LeavesTheTileRectangleUndeclared()
    {
        GradientFill fill = Fill.PathGradient(PathShadeKind.Circle, Rect(25_000, 25_000, 75_000, 75_000), Stop(0, 1), Stop(100_000, 2));

        Assert.AreEqual(new PathShading(PathShadeKind.Circle, Rect(25_000, 25_000, 75_000, 75_000)), fill.Shading);
        Assert.IsNull(fill.TileRect);
        Assert.ThrowsExactly<ArgumentException>(() => Fill.PathGradient(PathShadeKind.Circle, GradientFocus.Center, Stop(0, 1)));
    }
}
