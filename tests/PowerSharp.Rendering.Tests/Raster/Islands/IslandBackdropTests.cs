// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Backends;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Layers;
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
using PowerSharp.Rendering.Raster.Islands;
using PowerSharp.Rendering.Raster.Surfaces;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Rendering.Tests.Raster.Islands;

/// <summary>
/// The backdrop of a raster island (T25.06.03, FR-RAS-261, FR-DLS-076, spec 25 section 4.11, spec 03 section 5.2). The expected pixels
/// are those of a full-page render at the same resolution, cropped to the grid cells of the island; the commands that the island
/// executes are counted by an executor that records the index of every fill it draws.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-RAS-261")]
[Requirement("FR-DLS-076")]
public sealed class IslandBackdropTests
{
    private static readonly ColorF s_green = new(0f, 1f, 0f, 1f);
    private static readonly ColorF s_yellow = new(1f, 1f, 0f, 1f);
    private static readonly ColorF s_red = new(1f, 0f, 0f, 1f);

    // Runs the real handlers and records the index of the command of every fill.
    private sealed class RecordingExecutor : CommandExecutor
    {
        internal List<int> Fills { get; } = [];

        internal override void FillPath(RenderContext context, FillPathView command)
        {
            Fills.Add(context.CommandIndex);
            base.FillPath(context, command);
        }
    }

    private sealed class Rig : IDisposable
    {
        private readonly ResourceBudget _budget;

        internal Rig()
        {
            _budget = new ResourceBudget(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()), CancellationToken.None);
            Options = new RasterBackendOptions { Budget = _budget };
            Executor = new RecordingExecutor();
            Renderer = new RasterIslandRenderer(Options, RasterSimd.Select(Options.ForcedSimdWidth), glyphMasks: null, Executor);
        }

        internal RasterBackendOptions Options { get; }

        internal RecordingExecutor Executor { get; }

        internal RasterIslandRenderer Renderer { get; }

        internal RasterIsland Render(IslandRequest request)
        {
            return Renderer.Render(request, CancellationToken.None);
        }

        public void Dispose()
        {
            _budget.Dispose();
        }
    }

    // ------------------------------------------------------------------ helpers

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

    private static void Fill(DisplayListBuilder builder, float left, float top, float right, float bottom, ColorF color)
    {
        builder.FillPath(builder.AddPath(Rectangle(left, top, right, bottom)), builder.AddPaint(new SolidPaint(color)));
    }

    private static void FillGradient(DisplayListBuilder builder, float left, float top, float right, float bottom)
    {
        var stops = GradientStops.Create(
        [
            new GradientStop(0f, new ColorF(1f, 0f, 0f, 1f)),
            new GradientStop(0.4f, new ColorF(0.2f, 0.8f, 0.1f, 1f)),
            new GradientStop(1f, new ColorF(0f, 0.1f, 1f, 1f)),
        ]);
        var paint = new LinearGradientPaint(new PointF(left, top), new PointF(right, bottom), stops);
        builder.FillPath(builder.AddPath(Rectangle(left, top, right, bottom)), builder.AddPaint(paint));
    }

    // A Multiply layer of an opaque colour over what is drawn before it.
    private static void MultiplyLayer(DisplayListBuilder builder, float left, float top, float right, float bottom, ColorF color, bool withBounds = true)
    {
        RectangleF? bounds = withBounds ? new RectangleF(left, top, right - left, bottom - top) : null;
        builder.PushLayer(new LayerParams(1f, BlendMode.Multiply, isolated: true, bounds: bounds));
        Fill(builder, left, top, right, bottom, color);
        builder.PopLayer();
    }

    private static List<int> Indices(DisplayList page, Opcode opcode)
    {
        var indices = new List<int>();
        ReadOnlySpan<Command> commands = page.Commands;
        for (int i = 0; i < commands.Length; i++)
        {
            if (commands[i].Opcode == opcode)
            {
                indices.Add(i);
            }
        }

        return indices;
    }

    private static (int First, int Count) LayerRange(DisplayList page, int start = 0)
    {
        int first = Indices(page, Opcode.PushLayer).Find(i => i >= start);
        int depth = 0;
        ReadOnlySpan<Command> commands = page.Commands;
        for (int i = first; i < commands.Length; i++)
        {
            if (commands[i].Opcode == Opcode.PushLayer)
            {
                depth++;
            }
            else if (commands[i].Opcode == Opcode.PopLayer && --depth == 0)
            {
                return (first, i - first + 1);
            }
        }

        throw new InvalidOperationException("The layer is not closed.");
    }

    // A full-page render at the scale of a resolution, the way the page places its pixels; the page background is not drawn.
    private static (byte[] Bytes, int Width) RenderFullPage(DisplayList page, float dpi)
    {
        int width = (int)Math.Ceiling(page.PageSize.Width * (double)dpi / 72.0);
        int height = (int)Math.Ceiling(page.PageSize.Height * (double)dpi / 72.0);
        using var budget = new ResourceBudget(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()), CancellationToken.None);
        using var pool = new SurfacePool(budget);
        using Surface surface = pool.Rent(width, height);
        float scale = (float)(dpi / 72.0);
        var context = new RenderContext(pool, surface, budget, RasterLimits.Default, deviceTransform: Matrix3x2.CreateScale(scale));
        new CommandExecutor().RenderToSurface(page, context);
        byte[] bytes = new byte[width * height * 4];
        for (int y = 0; y < height; y++)
        {
            surface.GetRow(y).CopyTo(bytes.AsSpan(y * width * 4, width * 4));
        }

        return (bytes, width);
    }

    // The cells of the full-page render that an island covers, row by row.
    private static byte[] Crop((byte[] Bytes, int Width) full, IslandGrid grid)
    {
        byte[] bytes = new byte[grid.Width * grid.Height * 4];
        for (int y = 0; y < grid.Height; y++)
        {
            full.Bytes.AsSpan((int)(((((grid.Top + y) * full.Width) + grid.Left)) * 4), grid.Width * 4).CopyTo(bytes.AsSpan(y * grid.Width * 4));
        }

        return bytes;
    }

    private static byte[] Pixels(RasterIsland island)
    {
        int width = island.PixelSize.Width;
        int height = island.PixelSize.Height;
        byte[] bytes = new byte[width * height * 4];
        for (int y = 0; y < height; y++)
        {
            island.Image.Pixels.Slice(y * island.Image.Stride, width * 4).CopyTo(bytes.AsSpan(y * width * 4));
        }

        return bytes;
    }

    private static byte[] Pixel(RasterIsland island, int x, int y)
    {
        return island.Image.Pixels.Slice((y * island.Image.Stride) + (4 * x), 4).ToArray();
    }

    // ------------------------------------------------------------------ the backdrop under a blend-mode layer

    [TestMethod]
    [DataRow(72f)]
    [DataRow(150f)]
    [DataRow(300f)]
    public void MultiplyLayerOverAGradient_IslandWithBackdrop_EqualsTheFullPageRenderCroppedToTheBounds(float dpi)
    {
        var builder = new DisplayListBuilder(new SizeF(120f, 90f));
        FillGradient(builder, 0, 0, 120, 90);
        Fill(builder, 10, 60, 50, 85, s_green);
        MultiplyLayer(builder, 30, 20, 80, 60, new ColorF(0.5f, 0.8f, 1f, 1f));
        Fill(builder, 90, 10, 110, 30, s_red);
        DisplayList page = builder.Build();
        (int first, int count) = LayerRange(page);
        var bounds = new RectangleF(25.3f, 15.7f, 60.2f, 50.9f);
        (byte[] Bytes, int Width) full = RenderFullPage(page, dpi);

        using var rig = new Rig();
        using RasterIsland island = rig.Render(IslandRequest.ForCommandRange(page, first, count, bounds, dpi, IslandBackground.Backdrop));

        var grid = IslandGrid.Snap(bounds, dpi);
        Assert.AreEqual(new Size2I(grid.Width, grid.Height), island.PixelSize);
        CollectionAssert.AreEqual(Crop(full, grid), Pixels(island), $"The island with its backdrop at {dpi} dpi.");
    }

    [TestMethod]
    public void MultiplyLayer_IsBlendedWithTheBackdropAndNotWithTransparency()
    {
        var builder = new DisplayListBuilder(new SizeF(100f, 80f));
        Fill(builder, 0, 0, 100, 80, new ColorF(0.8f, 0.6f, 0.4f, 1f));
        MultiplyLayer(builder, 30, 20, 70, 50, new ColorF(0.2f, 0.8f, 1f, 1f));
        DisplayList page = builder.Build();
        (int first, int count) = LayerRange(page);
        var bounds = new RectangleF(20f, 10f, 60f, 50f);

        using var rig = new Rig();
        using RasterIsland withBackdrop = rig.Render(IslandRequest.ForCommandRange(page, first, count, bounds, 72f, IslandBackground.Backdrop));
        using RasterIsland without = rig.Render(IslandRequest.ForCommandRange(page, first, count, bounds, 72f, IslandBackground.Transparent));

        // Island pixel (20, 15) is page pixel (40, 25): inside the layer. Multiply: 0.8 × 0.2 = 0.16 → 40.8, 0.6 × 0.8 = 0.48 → 122.4, 0.4 × 1 = 0.4 → 102.
        byte[] inside = Pixel(withBackdrop, 20, 15);
        Assert.AreEqual(40.8, inside[0], 1.0);
        Assert.AreEqual(122.4, inside[1], 1.0);
        Assert.AreEqual(102.0, inside[2], 1.0);
        Assert.AreEqual(255, inside[3]);

        // The backdrop is in the island where the layer is not: page pixel (25, 12) holds the page fill 204, 153, 102.
        byte[] outside = Pixel(withBackdrop, 5, 2);
        Assert.AreEqual(204.0, outside[0], 1.0);
        Assert.AreEqual(153.0, outside[1], 1.0);
        Assert.AreEqual(102.0, outside[2], 1.0);
        Assert.AreEqual(255, outside[3]);

        // Without the backdrop, Multiply over nothing is the colour of the layer, and the island is transparent around it.
        CollectionAssert.AreEqual(new byte[] { 51, 204, 255, 255 }, Pixel(without, 20, 15));
        CollectionAssert.AreEqual(new byte[] { 0, 0, 0, 0 }, Pixel(without, 5, 2));
    }

    [TestMethod]
    public void IslandWithoutBackdrop_IsTransparentOutsideTheLayerContent_AndEqualsTheLayerAloneOfTheFullPage()
    {
        var around = new DisplayListBuilder(new SizeF(120f, 90f));
        FillGradient(around, 0, 0, 120, 90);
        MultiplyLayer(around, 30, 20, 80, 60, new ColorF(0.5f, 0.8f, 1f, 1f));
        DisplayList withContent = around.Build();

        var alone = new DisplayListBuilder(new SizeF(120f, 90f));
        MultiplyLayer(alone, 30, 20, 80, 60, new ColorF(0.5f, 0.8f, 1f, 1f));
        DisplayList layerOnly = alone.Build();
        (int first, int count) = LayerRange(withContent);
        var bounds = new RectangleF(20f, 10f, 70f, 60f);
        (byte[] Bytes, int Width) full = RenderFullPage(layerOnly, 150f);

        using var rig = new Rig();
        using RasterIsland island = rig.Render(IslandRequest.ForCommandRange(withContent, first, count, bounds, 150f, IslandBackground.Transparent));

        CollectionAssert.AreEqual(Crop(full, IslandGrid.Snap(bounds, 150f)), Pixels(island));
        CollectionAssert.AreEqual(new byte[] { 0, 0, 0, 0 }, Pixel(island, 2, 2));
    }

    // ------------------------------------------------------------------ what is executed

    [TestMethod]
    public void CommandsOutsideTheBounds_AreNotExecuted()
    {
        var builder = new DisplayListBuilder(new SizeF(160f, 90f));
        Fill(builder, 0, 0, 20, 20, s_red);
        PathId farClip = builder.AddPath(Rectangle(120, 0, 160, 30));
        builder.PushClip(farClip);
        Fill(builder, 120, 0, 150, 25, s_yellow);
        Fill(builder, 130, 5, 140, 15, s_green);
        builder.PopClip();
        Fill(builder, 40, 30, 70, 60, s_green);
        MultiplyLayer(builder, 30, 20, 80, 60, new ColorF(0.5f, 0.8f, 1f, 1f));
        DisplayList page = builder.Build();
        Assert.IsTrue(page.HasCommandBounds, "The builder computes the bounds that the backdrop is selected by.");
        List<int> fills = Indices(page, Opcode.FillPath);
        Assert.HasCount(5, fills);
        (int first, int count) = LayerRange(page);
        var bounds = new RectangleF(30f, 20f, 50f, 40f);

        using var rig = new Rig();
        using RasterIsland island = rig.Render(IslandRequest.ForCommandRange(page, first, count, bounds, 72f, IslandBackground.Backdrop));

        // The red fill and the whole far clip scope (two fills) are out of reach; the green fill under the layer and the layer's fill are drawn.
        CollectionAssert.AreEqual(new[] { fills[3], fills[4] }, rig.Executor.Fills);
    }

    [TestMethod]
    public void IslandWithoutBackdrop_ExecutesOnlyTheCommandsOfTheLayer()
    {
        var builder = new DisplayListBuilder(new SizeF(160f, 90f));
        Fill(builder, 40, 30, 70, 60, s_green);
        MultiplyLayer(builder, 30, 20, 80, 60, new ColorF(0.5f, 0.8f, 1f, 1f));
        DisplayList page = builder.Build();
        List<int> fills = Indices(page, Opcode.FillPath);
        (int first, int count) = LayerRange(page);

        using var rig = new Rig();
        using RasterIsland island = rig.Render(IslandRequest.ForCommandRange(page, first, count, new RectangleF(30f, 20f, 50f, 40f), 72f, IslandBackground.Transparent));

        CollectionAssert.AreEqual(new[] { fills[1] }, rig.Executor.Fills);
    }

    [TestMethod]
    public void BackdropUnder_AnOpenClip_IsClippedAndWhatLiesBeforeTheClipIsNot()
    {
        var builder = new DisplayListBuilder(new SizeF(120f, 90f));
        FillGradient(builder, 0, 0, 120, 90);
        builder.PushClip(builder.AddPath(Rectangle(40, 30, 90, 70)));
        Fill(builder, 0, 0, 120, 90, s_yellow);
        MultiplyLayer(builder, 50, 40, 80, 60, new ColorF(0.5f, 0.8f, 1f, 1f));
        builder.PopClip();
        DisplayList page = builder.Build();
        (int first, int count) = LayerRange(page);
        var bounds = new RectangleF(30f, 20f, 70f, 60f);
        (byte[] Bytes, int Width) full = RenderFullPage(page, 72f);

        using var rig = new Rig();
        using RasterIsland island = rig.Render(IslandRequest.ForCommandRange(page, first, count, bounds, 72f, IslandBackground.Backdrop));

        CollectionAssert.AreEqual(Crop(full, IslandGrid.Snap(bounds, 72f)), Pixels(island));

        // Page pixel (42, 32) is inside the clip and outside the layer: the yellow fill. Page pixel (32, 22) is outside the clip: the
        // gradient under it, which the clip does not cut.
        CollectionAssert.AreEqual(new byte[] { 255, 255, 0, 255 }, Pixel(island, 12, 12));
        CollectionAssert.AreNotEqual(new byte[] { 255, 255, 0, 255 }, Pixel(island, 2, 2));
        Assert.AreEqual(255, Pixel(island, 2, 2)[3]);
    }

    [TestMethod]
    public void BackdropUnder_AnOpenTransform_DrawsWhereThePageDrawsIt()
    {
        var builder = new DisplayListBuilder(new SizeF(120f, 90f));
        FillGradient(builder, 0, 0, 120, 90);
        builder.PushTransform(Matrix3x2.CreateTranslation(10f, 5f));
        Fill(builder, 20, 15, 60, 45, s_green);
        MultiplyLayer(builder, 30, 25, 70, 50, new ColorF(0.5f, 0.8f, 1f, 1f), withBounds: false);
        builder.PopTransform();
        Fill(builder, 100, 70, 115, 85, s_red);
        DisplayList page = builder.Build();
        (int first, int count) = LayerRange(page);
        var bounds = new RectangleF(25f, 15f, 60f, 50f);
        (byte[] Bytes, int Width) full = RenderFullPage(page, 150f);

        using var rig = new Rig();
        using RasterIsland island = rig.Render(IslandRequest.ForCommandRange(page, first, count, bounds, 150f, IslandBackground.Backdrop));

        CollectionAssert.AreEqual(Crop(full, IslandGrid.Snap(bounds, 150f)), Pixels(island));
    }

    // ------------------------------------------------------------------ the page background

    [TestMethod]
    public void IslandWithBackdrop_StartsWithThePageBackground()
    {
        var withBackground = new DisplayListBuilder(new SizeF(100f, 80f), new PageInfo(PowerSharp.Graphics.PageKind.Slide, 0, "Slide 1"), new ColorF(0.8f, 0.2f, 0.2f, 1f));
        Fill(withBackground, 10, 10, 30, 30, s_green);
        MultiplyLayer(withBackground, 30, 20, 70, 50, new ColorF(0.5f, 0.5f, 1f, 1f));
        DisplayList page = withBackground.Build();

        // The same page with the background as the first fill: what a full-page render draws first.
        var explicitFill = new DisplayListBuilder(new SizeF(100f, 80f));
        Fill(explicitFill, 0, 0, 100, 80, new ColorF(0.8f, 0.2f, 0.2f, 1f));
        Fill(explicitFill, 10, 10, 30, 30, s_green);
        MultiplyLayer(explicitFill, 30, 20, 70, 50, new ColorF(0.5f, 0.5f, 1f, 1f));
        DisplayList reference = explicitFill.Build();
        (int first, int count) = LayerRange(page);
        var bounds = new RectangleF(20f, 10f, 60f, 50f);

        using var rig = new Rig();
        using RasterIsland island = rig.Render(IslandRequest.ForCommandRange(page, first, count, bounds, 72f, IslandBackground.Backdrop));

        CollectionAssert.AreEqual(Crop(RenderFullPage(reference, 72f), IslandGrid.Snap(bounds, 72f)), Pixels(island));
        CollectionAssert.AreEqual(new byte[] { 204, 51, 51, 255 }, Pixel(island, 55, 45), "The corner of the island holds only the background.");
    }

    [TestMethod]
    public void IslandWithBackdrop_OfTheFirstCommand_HoldsThePageBackgroundAndTheCommand()
    {
        var builder = new DisplayListBuilder(new SizeF(100f, 80f), new PageInfo(PowerSharp.Graphics.PageKind.Slide, 0, "Slide 1"), new ColorF(0.8f, 0.2f, 0.2f, 1f));
        Fill(builder, 10, 10, 30, 30, s_green);
        DisplayList page = builder.Build();

        using var rig = new Rig();
        using RasterIsland island = rig.Render(IslandRequest.ForCommandRange(page, 0, 1, new RectangleF(0f, 0f, 50f, 50f), 72f, IslandBackground.Backdrop));

        CollectionAssert.AreEqual(new byte[] { 0, 255, 0, 255 }, Pixel(island, 20, 20));
        CollectionAssert.AreEqual(new byte[] { 204, 51, 51, 255 }, Pixel(island, 40, 40));
    }

    [TestMethod]
    public void SubListWithBackdrop_HasThePageBackgroundAlone()
    {
        var builder = new DisplayListBuilder(new SizeF(100f, 80f), new PageInfo(PowerSharp.Graphics.PageKind.Slide, 0, "Slide 1"), new ColorF(0.8f, 0.2f, 0.2f, 1f));
        DisplayListBuilder sub = builder.BeginSubList();
        Fill(sub, 10, 10, 30, 30, s_green);
        SubListId subId = sub.EndSubList();
        Fill(builder, 0, 0, 100, 80, s_yellow);
        DisplayList page = builder.Build();

        using var rig = new Rig();
        using RasterIsland island = rig.Render(IslandRequest.ForSubList(page, subId, new RectangleF(0f, 0f, 50f, 50f), 72f, IslandBackground.Backdrop));

        CollectionAssert.AreEqual(new byte[] { 0, 255, 0, 255 }, Pixel(island, 20, 20));
        CollectionAssert.AreEqual(new byte[] { 204, 51, 51, 255 }, Pixel(island, 40, 40), "The page fill that follows the sub-list is not under it.");
    }

    // ------------------------------------------------------------------ the plan

    [TestMethod]
    public void Collect_ListsTheUnitsInReachAndEntersTheScopesThatAreOpenAtTheLayer()
    {
        var builder = new DisplayListBuilder(new SizeF(160f, 90f));
        Fill(builder, 40, 30, 60, 50, s_red);
        Fill(builder, 0, 0, 10, 10, s_red);
        builder.PushClip(builder.AddPath(Rectangle(20, 10, 120, 80)));
        Fill(builder, 50, 30, 70, 50, s_green);
        builder.PushLayer(new LayerParams(0.5f, isolated: true, bounds: new RectangleF(60, 30, 20, 20)));
        Fill(builder, 60, 30, 80, 50, s_yellow);
        builder.PopLayer();
        builder.PushLayer(new LayerParams(1f, isolated: true, bounds: new RectangleF(130, 60, 20, 20)));
        Fill(builder, 130, 60, 150, 80, s_yellow);
        builder.PopLayer();
        builder.PushTransform(Matrix3x2.CreateTranslation(1f, 1f));
        Fill(builder, 62, 40, 90, 49, s_green);
        MultiplyLayer(builder, 55, 35, 85, 55, s_yellow);
        builder.PopTransform();
        builder.PopClip();
        DisplayList page = builder.Build();
        Assert.IsTrue(page.HasCommandBounds);
        List<int> fills = Indices(page, Opcode.FillPath);
        List<int> pushes = Indices(page, Opcode.PushLayer);
        List<int> pops = Indices(page, Opcode.PopLayer);
        int clip = Indices(page, Opcode.PushClip)[0];
        int transform = Indices(page, Opcode.PushTransform)[0];
        int layer = pushes[2];
        int layerEnd = pops[2];
        var island = new RectangleF(50f, 25f, 40f, 35f);

        var backdrop = IslandBackdrop.Collect(page, layer, layerEnd + 1, island);

        // In drawing order: the first fill, the clip that stays open, the fill and the layer inside it that reach the island (the layer
        // far to the right does not, nor does the fill at the corner of the page), the transform that stays open and the fill in it,
        // then the commands of the island.
        (int, int)[] expected =
        [
            (fills[0], fills[0] + 1),
            (clip, clip + 1),
            (fills[2], fills[2] + 1),
            (pushes[0], pops[0] + 1),
            (transform, transform + 1),
            (fills[5], fills[5] + 1),
            (layer, layerEnd + 1),
        ];
        Assert.AreEqual(expected.Length - 1, backdrop.BackdropCount);
        CollectionAssert.AreEqual(expected, backdrop.Spans.ToArray());
    }

    [TestMethod]
    public void Collect_OfTheFirstCommand_HasOnlyTheCommandsOfTheIsland()
    {
        var builder = new DisplayListBuilder(new SizeF(100f, 80f));
        Fill(builder, 10, 10, 30, 30, s_green);
        DisplayList page = builder.Build();

        var backdrop = IslandBackdrop.Collect(page, 0, 1, new RectangleF(0f, 0f, 50f, 50f));

        Assert.AreEqual(0, backdrop.BackdropCount);
        CollectionAssert.AreEqual(new[] { (0, 1) }, backdrop.Spans.ToArray());
    }
}
