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
using PowerSharp.Rendering.Raster.Compositing;
using PowerSharp.Rendering.Raster.Execution;
using PowerSharp.Rendering.Raster.Surfaces;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Rendering.Tests.Raster.Compositing;

/// <summary>
/// <c>FillPath</c> with a solid colour, end to end through the command executor (T25.01.06, FR-RAS-046, FR-RAS-040 to FR-RAS-042,
/// RR-RAS-003, RR-RAS-012): flattening, edge clipping, cells, the row sweep and the span compositor. Expected pixels are worked out by
/// hand from exact areas (a quarter-covered pixel has coverage 64, a half-covered one 128) and the arithmetic of spec 25 section 6.4.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-RAS-046")]
[Requirement("RR-RAS-003")]
[Requirement("RR-RAS-012")]
public sealed class FillRendererTests
{
    private const int SurfaceSize = 100;

    private static readonly Pixel s_clear = new(0, 0, 0, 0);

    private readonly record struct Pixel(byte R, byte G, byte B, byte A);

    private sealed class Harness : IDisposable
    {
        internal Harness(int? forcedWidth = null, Matrix3x2? device = null, bool antialias = true)
        {
            Budget = new ResourceBudget(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()), CancellationToken.None);
            Pool = new SurfacePool(Budget);
            Target = Pool.Rent(SurfaceSize, SurfaceSize);
            Context = new RenderContext(Pool, Target, Budget, RasterLimits.Default, deviceTransform: device, antialias: antialias, simd: RasterSimd.Select(forcedWidth));
        }

        internal ResourceBudget Budget { get; }

        internal SurfacePool Pool { get; }

        internal Surface Target { get; }

        internal RenderContext Context { get; }

        internal Pixel At(int x, int y)
        {
            Span<byte> row = Target.GetRow(y);
            return new Pixel(row[4 * x], row[(4 * x) + 1], row[(4 * x) + 2], row[(4 * x) + 3]);
        }

        public void Dispose()
        {
            Pool.Dispose();
            Budget.Dispose();
        }
    }

    // Runs the real handler and records what the compositor counted for each fill.
    private sealed class CountingExecutor : CommandExecutor
    {
        internal List<(long Fill, long Blend, long Skipped, RasterSimd Simd)> Counts { get; } = [];

        internal override void FillPath(RenderContext context, FillPathView command)
        {
            SpanCompositor compositor = context.Fills.Compositor;
            compositor.ResetCounters();
            base.FillPath(context, command);
            Counts.Add((compositor.FillRuns, compositor.BlendRuns, compositor.SkippedRuns, compositor.Simd));
        }
    }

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

    private static DisplayList Page(params (Path Path, ColorF Color, FillRule Rule)[] fills)
    {
        var builder = new DisplayListBuilder(new SizeF(SurfaceSize, SurfaceSize));
        foreach ((Path path, ColorF color, FillRule rule) in fills)
        {
            builder.FillPath(builder.AddPath(path), builder.AddPaint(new SolidPaint(color)), rule);
        }

        return builder.Build();
    }

    private static readonly ColorF s_red = new(1f, 0f, 0f, 1f);

    // ------------------------------------------------------------------ pixels

    [TestMethod]
    public void APixelAlignedOpaqueSquare_FillsExactlyItsPixelsWithTheFastPath()
    {
        using var harness = new Harness(forcedWidth: 128);
        var executor = new CountingExecutor();

        executor.RenderToSurface(Page((Rectangle(10f, 10f, 20f, 20f), s_red, FillRule.NonZero)), harness.Context);

        for (int y = 0; y < SurfaceSize; y++)
        {
            for (int x = 0; x < SurfaceSize; x++)
            {
                bool inside = x is >= 10 and < 20 && y is >= 10 and < 20;
                Assert.AreEqual(inside ? new Pixel(255, 0, 0, 255) : s_clear, harness.At(x, y), $"{x},{y}");
            }
        }

        // One full-coverage run per row of the square, all through the fill path.
        (long fill, long blend, long skipped, _) = executor.Counts[0];
        Assert.AreEqual(10, fill);
        Assert.AreEqual(0, blend);
        Assert.AreEqual(0, skipped);
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(128)]
    public void ASquareOnHalfPixels_GetsHalfAndQuarterCoverageAtItsEdgesAndCorners(int width)
    {
        using var harness = new Harness(forcedWidth: width);

        new CommandExecutor().RenderToSurface(Page((Rectangle(10.5f, 10.5f, 20.5f, 20.5f), s_red, FillRule.NonZero)), harness.Context);

        // Coverage 128 gives div255(255 x 128) = 128 on red and on alpha; a corner of a quarter gives 64.
        Assert.AreEqual(new Pixel(255, 0, 0, 255), harness.At(15, 15));
        Assert.AreEqual(new Pixel(128, 0, 0, 128), harness.At(10, 15));
        Assert.AreEqual(new Pixel(128, 0, 0, 128), harness.At(20, 15));
        Assert.AreEqual(new Pixel(128, 0, 0, 128), harness.At(15, 10));
        Assert.AreEqual(new Pixel(128, 0, 0, 128), harness.At(15, 20));
        Assert.AreEqual(new Pixel(64, 0, 0, 64), harness.At(10, 10));
        Assert.AreEqual(new Pixel(64, 0, 0, 64), harness.At(20, 20));
        Assert.AreEqual(new Pixel(64, 0, 0, 64), harness.At(10, 20));
        Assert.AreEqual(s_clear, harness.At(9, 15));
        Assert.AreEqual(s_clear, harness.At(21, 15));
        Assert.AreEqual(s_clear, harness.At(15, 21));
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(128)]
    public void WithAntialiasOff_EveryPixelIsZeroOr255ByItsCentre(int width)
    {
        using var harness = new Harness(forcedWidth: width, antialias: false);

        new CommandExecutor().RenderToSurface(Page((Rectangle(10.5f, 10.5f, 20.5f, 20.5f), s_red, FillRule.NonZero)), harness.Context);

        // The centres 10.5 .. 19.5 are inside; a centre on the left or top edge counts as inside and one on the right or bottom edge as outside.
        for (int y = 8; y < 23; y++)
        {
            for (int x = 8; x < 23; x++)
            {
                bool inside = x is >= 10 and < 20 && y is >= 10 and < 20;
                Assert.AreEqual(inside ? new Pixel(255, 0, 0, 255) : s_clear, harness.At(x, y), $"{x},{y}");
            }
        }
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(128)]
    public void ATranslucentColourBlendsOverTheBackground(int width)
    {
        using var harness = new Harness(forcedWidth: width);
        var white = new ColorF(1f, 1f, 1f, 1f);
        var blueFifth = new ColorF(0f, 0f, 1f, 0.2f);

        new CommandExecutor().RenderToSurface(
            Page((Rectangle(0f, 0f, 100f, 100f), white, FillRule.NonZero), (Rectangle(30f, 30f, 60f, 60f), blueFifth, FillRule.NonZero)),
            harness.Context);

        // Alpha 0.2 is 51 and blue is 51 premultiplied; d = s + round(255 x (255 - 51) / 255) = (204, 204, 51 + 204, 51 + 204).
        Assert.AreEqual(new Pixel(204, 204, 255, 255), harness.At(40, 40));
        Assert.AreEqual(new Pixel(255, 255, 255, 255), harness.At(29, 40));
        Assert.AreEqual(new Pixel(255, 255, 255, 255), harness.At(60, 40));
    }

    [TestMethod]
    public void ATransparentColourDrawsNothing()
    {
        using var harness = new Harness();
        var executor = new CountingExecutor();

        executor.RenderToSurface(Page((Rectangle(10f, 10f, 40f, 40f), new ColorF(1f, 0f, 0f, 0f), FillRule.NonZero)), harness.Context);

        Assert.AreEqual(s_clear, harness.At(20, 20));
        Assert.AreEqual((0L, 0L, 0L), (executor.Counts[0].Fill, executor.Counts[0].Blend, executor.Counts[0].Skipped));
    }

    [TestMethod]
    public void TheFillRuleDecidesTheInsideOfNestedSquares()
    {
        // Two squares wound the same way: the inner one is inside under NonZero (winding 2) and a hole under EvenOdd.
        var nested = new PathBuilder()
            .MoveTo(new Vector2(10f, 10f)).LineTo(new Vector2(50f, 10f)).LineTo(new Vector2(50f, 50f)).LineTo(new Vector2(10f, 50f)).Close()
            .MoveTo(new Vector2(20f, 20f)).LineTo(new Vector2(40f, 20f)).LineTo(new Vector2(40f, 40f)).LineTo(new Vector2(20f, 40f)).Close()
            .ToPath();

        using var nonZero = new Harness();
        using var evenOdd = new Harness();
        new CommandExecutor().RenderToSurface(Page((nested, s_red, FillRule.NonZero)), nonZero.Context);
        new CommandExecutor().RenderToSurface(Page((nested, s_red, FillRule.EvenOdd)), evenOdd.Context);

        Assert.AreEqual(new Pixel(255, 0, 0, 255), nonZero.At(30, 30));
        Assert.AreEqual(s_clear, evenOdd.At(30, 30));
        Assert.AreEqual(new Pixel(255, 0, 0, 255), nonZero.At(15, 30));
        Assert.AreEqual(new Pixel(255, 0, 0, 255), evenOdd.At(15, 30));
        Assert.AreEqual(s_clear, evenOdd.At(55, 30));
    }

    [TestMethod]
    public void TheDeviceTransformScalesAndMovesThePath()
    {
        // The square (5, 5)-(10, 10) scaled by 2 and moved by (3, 4) covers x 13..23 and y 14..24.
        using var harness = new Harness(device: new Matrix3x2(2f, 0f, 0f, 2f, 3f, 4f));

        new CommandExecutor().RenderToSurface(Page((Rectangle(5f, 5f, 10f, 10f), s_red, FillRule.NonZero)), harness.Context);

        Assert.AreEqual(new Pixel(255, 0, 0, 255), harness.At(13, 14));
        Assert.AreEqual(new Pixel(255, 0, 0, 255), harness.At(22, 23));
        Assert.AreEqual(s_clear, harness.At(12, 14));
        Assert.AreEqual(s_clear, harness.At(23, 23));
        Assert.AreEqual(s_clear, harness.At(22, 24));
    }

    [TestMethod]
    public void APixelAlignedRectangularClipCutsTheFill()
    {
        using var harness = new Harness(forcedWidth: 128);
        var builder = new DisplayListBuilder(new SizeF(SurfaceSize, SurfaceSize));
        PathId clip = builder.AddPath(Rectangle(30f, 30f, 40f, 45f));
        PathId big = builder.AddPath(Rectangle(0f, 0f, 100f, 100f));
        PaintId red = builder.AddPaint(new SolidPaint(s_red));
        builder.PushClip(clip);
        builder.FillPath(big, red);
        builder.PopClip();

        new CommandExecutor().RenderToSurface(builder.Build(), harness.Context);

        Assert.AreEqual(new Pixel(255, 0, 0, 255), harness.At(30, 30));
        Assert.AreEqual(new Pixel(255, 0, 0, 255), harness.At(39, 44));
        Assert.AreEqual(s_clear, harness.At(29, 30));
        Assert.AreEqual(s_clear, harness.At(40, 30));
        Assert.AreEqual(s_clear, harness.At(30, 29));
        Assert.AreEqual(s_clear, harness.At(30, 45));
    }

    [TestMethod]
    public void APathFarOutsideTheSurface_DrawsItsVisiblePartAndDoesNotThrow()
    {
        using var harness = new Harness();
        Path huge = Rectangle(-1e9f, -1e9f, 50f, 50f);

        new CommandExecutor().RenderToSurface(Page((huge, s_red, FillRule.NonZero)), harness.Context);

        Assert.AreEqual(new Pixel(255, 0, 0, 255), harness.At(0, 0));
        Assert.AreEqual(new Pixel(255, 0, 0, 255), harness.At(49, 49));
        Assert.AreEqual(s_clear, harness.At(50, 49));
        Assert.AreEqual(s_clear, harness.At(49, 50));
    }

    // ------------------------------------------------------------------ kernels and resources

    [TestMethod]
    public void ScalarAndVector128_RenderACurvedTranslucentPageToIdenticalBytes()
    {
        var shapes = new (Path, ColorF, FillRule)[]
        {
            (Rectangle(0f, 0f, 100f, 100f), new ColorF(0.8f, 0.8f, 0.2f, 1f), FillRule.NonZero),
            (Circle(50f, 50f, 33.3f), new ColorF(0.1f, 0.4f, 0.8f, 0.6f), FillRule.NonZero),
            (Circle(40.25f, 55.75f, 21.1f), new ColorF(0.8f, 0.1f, 0.1f, 0.35f), FillRule.EvenOdd),
            (new PathBuilder().MoveTo(new Vector2(3.3f, 90.1f)).LineTo(new Vector2(97.9f, 70.7f)).LineTo(new Vector2(60.2f, 5.5f)).Close().ToPath(), new ColorF(0f, 0.5f, 0f, 0.5f), FillRule.NonZero),
        };

        using var scalar = new Harness(forcedWidth: 0);
        using var vector = new Harness(forcedWidth: 128);
        new CommandExecutor().RenderToSurface(Page(shapes), scalar.Context);
        new CommandExecutor().RenderToSurface(Page(shapes), vector.Context);

        CollectionAssert.AreEqual(scalar.Target.Bytes.ToArray(), vector.Target.Bytes.ToArray());

        // Not a blank page: the circle's centre is a blend of the layers and a corner outside everything keeps the yellow background.
        Assert.AreNotEqual(scalar.At(50, 50), scalar.At(2, 2));
        Assert.AreEqual(new Pixel(204, 204, 51, 255), scalar.At(1, 1));
    }

    [TestMethod]
    public void TheContext_PassesItsKernelSelectionToTheCompositor()
    {
        using var scalar = new Harness(forcedWidth: 0);
        using var vector = new Harness(forcedWidth: 128);
        var scalarExecutor = new CountingExecutor();
        var vectorExecutor = new CountingExecutor();

        scalarExecutor.RenderToSurface(Page((Rectangle(1f, 1f, 4f, 4f), s_red, FillRule.NonZero)), scalar.Context);
        vectorExecutor.RenderToSurface(Page((Rectangle(1f, 1f, 4f, 4f), s_red, FillRule.NonZero)), vector.Context);

        Assert.AreEqual(SimdKernelSet.Scalar, scalarExecutor.Counts[0].Simd.Kernels);
        Assert.AreEqual(SimdKernelSet.Vector128, vectorExecutor.Counts[0].Simd.Kernels);
    }

    [TestMethod]
    public void AfterAPage_EveryRentedBufferIsReturnedAndTheContextRendersAgain()
    {
        using var harness = new Harness();
        var executor = new CommandExecutor();
        DisplayList page = Page((Circle(50f, 50f, 30f), s_red, FillRule.NonZero));
        long baseline = harness.Budget.Buffers.OutstandingCount;

        executor.RenderToSurface(page, harness.Context);
        Assert.AreEqual(baseline, harness.Budget.Buffers.OutstandingCount);
        harness.Target.Clear();
        executor.RenderToSurface(page, harness.Context);

        // Only the page surface is still rented; the edge, cell and span buffers went back with the page.
        Assert.AreEqual(1, harness.Pool.OutstandingCount);
        Assert.AreEqual(baseline, harness.Budget.Buffers.OutstandingCount);
        Assert.AreEqual(new Pixel(255, 0, 0, 255), harness.At(50, 50));
    }
}
