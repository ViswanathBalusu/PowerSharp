// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Layers;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Raster.Execution;
using PowerSharp.Rendering.Raster.Surfaces;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Raster.Surfaces;

/// <summary>
/// The sizing and the limits of layer surfaces (T25.08.06, FR-RAS-023, FR-RAS-380, FR-RAS-382): outward rounding of the transformed
/// bounds hint, intersection with the clip and the parent, a missing hint, flattening past the depth and pixel limits with PS2502,
/// and the release of the live pixels.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-RAS-023")]
[Requirement("FR-RAS-380")]
[Requirement("FR-RAS-382")]
public sealed class LayerSurfaceAllocatorTests
{
    private const int PageSize = 100;

    private sealed class Harness : IDisposable
    {
        internal Harness(RasterLimits? limits = null, long memoryBudgetBytes = 256L * 1024 * 1024)
        {
            Sink = new CollectingDiagnosticsSink();
            Budget = new ResourceBudget(ResourceLimits.Server with { MemoryBudgetBytes = memoryBudgetBytes }, new DiagnosticsReporter(Sink), default);
            Pool = new SurfacePool(Budget);
            Page = Pool.Rent(PageSize, PageSize);
            Context = new RenderContext(Pool, Page, Budget, limits ?? RasterLimits.Default);
        }

        internal CollectingDiagnosticsSink Sink { get; }

        internal ResourceBudget Budget { get; }

        internal SurfacePool Pool { get; }

        internal Surface Page { get; }

        internal RenderContext Context { get; }

        internal LayerRect PageRect => LayerRect.OfPage(Page);

        internal IEnumerable<Diagnostic> Ps2502 => Sink.Diagnostics.Where(static d => d.Code.Value == "PS2502");

        public void Dispose()
        {
            Pool.Dispose();
            Budget.Dispose();
        }
    }

    // The layer handler of a real render in miniature: allocates at PushLayer, redirects drawing, disposes at PopLayer.
    private sealed class AllocatingExecutor : CommandExecutor
    {
        private readonly LayerSurfaceAllocator _allocator = new();
        private readonly Stack<LayerAllocation> _open = new();

        internal List<LayerAllocation> Allocations { get; } = [];

        internal List<long> LiveAfterPush { get; } = [];

        internal long LiveAtEnd => _allocator.LivePixels;

        internal override void PushLayer(RenderContext context, PushLayerView command)
        {
            LayerRect parent = _open.Count == 0 ? LayerRect.OfPage(context.Target) : _open.Peek().Bounds;
            LayerAllocation allocation = _allocator.Allocate(context, command.Parameters, parent);
            _open.Push(allocation);
            Allocations.Add(allocation);
            LiveAfterPush.Add(_allocator.LivePixels);
            if (allocation.Surface is { } surface)
            {
                context.State.Target = surface;
            }
        }

        internal override void PopLayer(RenderContext context)
        {
            _open.Pop().Dispose();
        }
    }

    private static Matrix3x2 Translation(float x, float y)
    {
        return Matrix3x2.CreateTranslation(x, y);
    }

    private static DisplayList NestedLayers(int count, RectangleF? firstHint = null)
    {
        var builder = new DisplayListBuilder(new SizeF(PageSize, PageSize));
        for (int i = 0; i < count; i++)
        {
            builder.PushLayer(new LayerParams(1f, bounds: i == 0 ? firstHint : null));
        }

        for (int i = 0; i < count; i++)
        {
            builder.PopLayer();
        }

        return builder.Build();
    }

    private static Dictionary<string, string> Arguments(Diagnostic diagnostic)
    {
        return diagnostic.Arguments.ToDictionary(static p => p.Key, static p => p.Value);
    }

    // ------------------------------------------------------------------ sizing

    // Expected rectangles are computed by hand: the floor of each minimum and the ceiling of each maximum.
    [TestMethod]
    public void DeviceBounds_RoundsFractionalBoundsOutward()
    {
        using var harness = new Harness();

        // x: 10.3 .. 40.5 -> [10, 41); y: 20.75 .. 30.75 -> [20, 31).
        LayerRect rect = LayerSurfaceAllocator.DeviceBounds(harness.Context, new RectangleF(10.3f, 20.75f, 30.2f, 10f), harness.PageRect);

        Assert.AreEqual(new LayerRect(10, 20, 41, 31), rect);
        Assert.AreEqual(31, rect.Width);
        Assert.AreEqual(11, rect.Height);
        Assert.AreEqual(341L, rect.Area);
    }

    [TestMethod]
    public void DeviceBounds_KeepsBoundsOnWholePixelsExact()
    {
        using var harness = new Harness();

        LayerRect rect = LayerSurfaceAllocator.DeviceBounds(harness.Context, new RectangleF(4f, 6f, 8f, 10f), harness.PageRect);

        Assert.AreEqual(new LayerRect(4, 6, 12, 16), rect);
    }

    [TestMethod]
    public void DeviceBounds_TransformsTheHintWithTheCurrentTransform()
    {
        using var harness = new Harness();
        harness.Context.State.PushTransform(Matrix3x2.CreateScale(2f));
        harness.Context.State.PushTransform(Translation(2.5f, 2.5f));

        // Hint (1.25, 1) .. (3.25, 3) in the pushed space: translated to (3.75, 3.5) .. (5.75, 5.5), scaled to (7.5, 7) .. (11.5, 11).
        LayerRect rect = LayerSurfaceAllocator.DeviceBounds(harness.Context, new RectangleF(1.25f, 1f, 2f, 2f), harness.PageRect);

        Assert.AreEqual(new LayerRect(7, 7, 12, 11), rect);
    }

    [TestMethod]
    public void DeviceBounds_ANegativeScaleSwapsTheEdges()
    {
        using var harness = new Harness();
        harness.Context.State.PushTransform(Translation(50f, 50f));
        harness.Context.State.PushTransform(Matrix3x2.CreateScale(-1f));

        // The device point is 50 - p. Hint (1, 1) .. (3, 3) -> (49, 49) .. (47, 47): min and max swap to [47, 49).
        Assert.AreEqual(new LayerRect(47, 47, 49, 49), LayerSurfaceAllocator.DeviceBounds(harness.Context, new RectangleF(1f, 1f, 2f, 2f), harness.PageRect));

        // Hint (60, 60) .. (70, 70) -> (-10, -10) .. (-20, -20): outside the page.
        Assert.IsTrue(LayerSurfaceAllocator.DeviceBounds(harness.Context, new RectangleF(60f, 60f, 10f, 10f), harness.PageRect).IsEmpty);
    }

    [TestMethod]
    public void DeviceBounds_IsIntersectedWithTheClipBeforeRounding()
    {
        using var harness = new Harness();
        harness.Context.State.PushClip(new RectangleF(20.5f, 30f, 40f, 30f));

        // The clip is x 20.5 .. 60.5 and y 30 .. 60; rounding the intersection outward gives [20, 61) x [30, 60).
        LayerRect rect = LayerSurfaceAllocator.DeviceBounds(harness.Context, new RectangleF(0f, 0f, 100f, 100f), harness.PageRect);

        Assert.AreEqual(new LayerRect(20, 30, 61, 60), rect);
    }

    [TestMethod]
    public void DeviceBounds_IsIntersectedWithTheParent()
    {
        using var harness = new Harness();
        var parent = new LayerRect(10, 12, 50, 52);

        LayerRect rect = LayerSurfaceAllocator.DeviceBounds(harness.Context, new RectangleF(0f, 0f, 100f, 40f), parent);

        // x: hint 0 .. 100 against parent 10 .. 50; y: hint 0 .. 40 against parent 12 .. 52.
        Assert.AreEqual(new LayerRect(10, 12, 50, 40), rect);
    }

    [TestMethod]
    public void DeviceBounds_IsIntersectedWithTheClipAndTheParentTogether()
    {
        using var harness = new Harness();
        harness.Context.State.PushClip(new RectangleF(5.5f, 5.5f, 50f, 50f));
        var parent = new LayerRect(8, 0, 100, 40);

        // Clip x 5.5 .. 55.5 and y 5.5 .. 55.5; parent x 8 .. 100 and y 0 .. 40; hint everything: x [8, 56), y [5, 40).
        LayerRect rect = LayerSurfaceAllocator.DeviceBounds(harness.Context, new RectangleF(-10f, -10f, 300f, 300f), parent);

        Assert.AreEqual(new LayerRect(8, 5, 56, 40), rect);
    }

    [TestMethod]
    public void DeviceBounds_WithoutAHintCoversTheClipBounds()
    {
        using var harness = new Harness();
        harness.Context.State.PushClip(new RectangleF(5.5f, 6.5f, 10f, 10f));

        // Clip x 5.5 .. 15.5 and y 6.5 .. 16.5; no transform is needed, so even a broken one does not matter.
        harness.Context.State.PushTransform(new Matrix3x2(float.NaN, 0f, 0f, 1f, 0f, 0f));
        LayerRect rect = LayerSurfaceAllocator.DeviceBounds(harness.Context, null, harness.PageRect);

        Assert.AreEqual(new LayerRect(5, 6, 16, 17), rect);
        Assert.IsEmpty(harness.Sink.Diagnostics);
    }

    [TestMethod]
    public void DeviceBounds_WithoutAHintOrAClipCoversTheWholePage()
    {
        using var harness = new Harness();

        Assert.AreEqual(new LayerRect(0, 0, PageSize, PageSize), LayerSurfaceAllocator.DeviceBounds(harness.Context, null, harness.PageRect));
    }

    [TestMethod]
    public void DeviceBounds_ThatMissTheClipTheParentOrHaveNoAreaAreEmpty()
    {
        using var harness = new Harness();
        var hint = new RectangleF(10f, 10f, 20f, 20f);

        // Outside the parent.
        Assert.IsTrue(LayerSurfaceAllocator.DeviceBounds(harness.Context, hint, new LayerRect(40, 40, 90, 90)).IsEmpty);

        // Touching the parent along an edge only.
        Assert.IsTrue(LayerSurfaceAllocator.DeviceBounds(harness.Context, hint, new LayerRect(30, 0, 90, 90)).IsEmpty);

        // A hint without area, and a hint that is off the page.
        Assert.IsTrue(LayerSurfaceAllocator.DeviceBounds(harness.Context, new RectangleF(10f, 10f, 0f, 5f), harness.PageRect).IsEmpty);
        Assert.IsTrue(LayerSurfaceAllocator.DeviceBounds(harness.Context, new RectangleF(200f, 10f, 5f, 5f), harness.PageRect).IsEmpty);

        // An empty parent.
        Assert.IsTrue(LayerSurfaceAllocator.DeviceBounds(harness.Context, hint, default).IsEmpty);

        // Outside the clip.
        harness.Context.State.PushClip(new RectangleF(60f, 60f, 10f, 10f));
        Assert.IsTrue(LayerSurfaceAllocator.DeviceBounds(harness.Context, hint, harness.PageRect).IsEmpty);
        Assert.IsTrue(LayerSurfaceAllocator.DeviceBounds(harness.Context, null, new LayerRect(0, 0, 50, 50)).IsEmpty);
        Assert.IsEmpty(harness.Sink.Diagnostics);
    }

    [TestMethod]
    public void DeviceBounds_InAnEmptyClipAreEmpty()
    {
        using var harness = new Harness();
        harness.Context.State.PushClip(new RectangleF(10f, 10f, 5f, 5f));
        harness.Context.State.PushClip(new RectangleF(50f, 50f, 5f, 5f));

        Assert.IsTrue(harness.Context.State.IsClipEmpty);
        Assert.IsTrue(LayerSurfaceAllocator.DeviceBounds(harness.Context, null, harness.PageRect).IsEmpty);
    }

    [TestMethod]
    public void DeviceBounds_ExtremeHintsAndTransformsStayInsideTheParent()
    {
        using var harness = new Harness();
        harness.Context.State.PushTransform(Matrix3x2.CreateScale(3e38f));

        // 3e38 times 1.5e38 is far beyond a float, but the arithmetic is in double and the result is cut down by the parent.
        LayerRect rect = LayerSurfaceAllocator.DeviceBounds(harness.Context, new RectangleF(-1.5e38f, -1.5e38f, 3e38f, 3e38f), harness.PageRect);

        Assert.AreEqual(new LayerRect(0, 0, PageSize, PageSize), rect);
        Assert.IsEmpty(harness.Sink.Diagnostics);

        // A parent that reaches int.MaxValue does not overflow the rounding or the area either.
        var huge = new LayerRect(0, 0, int.MaxValue, int.MaxValue);
        Assert.AreEqual((long)int.MaxValue * int.MaxValue, huge.Area);
        Assert.AreEqual(new LayerRect(0, 0, PageSize, PageSize), LayerSurfaceAllocator.DeviceBounds(harness.Context, null, huge));
    }

    [TestMethod]
    public void DeviceBounds_WithATransformThatIsNotFiniteReportsPS2503AndIsEmpty()
    {
        using var harness = new Harness();
        harness.Context.State.PushTransform(new Matrix3x2(1f, 0f, 0f, 1f, float.PositiveInfinity, 0f));

        LayerRect rect = LayerSurfaceAllocator.DeviceBounds(harness.Context, new RectangleF(0f, 0f, 10f, 10f), harness.PageRect);

        Assert.IsTrue(rect.IsEmpty);
        Diagnostic diagnostic = harness.Sink.Diagnostics.Single();
        Assert.AreEqual("PS2503", diagnostic.Code.Value);
        Assert.AreEqual("PushLayer", Arguments(diagnostic)["opcode"]);
    }

    // ------------------------------------------------------------------ allocation through a render

    [TestMethod]
    public void Allocate_RentsASurfaceOfTheDeviceBoundsAndRedirectsDrawing()
    {
        using var harness = new Harness();
        var executor = new AllocatingExecutor();

        executor.RenderToSurface(NestedLayers(1, new RectangleF(10.5f, 20.5f, 30f, 10f)), harness.Context);

        LayerAllocation allocation = executor.Allocations.Single();
        Assert.AreEqual(LayerPlacement.Surface, allocation.Placement);
        Assert.AreEqual(LayerFlattenReason.None, allocation.Reason);

        // x 10.5 .. 40.5 -> [10, 41) = 31 wide; y 20.5 .. 30.5 -> [20, 31) = 11 high.
        Assert.AreEqual(new LayerRect(10, 20, 41, 31), allocation.Bounds);
        Assert.IsNotNull(allocation.Surface);
        Assert.AreEqual(31, allocation.Surface.Width);
        Assert.AreEqual(11, allocation.Surface.Height);
        Assert.AreEqual(341L, executor.LiveAfterPush.Single());
        Assert.IsTrue(allocation.Surface.IsDisposed);
        Assert.AreEqual(0L, executor.LiveAtEnd);
        Assert.AreEqual(1, harness.Pool.OutstandingCount);
        Assert.IsEmpty(harness.Ps2502);
    }

    [TestMethod]
    public void Allocate_SizesANestedLayerToItsParent()
    {
        using var harness = new Harness();
        var executor = new AllocatingExecutor();

        executor.RenderToSurface(NestedLayers(2, new RectangleF(20f, 20f, 30f, 30f)), harness.Context);

        Assert.AreEqual(new LayerRect(20, 20, 50, 50), executor.Allocations[0].Bounds);

        // The inner layer has no hint: the whole clip (the page), cut down to the outer layer.
        Assert.AreEqual(new LayerRect(20, 20, 50, 50), executor.Allocations[1].Bounds);
        Assert.AreEqual(LayerPlacement.Surface, executor.Allocations[1].Placement);
        CollectionAssert.AreEqual(new long[] { 900, 1800 }, executor.LiveAfterPush);
        Assert.AreEqual(0L, executor.LiveAtEnd);
    }

    [TestMethod]
    public void Allocate_ALayerOutsideTheClipIsEmptyAndRentsNothing()
    {
        using var harness = new Harness();
        var executor = new AllocatingExecutor();

        executor.RenderToSurface(NestedLayers(1, new RectangleF(500f, 500f, 10f, 10f)), harness.Context);

        LayerAllocation allocation = executor.Allocations.Single();
        Assert.AreEqual(LayerPlacement.Empty, allocation.Placement);
        Assert.IsNull(allocation.Surface);
        Assert.IsTrue(allocation.Bounds.IsEmpty);
        Assert.AreEqual(0L, executor.LiveAfterPush.Single());
        Assert.AreEqual(1, harness.Pool.RentedCount);
        Assert.IsEmpty(harness.Sink.Diagnostics);
    }

    [TestMethod]
    public void Allocate_AtDepth65FlattensTheLayerWithPS2502()
    {
        using var harness = new Harness();
        var executor = new AllocatingExecutor();

        executor.RenderToSurface(NestedLayers(65), harness.Context);

        Assert.AreEqual(65, executor.Allocations.Count);
        Assert.IsTrue(executor.Allocations.Take(64).All(static a => a.Placement == LayerPlacement.Surface));
        LayerAllocation flattened = executor.Allocations[64];
        Assert.AreEqual(LayerPlacement.Direct, flattened.Placement);
        Assert.AreEqual(LayerFlattenReason.Depth, flattened.Reason);
        Assert.IsNull(flattened.Surface);
        Assert.AreEqual(new LayerRect(0, 0, PageSize, PageSize), flattened.Bounds);
        Assert.AreEqual(1f, flattened.Opacity);

        // The flattened layer holds no pixels: the live count stays at 64 full-page layers.
        Assert.AreEqual(64L * PageSize * PageSize, executor.LiveAfterPush[64]);
        Assert.AreEqual(0L, executor.LiveAtEnd);

        Diagnostic diagnostic = harness.Ps2502.Single();
        Assert.AreEqual(DiagnosticSeverity.Warning, diagnostic.Severity);
        Assert.AreEqual(DiagnosticCategory.Limits, diagnostic.Category);
        Dictionary<string, string> arguments = Arguments(diagnostic);
        Assert.AreEqual("MaxRasterLayerDepth", arguments["limit"]);
        Assert.AreEqual("64", arguments["configured"]);
        Assert.AreEqual("65", arguments["observed"]);
        Assert.AreEqual(0, diagnostic.Location!.PageIndex);
    }

    [TestMethod]
    public void Allocate_ADeeperLayerIsFlattenedToo_AndTheDiagnosticIsReportedOncePerPage()
    {
        using var harness = new Harness(RasterLimits.Default with { MaxRasterLayerDepth = 2 });
        var executor = new AllocatingExecutor();

        executor.RenderToSurface(NestedLayers(4), harness.Context);

        CollectionAssert.AreEqual(
            new[] { LayerPlacement.Surface, LayerPlacement.Surface, LayerPlacement.Direct, LayerPlacement.Direct },
            executor.Allocations.Select(static a => a.Placement).ToArray());
        Assert.AreEqual("3", Arguments(harness.Ps2502.Single())["observed"]);
    }

    [TestMethod]
    public void Allocate_WithADepthLimitOf0FlattensEveryLayer()
    {
        using var harness = new Harness(RasterLimits.Default with { MaxRasterLayerDepth = 0 });
        var executor = new AllocatingExecutor();

        executor.RenderToSurface(NestedLayers(1), harness.Context);

        Assert.AreEqual(LayerPlacement.Direct, executor.Allocations.Single().Placement);
        Assert.AreEqual(1, harness.Ps2502.Count());
    }

    [TestMethod]
    public void Allocate_ALayerOverTheLivePixelLimitIsDrawnDirectlyWithItsOpacity()
    {
        using var harness = new Harness(RasterLimits.Default with { MaxRasterLayerPixels = 15_000 });
        var executor = new AllocatingExecutor();
        var builder = new DisplayListBuilder(new SizeF(PageSize, PageSize));
        builder.PushLayer(new LayerParams(0.5f, bounds: new RectangleF(0f, 0f, 100f, 100f)));
        builder.PushLayer(new LayerParams(0.25f));
        builder.PopLayer();
        builder.PopLayer();

        executor.RenderToSurface(builder.Build(), harness.Context);

        // The outer layer has 10,000 pixels; the inner one would bring the live pixels to 20,000, which is over 15,000.
        Assert.AreEqual(LayerPlacement.Surface, executor.Allocations[0].Placement);
        LayerAllocation inner = executor.Allocations[1];
        Assert.AreEqual(LayerPlacement.Direct, inner.Placement);
        Assert.AreEqual(LayerFlattenReason.Pixels, inner.Reason);
        Assert.AreEqual(0.25f, inner.Opacity);
        Assert.IsNull(inner.Surface);
        CollectionAssert.AreEqual(new long[] { 10_000, 10_000 }, executor.LiveAfterPush);

        Dictionary<string, string> arguments = Arguments(harness.Ps2502.Single());
        Assert.AreEqual("MaxRasterLayerPixels", arguments["limit"]);
        Assert.AreEqual("15000", arguments["configured"]);
        Assert.AreEqual("20000", arguments["observed"]);
    }

    [TestMethod]
    public void Allocate_ALayerOverTheLimitOnItsOwnIsDrawnDirectly()
    {
        using var harness = new Harness(RasterLimits.Default with { MaxRasterLayerPixels = 9_999 });
        var executor = new AllocatingExecutor();

        executor.RenderToSurface(NestedLayers(1), harness.Context);

        LayerAllocation allocation = executor.Allocations.Single();
        Assert.AreEqual(LayerPlacement.Direct, allocation.Placement);
        Assert.AreEqual(LayerFlattenReason.Pixels, allocation.Reason);
        Assert.AreEqual("10000", Arguments(harness.Ps2502.Single())["observed"]);
        Assert.AreEqual(1, harness.Pool.RentedCount);
    }

    [TestMethod]
    public void Allocate_ALayerExactlyAtTheLimitStillGetsASurface()
    {
        using var harness = new Harness(RasterLimits.Default with { MaxRasterLayerPixels = 10_000 });
        var executor = new AllocatingExecutor();

        executor.RenderToSurface(NestedLayers(1), harness.Context);

        Assert.AreEqual(LayerPlacement.Surface, executor.Allocations.Single().Placement);
        Assert.IsEmpty(harness.Ps2502);
    }

    [TestMethod]
    public void Allocate_ReleasesThePixelsOfAClosedLayerForTheNextOne()
    {
        using var harness = new Harness(RasterLimits.Default with { MaxRasterLayerPixels = 15_000 });
        var executor = new AllocatingExecutor();
        var builder = new DisplayListBuilder(new SizeF(PageSize, PageSize));
        for (int i = 0; i < 3; i++)
        {
            builder.PushLayer(new LayerParams(1f));
            builder.PopLayer();
        }

        executor.RenderToSurface(builder.Build(), harness.Context);

        Assert.IsTrue(executor.Allocations.All(static a => a.Placement == LayerPlacement.Surface));
        CollectionAssert.AreEqual(new long[] { 10_000, 10_000, 10_000 }, executor.LiveAfterPush);
        Assert.IsEmpty(harness.Ps2502);
        Assert.AreEqual(1, harness.Pool.OutstandingCount);
    }

    [TestMethod]
    public void Allocate_ALimitOf0PixelsFlattensEveryLayer()
    {
        using var harness = new Harness(RasterLimits.Default with { MaxRasterLayerPixels = 0 });
        var executor = new AllocatingExecutor();

        executor.RenderToSurface(NestedLayers(1), harness.Context);

        Assert.AreEqual(LayerPlacement.Direct, executor.Allocations.Single().Placement);
    }

    [TestMethod]
    public void Allocation_DisposeReturnsTheSurfaceOnceAndReleasesItsPixelsOnce()
    {
        using var harness = new Harness();
        var allocator = new LayerSurfaceAllocator();
        harness.Context.State.PushLayer(LayerParams.Default);
        LayerAllocation first = allocator.Allocate(harness.Context, LayerParams.Default, harness.PageRect);
        LayerAllocation second = allocator.Allocate(harness.Context, LayerParams.Default, harness.PageRect);
        Assert.AreEqual(20_000L, allocator.LivePixels);

        first.Dispose();
        first.Dispose();

        Assert.AreEqual(10_000L, allocator.LivePixels);
        Assert.IsTrue(first.Surface!.IsDisposed);
        Assert.IsFalse(second.Surface!.IsDisposed);
        second.Dispose();
        Assert.AreEqual(0L, allocator.LivePixels);
    }

    [TestMethod]
    public void Allocate_ASurfaceThatDoesNotFitTheMemoryBudgetFailsWithoutCountingItsPixels()
    {
        // The page surface is 100 x 100 x 4 = 40,000 bytes; a second one cannot be rented within 70,000 bytes.
        using var harness = new Harness(memoryBudgetBytes: 70_000);
        var allocator = new LayerSurfaceAllocator();
        harness.Context.State.PushLayer(LayerParams.Default);

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(
            () => allocator.Allocate(harness.Context, LayerParams.Default, harness.PageRect));

        Assert.AreEqual(LimitIds.MemoryBudgetBytes, exception.LimitId);
        Assert.AreEqual(0L, allocator.LivePixels);
        Assert.AreEqual(1, harness.Pool.OutstandingCount);
    }

    [TestMethod]
    public void Allocate_ChecksItsArguments()
    {
        var allocator = new LayerSurfaceAllocator();

        Assert.ThrowsExactly<ArgumentNullException>(() => allocator.Allocate(null!, LayerParams.Default, default));
        Assert.ThrowsExactly<ArgumentNullException>(() => LayerSurfaceAllocator.DeviceBounds(null!, null, default));
        Assert.ThrowsExactly<ArgumentNullException>(() => LayerRect.OfPage(null!));
    }
}
