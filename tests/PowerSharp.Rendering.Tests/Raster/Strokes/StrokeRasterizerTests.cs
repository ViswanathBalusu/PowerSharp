// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using System.Threading;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Raster.Compositing;
using PowerSharp.Rendering.Raster.Execution;
using PowerSharp.Rendering.Raster.Strokes;
using PowerSharp.Rendering.Raster.Surfaces;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Rendering.Tests.Raster.Strokes;

/// <summary>
/// <c>StrokePath</c> through the shared stroker (T25.02.01, FR-RAS-110, RR-RAS-005): the user-space tolerance 0.1 ÷ s_max, and the pixels
/// of strokes drawn end to end through the command executor. Expected values are worked out from the geometry: the exact area that an
/// axis-aligned rectangle covers of each pixel, and the unions of rectangles that joins and dashes produce.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-RAS-110")]
[Requirement("RR-RAS-005")]
public sealed class StrokeRasterizerTests
{
    private const int SurfaceSize = 100;

    private static readonly ColorF s_red = new(1f, 0f, 0f, 1f);

    private sealed class Harness : IDisposable
    {
        internal Harness(bool antialias = true)
        {
            Budget = new ResourceBudget(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()), CancellationToken.None);
            Pool = new SurfacePool(Budget);
            Target = Pool.Rent(SurfaceSize, SurfaceSize);
            Context = new RenderContext(Pool, Target, Budget, RasterLimits.Default, antialias: antialias, simd: RasterSimd.Select(0));
        }

        internal ResourceBudget Budget { get; }

        internal SurfacePool Pool { get; }

        internal Surface Target { get; }

        internal RenderContext Context { get; }

        // The alpha of a pixel; the paint is opaque red, so alpha equals the 8-bit coverage and the red channel.
        internal int Alpha(int x, int y)
        {
            return Target.GetRow(y)[(4 * x) + 3];
        }

        // The sum of the coverage of all pixels in units of pixels of area.
        internal double TotalCoverage()
        {
            long sum = 0;
            for (int y = 0; y < SurfaceSize; y++)
            {
                for (int x = 0; x < SurfaceSize; x++)
                {
                    sum += Alpha(x, y);
                }
            }

            return sum / 255.0;
        }

        public void Dispose()
        {
            Pool.Dispose();
            Budget.Dispose();
        }
    }

    private static Path Line(params Vector2[] points)
    {
        PathBuilder builder = new PathBuilder().MoveTo(points[0]);
        for (int i = 1; i < points.Length; i++)
        {
            builder.LineTo(points[i]);
        }

        return builder.ToPath();
    }

    private static DisplayList Page(Path path, StrokeStyle style, Matrix3x2? transform = null, ColorF? color = null)
    {
        var builder = new DisplayListBuilder(new SizeF(SurfaceSize, SurfaceSize));
        if (transform is { } matrix)
        {
            builder.PushTransform(matrix);
        }

        builder.StrokePath(builder.AddPath(path), builder.AddStroke(style), builder.AddPaint(new SolidPaint(color ?? s_red)));
        if (transform is not null)
        {
            builder.PopTransform();
        }

        return builder.Build();
    }

    // The area that the rectangle [left, right] x [top, bottom] covers of pixel (x, y), as a coverage in 0..255 (not rounded).
    private static double ExactCoverage(int x, int y, double left, double top, double right, double bottom)
    {
        double width = Math.Max(0.0, Math.Min(x + 1.0, right) - Math.Max(x, left));
        double height = Math.Max(0.0, Math.Min(y + 1.0, bottom) - Math.Max(y, top));
        return width * height * 255.0;
    }

    // ------------------------------------------------------------------ tolerance

    [TestMethod]
    public void TheToleranceIsADeviceTenthOfAPixelDividedByTheLargestScale()
    {
        // s_max of the identity is 1, of a uniform 4x scale 4 and of diag(1, 8) 8: 0.1, 0.025 and 0.0125 user-space points.
        Assert.AreEqual(0.1f, StrokeTolerance.For(Matrix3x2.Identity), 1e-7f);
        Assert.AreEqual(0.025f, StrokeTolerance.For(Matrix3x2.CreateScale(4f)), 1e-7f);
        Assert.AreEqual(0.0125f, StrokeTolerance.For(Matrix3x2.CreateScale(1f, 8f)), 1e-7f);
    }

    [TestMethod]
    public void TheToleranceIgnoresTranslationAndRotation()
    {
        Matrix3x2 rotated = Matrix3x2.CreateScale(1f, 8f) * Matrix3x2.CreateRotation(0.5f) * Matrix3x2.CreateTranslation(30f, -12f);

        Assert.AreEqual(0.0125f, StrokeTolerance.For(rotated), 1e-6f);
    }

    [TestMethod]
    public void TheToleranceFollowsTheLargestSingularValueOfASkew()
    {
        // [[1, 1], [0, 1]] has singular values (1 +- sqrt(5)) / 2 in absolute value: s_max = (1 + sqrt(5)) / 2 = 1.618034.
        var skew = new Matrix3x2(1f, 0f, 1f, 1f, 0f, 0f);

        Assert.AreEqual(0.1 / 1.6180339887, StrokeTolerance.For(skew), 1e-7);
    }

    [TestMethod]
    public void ATransformWithoutAnInverseOrScaleHasNoTolerance()
    {
        Assert.IsFalse(StrokeTolerance.TryFor(Matrix3x2.CreateScale(0f), out float zero));
        Assert.AreEqual(0f, zero);
        Assert.IsFalse(StrokeTolerance.TryFor(new Matrix3x2(1f, 0f, 0f, 0f, 5f, 5f), out _), "singular: everything lies on a line");
        Assert.IsFalse(StrokeTolerance.TryFor(Matrix3x2.CreateScale(1e-30f), out _), "the inverse overflows");
        Assert.IsFalse(StrokeTolerance.TryFor(new Matrix3x2(float.NaN, 0f, 0f, 1f, 0f, 0f), out _));
        Assert.AreEqual(0f, StrokeTolerance.For(new Matrix3x2(float.PositiveInfinity, 0f, 0f, 1f, 0f, 0f)));
    }

    // ------------------------------------------------------------------ pixels

    [TestMethod]
    public void ATenPointHorizontalStroke_CoversItsRectangleWithinOneStepPerPixel()
    {
        using var harness = new Harness();
        Path path = Line(new Vector2(20.5f, 50.25f), new Vector2(80.5f, 50.25f));

        new CommandExecutor().RenderToSurface(Page(path, new StrokeStyle(10f)), harness.Context);

        // The flat-capped stroke is the rectangle [20.5, 80.5] x [45.25, 55.25]: 60 x 10 = 600 square pixels.
        for (int y = 40; y < 60; y++)
        {
            for (int x = 15; x < 86; x++)
            {
                double expected = ExactCoverage(x, y, 20.5, 45.25, 80.5, 55.25);
                Assert.AreEqual(expected, harness.Alpha(x, y), 1.0, $"{x},{y}");
            }
        }

        Assert.AreEqual(0, harness.Alpha(19, 50));
        Assert.AreEqual(0, harness.Alpha(50, 44));
        Assert.AreEqual(0, harness.Alpha(81, 50));
        Assert.AreEqual(600.0, harness.TotalCoverage(), 600.0 * 0.002);
    }

    [TestMethod]
    public void AStrokeUnderAScaleIsDrawnAtDeviceSize()
    {
        using var harness = new Harness();
        Path path = Line(new Vector2(5f, 10.25f), new Vector2(30f, 10.25f));

        // The user-space stroke [5, 30] x [8.25, 12.25] under a 2x scale: [10, 60] x [16.5, 24.5], area 50 x 8 = 400.
        new CommandExecutor().RenderToSurface(Page(path, new StrokeStyle(4f), Matrix3x2.CreateScale(2f)), harness.Context);

        for (int y = 12; y < 30; y++)
        {
            for (int x = 6; x < 66; x++)
            {
                Assert.AreEqual(ExactCoverage(x, y, 10.0, 16.5, 60.0, 24.5), harness.Alpha(x, y), 1.0, $"{x},{y}");
            }
        }

        Assert.AreEqual(400.0, harness.TotalCoverage(), 400.0 * 0.002);
    }

    [TestMethod]
    public void AnAnisotropicScaleGivesAnEllipticalPen()
    {
        using var harness = new Harness();
        Path path = Line(new Vector2(4f, 5f), new Vector2(4f, 15f));

        // A vertical line of width 2 under scale (5, 1): the pen is 5 times wider than tall, so the stroke is 10 pixels wide.
        new CommandExecutor().RenderToSurface(Page(path, new StrokeStyle(2f), Matrix3x2.CreateScale(5f, 1f)), harness.Context);

        for (int y = 0; y < 25; y++)
        {
            for (int x = 10; x < 30; x++)
            {
                bool inside = x is >= 15 and < 25 && y is >= 5 and < 15;
                Assert.AreEqual(inside ? 255 : 0, harness.Alpha(x, y), $"{x},{y}");
            }
        }
    }

    [TestMethod]
    public void ARotatedStrokeKeepsItsArea()
    {
        using var harness = new Harness();
        Path path = Line(new Vector2(0f, 0f), new Vector2(60f, 0f));
        Matrix3x2 transform = Matrix3x2.CreateRotation(MathF.PI / 6f) * Matrix3x2.CreateTranslation(20f, 20f);

        new CommandExecutor().RenderToSurface(Page(path, new StrokeStyle(10f), transform), harness.Context);

        Assert.AreEqual(600.0, harness.TotalCoverage(), 600.0 * 0.01);
    }

    [TestMethod]
    public void AMiterJoinFillsTheOuterCornerAndTheUnionIsFilledOnce()
    {
        using var harness = new Harness();
        Path path = Line(new Vector2(20f, 20f), new Vector2(60f, 20f), new Vector2(60f, 60f));

        new CommandExecutor().RenderToSurface(Page(path, new StrokeStyle(10f, StrokeCap.Flat, StrokeJoin.Miter)), harness.Context);

        // The horizontal rectangle [20, 60] x [15, 25], the vertical one [55, 65] x [20, 60] and the miter square [60, 65] x [15, 20]:
        // 400 + 400 - 25 (overlap) + 25 = 800 pixels, every one fully covered, none twice as dense.
        for (int y = 10; y < 70; y++)
        {
            for (int x = 15; x < 70; x++)
            {
                bool inside = (x is >= 20 and < 60 && y is >= 15 and < 25)
                    || (x is >= 55 and < 65 && y is >= 15 and < 60);
                Assert.AreEqual(inside ? 255 : 0, harness.Alpha(x, y), $"{x},{y}");
            }
        }
    }

    [TestMethod]
    public void ABevelJoinCutsTheOuterCorner()
    {
        using var harness = new Harness();
        Path path = Line(new Vector2(20f, 20f), new Vector2(60f, 20f), new Vector2(60f, 60f));

        new CommandExecutor().RenderToSurface(Page(path, new StrokeStyle(10f, StrokeCap.Flat, StrokeJoin.Bevel)), harness.Context);

        // The bevel is the triangle (60, 15), (65, 20), (60, 20): half of the corner square, 12.5 pixels, so the area is 787.5.
        Assert.AreEqual(787.5, harness.TotalCoverage(), 787.5 * 0.002);
        Assert.AreEqual(0, harness.Alpha(64, 15), "the tip of the corner square is cut off");
        Assert.AreEqual(255, harness.Alpha(60, 19));
    }

    [TestMethod]
    public void ADashedStroke_DrawsTheDashesFromTheOffsetWithCapsOnTheDashes()
    {
        using var harness = new Harness();
        Path path = Line(new Vector2(10f, 50f), new Vector2(90f, 50f));
        var style = new StrokeStyle(4f, StrokeCap.Flat, StrokeJoin.Miter, StrokeStyle.DefaultMiterLimit, [10f, 10f], 0f, capsOnDashes: true);

        new CommandExecutor().RenderToSurface(Page(path, style), harness.Context);

        // Dashes [10, 20], [30, 40], [50, 60] and [70, 80], each 4 pixels tall (y 48 to 52).
        for (int x = 5; x < 95; x++)
        {
            bool inDash = x is (>= 10 and < 20) or (>= 30 and < 40) or (>= 50 and < 60) or (>= 70 and < 80);
            for (int y = 46; y < 54; y++)
            {
                bool inside = inDash && y is >= 48 and < 52;
                Assert.AreEqual(inside ? 255 : 0, harness.Alpha(x, y), $"{x},{y}");
            }
        }
    }

    [TestMethod]
    public void ADashOffsetShiftsTheDashes()
    {
        using var harness = new Harness();
        Path path = Line(new Vector2(10f, 50f), new Vector2(50f, 50f));
        var style = new StrokeStyle(2f, StrokeCap.Flat, StrokeJoin.Miter, StrokeStyle.DefaultMiterLimit, [10f, 10f], 5f);

        new CommandExecutor().RenderToSurface(Page(path, style), harness.Context);

        // The pattern starts 5 units in: a dash of 5 first ([10, 15]), then gap [15, 25], dash [25, 35], gap [35, 45], dash [45, 50].
        for (int x = 5; x < 55; x++)
        {
            bool inDash = x is (>= 10 and < 15) or (>= 25 and < 35) or (>= 45 and < 50);
            Assert.AreEqual(inDash ? 255 : 0, harness.Alpha(x, 49), $"{x}");
            Assert.AreEqual(inDash ? 255 : 0, harness.Alpha(x, 50), $"{x}");
            Assert.AreEqual(0, harness.Alpha(x, 51), $"{x}");
        }
    }

    [TestMethod]
    public void ARoundCapExtendsTheStrokeByHalfTheWidth()
    {
        using var harness = new Harness();
        Path path = Line(new Vector2(30f, 50f), new Vector2(70f, 50f));

        new CommandExecutor().RenderToSurface(Page(path, new StrokeStyle(10f, StrokeCap.Round)), harness.Context);

        // 40 x 10 rectangle plus a disc of radius 5: 400 + pi x 25 = 478.54.
        Assert.AreEqual(400.0 + (Math.PI * 25.0), harness.TotalCoverage(), 478.54 * 0.01);
        Assert.AreEqual(255, harness.Alpha(26, 50));
        Assert.AreEqual(0, harness.Alpha(24, 50));
    }

    [TestMethod]
    public void ASelfOverlappingStrokeIsFilledOnceNotTwice()
    {
        using var harness = new Harness();

        // A translucent stroke that doubles back over itself: with the non-zero rule the overlap is painted once, so the pixel keeps
        // one layer of the paint (alpha 128 for a 0.5 alpha colour), not two.
        Path path = Line(new Vector2(20f, 50f), new Vector2(60f, 50f), new Vector2(30f, 50f));
        var colour = new ColorF(1f, 0f, 0f, 128f / 255f);

        new CommandExecutor().RenderToSurface(Page(path, new StrokeStyle(10f), color: colour), harness.Context);

        Assert.AreEqual(128, harness.Alpha(40, 50));
        Assert.AreEqual(128, harness.Alpha(25, 50));
    }

    // ------------------------------------------------------------------ nothing drawn

    [TestMethod]
    public void AZeroScaleTransformDrawsNothing()
    {
        using var harness = new Harness();
        Path path = Line(new Vector2(20f, 50f), new Vector2(80f, 50f));

        new CommandExecutor().RenderToSurface(Page(path, new StrokeStyle(10f), Matrix3x2.CreateScale(0f)), harness.Context);

        Assert.AreEqual(0.0, harness.TotalCoverage());
    }

    [TestMethod]
    public void ASingularTransformDrawsNothingThroughTheHandler()
    {
        using var harness = new Harness();
        Path path = Line(new Vector2(20f, 50f), new Vector2(80f, 50f));

        // The y axis collapses: the guards let the stroke through (its box is a line), the handler finds no inverse and draws nothing.
        new CommandExecutor().RenderToSurface(Page(path, new StrokeStyle(10f), new Matrix3x2(1f, 0f, 0f, 0f, 0f, 50f)), harness.Context);

        Assert.AreEqual(0.0, harness.TotalCoverage());
    }

    [TestMethod]
    public void ATransparentPaintDrawsNothing()
    {
        using var harness = new Harness();
        Path path = Line(new Vector2(20f, 50f), new Vector2(80f, 50f));

        new CommandExecutor().RenderToSurface(Page(path, new StrokeStyle(10f), color: new ColorF(1f, 0f, 0f, 0f)), harness.Context);
        new CommandExecutor().RenderToSurface(Page(path, new StrokeStyle(0f), color: new ColorF(1f, 0f, 0f, 0f)), harness.Context);

        Assert.AreEqual(0.0, harness.TotalCoverage());
    }

    [TestMethod]
    public void TheOutlineBuffersAreReturnedToTheBudgetWhenThePageEnds()
    {
        using var harness = new Harness();
        long baseline = harness.Budget.Buffers.OutstandingCount;
        Path path = Line(new Vector2(20f, 50f), new Vector2(80f, 50f));

        new CommandExecutor().RenderToSurface(Page(path, new StrokeStyle(10f, StrokeCap.Round, StrokeJoin.Round)), harness.Context);

        Assert.AreEqual(baseline, harness.Budget.Buffers.OutstandingCount);
    }
}
