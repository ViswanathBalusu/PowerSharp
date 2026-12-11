// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Images;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Graphics.Tests.Images;

// Expected corners are worked out by hand for the rectangle (10, 20, 100, 50), whose center is (60, 45): a clockwise quarter turn on the
// y-down page takes the offset (dx, dy) from the center to (-dy, dx), a half turn to (-dx, -dy) and three quarters to (dy, -dx); a flip
// mirrors inside the rectangle before the rotation (the order of DrawingML a:xfrm). Matrices are row-vector matrices (p' = p x M), applied with
// Vector2.Transform.
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DLS-055")]
public sealed class ImagePlacementTests
{
    private const float Epsilon = 1e-4f;

    private static readonly RectangleF s_rect = new(10f, 20f, 100f, 50f);
    private static readonly Vector2[] s_unitCorners = [new(0f, 0f), new(1f, 0f), new(1f, 1f), new(0f, 1f)];

    private static void AssertCorners(Matrix3x2 matrix, Vector2 topLeft, Vector2 topRight, Vector2 bottomRight, Vector2 bottomLeft, string message)
    {
        Vector2[] expected = [topLeft, topRight, bottomRight, bottomLeft];
        for (int i = 0; i < 4; i++)
        {
            var actual = Vector2.Transform(s_unitCorners[i], matrix);
            Assert.AreEqual(expected[i].X, actual.X, Epsilon, message + " corner " + i + " x, actual " + actual);
            Assert.AreEqual(expected[i].Y, actual.Y, Epsilon, message + " corner " + i + " y, actual " + actual);
        }
    }

    [TestMethod]
    public void Map_WithoutRotationOrFlip_ScalesTheUnitSquareToTheRectangle()
    {
        Matrix3x2 matrix = ImagePlacement.Map(s_rect);

        Assert.AreEqual(new Matrix3x2(100f, 0f, 0f, 50f, 10f, 20f), matrix);
        AssertCorners(matrix, new(10f, 20f), new(110f, 20f), new(110f, 70f), new(10f, 70f), "plain");
    }

    [TestMethod]
    public void Map_FlipHorizontal_MirrorsLeftAndRight()
    {
        Matrix3x2 matrix = ImagePlacement.Map(s_rect, flipHorizontal: true);

        Assert.AreEqual(new Matrix3x2(-100f, 0f, 0f, 50f, 110f, 20f), matrix);
        AssertCorners(matrix, new(110f, 20f), new(10f, 20f), new(10f, 70f), new(110f, 70f), "flip H");
    }

    [TestMethod]
    public void Map_FlipVertical_MirrorsTopAndBottom()
    {
        Matrix3x2 matrix = ImagePlacement.Map(s_rect, flipVertical: true);

        Assert.AreEqual(new Matrix3x2(100f, 0f, 0f, -50f, 10f, 70f), matrix);
        AssertCorners(matrix, new(10f, 70f), new(110f, 70f), new(110f, 20f), new(10f, 20f), "flip V");
    }

    [TestMethod]
    public void Map_BothFlips_MirrorBothAxes()
    {
        Matrix3x2 matrix = ImagePlacement.Map(s_rect, flipHorizontal: true, flipVertical: true);

        AssertCorners(matrix, new(110f, 70f), new(10f, 70f), new(10f, 20f), new(110f, 20f), "flip H and V");
    }

    [TestMethod]
    public void Map_QuarterTurn_RotatesClockwiseAboutTheCenter()
    {
        Matrix3x2 matrix = ImagePlacement.Map(s_rect, Angle.Quarter);

        AssertCorners(matrix, new(85f, -5f), new(85f, 95f), new(35f, 95f), new(35f, -5f), "90 degrees");
        Assert.AreEqual(0f, matrix.M11, "the linear part of a quarter turn holds only 0, 100 and 50");
        Assert.AreEqual(0f, matrix.M22);
    }

    [TestMethod]
    public void Map_HalfTurn_EqualsBothFlips()
    {
        Matrix3x2 matrix = ImagePlacement.Map(s_rect, Angle.Half);

        AssertCorners(matrix, new(110f, 70f), new(10f, 70f), new(10f, 20f), new(110f, 20f), "180 degrees");
        Assert.AreEqual(ImagePlacement.Map(s_rect, default, flipHorizontal: true, flipVertical: true), matrix);
    }

    [TestMethod]
    public void Map_ThreeQuarterTurn_AndNegativeQuarter_AreTheSame()
    {
        Matrix3x2 matrix = ImagePlacement.Map(s_rect, new Angle(3 * 5_400_000));

        AssertCorners(matrix, new(35f, 95f), new(35f, -5f), new(85f, -5f), new(85f, 95f), "270 degrees");
        AssertCorners(ImagePlacement.Map(s_rect, new Angle(-5_400_000)), new(35f, 95f), new(35f, -5f), new(85f, -5f), new(85f, 95f), "-90 degrees");
    }

    [TestMethod]
    public void Map_FullTurn_IsTheUnrotatedMatrix()
    {
        Assert.AreEqual(ImagePlacement.Map(s_rect), ImagePlacement.Map(s_rect, new Angle(Angle.FullCircleUnits)));
        Assert.AreEqual(ImagePlacement.Map(s_rect), ImagePlacement.Map(s_rect, Angle.Zero));
    }

    [TestMethod]
    public void Map_QuarterTurnWithFlipHorizontal_FlipsBeforeItRotates()
    {
        Matrix3x2 matrix = ImagePlacement.Map(s_rect, Angle.Quarter, flipHorizontal: true);

        AssertCorners(matrix, new(85f, 95f), new(85f, -5f), new(35f, -5f), new(35f, 95f), "90 degrees and flip H");
    }

    [TestMethod]
    public void Map_QuarterTurnWithFlipVertical_FlipsBeforeItRotates()
    {
        Matrix3x2 matrix = ImagePlacement.Map(s_rect, Angle.Quarter, flipVertical: true);

        // Flip V gives the corners (10,70) (110,70) (110,20) (10,20); the quarter turn then takes offsets (dx, dy) to (-dy, dx).
        AssertCorners(matrix, new(35f, -5f), new(35f, 95f), new(85f, 95f), new(85f, -5f), "90 degrees and flip V");
    }

    [TestMethod]
    public void Map_QuarterTurnWithBothFlips_EqualsThreeQuarterTurn()
    {
        Matrix3x2 matrix = ImagePlacement.Map(s_rect, Angle.Quarter, flipHorizontal: true, flipVertical: true);

        Assert.AreEqual(ImagePlacement.Map(s_rect, new Angle(3 * 5_400_000)), matrix);
    }

    [TestMethod]
    public void Map_ArbitraryAngle_RotatesEveryCornerAboutTheCenter()
    {
        var rect = new RectangleF(0f, 0f, 100f, 100f);
        const double Degrees = 30.0;
        Matrix3x2 matrix = ImagePlacement.Map(rect, Angle.FromDegrees(Degrees));
        double cos = Math.Cos(Degrees * Math.PI / 180.0);
        double sin = Math.Sin(Degrees * Math.PI / 180.0);

        Vector2[] unit = s_unitCorners;
        for (int i = 0; i < 4; i++)
        {
            double dx = (unit[i].X * 100.0) - 50.0;
            double dy = (unit[i].Y * 100.0) - 50.0;
            var actual = Vector2.Transform(unit[i], matrix);
            Assert.AreEqual((float)(50.0 + (dx * cos) - (dy * sin)), actual.X, Epsilon, "x of corner " + i);
            Assert.AreEqual((float)(50.0 + (dx * sin) + (dy * cos)), actual.Y, Epsilon, "y of corner " + i);
        }

        var center = Vector2.Transform(new Vector2(0.5f, 0.5f), matrix);
        Assert.AreEqual(50f, center.X, Epsilon);
        Assert.AreEqual(50f, center.Y, Epsilon);
    }

    [TestMethod]
    public void Map_Rotation_KeepsTheSideLengthsOfTheRectangle()
    {
        Matrix3x2 matrix = ImagePlacement.Map(s_rect, Angle.FromDegrees(37.5), flipHorizontal: true);

        Vector2 axes = MatrixMath.AxisScales(matrix);
        Assert.AreEqual(100f, axes.X, Epsilon);
        Assert.AreEqual(50f, axes.Y, Epsilon);
    }

    [TestMethod]
    public void Map_NoEntryIsNegativeZero()
    {
        foreach (Angle rotation in new[] { Angle.Zero, Angle.Quarter, Angle.Half, new Angle(3 * 5_400_000) })
        {
            foreach (bool flipH in new[] { false, true })
            {
                foreach (bool flipV in new[] { false, true })
                {
                    Matrix3x2 m = ImagePlacement.Map(new RectangleF(0f, 0f, 20f, 10f), rotation, flipH, flipV);
                    float[] entries = [m.M11, m.M12, m.M21, m.M22, m.M31, m.M32];
                    foreach (float entry in entries)
                    {
                        Assert.IsFalse(entry == 0f && float.IsNegative(entry), $"rotation {rotation.Units}, flips {flipH} {flipV}: {m}");
                    }
                }
            }
        }
    }

    [TestMethod]
    public void Map_EmptyRectangle_GivesASingularMatrix()
    {
        Matrix3x2 matrix = ImagePlacement.Map(new RectangleF(5f, 5f, 0f, 10f));

        Assert.AreEqual(0f, (matrix.M11 * matrix.M22) - (matrix.M12 * matrix.M21));
    }

    [TestMethod]
    public void Map_RejectsRectanglesThatAreNotFiniteOrHaveANegativeSize()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ImagePlacement.Map(new RectangleF(float.NaN, 0f, 1f, 1f)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ImagePlacement.Map(new RectangleF(0f, 0f, float.PositiveInfinity, 1f)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ImagePlacement.Map(new RectangleF(0f, 0f, -1f, 1f)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ImagePlacement.Map(new RectangleF(0f, 0f, 1f, -1f)));
    }

    [TestMethod]
    public void Map_IsDeterministic()
    {
        Matrix3x2 first = ImagePlacement.Map(new RectangleF(1.3f, 2.7f, 33.3f, 17.9f), Angle.FromDegrees(33.3), true, false);
        Matrix3x2 second = ImagePlacement.Map(new RectangleF(1.3f, 2.7f, 33.3f, 17.9f), Angle.FromDegrees(33.3), true, false);

        Assert.AreEqual(first, second);
    }

    [TestMethod]
    public void ImageInterpolation_HasTheFourFiltersAndBilinearIsTheDefault()
    {
        Assert.AreEqual(0, (int)ImageInterpolation.Bilinear, "Bilinear is zero, so the default value is the default filter");
        CollectionAssert.AreEquivalent(
            new[] { ImageInterpolation.Nearest, ImageInterpolation.Bilinear, ImageInterpolation.Bicubic, ImageInterpolation.HighQuality },
            Enum.GetValues<ImageInterpolation>());
        Assert.AreEqual(1, (int)ImageInterpolation.Nearest);
        Assert.AreEqual(2, (int)ImageInterpolation.Bicubic);
        Assert.AreEqual(3, (int)ImageInterpolation.HighQuality);
    }
}
