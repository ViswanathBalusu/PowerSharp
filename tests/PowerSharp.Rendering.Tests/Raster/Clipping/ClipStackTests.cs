// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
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
using PowerSharp.Rendering.Raster.Clipping;
using PowerSharp.Rendering.Raster.Compositing;
using PowerSharp.Rendering.Raster.Coverage;
using PowerSharp.Rendering.Raster.Execution;
using PowerSharp.Rendering.Raster.Surfaces;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Rendering.Tests.Raster.Clipping;

/// <summary>
/// The clip stack (T25.01.07, FR-RAS-070 to FR-RAS-072, FR-RAS-074, RR-RAS-011): rectangular clips on whole pixels need no mask, other
/// clips are 8-bit masks built lazily over their clipped bounds, nested masks multiply with div255, and <c>PopClip</c> restores the clip
/// exactly. Expected pixels are worked out by hand from exact areas (a half-covered pixel has coverage 128, a quarter-covered one 64)
/// and the arithmetic of spec 25 section 6.4.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-RAS-070")]
[Requirement("FR-RAS-071")]
[Requirement("FR-RAS-072")]
[Requirement("FR-RAS-074")]
[Requirement("RR-RAS-011")]
public sealed class ClipStackTests
{
    private const int SurfaceSize = 100;

    private static readonly Pixel s_clear = new(0, 0, 0, 0);

    private static readonly Pixel s_white = new(255, 255, 255, 255);

    private static readonly ColorF s_whiteColor = new(1f, 1f, 1f, 1f);

    private static readonly ColorF s_redColor = new(1f, 0f, 0f, 1f);

    private static readonly ColorF s_blueColor = new(0f, 0f, 1f, 1f);

    private readonly record struct Pixel(byte R, byte G, byte B, byte A);

    // What a handler saw of the pool and the clip stack at one moment.
    private sealed record Probe(string Where, long Rented, long Returned, int Outstanding, bool HasMask, long MasksBuilt, RectClip Box, RectClip? MaskBounds);

    private sealed class Harness : IDisposable
    {
        internal Harness(Matrix3x2? device = null, bool antialias = true, int? forcedWidth = null)
        {
            Sink = new CollectingDiagnosticsSink();
            Budget = new ResourceBudget(ResourceLimits.Server, new DiagnosticsReporter(Sink), CancellationToken.None);
            Pool = new SurfacePool(Budget);
            Target = Pool.Rent(SurfaceSize, SurfaceSize);
            Context = new RenderContext(Pool, Target, Budget, RasterLimits.Default, deviceTransform: device, antialias: antialias, simd: RasterSimd.Select(forcedWidth));
        }

        internal CollectingDiagnosticsSink Sink { get; }

        internal ResourceBudget Budget { get; }

        internal SurfacePool Pool { get; }

        internal Surface Target { get; }

        internal RenderContext Context { get; }

        internal Pixel At(int x, int y)
        {
            Span<byte> row = Target.GetRow(y);
            return new Pixel(row[4 * x], row[(4 * x) + 1], row[(4 * x) + 2], row[(4 * x) + 3]);
        }

        internal byte[] Snapshot()
        {
            return Target.Bytes.ToArray();
        }

        public void Dispose()
        {
            Pool.Dispose();
            Budget.Dispose();
        }
    }

    // Runs the real handlers and records the state of the pool around them.
    private sealed class ProbeExecutor : CommandExecutor
    {
        internal List<Probe> Probes { get; } = [];

        internal override void PushClip(RenderContext context, PushClipView command)
        {
            base.PushClip(context, command);
            Record(context, "PushClip", withMask: false);
        }

        internal override void FillPath(RenderContext context, FillPathView command)
        {
            Record(context, "FillPath.before", withMask: false);
            base.FillPath(context, command);
            Record(context, "FillPath.after", withMask: true);
        }

        internal override void PopClip(RenderContext context)
        {
            Record(context, "PopClip.before", withMask: false);
            base.PopClip(context);
            Record(context, "PopClip.after", withMask: false);
        }

        internal Probe First(string where)
        {
            return Probes.Find(p => p.Where == where)!;
        }

        private void Record(RenderContext context, string where, bool withMask)
        {
            RectClip? maskBounds = null;
            if (withMask && context.Clips.HasMask && context.Clips.TryResolve(context, out ClipView view) && view.Mask is { } mask)
            {
                maskBounds = mask.Bounds;
            }

            SurfacePool pool = context.Surfaces;
            Probes.Add(new Probe(where, pool.RentedCount, pool.ReturnedCount, pool.OutstandingCount, context.Clips.HasMask, context.Clips.MasksBuilt, context.Clips.Box, maskBounds));
        }
    }

    // ------------------------------------------------------------------ paths

    private static Path Rectangle(float left, float top, float right, float bottom)
    {
        return new PathBuilder()
            .MoveTo(new Vector2(left, top))
            .LineTo(new Vector2(right, top))
            .LineTo(new Vector2(right, bottom))
            .LineTo(new Vector2(left, bottom))
            .Close()
            .ToPath();
    }

    private static Path Circle(float cx, float cy, float r)
    {
        const float Kappa = 0.5522847498f;
        float c = Kappa * r;
        return new PathBuilder()
            .MoveTo(new Vector2(cx + r, cy))
            .CubicTo(new Vector2(cx + r, cy + c), new Vector2(cx + c, cy + r), new Vector2(cx, cy + r))
            .CubicTo(new Vector2(cx - c, cy + r), new Vector2(cx - r, cy + c), new Vector2(cx - r, cy))
            .CubicTo(new Vector2(cx - r, cy - c), new Vector2(cx - c, cy - r), new Vector2(cx, cy - r))
            .CubicTo(new Vector2(cx + c, cy - r), new Vector2(cx + r, cy - c), new Vector2(cx + r, cy))
            .Close()
            .ToPath();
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

    // A page of clips and fills: each step is a clip push, a clip pop or a fill of a path with a solid colour.
    private sealed class PageScript
    {
        private readonly DisplayListBuilder _builder = new(new SizeF(SurfaceSize, SurfaceSize));

        internal PageScript Clip(Path path, FillRule rule = FillRule.NonZero, bool antialias = true)
        {
            _builder.PushClip(_builder.AddPath(path), rule, antialias);
            return this;
        }

        internal PageScript Pop()
        {
            _builder.PopClip();
            return this;
        }

        internal PageScript Fill(Path path, ColorF color, FillRule rule = FillRule.NonZero)
        {
            _builder.FillPath(_builder.AddPath(path), _builder.AddPaint(new SolidPaint(color)), rule);
            return this;
        }

        internal DisplayList Build()
        {
            return _builder.Build();
        }
    }

    private static PageScript Script()
    {
        return new PageScript();
    }

    private static Path WholePage()
    {
        return Rectangle(0f, 0f, SurfaceSize, SurfaceSize);
    }

    private static bool IsClear(Harness harness)
    {
        foreach (byte b in harness.Target.Bytes)
        {
            if (b != 0)
            {
                return false;
            }
        }

        return true;
    }

    // ------------------------------------------------------------------ rectangles on whole pixels need no mask (FR-RAS-071)

    [TestMethod]
    public void APixelAlignedRectangle_RentsNoMaskAndCutsTheFillExactly()
    {
        using var harness = new Harness();
        var executor = new ProbeExecutor();
        long baseline = harness.Pool.RentedCount;

        executor.RenderToSurface(Script().Clip(Rectangle(30f, 30f, 40f, 45f)).Fill(WholePage(), s_redColor).Pop().Build(), harness.Context);

        Assert.AreEqual(baseline, harness.Pool.RentedCount, "No surface or mask was rented for the clip.");
        Assert.AreEqual(0L, executor.First("FillPath.after").MasksBuilt);
        Assert.IsFalse(executor.First("PushClip").HasMask);
        Assert.AreEqual(new RectClip(30, 30, 40, 45), executor.First("PushClip").Box);
        Assert.AreEqual(new Pixel(255, 0, 0, 255), harness.At(30, 30));
        Assert.AreEqual(new Pixel(255, 0, 0, 255), harness.At(39, 44));
        Assert.AreEqual(s_clear, harness.At(29, 30));
        Assert.AreEqual(s_clear, harness.At(40, 30));
        Assert.AreEqual(s_clear, harness.At(30, 29));
        Assert.AreEqual(s_clear, harness.At(30, 45));
        Assert.AreEqual(10 * 15, CountOpaque(harness));
    }

    [TestMethod]
    public void ARectangleOnWholePixelsOnlyAfterTheDeviceTransform_StaysARectangle()
    {
        // (5, 5)-(15, 15) scaled by 2 is (10, 10)-(30, 30).
        using var harness = new Harness(device: new Matrix3x2(2f, 0f, 0f, 2f, 0f, 0f));
        var executor = new ProbeExecutor();
        long baseline = harness.Pool.RentedCount;

        executor.RenderToSurface(Script().Clip(Rectangle(5f, 5f, 15f, 15f)).Fill(Rectangle(0f, 0f, 50f, 50f), s_redColor).Pop().Build(), harness.Context);

        Assert.AreEqual(baseline, harness.Pool.RentedCount);
        Assert.AreEqual(20 * 20, CountOpaque(harness));
        Assert.AreEqual(new Pixel(255, 0, 0, 255), harness.At(10, 10));
        Assert.AreEqual(new Pixel(255, 0, 0, 255), harness.At(29, 29));
        Assert.AreEqual(s_clear, harness.At(9, 10));
        Assert.AreEqual(s_clear, harness.At(30, 29));
    }

    [TestMethod]
    public void ARectangleTurnedByNinetyDegrees_StaysARectangle()
    {
        // x' = 100 - y and y' = x: (10, 10)-(30, 20) becomes x' in [80, 90] and y' in [10, 30].
        using var harness = new Harness(device: new Matrix3x2(0f, 1f, -1f, 0f, 100f, 0f));
        long baseline = harness.Pool.RentedCount;

        new CommandExecutor().RenderToSurface(Script().Clip(Rectangle(10f, 10f, 30f, 20f)).Fill(Rectangle(0f, 0f, 100f, 100f), s_redColor).Pop().Build(), harness.Context);

        Assert.AreEqual(baseline, harness.Pool.RentedCount);
        Assert.AreEqual(10 * 20, CountOpaque(harness));
        Assert.AreEqual(new Pixel(255, 0, 0, 255), harness.At(80, 10));
        Assert.AreEqual(new Pixel(255, 0, 0, 255), harness.At(89, 29));
        Assert.AreEqual(s_clear, harness.At(79, 10));
        Assert.AreEqual(s_clear, harness.At(90, 10));
    }

    [TestMethod]
    public void NestedPixelAlignedRectangles_IntersectWithoutAMask()
    {
        using var harness = new Harness();
        long baseline = harness.Pool.RentedCount;

        new CommandExecutor().RenderToSurface(
            Script().Clip(Rectangle(10f, 10f, 60f, 60f)).Clip(Rectangle(40f, 20f, 90f, 90f)).Fill(WholePage(), s_redColor).Pop().Pop().Build(),
            harness.Context);

        // The intersection is x 40..59 and y 20..59.
        Assert.AreEqual(baseline, harness.Pool.RentedCount);
        Assert.AreEqual(20 * 40, CountOpaque(harness));
        Assert.AreEqual(new Pixel(255, 0, 0, 255), harness.At(40, 20));
        Assert.AreEqual(new Pixel(255, 0, 0, 255), harness.At(59, 59));
        Assert.AreEqual(s_clear, harness.At(39, 20));
        Assert.AreEqual(s_clear, harness.At(60, 59));
        Assert.AreEqual(s_clear, harness.At(40, 19));
    }

    [TestMethod]
    public void TheFillRuleAndTheAntialiasFlagDoNotMatterForARectangleOnWholePixels()
    {
        using var harness = new Harness();
        long baseline = harness.Pool.RentedCount;

        new CommandExecutor().RenderToSurface(
            Script().Clip(Rectangle(10f, 10f, 20f, 20f), FillRule.EvenOdd, antialias: false).Fill(WholePage(), s_redColor).Pop().Build(),
            harness.Context);

        Assert.AreEqual(baseline, harness.Pool.RentedCount);
        Assert.AreEqual(100, CountOpaque(harness));
    }

    // ------------------------------------------------------------------ masks are lazy, bounded and exact (FR-RAS-072, FR-RAS-074)

    [TestMethod]
    public void NoMaskExistsBeforeTheFirstDraw_AndOneIsRentedByTheDraw()
    {
        using var harness = new Harness();
        var executor = new ProbeExecutor();
        long baseline = harness.Pool.RentedCount;

        executor.RenderToSurface(Script().Clip(Circle(50f, 50f, 30.4f)).Fill(WholePage(), s_redColor).Pop().Build(), harness.Context);

        Probe pushed = executor.First("PushClip");
        Probe before = executor.First("FillPath.before");
        Probe after = executor.First("FillPath.after");
        Assert.IsTrue(pushed.HasMask, "The clip needs a mask.");
        Assert.AreEqual(baseline, pushed.Rented, "PushClip rented nothing.");
        Assert.AreEqual(baseline, before.Rented, "Nothing was rented before the draw.");
        Assert.AreEqual(0L, before.MasksBuilt);
        Assert.AreEqual(baseline + 1, after.Rented, "The first draw rented exactly one mask.");
        Assert.AreEqual(1L, after.MasksBuilt);
        Assert.AreEqual(2, after.Outstanding);

        // PopClip returns the mask to the pool, and a page end leaves nothing rented but the page surface.
        Probe popped = executor.First("PopClip.after");
        Assert.AreEqual(1, popped.Outstanding);
        Assert.AreEqual(after.Returned + 1, popped.Returned);
        Assert.AreEqual(1, harness.Pool.OutstandingCount);
    }

    [TestMethod]
    public void AClipThatNothingDrawsInRentsNoMask()
    {
        using var harness = new Harness();
        long baseline = harness.Pool.RentedCount;

        // No draw at all, and a draw whose box lies outside the clip's bounds.
        new CommandExecutor().RenderToSurface(
            Script().Clip(Circle(20f, 20f, 10.4f)).Pop().Clip(Circle(20f, 20f, 10.4f)).Fill(Rectangle(60f, 60f, 90f, 90f), s_redColor).Pop().Build(),
            harness.Context);

        Assert.AreEqual(baseline, harness.Pool.RentedCount);
        Assert.IsTrue(IsClear(harness));
    }

    [TestMethod]
    public void TheMaskBoundsAreTheDeviceBoundsOfTheClipRoundedOutward()
    {
        using var harness = new Harness();
        var executor = new ProbeExecutor();

        // The circle spans x and y from 50.5 - 10.2 = 40.3 to 60.7, so the whole pixels 40 to 60 inclusive.
        executor.RenderToSurface(Script().Clip(Circle(50.5f, 50.5f, 10.2f)).Fill(WholePage(), s_redColor).Pop().Build(), harness.Context);

        Assert.AreEqual(new RectClip(40, 40, 61, 61), executor.First("FillPath.after").MaskBounds);
        Assert.AreEqual(new RectClip(40, 40, 61, 61), executor.First("PushClip").Box);
    }

    [TestMethod]
    public void TheMaskBoundsAreCutToTheClipItIsNestedIn()
    {
        using var harness = new Harness();
        var executor = new ProbeExecutor();

        // The circle spans 10.3 to 70.3 in both directions; the rectangle around it leaves the pixels 20 to 59.
        executor.RenderToSurface(
            Script().Clip(Rectangle(20f, 20f, 60f, 60f)).Clip(Circle(40.3f, 40.3f, 30f)).Fill(WholePage(), s_redColor).Pop().Pop().Build(),
            harness.Context);

        Assert.AreEqual(new RectClip(20, 20, 60, 60), executor.First("FillPath.after").MaskBounds);
    }

    [TestMethod]
    public void AClipUnderATransform_UsesTheTransformOfItsPush()
    {
        // The circle (centre 20, radius 10.2) moved by (30, 40): its device bounds are x 39.8 to 60.2 and y 49.8 to 70.2.
        using var harness = new Harness(device: new Matrix3x2(1f, 0f, 0f, 1f, 30f, 40f));
        var executor = new ProbeExecutor();

        executor.RenderToSurface(Script().Clip(Circle(20f, 20f, 10.2f)).Fill(Rectangle(0f, 0f, 100f, 100f), s_redColor).Pop().Build(), harness.Context);

        Assert.AreEqual(new RectClip(39, 49, 61, 71), executor.First("FillPath.after").MaskBounds);
        Assert.AreEqual(new Pixel(255, 0, 0, 255), harness.At(50, 60));
        Assert.AreEqual(s_clear, harness.At(45, 45));
    }

    [TestMethod]
    public void AMaskClipIsTheCoverageOfItsPath()
    {
        using var harness = new Harness();

        // Edges at x = 10.5 and x = 30.25 on whole rows: half a pixel is 128, a quarter of a pixel is 64.
        new CommandExecutor().RenderToSurface(
            Script().Clip(Rectangle(10.5f, 10f, 30.25f, 20f)).Fill(WholePage(), s_whiteColor).Pop().Build(),
            harness.Context);

        Assert.AreEqual(new Pixel(128, 128, 128, 128), harness.At(10, 15));
        Assert.AreEqual(s_white, harness.At(11, 15));
        Assert.AreEqual(s_white, harness.At(29, 15));
        Assert.AreEqual(new Pixel(64, 64, 64, 64), harness.At(30, 15));
        Assert.AreEqual(s_clear, harness.At(9, 15));
        Assert.AreEqual(s_clear, harness.At(31, 15));
        Assert.AreEqual(s_white, harness.At(11, 10));
        Assert.AreEqual(s_white, harness.At(11, 19));
        Assert.AreEqual(s_clear, harness.At(11, 9));
        Assert.AreEqual(s_clear, harness.At(11, 20));
    }

    [TestMethod]
    public void ATriangleClipHasItsInsideAndNothingOutside()
    {
        using var harness = new Harness();

        new CommandExecutor().RenderToSurface(
            Script().Clip(Polygon((10f, 10f), (90f, 10f), (10f, 90f))).Fill(WholePage(), s_redColor).Pop().Build(),
            harness.Context);

        // The diagonal is x + y = 100; pixels well on either side are fully covered or not at all.
        Assert.AreEqual(new Pixel(255, 0, 0, 255), harness.At(20, 20));
        Assert.AreEqual(new Pixel(255, 0, 0, 255), harness.At(15, 70));
        Assert.AreEqual(new Pixel(255, 0, 0, 255), harness.At(70, 15));
        Assert.AreEqual(s_clear, harness.At(70, 70));
        Assert.AreEqual(s_clear, harness.At(5, 5));
        Assert.AreEqual(s_clear, harness.At(95, 15));
    }

    [TestMethod]
    public void TheFillRuleOfTheClipDecidesItsInside()
    {
        // Two squares wound the same way: the inner one is inside under NonZero (winding 2) and a hole under EvenOdd.
        var nested = new PathBuilder()
            .MoveTo(new Vector2(10f, 10f)).LineTo(new Vector2(50f, 10f)).LineTo(new Vector2(50f, 50f)).LineTo(new Vector2(10f, 50f)).Close()
            .MoveTo(new Vector2(20f, 20f)).LineTo(new Vector2(40f, 20f)).LineTo(new Vector2(40f, 40f)).LineTo(new Vector2(20f, 40f)).Close()
            .ToPath();
        using var nonZero = new Harness();
        using var evenOdd = new Harness();

        new CommandExecutor().RenderToSurface(Script().Clip(nested, FillRule.NonZero).Fill(WholePage(), s_redColor).Pop().Build(), nonZero.Context);
        new CommandExecutor().RenderToSurface(Script().Clip(nested, FillRule.EvenOdd).Fill(WholePage(), s_redColor).Pop().Build(), evenOdd.Context);

        Assert.AreEqual(new Pixel(255, 0, 0, 255), nonZero.At(30, 30));
        Assert.AreEqual(s_clear, evenOdd.At(30, 30));
        Assert.AreEqual(new Pixel(255, 0, 0, 255), nonZero.At(15, 30));
        Assert.AreEqual(new Pixel(255, 0, 0, 255), evenOdd.At(15, 30));
        Assert.AreEqual(s_clear, evenOdd.At(55, 30));
        Assert.AreEqual(s_clear, nonZero.At(55, 30));
    }

    [TestMethod]
    public void ARectangleTurnedByFortyFiveDegrees_NeedsAMask()
    {
        // The square (-10, -10)-(10, 10) turned by 45 degrees about the point (50, 50) is a diamond of half-diagonal 14.142.
        float c = MathF.Cos(MathF.PI / 4f);
        float s = MathF.Sin(MathF.PI / 4f);
        using var harness = new Harness(device: new Matrix3x2(c, s, -s, c, 50f, 50f));
        var executor = new ProbeExecutor();

        executor.RenderToSurface(Script().Clip(Rectangle(-10f, -10f, 10f, 10f)).Fill(Rectangle(-50f, -50f, 50f, 50f), s_redColor).Pop().Build(), harness.Context);

        Assert.IsTrue(executor.First("PushClip").HasMask);
        Assert.AreEqual(1L, executor.First("FillPath.after").MasksBuilt);
        Assert.AreEqual(new Pixel(255, 0, 0, 255), harness.At(50, 50));
        Assert.AreEqual(new Pixel(255, 0, 0, 255), harness.At(55, 50));
        Assert.AreEqual(s_clear, harness.At(50, 30));
        Assert.AreEqual(s_clear, harness.At(40, 40));
    }

    // ------------------------------------------------------------------ nesting multiplies coverage with div255 (FR-RAS-072)

    [TestMethod]
    public void TwoNestedHalfCoverageMasks_GiveCoverage64()
    {
        using var harness = new Harness();
        var executor = new ProbeExecutor();

        // Both clips have their left edge in the middle of column 10: coverage 128 each, and div255(128 x 128) = 64.
        executor.RenderToSurface(
            Script().Clip(Rectangle(10.5f, 10f, 30f, 20f)).Clip(Rectangle(10.5f, 10f, 30f, 20f)).Fill(WholePage(), s_whiteColor).Pop().Pop().Build(),
            harness.Context);

        Assert.AreEqual(new Pixel(64, 64, 64, 64), harness.At(10, 15));
        Assert.AreEqual(s_white, harness.At(11, 15));
        Assert.AreEqual(s_white, harness.At(29, 15));
        Assert.AreEqual(s_clear, harness.At(30, 15));
        Assert.AreEqual(s_clear, harness.At(9, 15));
        Assert.AreEqual(2L, executor.First("FillPath.after").MasksBuilt, "Both masks were built, the outer one first.");
        Assert.AreEqual(new RectClip(10, 10, 30, 20), executor.First("FillPath.after").MaskBounds);
    }

    [TestMethod]
    public void TheCoverageOfNestedMasksIsTheProductWithExactRounding()
    {
        using var harness = new Harness();

        // Column 10 of the outer clip has coverage 191 (x from 10.25: round(0.75 x 255)) and of the inner one 128 (x from 10.5).
        new CommandExecutor().RenderToSurface(
            Script().Clip(Rectangle(10.25f, 10f, 30f, 20f)).Clip(Rectangle(10.5f, 10f, 30f, 20f)).Fill(WholePage(), s_whiteColor).Pop().Pop().Build(),
            harness.Context);

        // 191 x 128 = 24,448 and div255 gives (24,448 + 128 + (24,576 >> 8)) >> 8 = (24,576 + 96) >> 8 = 96.
        Assert.AreEqual(new Pixel(96, 96, 96, 96), harness.At(10, 15));
        Assert.AreEqual(s_white, harness.At(11, 15));
    }

    [TestMethod]
    public void ARectangleNestedInAMask_SharesTheMaskOfTheOuterClip()
    {
        using var harness = new Harness();
        var executor = new ProbeExecutor();
        long baseline = harness.Pool.RentedCount;

        // The rectangle from column 40 on keeps the part of the mask clip that lies right of it: its last column, half covered.
        executor.RenderToSurface(
            Script().Clip(Rectangle(10.5f, 10f, 40.5f, 20f)).Clip(Rectangle(40f, 0f, 100f, 100f)).Fill(WholePage(), s_whiteColor).Pop().Pop().Build(),
            harness.Context);

        // One mask in all, and only the outer clip's coverage inside the inner rectangle: column 40 is half covered by the outer clip.
        Assert.AreEqual(baseline + 1, executor.First("FillPath.after").Rented);
        Assert.AreEqual(1L, executor.First("FillPath.after").MasksBuilt);
        Assert.AreEqual(new Pixel(128, 128, 128, 128), harness.At(40, 15));
        Assert.AreEqual(s_clear, harness.At(41, 15));
        Assert.AreEqual(s_clear, harness.At(39, 15));
    }

    [TestMethod]
    public void AMaskNestedInARectangle_IsBuiltOverTheRectangle()
    {
        using var harness = new Harness();
        var executor = new ProbeExecutor();

        executor.RenderToSurface(
            Script().Clip(Rectangle(0f, 0f, 50f, 100f)).Clip(Circle(50f, 50f, 30.5f)).Fill(WholePage(), s_redColor).Pop().Pop().Build(),
            harness.Context);

        // The circle spans x 19.5 to 80.5, so the mask covers x 19 to 49 after the cut by the rectangle, and y 19 to 80.
        Assert.AreEqual(new RectClip(19, 19, 50, 81), executor.First("FillPath.after").MaskBounds);
        Assert.AreEqual(new Pixel(255, 0, 0, 255), harness.At(49, 50));
        Assert.AreEqual(s_clear, harness.At(50, 50));
        Assert.AreEqual(s_clear, harness.At(25, 25));
    }

    // ------------------------------------------------------------------ PopClip restores the clip exactly (FR-RAS-070)

    [TestMethod]
    public void AFillAfterPopClipIsByteIdenticalToTheSameFillUnderTheOuterMaskAlone()
    {
        Path outer = Circle(50f, 50f, 48.3f);
        Path inner = Circle(25.3f, 50.2f, 20.1f);
        Path leftHalf = Rectangle(0f, 0f, 50f, 100f);
        Path rightHalf = Rectangle(50f, 0f, 100f, 100f);

        // The inner clip is only drawn into on the left half and the fill after its PopClip is on the right half, so that the two halves
        // of a page that does both can be compared with a page that does only one of them.
        using var both = new Harness();
        using var leftOnly = new Harness();
        using var rightOnly = new Harness();
        new CommandExecutor().RenderToSurface(
            Script().Clip(outer).Clip(inner).Fill(leftHalf, s_redColor).Pop().Fill(rightHalf, s_blueColor).Pop().Build(),
            both.Context);
        new CommandExecutor().RenderToSurface(Script().Clip(outer).Clip(inner).Fill(leftHalf, s_redColor).Pop().Pop().Build(), leftOnly.Context);
        new CommandExecutor().RenderToSurface(Script().Clip(outer).Fill(rightHalf, s_blueColor).Pop().Build(), rightOnly.Context);

        for (int y = 0; y < SurfaceSize; y++)
        {
            for (int x = 0; x < SurfaceSize; x++)
            {
                Pixel expected = x < 50 ? leftOnly.At(x, y) : rightOnly.At(x, y);
                Assert.AreEqual(expected, both.At(x, y), $"{x},{y}");
            }
        }

        // Not a blank page: the outer clip is a disc, so its middle is blue and its corner is clear, and the inner clip cut the red.
        Assert.AreEqual(new Pixel(0, 0, 255, 255), both.At(75, 50));
        Assert.AreEqual(s_clear, both.At(99, 1));
        Assert.AreEqual(new Pixel(255, 0, 0, 255), both.At(25, 50));
        Assert.AreEqual(s_clear, both.At(25, 10), "The inner circle does not reach this pixel of the outer disc.");
    }

    [TestMethod]
    public void AFillAfterPopClipIsByteIdenticalToTheSameFillUnderTheOuterRectangleAlone()
    {
        Path outer = Rectangle(10f, 10f, 90f, 90f);
        Path inner = Rectangle(0f, 0f, 30f, 100f);
        Path leftHalf = Rectangle(0f, 0f, 50f, 100f);
        Path rightHalf = Rectangle(50f, 0f, 100f, 100f);
        using var both = new Harness();
        using var rightOnly = new Harness();

        new CommandExecutor().RenderToSurface(
            Script().Clip(outer).Clip(inner).Fill(leftHalf, s_redColor).Pop().Fill(rightHalf, s_blueColor).Pop().Build(),
            both.Context);
        new CommandExecutor().RenderToSurface(Script().Clip(outer).Fill(rightHalf, s_blueColor).Pop().Build(), rightOnly.Context);

        for (int y = 0; y < SurfaceSize; y++)
        {
            for (int x = 50; x < SurfaceSize; x++)
            {
                Assert.AreEqual(rightOnly.At(x, y), both.At(x, y), $"{x},{y}");
            }
        }

        Assert.AreEqual(new Pixel(0, 0, 255, 255), both.At(89, 89));
        Assert.AreEqual(new Pixel(255, 0, 0, 255), both.At(20, 50));
        Assert.AreEqual(s_clear, both.At(40, 50), "The red fill stopped at the inner rectangle.");
    }

    [TestMethod]
    public void PopClipRestoresTheBoxAndTheMaskOfTheOuterClip()
    {
        using var harness = new Harness();
        var executor = new ProbeExecutor();

        executor.RenderToSurface(
            Script().Clip(Circle(50.5f, 50.5f, 30.2f)).Fill(WholePage(), s_redColor).Clip(Rectangle(40f, 40f, 45f, 45f)).Pop().Fill(WholePage(), s_redColor).Pop().Build(),
            harness.Context);

        // The box and the mask that the outer clip had before the inner one are what it has after the inner one is popped.
        List<Probe> popped = executor.Probes.FindAll(p => p.Where == "PopClip.after");
        Assert.AreEqual(2, popped.Count);
        Assert.AreEqual(new RectClip(20, 20, 81, 81), popped[0].Box);
        Assert.IsTrue(popped[0].HasMask);
        Assert.AreEqual(new RectClip(0, 0, SurfaceSize, SurfaceSize), popped[1].Box);
        Assert.IsFalse(popped[1].HasMask);
        Assert.AreEqual(1L, popped[1].MasksBuilt, "The mask was built once and kept for the second fill.");
    }

    // ------------------------------------------------------------------ empty clips (FR-RAS-070)

    [TestMethod]
    public void DrawsInsideAnEmptyRectangleIntersection_TouchNoPixel()
    {
        using var harness = new Harness();
        var executor = new ProbeExecutor();
        long baseline = harness.Pool.RentedCount;

        executor.RenderToSurface(
            Script().Clip(Rectangle(0f, 0f, 10f, 10f)).Clip(Rectangle(50f, 50f, 60f, 60f)).Fill(WholePage(), s_redColor).Pop().Pop().Build(),
            harness.Context);

        Assert.IsTrue(IsClear(harness));
        Assert.AreEqual(baseline, harness.Pool.RentedCount);
        Assert.IsFalse(executor.First("PushClip").Box.IsEmpty, "The first clip is not empty.");
        Assert.IsTrue(executor.Probes.FindAll(p => p.Where == "PushClip")[1].Box.IsEmpty, "The intersection is empty.");
    }

    [TestMethod]
    public void DrawsInsideAMaskThatLiesOutsideItsParent_TouchNoPixel()
    {
        using var harness = new Harness();
        long baseline = harness.Pool.RentedCount;

        new CommandExecutor().RenderToSurface(
            Script().Clip(Rectangle(0f, 0f, 20f, 20f)).Clip(Circle(70f, 70f, 10.5f)).Fill(WholePage(), s_redColor).Pop().Pop().Build(),
            harness.Context);

        Assert.IsTrue(IsClear(harness));
        Assert.AreEqual(baseline, harness.Pool.RentedCount);
    }

    [TestMethod]
    public void DrawsInsideARectangleOfNoArea_TouchNoPixel()
    {
        using var harness = new Harness();

        new CommandExecutor().RenderToSurface(
            Script().Clip(Rectangle(30f, 30f, 30f, 60f)).Fill(WholePage(), s_redColor).Pop().Build(),
            harness.Context);

        Assert.IsTrue(IsClear(harness));
    }

    [TestMethod]
    public void DrawsInsideAPathOfNoArea_TouchNoPixelAndRentNoMask()
    {
        using var harness = new Harness();
        long baseline = harness.Pool.RentedCount;

        // A diagonal line has bounds but no area: its mask would be empty, so the clip is found empty at the first draw.
        var line = new PathBuilder().MoveTo(new Vector2(10f, 10f)).LineTo(new Vector2(80f, 70f)).LineTo(new Vector2(10f, 10f)).Close().ToPath();
        new CommandExecutor().RenderToSurface(Script().Clip(line).Fill(WholePage(), s_redColor).Pop().Build(), harness.Context);

        Assert.IsTrue(IsClear(harness));
        Assert.AreEqual(baseline, harness.Pool.RentedCount);
    }

    [TestMethod]
    public void AnEmptyClipEndsWithItsPopClip()
    {
        using var harness = new Harness();

        new CommandExecutor().RenderToSurface(
            Script().Clip(Rectangle(0f, 0f, 10f, 10f)).Clip(Rectangle(50f, 50f, 60f, 60f)).Pop().Fill(Rectangle(0f, 0f, 20f, 20f), s_redColor).Pop().Build(),
            harness.Context);

        // After the empty inner clip is popped, the outer one (0, 0)-(10, 10) is the clip again.
        Assert.AreEqual(100, CountOpaque(harness));
        Assert.AreEqual(new Pixel(255, 0, 0, 255), harness.At(9, 9));
        Assert.AreEqual(s_clear, harness.At(10, 9));
    }

    // ------------------------------------------------------------------ pixel-centre sampling for non-antialiased clips (RR-RAS-011)

    [TestMethod]
    public void ANonAntialiasedClip_HasOnlyCoverage0And255AtPixelCentres()
    {
        using var harness = new Harness();

        // A diamond of half-diagonal 20.25 about (50, 50): the centre (x + 0.5, y + 0.5) is inside when |dx| + |dy| < 20.25, which for
        // half-integer offsets means |dx| + |dy| <= 20; no centre is on an edge.
        Path diamond = Polygon((50f, 29.75f), (70.25f, 50f), (50f, 70.25f), (29.75f, 50f));
        new CommandExecutor().RenderToSurface(Script().Clip(diamond, antialias: false).Fill(WholePage(), s_whiteColor).Pop().Build(), harness.Context);

        for (int y = 0; y < SurfaceSize; y++)
        {
            for (int x = 0; x < SurfaceSize; x++)
            {
                double distance = Math.Abs(x + 0.5 - 50.0) + Math.Abs(y + 0.5 - 50.0);
                Assert.AreEqual(distance < 20.25 ? s_white : s_clear, harness.At(x, y), $"{x},{y}");
            }
        }
    }

    [TestMethod]
    public void AnAntialiasedClipOfTheSameShape_HasPartialCoverageAtItsEdges()
    {
        using var harness = new Harness();

        Path diamond = Polygon((50f, 29.75f), (70.25f, 50f), (50f, 70.25f), (29.75f, 50f));
        new CommandExecutor().RenderToSurface(Script().Clip(diamond).Fill(WholePage(), s_whiteColor).Pop().Build(), harness.Context);

        bool partial = false;
        for (int y = 0; y < SurfaceSize && !partial; y++)
        {
            for (int x = 0; x < SurfaceSize; x++)
            {
                byte alpha = harness.At(x, y).A;
                if (alpha is not (0 or 255))
                {
                    partial = true;
                    break;
                }
            }
        }

        Assert.IsTrue(partial);
    }

    [TestMethod]
    public void ARenderWithAntialiasOff_RasterizesEveryMaskClipAtPixelCentres()
    {
        using var harness = new Harness(antialias: false);

        // x from 10.5 to 30.25: the centres 10.5 to 29.5 are inside, the one at 10.5 on the left edge counts, the one at 30.5 is outside.
        new CommandExecutor().RenderToSurface(Script().Clip(Rectangle(10.5f, 10f, 30.25f, 20f)).Fill(WholePage(), s_whiteColor).Pop().Build(), harness.Context);

        Assert.AreEqual(s_white, harness.At(10, 15));
        Assert.AreEqual(s_white, harness.At(29, 15));
        Assert.AreEqual(s_clear, harness.At(30, 15));
        Assert.AreEqual(s_clear, harness.At(9, 15));
    }

    // ------------------------------------------------------------------ kernels and resources

    [TestMethod]
    public void ScalarAndVector128_RenderMaskedFillsToIdenticalBytes()
    {
        Path circle = Circle(48.7f, 52.1f, 35.3f);
        Path star = Polygon((50f, 5f), (61f, 40f), (97f, 40f), (68f, 62f), (79f, 96f), (50f, 75f), (21f, 96f), (32f, 62f), (3f, 40f), (39f, 40f));
        DisplayList page = Script()
            .Clip(circle).Clip(star, FillRule.EvenOdd)
            .Fill(WholePage(), new ColorF(0.8f, 0.2f, 0.1f, 0.7f))
            .Pop()
            .Fill(Rectangle(20f, 20f, 80f, 80f), new ColorF(0.1f, 0.4f, 0.8f, 0.5f))
            .Pop()
            .Build();
        using var scalar = new Harness(forcedWidth: 0);
        using var vector = new Harness(forcedWidth: 128);

        new CommandExecutor().RenderToSurface(page, scalar.Context);
        new CommandExecutor().RenderToSurface(page, vector.Context);

        CollectionAssert.AreEqual(scalar.Snapshot(), vector.Snapshot());
        Assert.IsFalse(IsClear(scalar));
    }

    [TestMethod]
    public void AfterAPage_EveryMaskAndBufferIsReturned()
    {
        using var harness = new Harness();
        var executor = new CommandExecutor();
        DisplayList page = Script().Clip(Circle(50f, 50f, 30.3f)).Clip(Circle(55f, 50f, 30.3f)).Fill(WholePage(), s_redColor).Pop().Pop().Build();
        long baseline = harness.Budget.Buffers.OutstandingCount;

        executor.RenderToSurface(page, harness.Context);
        harness.Target.Clear();
        executor.RenderToSurface(page, harness.Context);

        Assert.AreEqual(1, harness.Pool.OutstandingCount);
        Assert.AreEqual(baseline, harness.Budget.Buffers.OutstandingCount);
        Assert.AreEqual(0, harness.Context.Clips.Depth);
        Assert.AreEqual(new Pixel(255, 0, 0, 255), harness.At(52, 50));
    }

    [TestMethod]
    public void AFailedPage_ReturnsTheMasksThatWereBuilt()
    {
        using var harness = new Harness();
        long baseline = harness.Budget.Buffers.OutstandingCount;
        var executor = new FailingExecutor();

        _ = Assert.ThrowsExactly<InvalidOperationException>(
            () => executor.RenderToSurface(Script().Clip(Circle(50f, 50f, 30.3f)).Fill(WholePage(), s_redColor).Pop().Build(), harness.Context));

        Assert.AreEqual(1, harness.Pool.OutstandingCount, "Only the page surface is still rented.");
        Assert.AreEqual(baseline, harness.Budget.Buffers.OutstandingCount);
        Assert.AreEqual(0, harness.Context.Clips.Depth);
    }

    private sealed class FailingExecutor : CommandExecutor
    {
        internal override void FillPath(RenderContext context, FillPathView command)
        {
            base.FillPath(context, command);
            throw new InvalidOperationException("A handler failed after the mask was built.");
        }
    }

    // ------------------------------------------------------------------ RectClip

    [TestMethod]
    public void RectClip_RecognizesRectanglesOnWholePixels()
    {
        Matrix3x2 identity = Matrix3x2.Identity;

        Assert.IsTrue(RectClip.TryFromPath(Rectangle(10f, 20f, 30f, 50f), in identity, out RectClip closed));
        Assert.AreEqual(new RectClip(10, 20, 30, 50), closed);

        // Wound the other way, open, and with the start repeated at the end: all the same rectangle.
        var counterClockwise = new PathBuilder().MoveTo(new Vector2(10f, 20f)).LineTo(new Vector2(10f, 50f)).LineTo(new Vector2(30f, 50f)).LineTo(new Vector2(30f, 20f)).ToPath();
        Assert.IsTrue(RectClip.TryFromPath(counterClockwise, in identity, out RectClip open));
        Assert.AreEqual(new RectClip(10, 20, 30, 50), open);
        var repeated = new PathBuilder().MoveTo(new Vector2(10f, 20f)).LineTo(new Vector2(30f, 20f)).LineTo(new Vector2(30f, 50f)).LineTo(new Vector2(10f, 50f)).LineTo(new Vector2(10f, 20f)).Close().ToPath();
        Assert.IsTrue(RectClip.TryFromPath(repeated, in identity, out RectClip five));
        Assert.AreEqual(new RectClip(10, 20, 30, 50), five);

        // Negative coordinates are whole pixels as well.
        Assert.IsTrue(RectClip.TryFromPath(Rectangle(-10f, -20f, 5f, 5f), in identity, out RectClip negative));
        Assert.AreEqual(new RectClip(-10, -20, 5, 5), negative);

        var scale = new Matrix3x2(0.5f, 0f, 0f, 0.5f, 3f, 4f);
        Assert.IsTrue(RectClip.TryFromPath(Rectangle(20f, 20f, 40f, 60f), in scale, out RectClip scaled));
        Assert.AreEqual(new RectClip(13, 14, 23, 34), scaled);
    }

    [TestMethod]
    public void RectClip_RefusesEverythingElse()
    {
        Matrix3x2 identity = Matrix3x2.Identity;

        Assert.IsFalse(RectClip.TryFromPath(Rectangle(10.5f, 20f, 30f, 50f), in identity, out _), "an edge between pixels");
        Assert.IsFalse(RectClip.TryFromPath(Rectangle(10f, 20f, 30f, 50.25f), in identity, out _), "an edge between pixels");
        Assert.IsFalse(RectClip.TryFromPath(Polygon((10f, 10f), (30f, 10f), (10f, 30f)), in identity, out _), "a triangle");
        Assert.IsFalse(RectClip.TryFromPath(Polygon((10f, 10f), (30f, 15f), (30f, 30f), (10f, 25f)), in identity, out _), "a parallelogram");
        Assert.IsFalse(RectClip.TryFromPath(Polygon((20f, 10f), (30f, 20f), (20f, 30f), (10f, 20f)), in identity, out _), "a diamond");
        Assert.IsFalse(RectClip.TryFromPath(Circle(50f, 50f, 10f), in identity, out _), "a circle");
        var two = new PathBuilder()
            .MoveTo(new Vector2(0f, 0f)).LineTo(new Vector2(10f, 0f)).LineTo(new Vector2(10f, 10f)).LineTo(new Vector2(0f, 10f)).Close()
            .MoveTo(new Vector2(20f, 0f)).LineTo(new Vector2(30f, 0f)).LineTo(new Vector2(30f, 10f)).LineTo(new Vector2(20f, 10f)).Close()
            .ToPath();
        Assert.IsFalse(RectClip.TryFromPath(two, in identity, out _), "two rectangles");
        Assert.IsFalse(RectClip.TryFromPath(Path.Empty, in identity, out _), "no path");

        float c = MathF.Cos(MathF.PI / 6f);
        float s = MathF.Sin(MathF.PI / 6f);
        var turned = new Matrix3x2(c, s, -s, c, 0f, 0f);
        Assert.IsFalse(RectClip.TryFromPath(Rectangle(10f, 10f, 30f, 30f), in turned, out _), "turned by 30 degrees");
    }

    [TestMethod]
    public void RectClip_IntersectsAndRoundsOutward()
    {
        var a = new RectClip(10, 10, 50, 50);

        Assert.AreEqual(new RectClip(30, 20, 50, 50), a.Intersect(new RectClip(30, 20, 90, 90)));
        Assert.AreEqual(RectClip.Empty, a.Intersect(new RectClip(50, 10, 90, 50)), "rectangles that only touch share no pixel");
        Assert.AreEqual(RectClip.Empty, a.Intersect(RectClip.Empty));
        Assert.IsTrue(a.Contains(10, 10));
        Assert.IsFalse(a.Contains(50, 10));
        Assert.AreEqual(40, a.Width);
        Assert.AreEqual(0, RectClip.Empty.Width);

        var limit = new RectClip(0, 0, 100, 100);
        Assert.AreEqual(new RectClip(10, 20, 31, 41), RectClip.FromBoundsOutward(new RectangleF(10.2f, 20.9f, 20.5f, 19.5f), limit));
        Assert.AreEqual(new RectClip(0, 0, 100, 100), RectClip.FromBoundsOutward(new RectangleF(-1e9f, -1e9f, 2e9f, 2e9f), limit));
        Assert.AreEqual(RectClip.Empty, RectClip.FromBoundsOutward(new RectangleF(200f, 20f, 10f, 10f), limit));
        Assert.AreEqual(RectClip.Empty, RectClip.FromBoundsOutward(new RectangleF(float.NaN, 20f, 10f, 10f), limit));
    }

    // ------------------------------------------------------------------ ClipMask

    [TestMethod]
    public void ClipMask_MultipliesSpanCoverageByTheMask()
    {
        using var harness = new Harness();
        using ClipMask mask = harness.Pool.RentMask(left: 10, top: 5, width: 8, height: 2);
        byte[] row = [0, 255, 128, 128, 255, 64, 0, 255];
        row.CopyTo(mask.GetRow(5));
        using var output = new SpanList(harness.Budget);

        // Columns 8 to 13 with coverage 200 and columns 14 to 19 with coverage 255; only columns 10 to 17 have a mask.
        mask.Apply(5, [new CoverageSpan(8, 6, 200), new CoverageSpan(14, 6, 255)], output);

        // 200 x 255 -> 200; 200 x 128 = 25,600 -> 100 ((25,600 + 128 + 100) >> 8); 255 x 255 -> 255; 255 x 64 -> 64. The pixels with mask 0
        // (columns 10 and 16) and the columns left and right of the mask are left out.
        CoverageSpan[] expected =
        [
            new(11, 1, 200),
            new(12, 2, 100),
            new(14, 1, 255),
            new(15, 1, 64),
            new(17, 1, 255),
        ];
        CollectionAssert.AreEqual(expected, output.Spans.ToArray());
        Assert.AreEqual(new RectClip(10, 5, 18, 7), mask.Bounds);
        Assert.AreEqual((byte)128, mask.CoverageAt(12, 5));
        Assert.AreEqual((byte)0, mask.CoverageAt(12, 4), "outside the mask");
        Assert.AreEqual((byte)0, mask.CoverageAt(18, 5), "outside the mask");

        mask.Apply(9, [new CoverageSpan(8, 4, 200)], output);
        Assert.AreEqual(0, output.Count, "a row outside the mask has no spans");
    }

    [TestMethod]
    public void TheMaskIsRentedFromThePoolAndCountsAgainstIt()
    {
        using var harness = new Harness();
        long rented = harness.Pool.RentedCount;
        int outstanding = harness.Pool.OutstandingCount;

        ClipMask mask = harness.Pool.RentMask(left: 3, top: 4, width: 20, height: 10);

        Assert.AreEqual(rented + 1, harness.Pool.RentedCount);
        Assert.AreEqual(outstanding + 1, harness.Pool.OutstandingCount);
        Assert.AreEqual(200, mask.Length);
        foreach (byte b in mask.Bytes)
        {
            Assert.AreEqual((byte)0, b, "a new mask has no coverage");
        }

        mask.Dispose();
        mask.Dispose();
        Assert.AreEqual(outstanding, harness.Pool.OutstandingCount);
        Assert.IsTrue(mask.IsDisposed);
        _ = Assert.ThrowsExactly<ObjectDisposedException>(() => mask.Bytes.Length);
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => harness.Pool.RentMask(0, 0, 0, 5));
    }

    // ------------------------------------------------------------------ helpers

    private static int CountOpaque(Harness harness)
    {
        int count = 0;
        for (int y = 0; y < SurfaceSize; y++)
        {
            for (int x = 0; x < SurfaceSize; x++)
            {
                if (harness.At(x, y).A == 255)
                {
                    count++;
                }
            }
        }

        return count;
    }
}
