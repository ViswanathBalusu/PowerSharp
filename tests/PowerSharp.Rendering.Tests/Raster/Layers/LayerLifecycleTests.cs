// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Layers;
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
using PowerSharp.Rendering.Raster.Execution;
using PowerSharp.Rendering.Raster.Layers;
using PowerSharp.Rendering.Raster.Surfaces;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Rendering.Tests.Raster.Layers;

/// <summary>
/// The lifecycle of a layer (T25.05.01, FR-RAS-200, FR-RAS-206, FR-RAS-207, RR-RAS-004): its surface, its device space, opacity applied
/// at <c>PopLayer</c>, the clips around it, empty and flattened layers, and the pool at the end. Expected pixels are worked out by hand
/// with the arithmetic of spec 25 section 6.4 (div255(x) = round(x ÷ 255)) on a white page. The tests of the surface itself use isolated
/// layers, because a non-isolated layer of opacity 1 without mask or effects draws straight into its parent (T25.05.02).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-RAS-200")]
[Requirement("FR-RAS-206")]
[Requirement("FR-RAS-207")]
[Requirement("RR-RAS-004")]
public sealed class LayerLifecycleTests
{
    private const int PageSize = 100;

    private static readonly Pixel s_white = new(255, 255, 255, 255);
    private static readonly Pixel s_red = new(255, 0, 0, 255);
    private static readonly Pixel s_blue = new(0, 0, 255, 255);
    private static readonly ColorF s_black = new(0f, 0f, 0f, 1f);
    private static readonly ColorF s_redColor = new(1f, 0f, 0f, 1f);
    private static readonly ColorF s_blueColor = new(0f, 0f, 1f, 1f);

    private static readonly int[] s_outstanding = [2, 3, 4];

    private readonly record struct Pixel(byte R, byte G, byte B, byte A);

    private sealed class Harness : IDisposable
    {
        internal Harness(RasterLimits? limits = null, int? forcedWidth = null, CancellationToken cancellation = default)
        {
            Sink = new CollectingDiagnosticsSink();
            Budget = new ResourceBudget(ResourceLimits.Server, new DiagnosticsReporter(Sink), CancellationToken.None);
            Pool = new SurfacePool(Budget);
            Target = Pool.Rent(PageSize, PageSize);
            Target.Fill(255, 255, 255, 255);
            Context = new RenderContext(Pool, Target, Budget, limits ?? RasterLimits.Default, simd: RasterSimd.Select(forcedWidth), cancellation: cancellation);
        }

        internal CollectingDiagnosticsSink Sink { get; }

        internal ResourceBudget Budget { get; }

        internal SurfacePool Pool { get; }

        internal Surface Target { get; }

        internal RenderContext Context { get; }

        internal IEnumerable<Diagnostic> Ps2502 => Sink.Diagnostics.Where(static d => d.Code.Value == "PS2502");

        internal Pixel At(int x, int y)
        {
            return ReadPixel(Target, x, y);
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

    // What a fill saw: the surface it draws into, the state of the clip stack and the pool at that moment.
    private sealed record Probe(
        int SurfaceWidth,
        int SurfaceHeight,
        Matrix3x2 Transform,
        int ClipDepth,
        RectClip ClipBox,
        int Outstanding,
        int LayerDepth,
        byte DirectOpacity);

    // Runs the real layer handlers and the real fills, and records what each fill saw.
    private sealed class ProbingExecutor : CommandExecutor
    {
        internal List<Probe> Probes { get; } = [];

        internal Action<int>? OnFill { get; init; }

        internal override void FillPath(RenderContext context, FillPathView command)
        {
            Surface target = context.State.Target;
            Probes.Add(new Probe(
                target.Width,
                target.Height,
                context.State.Transform,
                context.Clips.Depth,
                context.Clips.Box,
                context.Surfaces.OutstandingCount,
                context.Layers.Depth,
                context.Layers.DirectOpacity));
            OnFill?.Invoke(Probes.Count);
            base.FillPath(context, command);
        }
    }

    private static Pixel ReadPixel(Surface surface, int x, int y)
    {
        Span<byte> row = surface.GetRow(y);
        return new Pixel(row[4 * x], row[(4 * x) + 1], row[(4 * x) + 2], row[(4 * x) + 3]);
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

    private static void Fill(DisplayListBuilder builder, Path path, ColorF color)
    {
        builder.FillPath(builder.AddPath(path), builder.AddPaint(new SolidPaint(color)));
    }

    private static DisplayListBuilder NewPage()
    {
        return new DisplayListBuilder(new SizeF(PageSize, PageSize));
    }

    private static void AssertAtRest(Harness harness)
    {
        Assert.IsTrue(harness.Context.State.IsAtBase, "The state is back at the start of the page.");
        Assert.AreSame(harness.Target, harness.Context.State.Target);
        Assert.AreEqual(0, harness.Context.Layers.Depth, "No layer is left open.");
        Assert.AreEqual(0L, harness.Context.Layers.LivePixels, "No layer pixel is live.");
        Assert.AreEqual(1, harness.Pool.OutstandingCount, "Only the page surface is rented.");
        Assert.AreEqual(0, harness.Context.Clips.Depth);
    }

    // ------------------------------------------------------------------ opacity

    [TestMethod]
    public void Opacity_OnTwoOverlappingOpaqueSquares_ShowsNoDoubleDarkening()
    {
        using var harness = new Harness();
        DisplayListBuilder builder = NewPage();
        builder.PushLayer(new LayerParams(0.5f));
        Fill(builder, Rectangle(10f, 10f, 30f, 30f), s_black);
        Fill(builder, Rectangle(20f, 20f, 40f, 40f), s_black);
        builder.PopLayer();

        new ProbingExecutor().RenderToSurface(builder.Build(), harness.Context);

        // Opacity 0.5 is the factor 128. A black pixel of alpha 255 becomes (0, 0, 0, 128) and composites onto white as
        // d = s + div255(255 × (255 − 128)) = div255(32,385) = 127 on every channel, the alpha being 128 + 127 = 255.
        var gray = new Pixel(127, 127, 127, 255);
        Assert.AreEqual(gray, harness.At(15, 15), "Outside the overlap.");
        Assert.AreEqual(gray, harness.At(35, 35), "Outside the overlap.");
        Assert.AreEqual(gray, harness.At(25, 25), "In the overlap: the layer is one unit, so the overlap is no darker.");
        Assert.AreEqual(s_white, harness.At(9, 9));
        Assert.AreEqual(s_white, harness.At(40, 40));
        AssertAtRest(harness);
    }

    [TestMethod]
    public void PerCommandAlpha_DarkensTheOverlap_UnlikeALayerOpacity()
    {
        using var harness = new Harness();
        DisplayListBuilder builder = NewPage();
        var half = new ColorF(0f, 0f, 0f, 128f / 255f);
        Fill(builder, Rectangle(10f, 10f, 30f, 30f), half);
        Fill(builder, Rectangle(20f, 20f, 40f, 40f), half);

        new ProbingExecutor().RenderToSurface(builder.Build(), harness.Context);

        // The first square gives 127; under the second, d = div255(127 × (255 − 128)) = div255(16,129) = 63.
        Assert.AreEqual(new Pixel(127, 127, 127, 255), harness.At(15, 15));
        Assert.AreEqual(new Pixel(63, 63, 63, 255), harness.At(25, 25));
    }

    [TestMethod]
    [DataRow(0f, (byte)0)]
    [DataRow(1f, (byte)255)]
    [DataRow(0.5f, (byte)128)]
    [DataRow(0.4f, (byte)102)]
    [DataRow(0.2f, (byte)51)]
    [DataRow(0.001f, (byte)0)]
    [DataRow(0.002f, (byte)1)]
    [DataRow(0.998f, (byte)254)]
    public void OpacityFactor_IsTheOpacityTimes255RoundedHalfUp(float opacity, byte expected)
    {
        Assert.AreEqual(expected, LayerStack.OpacityFactor(opacity));
    }

    [TestMethod]
    public void Opacity_ScalesEveryPremultipliedChannel()
    {
        using var harness = new Harness();
        DisplayListBuilder builder = NewPage();
        builder.PushLayer(new LayerParams(0.4f));
        Fill(builder, Rectangle(0f, 0f, 20f, 20f), s_black);
        builder.PopLayer();
        builder.PushLayer(new LayerParams(0.5f));
        Fill(builder, Rectangle(50f, 50f, 60f, 60f), s_redColor);
        builder.PopLayer();

        new ProbingExecutor().RenderToSurface(builder.Build(), harness.Context);

        // Factor 102: black over white gives div255(255 × 153) = 153. Factor 128, red (255, 0, 0, 255) → (128, 0, 0, 128):
        // R = 128 + div255(255 × 127) = 255, G = B = div255(255 × 127) = 127.
        Assert.AreEqual(new Pixel(153, 153, 153, 255), harness.At(5, 5));
        Assert.AreEqual(new Pixel(255, 127, 127, 255), harness.At(55, 55));
    }

    [TestMethod]
    public void OpacityZero_ChangesNothing_AndOpacityOneEqualsDrawingDirectly()
    {
        using var zero = new Harness();
        DisplayListBuilder transparent = NewPage();
        transparent.PushLayer(new LayerParams(0f));
        Fill(transparent, Rectangle(10f, 10f, 30f, 30f), s_black);
        transparent.PopLayer();
        new ProbingExecutor().RenderToSurface(transparent.Build(), zero.Context);
        Assert.AreEqual(s_white, zero.At(15, 15));
        AssertAtRest(zero);

        using var layered = new Harness();
        using var direct = new Harness();
        DisplayListBuilder inside = NewPage();
        inside.PushLayer(new LayerParams(1f, isolated: true));
        Fill(inside, Rectangle(10.25f, 10.5f, 30.75f, 30f), s_redColor);
        inside.PopLayer();
        DisplayListBuilder outside = NewPage();
        Fill(outside, Rectangle(10.25f, 10.5f, 30.75f, 30f), s_redColor);
        new ProbingExecutor().RenderToSurface(inside.Build(), layered.Context);
        new ProbingExecutor().RenderToSurface(outside.Build(), direct.Context);
        CollectionAssert.AreEqual(direct.Snapshot(), layered.Snapshot(), "An opaque isolated layer of opacity 1 draws what direct drawing draws.");
    }

    [TestMethod]
    public void TheSurface_IsTheSameForEverySimdWidth()
    {
        byte[]? reference = null;
        foreach (int? width in new int?[] { 0, 128, null })
        {
            using var harness = new Harness(forcedWidth: width);
            DisplayListBuilder builder = NewPage();
            builder.PushLayer(new LayerParams(0.37f, clipPathId: builder.AddPath(Circle(50f, 50f, 30f))));
            Fill(builder, Rectangle(10.3f, 10.6f, 80f, 70.2f), s_redColor);
            Fill(builder, Rectangle(30f, 30f, 95.5f, 95.25f), new ColorF(0f, 0f, 1f, 0.6f));
            builder.PopLayer();

            new ProbingExecutor().RenderToSurface(builder.Build(), harness.Context);

            byte[] pixels = harness.Snapshot();
            reference ??= pixels;
            CollectionAssert.AreEqual(reference, pixels, $"Forced width {width}.");
            Assert.AreNotEqual(s_white, harness.At(50, 50), "The layer drew something.");
        }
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

    // ------------------------------------------------------------------ device space of a layer

    [TestMethod]
    public void ALayer_DrawsInItsOwnDeviceSpace_AtItsOffset()
    {
        using var harness = new Harness();
        DisplayListBuilder builder = NewPage();
        builder.PushLayer(new LayerParams(1f, isolated: true, bounds: new RectangleF(50f, 50f, 30f, 30f)));
        Fill(builder, Rectangle(60f, 60f, 70f, 70f), s_redColor);
        builder.PopLayer();
        var executor = new ProbingExecutor();

        executor.RenderToSurface(builder.Build(), harness.Context);

        Probe probe = executor.Probes.Single();
        Assert.AreEqual(30, probe.SurfaceWidth);
        Assert.AreEqual(30, probe.SurfaceHeight);
        Assert.AreEqual(new Vector2(-50f, -50f), probe.Transform.Translation, "Page pixel (50, 50) is pixel (0, 0) of the layer.");
        Assert.AreEqual(new RectClip(0, 0, 30, 30), probe.ClipBox);
        Assert.AreEqual(0, probe.ClipDepth);
        Assert.AreEqual(2, probe.Outstanding, "The page and the layer are rented.");
        Assert.AreEqual(s_red, harness.At(60, 60));
        Assert.AreEqual(s_red, harness.At(69, 69));
        Assert.AreEqual(s_white, harness.At(59, 59));
        Assert.AreEqual(s_white, harness.At(70, 70));
        AssertAtRest(harness);
    }

    [TestMethod]
    public void NestedLayers_AreEachPlacedInTheDeviceSpaceOfTheirParent()
    {
        using var harness = new Harness();
        DisplayListBuilder builder = NewPage();
        builder.PushLayer(new LayerParams(1f, isolated: true, bounds: new RectangleF(50f, 50f, 30f, 30f)));
        Fill(builder, Rectangle(60f, 60f, 70f, 70f), s_redColor);
        builder.PushLayer(new LayerParams(1f, isolated: true, bounds: new RectangleF(60f, 60f, 10f, 10f)));
        Fill(builder, Rectangle(55f, 55f, 65f, 65f), s_blueColor);
        builder.PopLayer();
        builder.PopLayer();
        var executor = new ProbingExecutor();

        executor.RenderToSurface(builder.Build(), harness.Context);

        Assert.AreEqual(s_blue, harness.At(62, 62), "Inside the inner layer.");
        Assert.AreEqual(s_blue, harness.At(64, 64));
        Assert.AreEqual(s_red, harness.At(66, 62), "The outer square outside the blue one.");
        Assert.AreEqual(s_red, harness.At(62, 66));
        Assert.AreEqual(s_white, harness.At(57, 57), "The blue square is cut to the inner layer's bounds.");
        Assert.AreEqual(s_white, harness.At(59, 62));
        Assert.AreEqual(10, executor.Probes[1].SurfaceWidth);
        Assert.AreEqual(new Vector2(-60f, -60f), executor.Probes[1].Transform.Translation, "The inner layer's pixel (0, 0) is page pixel (60, 60).");
        AssertAtRest(harness);
    }

    [TestMethod]
    public void ATransformAroundALayer_PlacesItsBoundsAndItsContent()
    {
        using var harness = new Harness();
        DisplayListBuilder builder = NewPage();
        builder.PushTransform(new Matrix3x2(2f, 0f, 0f, 2f, 10f, 10f));
        builder.PushLayer(new LayerParams(1f, isolated: true, bounds: new RectangleF(5f, 5f, 10f, 10f)));
        Fill(builder, Rectangle(0f, 0f, 100f, 100f), s_redColor);
        builder.PopLayer();
        builder.PopTransform();
        var executor = new ProbingExecutor();

        executor.RenderToSurface(builder.Build(), harness.Context);

        // The hint (5, 5, 10, 10) maps to device (20, 20) to (40, 40).
        Assert.AreEqual(20, executor.Probes.Single().SurfaceWidth);
        Assert.AreEqual(s_red, harness.At(20, 20));
        Assert.AreEqual(s_red, harness.At(39, 39));
        Assert.AreEqual(s_white, harness.At(19, 19));
        Assert.AreEqual(s_white, harness.At(40, 40));
    }

    [TestMethod]
    public void AClipInsideALayer_IsInThePageSpaceOfItsCommand()
    {
        using var harness = new Harness();
        DisplayListBuilder builder = NewPage();
        builder.PushLayer(new LayerParams(1f, isolated: true, bounds: new RectangleF(40f, 40f, 40f, 40f)));
        builder.PushClip(builder.AddPath(Rectangle(50f, 50f, 60f, 60f)));
        Fill(builder, Rectangle(0f, 0f, 100f, 100f), s_redColor);
        builder.PopClip();
        builder.PopLayer();
        var executor = new ProbingExecutor();

        executor.RenderToSurface(builder.Build(), harness.Context);

        Assert.AreEqual(new RectClip(10, 10, 20, 20), executor.Probes.Single().ClipBox, "In the pixels of the layer surface.");
        Assert.AreEqual(s_red, harness.At(50, 50));
        Assert.AreEqual(s_red, harness.At(59, 59));
        Assert.AreEqual(s_white, harness.At(49, 49));
        Assert.AreEqual(s_white, harness.At(60, 60));
        AssertAtRest(harness);
    }

    // ------------------------------------------------------------------ clips

    [TestMethod]
    public void AClipAroundTheLayer_CutsTheCompositeNotTheContent()
    {
        using var harness = new Harness();
        DisplayListBuilder builder = NewPage();
        builder.PushClip(builder.AddPath(Rectangle(30f, 30f, 70f, 70f)));
        builder.PushLayer(new LayerParams(1f, isolated: true));
        Fill(builder, Rectangle(0f, 0f, 100f, 100f), s_redColor);
        builder.PopLayer();
        builder.PopClip();
        var executor = new ProbingExecutor();

        executor.RenderToSurface(builder.Build(), harness.Context);

        Probe probe = executor.Probes.Single();
        Assert.AreEqual(40, probe.SurfaceWidth, "The layer is sized to the clip.");
        Assert.AreEqual(0, probe.ClipDepth, "The clip around the layer is not open inside it.");
        Assert.AreEqual(s_red, harness.At(30, 30));
        Assert.AreEqual(s_red, harness.At(69, 69));
        Assert.AreEqual(s_white, harness.At(29, 50));
        Assert.AreEqual(s_white, harness.At(70, 50));
        AssertAtRest(harness);
    }

    [TestMethod]
    public void TheClipOfTheLayer_AppliesAtCompositeTime_WithItsCoverage()
    {
        using var harness = new Harness();
        DisplayListBuilder builder = NewPage();

        // A clip whose left edge is half a pixel inside column 10: coverage 128 there, 255 inside, 0 outside.
        PathId clip = builder.AddPath(Rectangle(10.5f, 10f, 20f, 20f));
        builder.PushLayer(new LayerParams(1f, isolated: true, clipPathId: clip));
        Fill(builder, Rectangle(0f, 0f, 100f, 100f), s_redColor);
        builder.PopLayer();
        var executor = new ProbingExecutor();

        executor.RenderToSurface(builder.Build(), harness.Context);

        Probe probe = executor.Probes.Single();
        Assert.AreEqual(10, probe.SurfaceWidth, "The layer covers the clip's bounds, rounded outward.");
        Assert.AreEqual(0, probe.ClipDepth, "The clip applies around the layer, not inside it.");

        // Coverage 128: s = (128, 0, 0, 128); R = 128 + div255(255 × 127) = 255, G = B = 127.
        Assert.AreEqual(new Pixel(255, 127, 127, 255), harness.At(10, 15));
        Assert.AreEqual(s_red, harness.At(11, 15));
        Assert.AreEqual(s_red, harness.At(19, 19));
        Assert.AreEqual(s_white, harness.At(9, 15));
        Assert.AreEqual(s_white, harness.At(20, 15));
        Assert.AreEqual(s_white, harness.At(15, 9));
        Assert.AreEqual(s_white, harness.At(15, 20));
        AssertAtRest(harness);
    }

    [TestMethod]
    public void TheClipOfTheLayer_AndOpacity_ApplyOneAfterTheOther()
    {
        using var harness = new Harness();
        DisplayListBuilder builder = NewPage();
        PathId clip = builder.AddPath(Rectangle(10.5f, 10f, 20f, 20f));
        builder.PushLayer(new LayerParams(0.5f, clipPathId: clip));
        Fill(builder, Rectangle(0f, 0f, 100f, 100f), s_black);
        builder.PopLayer();

        new ProbingExecutor().RenderToSurface(builder.Build(), harness.Context);

        // Opacity first: (0, 0, 0, 255) → (0, 0, 0, 128). Then coverage 128: (0, 0, 0, div255(128 × 128)) = (0, 0, 0, 64).
        // d = div255(255 × (255 − 64)) = div255(48,705) = 191 on the colour channels; the alpha is 64 + 191 = 255.
        Assert.AreEqual(new Pixel(191, 191, 191, 255), harness.At(10, 15));
        Assert.AreEqual(new Pixel(127, 127, 127, 255), harness.At(15, 15));
    }

    [TestMethod]
    public void ALayerClipThatCannotBeFound_ExcludesTheLayer()
    {
        using var harness = new Harness();
        DisplayListBuilder builder = NewPage();
        builder.PushLayer(new LayerParams(1f, clipPathId: builder.AddPath(Rectangle(500f, 500f, 600f, 600f))));
        Fill(builder, Rectangle(0f, 0f, 100f, 100f), s_redColor);
        builder.PopLayer();
        var executor = new ProbingExecutor();

        executor.RenderToSurface(builder.Build(), harness.Context);

        Assert.AreEqual(0, executor.Probes.Count, "A clip outside the page leaves the layer no pixel, so its content is skipped.");
        Assert.AreEqual(1L, harness.Context.Layers.SkippedLayers);
        Assert.AreEqual(s_white, harness.At(50, 50));
        AssertAtRest(harness);
    }

    // ------------------------------------------------------------------ empty layers

    [TestMethod]
    public void ALayerWithEmptyBounds_SkipsItsCommands_AndKeepsTheScopesBalanced()
    {
        using var harness = new Harness();
        DisplayListBuilder builder = NewPage();
        builder.PushLayer(new LayerParams(1f, bounds: new RectangleF(200f, 200f, 10f, 10f)));
        builder.PushTransform(Matrix3x2.CreateTranslation(3f, 3f));
        builder.PushClip(builder.AddPath(Rectangle(0f, 0f, 50f, 50f)));
        Fill(builder, Rectangle(0f, 0f, 100f, 100f), s_redColor);
        builder.PushLayer(LayerParams.Default);
        Fill(builder, Rectangle(0f, 0f, 100f, 100f), s_redColor);
        builder.PopLayer();
        builder.PopClip();
        builder.PopTransform();
        builder.PopLayer();
        Fill(builder, Rectangle(10f, 10f, 20f, 20f), s_blueColor);
        var executor = new ProbingExecutor();

        executor.RenderToSurface(builder.Build(), harness.Context);

        Assert.AreEqual(1, executor.Probes.Count, "Only the fill after the layer runs.");
        Assert.AreEqual(2L, harness.Context.Layers.SkippedLayers, "The layer and the layer inside it.");
        Assert.AreEqual(0L, harness.Context.Layers.CompositedLayers);
        Assert.AreEqual(s_blue, harness.At(15, 15));
        Assert.AreEqual(s_white, harness.At(60, 60));
        Assert.AreEqual(s_white, harness.At(5, 5));
        AssertAtRest(harness);
    }

    [TestMethod]
    public void ALayerOutsideTheClip_IsSkipped()
    {
        using var harness = new Harness();
        DisplayListBuilder builder = NewPage();
        builder.PushClip(builder.AddPath(Rectangle(0f, 0f, 20f, 20f)));
        builder.PushLayer(new LayerParams(1f, bounds: new RectangleF(50f, 50f, 10f, 10f)));
        Fill(builder, Rectangle(0f, 0f, 100f, 100f), s_redColor);
        builder.PopLayer();
        Fill(builder, Rectangle(0f, 0f, 5f, 5f), s_blueColor);
        builder.PopClip();
        var executor = new ProbingExecutor();

        executor.RenderToSurface(builder.Build(), harness.Context);

        Assert.AreEqual(1, executor.Probes.Count);
        Assert.AreEqual(1L, harness.Context.Layers.SkippedLayers);
        Assert.AreEqual(s_blue, harness.At(2, 2));
        Assert.AreEqual(s_white, harness.At(55, 55));
        AssertAtRest(harness);
    }

    // ------------------------------------------------------------------ flattened layers

    [TestMethod]
    public void ALayerBeyondTheDepthLimit_DrawsIntoItsParentWithItsOpacityFolded()
    {
        using var harness = new Harness(RasterLimits.Default with { MaxRasterLayerDepth = 1 });
        DisplayListBuilder builder = NewPage();
        builder.PushLayer(new LayerParams(1f));
        builder.PushLayer(new LayerParams(0.5f));
        Fill(builder, Rectangle(10f, 10f, 20f, 20f), s_redColor);
        builder.PopLayer();
        Fill(builder, Rectangle(40f, 40f, 50f, 50f), s_redColor);
        builder.PopLayer();
        var executor = new ProbingExecutor();

        executor.RenderToSurface(builder.Build(), harness.Context);

        Assert.AreEqual((byte)128, executor.Probes[0].DirectOpacity, "Inside the flattened layer the handlers multiply the factor 128.");
        Assert.AreEqual((byte)255, executor.Probes[1].DirectOpacity, "After it, the factor is gone.");
        Assert.AreEqual(1L, harness.Context.Layers.FlattenedLayers);
        Assert.AreEqual(1, harness.Ps2502.Count());
        Assert.AreEqual(s_red, harness.At(45, 45));
        AssertAtRest(harness);
    }

    [TestMethod]
    public void ApplyDirectOpacity_MultipliesEveryChannelOfAColour()
    {
        var stack = new LayerStack();
        var color = SpanSource.Solid(100, 50, 0, 200);
        SpanSource unchanged = stack.ApplyDirectOpacity(in color, SimdKernelSet.Scalar);
        Assert.AreEqual(color.Red, unchanged.Red, "Nothing is flattened: the source is unchanged.");
        Assert.AreEqual(color.Alpha, unchanged.Alpha);

        using var harness = new Harness(RasterLimits.Default with { MaxRasterLayerDepth = 0 });
        DisplayListBuilder builder = NewPage();
        builder.PushLayer(new LayerParams(0.5f));
        builder.PopLayer();
        var executor = new FactorExecutor();

        executor.RenderToSurface(builder.Build(), harness.Context);

        // Factor 128: div255(100 × 128) = 50, div255(50 × 128) = 25, 0, div255(200 × 128) = 100.
        SpanSource scaled = executor.Scaled;
        Assert.AreEqual(50, scaled.Red);
        Assert.AreEqual(25, scaled.Green);
        Assert.AreEqual(0, scaled.Blue);
        Assert.AreEqual(100, scaled.Alpha);
        Assert.AreEqual((byte)255, harness.Context.Layers.DirectOpacity);
    }

    private sealed class FactorExecutor : CommandExecutor
    {
        internal SpanSource Scaled { get; private set; }

        internal override void PushLayer(RenderContext context, PushLayerView command)
        {
            base.PushLayer(context, command);
            var color = SpanSource.Solid(100, 50, 0, 200);
            Scaled = context.Layers.ApplyDirectOpacity(in color, SimdKernelSet.Scalar);
        }
    }
    // ------------------------------------------------------------------ the pool

    [TestMethod]
    public void ThePool_IsBalanced_AfterNestedLayers()
    {
        using var harness = new Harness();
        DisplayListBuilder builder = NewPage();
        builder.PushLayer(new LayerParams(0.9f));
        Fill(builder, Rectangle(0f, 0f, 90f, 90f), s_redColor);
        builder.PushLayer(new LayerParams(0.8f));
        Fill(builder, Rectangle(10f, 10f, 80f, 80f), s_blueColor);
        builder.PushLayer(new LayerParams(0.7f, bounds: new RectangleF(20f, 20f, 30f, 30f)));
        Fill(builder, Rectangle(20f, 20f, 50f, 50f), s_black);
        builder.PopLayer();
        builder.PopLayer();
        builder.PopLayer();
        var executor = new ProbingExecutor();

        executor.RenderToSurface(builder.Build(), harness.Context);

        CollectionAssert.AreEqual(s_outstanding, executor.Probes.Select(static p => p.Outstanding).ToArray(), "One more surface per open layer.");
        Assert.AreEqual(3L, harness.Context.Layers.CompositedLayers);
        Assert.AreEqual(harness.Pool.RentedCount - 1, harness.Pool.ReturnedCount, "Every rented surface but the page came back.");
        AssertAtRest(harness);
    }

    [TestMethod]
    public void ThePool_IsBalanced_WhenTheRenderIsCancelledInsideNestedLayers()
    {
        using var cancel = new CancellationTokenSource();
        using var harness = new Harness(cancellation: cancel.Token);
        DisplayListBuilder builder = NewPage();
        builder.PushLayer(new LayerParams(0.9f));
        builder.PushLayer(new LayerParams(0.8f));
        Fill(builder, Rectangle(10f, 10f, 80f, 80f), s_blueColor);
        builder.PopLayer();
        builder.PopLayer();
        var executor = new ProbingExecutor { OnFill = _ => cancel.Cancel() };

        Assert.ThrowsExactly<OperationCanceledException>(() => executor.RenderToSurface(builder.Build(), harness.Context));

        AssertAtRest(harness);
    }

    [TestMethod]
    public void TheClipFrame_HidesTheClipsAroundALayerUntilItEnds()
    {
        using var harness = new Harness();
        ClipStack clips = harness.Context.Clips;
        RectClip page = clips.Box;

        ClipFrame frame = clips.EnterLayer(new RectClip(0, 0, 10, 10));

        Assert.AreEqual(new RectClip(0, 0, 10, 10), clips.Box);
        Assert.AreEqual(0, clips.Depth);
        clips.Pop();
        Assert.AreEqual(0, clips.Depth, "Nothing outside the layer can be closed from inside it.");
        clips.ExitLayer(frame);
        Assert.AreEqual(page, clips.Box);
    }
}
