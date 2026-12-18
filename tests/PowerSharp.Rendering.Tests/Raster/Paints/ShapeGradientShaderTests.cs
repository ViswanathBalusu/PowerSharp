// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Raster.Compositing;
using PowerSharp.Rendering.Raster.Execution;
using PowerSharp.Rendering.Raster.Paints;
using PowerSharp.Rendering.Raster.Surfaces;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Rendering.Tests.Raster.Paints;

/// <summary>
/// The shape gradient (T25.03.06, FR-RAS-134, spec 25 section 6.5): t = d_focus ÷ (d_focus + d_boundary), with d_boundary the exact distance
/// from an inside pixel centre to the nearest outside pixel centre and d_focus the distance to the focus rectangle in device space. The
/// expected values are worked out by hand from pixel centres and the edges of the shapes, or, for the circle, from the analytic radial
/// parameter r ÷ R; the colour of a parameter is worked out from the black-to-white ramp (entry round(t × 1023), value
/// round(entry × 255 ÷ 1023)).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-RAS-134")]
public sealed class ShapeGradientShaderTests
{
    private sealed class Harness : IDisposable
    {
        internal Harness(int width, int height, RasterLimits? limits = null)
        {
            Sink = new CollectingDiagnosticsSink();
            Budget = new ResourceBudget(ResourceLimits.Server, new DiagnosticsReporter(Sink), CancellationToken.None);
            Pool = new SurfacePool(Budget);
            Target = Pool.Rent(width, height);
            Context = new RenderContext(Pool, Target, Budget, limits ?? RasterLimits.Default);
        }

        internal CollectingDiagnosticsSink Sink { get; }

        internal ResourceBudget Budget { get; }

        internal SurfacePool Pool { get; }

        internal Surface Target { get; }

        internal RenderContext Context { get; }

        // The grey level of an opaque grey pixel; fails for any other pixel.
        internal int GreyAt(int x, int y)
        {
            Span<byte> row = Target.GetRow(y);
            byte r = row[4 * x];
            Assert.AreEqual(r, row[(4 * x) + 1], $"{x},{y}: green");
            Assert.AreEqual(r, row[(4 * x) + 2], $"{x},{y}: blue");
            Assert.AreEqual(255, row[(4 * x) + 3], $"{x},{y}: alpha");
            return r;
        }

        internal byte AlphaAt(int x, int y)
        {
            return Target.GetRow(y)[(4 * x) + 3];
        }

        public void Dispose()
        {
            Pool.Dispose();
            Budget.Dispose();
        }
    }

    // Records what the shape gradient cache did after each fill.
    private sealed class CacheProbeExecutor : CommandExecutor
    {
        internal List<(int Builds, int Hits, int Cached)> Counts { get; } = [];

        internal override void FillPath(RenderContext context, FillPathView command)
        {
            base.FillPath(context, command);
            ShapeGradientCache cache = context.ShapeGradients;
            Counts.Add((cache.Builds, cache.Hits, cache.CachedCount));
        }
    }

    private static GradientStops BlackToWhite()
    {
        return GradientStops.Create([new GradientStop(0f, new ColorF(0f, 0f, 0f, 1f)), new GradientStop(1f, new ColorF(1f, 1f, 1f, 1f))]);
    }

    // The grey level of a parameter on the black-to-white ramp.
    private static int GreyOf(double t)
    {
        int entry = (int)Math.Floor((Math.Clamp(t, 0.0, 1.0) * 1023.0) + 0.5);
        return (int)Math.Floor((entry * 255.0 / 1023.0) + 0.5);
    }

    private static Path Polygon(params (float X, float Y)[] points)
    {
        PathBuilder builder = new PathBuilder().MoveTo(new Vector2(points[0].X, points[0].Y));
        for (int i = 1; i < points.Length; i++)
        {
            builder.LineTo(new Vector2(points[i].X, points[i].Y));
        }

        return builder.Close().ToPath();
    }

    private static Path Rectangle(float left, float top, float right, float bottom)
    {
        return Polygon((left, top), (right, top), (right, bottom), (left, bottom));
    }

    // A page whose whole area is filled with a shape gradient of the given boundary and focus, so that every target pixel is the colour of
    // the shader at that pixel.
    private static DisplayList Page(int width, int height, Path boundary, RectangleF focus, Matrix3x2? paintTransform = null)
    {
        var builder = new DisplayListBuilder(new SizeF(width, height));
        PathId shape = builder.AddPath(boundary);
        PaintId paint = builder.AddPaint(new ShapeGradientPaint(shape, focus, BlackToWhite(), transform: paintTransform));
        builder.FillPath(builder.AddPath(Rectangle(0f, 0f, width, height)), paint);
        return builder.Build();
    }

    // The L of the tests: a 60 x 20 top arm and a 20 x 60 left arm, with the notch x > 20, y > 20.
    private static Path LShape()
    {
        return Polygon((0f, 0f), (60f, 0f), (60f, 20f), (20f, 20f), (20f, 60f), (0f, 60f));
    }

    [TestMethod]
    public void ACircularShapeGradient_MatchesTheEquivalentRadialGradientWithinTwoSteps()
    {
        // A circle of radius 200 about (205, 205), as a polygon of 720 vertices (its sides are less than 0.002 pixels inside the circle),
        // with a point focus at the centre: the equivalent radial gradient has t = r ÷ R inside and 1 outside.
        const double Radius = 200.0;
        const double Centre = 205.0;
        var points = new (float X, float Y)[720];
        for (int i = 0; i < points.Length; i++)
        {
            double angle = 2.0 * Math.PI * i / points.Length;
            points[i] = ((float)(Centre + (Radius * Math.Cos(angle))), (float)(Centre + (Radius * Math.Sin(angle))));
        }

        using var harness = new Harness(410, 410);
        new CommandExecutor().RenderToSurface(Page(410, 410, Polygon(points), new RectangleF((float)Centre, (float)Centre, 0f, 0f)), harness.Context);

        int worst = 0;
        for (int y = 0; y < 410; y++)
        {
            for (int x = 0; x < 410; x++)
            {
                double r = Math.Sqrt(Math.Pow(x + 0.5 - Centre, 2) + Math.Pow(y + 0.5 - Centre, 2));
                int expected = GreyOf(Math.Min(r / Radius, 1.0));
                int error = Math.Abs(harness.GreyAt(x, y) - expected);
                worst = Math.Max(worst, error);
                Assert.IsTrue(error <= 2, $"{x},{y}: r = {r}, {harness.GreyAt(x, y)} against {expected}");
            }
        }

        Assert.IsTrue(worst >= 1, "the distance to the nearest outside pixel centre is not the distance to the circle");
    }

    [TestMethod]
    public void AConcaveLShape_HasTheParameterOfItsPixelCentresAtKnownPoints()
    {
        using var harness = new Harness(70, 70);
        new CommandExecutor().RenderToSurface(Page(70, 70, LShape(), new RectangleF(0f, 0f, 10f, 10f)), harness.Context);

        // (10, 50) in the left arm: the nearest outside centres are (20.5, 50.5) right of the arm and (10.5, 60.5) below it, 10 away; the
        // focus [0, 10]² is 0.5 across and 40.5 up.
        double focusA = Math.Sqrt((0.5 * 0.5) + (40.5 * 40.5));
        Assert.AreEqual(GreyOf(focusA / (focusA + 10.0)), harness.GreyAt(10, 50));

        // (10, 10) in the corner of the two arms: the border pixels at -0.5 are 11 away, the notch pixel (20.5, 20.5) is √200; the focus is
        // √0.5 away diagonally.
        double focusB = Math.Sqrt(0.5);
        Assert.AreEqual(GreyOf(focusB / (focusB + 11.0)), harness.GreyAt(10, 10));

        // (18, 18) next to the concave corner: the nearest outside centre is the notch pixel (20.5, 20.5), √8 away, because the distance is
        // Euclidean and not along an axis (the pixels right of and below it are inside).
        double focusC = Math.Sqrt((8.5 * 8.5) + (8.5 * 8.5));
        Assert.AreEqual(GreyOf(focusC / (focusC + Math.Sqrt(8.0))), harness.GreyAt(18, 18));

        // (59, 10) at the end of the top arm: the outside column 60 is 1 away; the focus is 49.5 across and 0.5 up.
        double focusD = Math.Sqrt((49.5 * 49.5) + (0.5 * 0.5));
        Assert.AreEqual(GreyOf(focusD / (focusD + 1.0)), harness.GreyAt(59, 10));

        // In the notch and outside the shape, d_boundary = 0 and t = 1.
        Assert.AreEqual(255, harness.GreyAt(25, 25));
        Assert.AreEqual(255, harness.GreyAt(65, 5));
        Assert.AreEqual(255, harness.GreyAt(5, 65));
    }

    [TestMethod]
    public void TheParameterIsZeroInsideTheFocus()
    {
        using var harness = new Harness(70, 70);
        new CommandExecutor().RenderToSurface(Page(70, 70, LShape(), new RectangleF(3f, 4f, 9f, 7f)), harness.Context);

        for (int y = 0; y < 70; y++)
        {
            for (int x = 0; x < 70; x++)
            {
                bool inFocus = x + 0.5 >= 3.0 && x + 0.5 <= 12.0 && y + 0.5 >= 4.0 && y + 0.5 <= 11.0;
                int grey = harness.GreyAt(x, y);
                if (inFocus)
                {
                    Assert.AreEqual(0, grey, $"{x},{y}");
                }
                else
                {
                    Assert.IsTrue(grey > 0, $"{x},{y}");
                }
            }
        }
    }

    [TestMethod]
    public void AFocusOutsideTheShape_GivesZeroThereToo_BecauseBothDistancesAreZero()
    {
        using var harness = new Harness(70, 70);
        new CommandExecutor().RenderToSurface(Page(70, 70, LShape(), new RectangleF(40f, 40f, 10f, 10f)), harness.Context);

        Assert.AreEqual(0, harness.GreyAt(45, 45), "in the notch, inside the focus");
        Assert.AreEqual(255, harness.GreyAt(30, 30), "in the notch, outside the focus");
    }

    [TestMethod]
    public void ThePaintTransformMapsTheBoundaryAndTheFocusToTheDevice()
    {
        // The square [0, 10]² and the focus [4, 6]² under a scale of 3 are [0, 30]² and [12, 18]² on the device.
        using var harness = new Harness(40, 40);
        new CommandExecutor().RenderToSurface(Page(40, 40, Rectangle(0f, 0f, 10f, 10f), new RectangleF(4f, 4f, 2f, 2f), Matrix3x2.CreateScale(3f)), harness.Context);

        Assert.AreEqual(0, harness.GreyAt(14, 14));

        // (2, 15): the border column at -0.5 is 3 away; the focus is 12 − 2.5 = 9.5 across.
        Assert.AreEqual(GreyOf(9.5 / 12.5), harness.GreyAt(2, 15));
        Assert.AreEqual(255, harness.GreyAt(35, 15));
    }

    [TestMethod]
    public void TheShaderGivesTheSameBytesForAnySegmentationOfARow_AndIsOpaqueForOpaqueStops()
    {
        using var harness = new Harness(70, 70);
        DisplayList page = Page(70, 70, LShape(), new RectangleF(0f, 0f, 10f, 10f));
        harness.Context.BeginPage(page);
        try
        {
            Assert.IsTrue(page.Resources.Paints.TryGet(new PaintId(0), out Paint? paint));
            Assert.IsTrue(ShaderFactory.TryCreate(harness.Context, paint, Matrix3x2.Identity, out SpanSource source));
            ISpanShader shader = source.Shader!;
            Assert.IsTrue(shader.IsOpaque);

            // From column -20 to 99, across the box of the map, the shape and beyond it on both sides.
            byte[] whole = new byte[120 * 4];
            shader.Shade(-20, 15, whole);
            byte[] pieces = new byte[120 * 4];
            int done = 0;
            int step = 1;
            while (done < 120)
            {
                int n = Math.Min(step, 120 - done);
                shader.Shade(-20 + done, 15, pieces.AsSpan(done * 4, n * 4));
                done += n;
                step = (step % 7) + 1;
            }

            CollectionAssert.AreEqual(whole, pieces);
            Assert.AreEqual(255, whole[0], "column -20 is outside the shape and the focus: white");
        }
        finally
        {
            harness.Context.EndPage();
        }
    }

    [TestMethod]
    public void ARepeatedFill_ReusesTheMap_AndTheMapsReturnToThePoolWithThePage()
    {
        using var harness = new Harness(70, 70);
        var builder = new DisplayListBuilder(new SizeF(70, 70));
        PathId shape = builder.AddPath(LShape());
        PaintId paint = builder.AddPaint(new ShapeGradientPaint(shape, new RectangleF(0f, 0f, 10f, 10f), BlackToWhite()));
        PathId area = builder.AddPath(Rectangle(0f, 0f, 35f, 70f));
        builder.FillPath(area, paint);
        builder.FillPath(builder.AddPath(Rectangle(35f, 0f, 70f, 70f)), paint);
        builder.PushTransform(Matrix3x2.CreateTranslation(1f, 0f));
        builder.FillPath(area, paint);
        builder.PopTransform();
        var executor = new CacheProbeExecutor();
        int before = harness.Budget.Buffers.OutstandingCount;

        executor.RenderToSurface(builder.Build(), harness.Context);

        // The second fill has the same paint and transform: it hits; the third is under another current transform, so it builds a map.
        CollectionAssert.AreEqual(new[] { (1, 0, 1), (1, 1, 1), (2, 1, 2) }, executor.Counts.ToArray());
        Assert.AreEqual(before, harness.Budget.Buffers.OutstandingCount, "the maps went back with the page");
        Assert.AreEqual(1, harness.Pool.OutstandingCount);
    }

    [TestMethod]
    public void ABoundaryWithMorePixelsThanTheLayerLimit_DrawsNothingAndReportsPS2502()
    {
        using var harness = new Harness(70, 70, RasterLimits.Default with { MaxRasterLayerPixels = 1000 });
        new CommandExecutor().RenderToSurface(Page(70, 70, LShape(), new RectangleF(0f, 0f, 10f, 10f)), harness.Context);

        Assert.AreEqual(0, harness.AlphaAt(10, 10));
        Diagnostic diagnostic = harness.Sink.Diagnostics.Single(d => d.Code.Value == "PS2502");
        var arguments = diagnostic.Arguments.ToDictionary(static p => p.Key, static p => p.Value);
        Assert.AreEqual("MaxRasterLayerPixels", arguments["limit"]);
        Assert.AreEqual("1000", arguments["configured"]);
        Assert.AreEqual("3844", arguments["observed"], "62 x 62: the bounds [0, 60]² and a border of one pixel");
    }

    [TestMethod]
    public void ASingularPaintSpace_DrawsNothing()
    {
        using var harness = new Harness(16, 16);
        var paint = new ShapeGradientPaint(new PathId(0), new RectangleF(0f, 0f, 1f, 1f), BlackToWhite(), transform: Matrix3x2.CreateScale(0f, 1f));

        Assert.IsFalse(ShaderFactory.TryCreate(harness.Context, paint, Matrix3x2.Identity, out SpanSource source));
        Assert.IsNull(source.Shader);
    }

    [TestMethod]
    public void IndexOf_IsZeroWhenBothDistancesAreZero_AndOneOnTheBoundary()
    {
        Assert.AreEqual(0, ShapeGradientMap.IndexOf(0.0, 0.0));
        Assert.AreEqual(0, ShapeGradientMap.IndexOf(0.0, 5.0));
        Assert.AreEqual(GradientLut.LastIndex, ShapeGradientMap.IndexOf(3.0, 0.0));
        Assert.AreEqual(512, ShapeGradientMap.IndexOf(1.0, 1.0), "round(0.5 × 1023) = 511.5, ties up");
        Assert.AreEqual(0, ShapeGradientMap.IndexOf(2.0, double.PositiveInfinity));
    }
}
