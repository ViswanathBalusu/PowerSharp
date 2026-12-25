// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.Graphics.Paints;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Themes;

namespace PowerSharp.Rendering.Tests.Scene.Paints;

/// <summary>What the tests of paints share.</summary>
internal static class GradientScene
{
    public const float Tolerance = 1e-3f;

    /// <summary>Gets black to white.</summary>
    public static GradientStops Stops { get; } = GradientStops.Create([new GradientStop(0, new ColorF(0, 0, 0, 1)), new GradientStop(1, new ColorF(1, 1, 1, 1))]);

    /// <summary>Gets the effective theme of an empty slide.</summary>
    public static EffectiveTheme NewTheme()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        return scene.Presentation.Slides[0].GetEffectiveTheme();
    }

    /// <summary>Places a box at a point, turned about its center and mirrored.</summary>
    public static FillRotation Place(float x, float y, float width, float height, double degrees = 0, bool flipHorizontal = false, bool flipVertical = false)
    {
        Matrix3x2 matrix = Matrix3x2.CreateTranslation(-width / 2, -height / 2)
            * Matrix3x2.CreateScale(flipHorizontal ? -1 : 1, flipVertical ? -1 : 1)
            * Matrix3x2.CreateRotation((float)(degrees * Math.PI / 180))
            * Matrix3x2.CreateTranslation(x + (width / 2), y + (height / 2));
        return new FillRotation(new SizeF(width, height), matrix, matrix);
    }

    public static void AssertPoint(double x, double y, PointF point, float tolerance = Tolerance)
    {
        Assert.AreEqual(x, point.X, tolerance);
        Assert.AreEqual(y, point.Y, tolerance);
    }

    public static void AssertBox(double x, double y, double width, double height, RectangleF box)
    {
        AssertPoint(x, y, new PointF(box.X, box.Y));
        AssertPoint(width, height, new PointF(box.Width, box.Height));
    }

    /// <summary>Gets the point of the page that a point of the paint space is drawn at.</summary>
    public static PointF ToPage(PointF point, Matrix3x2 paint, in FillRotation rotation)
    {
        var page = Vector2.Transform(new Vector2(point.X, point.Y), paint * rotation.CommandToPage);
        return new PointF(page.X, page.Y);
    }

    public static void AssertMatrix(Matrix3x2 expected, Matrix3x2 actual)
    {
        for (int row = 0; row < 3; row++)
        {
            for (int column = 0; column < 2; column++)
            {
                Assert.AreEqual(expected[row, column], actual[row, column], Tolerance, FormattableString.Invariant($"{row},{column}"));
            }
        }
    }
}
