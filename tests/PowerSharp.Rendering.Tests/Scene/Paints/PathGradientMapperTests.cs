// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Scene;

namespace PowerSharp.Rendering.Tests.Scene.Paints;

/// <summary>Path gradients (T24.02.04, FR-SCN-094, FR-SCN-095). The box is 200 × 100.</summary>
[TestClass]
public sealed class PathGradientMapperTests
{
    /// <summary>The circles end in the one around the tile rectangle, which is the doubled box for a corner.</summary>
    [TestMethod]
    [DataRow(null, 100, 50, 100, 50, 111.80340)]
    [DataRow(RectCorner.TopLeft, 0, 0, 200, 100, 223.60680)]
    [DataRow(RectCorner.TopRight, 200, 0, 0, 100, 223.60680)]
    [DataRow(RectCorner.BottomLeft, 0, 100, 200, 0, 223.60680)]
    [DataRow(RectCorner.BottomRight, 200, 100, 0, 0, 223.60680)]
    public void Circle_Presets(RectCorner? corner, double focusX, double focusY, double centerX, double centerY, double radius)
    {
        var paint = (RadialGradientPaint)Map(PathShadeKind.Circle, corner);

        Assert.AreEqual(Matrix3x2.Identity, paint.Transform);
        GradientScene.AssertPoint(focusX, focusY, paint.FocalCenter);
        GradientScene.AssertPoint(centerX, centerY, paint.Center);
        Assert.AreEqual(0f, paint.FocalRadius);
        Assert.AreEqual(radius, paint.Radius, radius / 4000);
    }

    /// <summary>The position of the color at some points, read from slides that PowerPoint exported.</summary>
    [TestMethod]
    [DataRow(null, 100, 60, 0.0894)]
    [DataRow(null, 190, 50, 0.805)]
    [DataRow(RectCorner.TopLeft, 180, 0, 0.45)]
    [DataRow(RectCorner.TopLeft, 0, 90, 0.45)]
    [DataRow(RectCorner.TopLeft, 180, 90, 0.45)]
    [DataRow(RectCorner.BottomRight, 20, 10, 0.45)]
    public void Circle_MatchesPowerPoint(RectCorner? corner, double x, double y, double expected)
    {
        var paint = (RadialGradientPaint)Map(PathShadeKind.Circle, corner);

        // The circle at t goes through the point: |q - t d| = t r, the positive root of (r² - d²) t² + 2 (q · d) t - q² = 0.
        (double dx, double dy) = (paint.Center.X - paint.FocalCenter.X, paint.Center.Y - paint.FocalCenter.Y);
        (double qx, double qy) = (x - paint.FocalCenter.X, y - paint.FocalCenter.Y);
        double a = ((double)paint.Radius * paint.Radius) - (dx * dx) - (dy * dy);
        double b = (qx * dx) + (qy * dy);
        double c = (qx * qx) + (qy * qy);
        Assert.IsGreaterThan(0, a);
        Assert.AreEqual(expected, (Math.Sqrt((b * b) + (a * c)) - b) / a, 0.002);
    }

    /// <summary>PowerPoint uses the point that divides the box as the insets do, not a circle of the size of the rectangle.</summary>
    [TestMethod]
    [DataRow(25_000, 25_000, 25_000, 25_000, 100, 50)]
    [DataRow(10_000, 10_000, 50_000, 50_000, 33.33333, 16.66667)]
    [DataRow(30_000, 20_000, 70_000, 80_000, 60, 20)]
    [DataRow(0, 0, 0, 0, 100, 50)]
    public void Circle_FocusRectangle_IsAPoint(int left, int top, int right, int bottom, double x, double y)
    {
        var paint = (RadialGradientPaint)Map(PathShadeKind.Circle, new RelativeRect(new Ratio(left), new Ratio(top), new Ratio(right), new Ratio(bottom)));

        GradientScene.AssertPoint(x, y, paint.FocalCenter);
        Assert.AreEqual(0f, paint.FocalRadius);
        Assert.AreEqual(111.80340, paint.Radius, 0.001);
    }

    [TestMethod]
    [DataRow(null, 100, 50, 0, 0, 200, 100)]
    [DataRow(RectCorner.TopLeft, 0, 0, 0, 0, 400, 200)]
    [DataRow(RectCorner.TopRight, 200, 0, -200, 0, 400, 200)]
    [DataRow(RectCorner.BottomLeft, 0, 100, 0, -100, 400, 200)]
    [DataRow(RectCorner.BottomRight, 200, 100, -200, -100, 400, 200)]
    public void Rectangle_Presets(RectCorner? corner, double focusX, double focusY, double x, double y, double width, double height)
    {
        var paint = (RectGradientPaint)Map(PathShadeKind.Rectangle, corner);

        Assert.AreEqual(Matrix3x2.Identity, paint.Transform);
        GradientScene.AssertBox(focusX, focusY, 0, 0, paint.Focus);
        GradientScene.AssertBox(x, y, width, height, paint.Bounds);
    }

    [TestMethod]
    public void Rectangle_FocusWithArea_IsKept()
    {
        var paint = (RectGradientPaint)Map(PathShadeKind.Rectangle, new RelativeRect(new Ratio(10_000), new Ratio(10_000), new Ratio(50_000), new Ratio(50_000)));

        GradientScene.AssertBox(20, 10, 80, 40, paint.Focus);
    }

    /// <summary>A gradient that follows the shape ends at the shape; the doubled box of the corner presets does not count.</summary>
    [TestMethod]
    [DataRow(null, 100, 50)]
    [DataRow(RectCorner.TopLeft, 0, 0)]
    [DataRow(RectCorner.TopRight, 200, 0)]
    [DataRow(RectCorner.BottomLeft, 0, 100)]
    [DataRow(RectCorner.BottomRight, 200, 100)]
    public void Shape_Presets(RectCorner? corner, double focusX, double focusY)
    {
        var paint = (ShapeGradientPaint)Map(PathShadeKind.Shape, corner);

        Assert.AreEqual(new PathId(7), paint.Boundary);
        Assert.AreEqual(Matrix3x2.Identity, paint.Transform);
        GradientScene.AssertBox(focusX, focusY, 0, 0, paint.Focus);
    }

    /// <summary>A shape of 200 × 100 at (10, 20) turned by 45°: its center is (110, 70) and the upright rectangle around it has the side 300 ÷ √2.</summary>
    [TestMethod]
    [DataRow(true)]
    [DataRow(null)]
    [DataRow(false)]
    public void Rotation_OfAShapeAt45Degrees(bool? rotates)
    {
        const double Side = 212.13203;
        FillRotation place = GradientScene.Place(10, 20, 200, 100, 45);
        var rect = (RectGradientPaint)Map(PathShadeKind.Rectangle, GradientFocus.Center, rotates, place);
        var circle = (RadialGradientPaint)Map(PathShadeKind.Circle, GradientFocus.Center, rotates, place);
        var shape = (ShapeGradientPaint)Map(PathShadeKind.Shape, GradientFocus.Center, rotates, place);

        Assert.AreEqual(Matrix3x2.Identity, shape.Transform);
        if (rotates != false)
        {
            Assert.AreEqual(Matrix3x2.Identity, rect.Transform);
            Assert.AreEqual(Matrix3x2.Identity, circle.Transform);
            GradientScene.AssertBox(0, 0, 200, 100, rect.Bounds);
            return;
        }

        // Page space to the local box: move the center of the shape to the origin, turn back by 45° and move to the center of the box.
        const float Half = 0.70710678f;
        var expected = new Matrix3x2(Half, -Half, Half, Half, 100 - (180 * Half), 50 + (40 * Half));
        GradientScene.AssertMatrix(expected, rect.Transform);
        GradientScene.AssertMatrix(expected, circle.Transform);
        GradientScene.AssertBox(110 - (Side / 2), 70 - (Side / 2), Side, Side, rect.Bounds);
        GradientScene.AssertPoint(110, 70, circle.Center);
        Assert.AreEqual(150, circle.Radius, 0.001);
    }

    [TestMethod]
    public void Rotation_GroupFill_MapsTheBoxOfTheGroupIntoTheShape()
    {
        var place = new FillRotation(new SizeF(400, 200), Matrix3x2.CreateTranslation(50, 60), Matrix3x2.CreateTranslation(80, 100));

        var paint = (RectGradientPaint)Map(PathShadeKind.Rectangle, GradientFocus.Center, null, place);

        GradientScene.AssertBox(0, 0, 400, 200, paint.Bounds);
        Assert.AreEqual(Matrix3x2.CreateTranslation(-30, -40), paint.Transform);
    }

    private static Paint Map(PathShadeKind kind, RectCorner? corner)
    {
        return Map(kind, corner is { } from ? GradientFocus.FromCorner(from) : GradientFocus.Center, null, GradientScene.Place(10, 20, 200, 100));
    }

    private static Paint Map(PathShadeKind kind, RelativeRect focus)
    {
        return Map(kind, (focus, RelativeRect.None), null, GradientScene.Place(10, 20, 200, 100));
    }

    private static Paint Map(PathShadeKind kind, (RelativeRect Focus, RelativeRect Tile) rectangles, bool? rotates, FillRotation place)
    {
        var shading = new PathShading(kind, rectangles.Focus);
        var fill = new GradientFill([], shading, rectangles.Tile, TileFlip.None, rotates);
        return PathGradientMapper.Map(fill, shading, GradientScene.Stops, place, static () => new PathId(7));
    }
}