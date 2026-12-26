// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Backends;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Effects;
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
using PowerSharp.Rendering.Raster.Execution;
using PowerSharp.Rendering.Raster.Surfaces;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Rendering.Tests.Raster.Islands;

/// <summary>
/// Raster island rendering of a layer subtree, a page range, a sub-list and a whole page (T25.06.01, FR-RAS-260, FR-RAS-265, FR-DLS-074).
/// The expected pixels are worked out from the geometry of the test shapes at 72 dpi, where a point is a pixel; the 300-dpi checks compare
/// an island with the same region of a render of the page that holds only the layer, and the grid of a fractional rectangle is computed
/// here with float64 arithmetic.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-RAS-260")]
[Requirement("FR-RAS-265")]
[Requirement("FR-DLS-074")]
public sealed class RasterIslandRendererTests
{
    private static readonly ColorF s_red = new(1f, 0f, 0f, 1f);
    private static readonly ColorF s_green = new(0f, 1f, 0f, 1f);
    private static readonly ColorF s_blue = new(0f, 0f, 1f, 1f);

    private sealed class Rig : IDisposable
    {
        internal Rig(Func<RasterBackendOptions, RasterBackendOptions>? configure = null)
        {
            Sink = new CollectingDiagnosticsSink();
            Budget = new ResourceBudget(ResourceLimits.Server, new DiagnosticsReporter(Sink), CancellationToken.None);
            RasterBackendOptions options = new() { Budget = Budget };
            Backend = new ManagedRasterBackend(configure is null ? options : configure(options));
        }

        internal CollectingDiagnosticsSink Sink { get; }

        internal ResourceBudget Budget { get; }

        internal ManagedRasterBackend Backend { get; }

        internal RasterIsland Render(IslandRequest request, CancellationToken ct = default)
        {
            return ((IRasterIslandRenderer)Backend).Render(request, ct);
        }

        public void Dispose()
        {
            Budget.Dispose();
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

    private static Matrix3x2 Translation(float x, float y)
    {
        return Matrix3x2.CreateTranslation(x, y);
    }

    // The index of the command with the given opcode that comes first at or after a start.
    private static int Find(DisplayList page, PowerSharp.Graphics.Commands.Opcode opcode, int start = 0)
    {
        ReadOnlySpan<PowerSharp.Graphics.Commands.Command> commands = page.Commands;
        for (int i = start; i < commands.Length; i++)
        {
            if (commands[i].Opcode == opcode)
            {
                return i;
            }
        }

        throw new InvalidOperationException("The page has no such command.");
    }

    // The range of the layer that opens at the first PushLayer at or after a start, up to and including its PopLayer.
    private static (int First, int Count) LayerRange(DisplayList page, int start = 0)
    {
        int first = Find(page, PowerSharp.Graphics.Commands.Opcode.PushLayer, start);
        int depth = 0;
        ReadOnlySpan<PowerSharp.Graphics.Commands.Command> commands = page.Commands;
        for (int i = first; i < commands.Length; i++)
        {
            if (commands[i].Opcode == PowerSharp.Graphics.Commands.Opcode.PushLayer)
            {
                depth++;
            }
            else if (commands[i].Opcode == PowerSharp.Graphics.Commands.Opcode.PopLayer && --depth == 0)
            {
                return (first, i - first + 1);
            }
        }

        throw new InvalidOperationException("The layer is not closed.");
    }

    private static byte[] Pixel(RasterIsland island, int x, int y)
    {
        int stride = island.Image.Stride;
        return island.Image.Pixels.Slice((y * stride) + (4 * x), 4).ToArray();
    }

    private static void AssertPixel(RasterIsland island, int x, int y, byte red, byte green, byte blue, byte alpha, string? message = null)
    {
        CollectionAssert.AreEqual(new[] { red, green, blue, alpha }, Pixel(island, x, y), message ?? $"Pixel ({x}, {y}).");
    }

    // The opaque layer used by most tests: an isolated layer with a blue rectangle (30, 20)-(70, 50) and a hint that matches it.
    private static void OpaqueLayer(DisplayListBuilder builder, ColorF color)
    {
        builder.PushLayer(new LayerParams(1f, isolated: true, bounds: new RectangleF(30, 20, 40, 30)));
        Fill(builder, 30, 20, 70, 50, color);
        builder.PopLayer();
    }

    // A layer with a blurred, offset shadow around a rectangle, as an effect fallback has it.
    private static void ShadowedLayer(DisplayListBuilder builder, float left, float top, float width, float height)
    {
        builder.PushLayer(new LayerParams(
            1f,
            isolated: true,
            effects: EffectStack.Create(new OuterShadowEffect(new ColorF(0f, 0f, 0f, 0.6f), 4f, 6f, 1f)),
            bounds: new RectangleF(left, top, width, height)));
        Fill(builder, left, top, left + width, top + height, new ColorF(0.8f, 0.2f, 0.1f, 1f));
        builder.PopLayer();
    }

    // A layer with an effect whose blur at 300 dpi is wide enough for reduced samples, at a place that is on no even pixel.
    private static void WideBlur(DisplayListBuilder builder, string kind)
    {
        var bounds = new RectangleF(61.1f, 41.3f, 50f, 40f);
        var shade = new ColorF(0.1f, 0.3f, 0.9f, 0.8f);
        SoftMask? mask = null;
        Effect? effect = kind switch
        {
            "blur" => new BlurEffect(6f, growBounds: true),
            "soft edge" => new SoftEdgeEffect(9f),
            "glow" => new GlowEffect(shade, 14f),
            "inner shadow" => new InnerShadowEffect(shade, 6f, 3f, 0.7f),
            "outer shadow" => new OuterShadowEffect(shade, 6f, 3f, 0.7f),
            _ => null,
        };
        if (effect is null)
        {
            DisplayListBuilder list = builder.BeginSubList();
            list.PushLayer(new LayerParams(1f, isolated: true, effects: EffectStack.Create(new BlurEffect(6f, growBounds: true)), bounds: new RectangleF(70f, 50f, 30f, 20f)));
            Fill(list, 70f, 50f, 100f, 70f, shade);
            list.PopLayer();
            mask = SoftMask.CreateAlpha(list.EndSubList());
        }

        builder.PushLayer(new LayerParams(1f, isolated: true, mask: mask, effects: effect is null ? null : EffectStack.Create(effect), bounds: bounds));
        Fill(builder, 63.7f, 44.9f, 107.3f, 78.1f, new ColorF(0.8f, 0.2f, 0.1f, 1f));
        builder.PopLayer();
    }

    // Renders a page at the scale of a resolution into its own surface, the way a full-page render at that resolution places the pixels.
    private static byte[] RenderFullPage(DisplayList page, int width, int height, float dpi)
    {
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

        return bytes;
    }

    // ------------------------------------------------------------------ the layer subtree

    [TestMethod]
    public void Layer_InTheMiddleOfAPage_RendersOnlyThatLayer()
    {
        using var rig = new Rig();
        var builder = new DisplayListBuilder(new SizeF(100f, 80f));
        Fill(builder, 0, 0, 100, 80, s_red);
        OpaqueLayer(builder, s_blue);
        Fill(builder, 40, 30, 60, 40, s_green);
        DisplayList page = builder.Build();
        (int first, int count) = LayerRange(page);

        using RasterIsland island = rig.Render(IslandRequest.ForCommandRange(page, first, count, new RectangleF(20, 10, 60, 50), 72f));

        Assert.AreEqual(new Size2I(60, 50), island.PixelSize);
        Assert.AreEqual(new RectangleF(20, 10, 60, 50), island.Placement);
        for (int y = 0; y < 50; y++)
        {
            for (int x = 0; x < 60; x++)
            {
                // The layer covers page pixels 30..69 by 20..49, which are island pixels 10..49 by 10..39.
                bool inside = x is >= 10 and < 50 && y is >= 10 and < 40;
                byte[] expected = inside ? [0, 0, 255, 255] : [0, 0, 0, 0];
                CollectionAssert.AreEqual(expected, Pixel(island, x, y), $"Pixel ({x}, {y}): neither the red page fill nor the green fill after the layer is drawn.");
            }
        }
    }

    [TestMethod]
    public void Layer_WithAShadow_EqualsTheSameRegionOfA300DpiFullPageRenderOfAPageWithOnlyThatLayer()
    {
        // The page of the island has other content around the layer; the reference page has only the layer.
        var around = new DisplayListBuilder(new SizeF(200f, 150f));
        Fill(around, 0, 0, 200, 150, s_red);
        ShadowedLayer(around, 60f, 40f, 40f, 30f);
        Fill(around, 90, 60, 150, 120, s_green);
        DisplayList withContent = around.Build();

        var alone = new DisplayListBuilder(new SizeF(200f, 150f));
        ShadowedLayer(alone, 60f, 40f, 40f, 30f);
        DisplayList layerOnly = alone.Build();

        // The bounds hold the content with the blur (6 pt) and the offset (6 pt) with room to spare.
        var bounds = new RectangleF(45f, 25f, 85f, 70f);
        const float Dpi = 300f;
        byte[] reference = RenderFullPage(layerOnly, 834, 625, Dpi);

        using var rig = new Rig();
        foreach (DisplayList page in new[] { withContent, layerOnly })
        {
            (int first, int count) = LayerRange(page);
            using RasterIsland island = rig.Render(IslandRequest.ForCommandRange(page, first, count, bounds, Dpi));

            // The grid of the bounds at 300 dpi, in float64: x × 300 ÷ 72, rounded outward.
            int left = (int)Math.Floor(45.0 * 300.0 / 72.0);
            int top = (int)Math.Floor(25.0 * 300.0 / 72.0);
            int right = (int)Math.Ceiling(130.0 * 300.0 / 72.0);
            int bottom = (int)Math.Ceiling(95.0 * 300.0 / 72.0);
            Assert.AreEqual(new Size2I(right - left, bottom - top), island.PixelSize);

            bool anyShadow = false;
            for (int y = 0; y < island.PixelSize.Height; y++)
            {
                ReadOnlySpan<byte> row = island.Image.Pixels.Slice(y * island.Image.Stride, island.PixelSize.Width * 4);
                ReadOnlySpan<byte> expected = reference.AsSpan((((top + y) * 834) + left) * 4, island.PixelSize.Width * 4);
                CollectionAssert.AreEqual(expected.ToArray(), row.ToArray(), $"Row {y} of the island.");
                anyShadow |= row.IndexOfAnyExcept((byte)0) >= 0;
            }

            Assert.IsTrue(anyShadow, "The island must contain the layer.");
        }
    }

    [TestMethod]
    [Requirement("FR-RAS-261")]
    [DataRow("blur")]
    [DataRow("soft edge")]
    [DataRow("glow")]
    [DataRow("inner shadow")]
    [DataRow("outer shadow")]
    [DataRow("mask")]
    public void WideBlurs_InAnIsland_AreThoseOfThePage(string kind)
    {
        var builder = new DisplayListBuilder(new SizeF(200f, 150f));
        WideBlur(builder, kind);
        DisplayList page = builder.Build();
        byte[] reference = RenderFullPage(page, 834, 625, 300f);
        (int first, int count) = LayerRange(page);
        using var rig = new Rig();

        // Islands whose first pixels are on every kind of place in a group of four.
        for (int i = 0; i < 4; i++)
        {
            int left = 100 + i;
            int top = 47 + (3 * i);
            var bounds = RectangleF.FromEdges((left + 0.5f) * 0.24f, (top + 0.5f) * 0.24f, 175f, 125f);
            using RasterIsland island = rig.Render(IslandRequest.ForCommandRange(page, first, count, bounds, 300f));

            for (int y = 0; y < island.PixelSize.Height; y++)
            {
                ReadOnlySpan<byte> row = island.Image.Pixels.Slice(y * island.Image.Stride, island.PixelSize.Width * 4);
                ReadOnlySpan<byte> expected = reference.AsSpan((((top + y) * 834) + left) * 4, row.Length);
                Assert.IsTrue(expected.SequenceEqual(row), $"Row {y} of the island at ({left}, {top}).");
            }
        }
    }

    [TestMethod]
    public void Island_InsideTransformAndClip_DrawsUnderThemAsOnThePage()
    {
        using var rig = new Rig();
        var builder = new DisplayListBuilder(new SizeF(120f, 100f));
        PathId clip = builder.AddPath(Rectangle(0, 0, 40, 25));
        builder.PushTransform(Translation(20f, 10f));
        builder.PushClip(clip);
        builder.PushLayer(new LayerParams(1f, isolated: true, bounds: new RectangleF(10, 5, 60, 40)));
        Fill(builder, 10, 5, 70, 45, s_blue);
        builder.PopLayer();
        builder.PopClip();
        builder.PopTransform();
        DisplayList page = builder.Build();
        (int first, int count) = LayerRange(page);

        using RasterIsland island = rig.Render(IslandRequest.ForCommandRange(page, first, count, new RectangleF(10, 0, 80, 60), 72f));

        // The clip is the page rectangle (20, 10)-(60, 35); the fill is (30, 15)-(90, 55). Their intersection is (30, 15)-(60, 35),
        // which is island pixels 20..49 by 15..34.
        Assert.AreEqual(new Size2I(80, 60), island.PixelSize);
        for (int y = 0; y < 60; y++)
        {
            for (int x = 0; x < 80; x++)
            {
                bool inside = x is >= 20 and < 50 && y is >= 15 and < 35;
                byte[] expected = inside ? [0, 0, 255, 255] : [0, 0, 0, 0];
                CollectionAssert.AreEqual(expected, Pixel(island, x, y), $"Pixel ({x}, {y}).");
            }
        }
    }

    [TestMethod]
    public void Island_OfALayerInsideAnotherLayer_DoesNotApplyTheOpacityOfTheEnclosingLayer()
    {
        using var rig = new Rig();
        var builder = new DisplayListBuilder(new SizeF(100f, 80f));
        builder.PushLayer(new LayerParams(0.5f, isolated: true, bounds: new RectangleF(0, 0, 100, 80)));
        OpaqueLayer(builder, s_blue);
        builder.PopLayer();
        DisplayList page = builder.Build();
        (int first, int count) = LayerRange(page, Find(page, PowerSharp.Graphics.Commands.Opcode.PushLayer) + 1);

        using RasterIsland island = rig.Render(IslandRequest.ForCommandRange(page, first, count, new RectangleF(30, 20, 40, 30), 72f));

        AssertPixel(island, 20, 15, 0, 0, 255, 255, "The enclosing layer's 50 % opacity applies to the page, not to the island.");
    }

    [TestMethod]
    public void Island_OfALayerWithADrawList_DrawsTheSubList()
    {
        using var rig = new Rig();
        var builder = new DisplayListBuilder(new SizeF(100f, 80f));
        DisplayListBuilder sub = builder.BeginSubList();
        Fill(sub, 0, 0, 10, 10, s_green);
        SubListId subId = sub.EndSubList();
        builder.PushLayer(new LayerParams(1f, isolated: true, bounds: new RectangleF(40, 30, 10, 10)));
        builder.DrawList(subId, Translation(40f, 30f));
        builder.PopLayer();
        DisplayList page = builder.Build();
        (int first, int count) = LayerRange(page);

        using RasterIsland island = rig.Render(IslandRequest.ForCommandRange(page, first, count, new RectangleF(30, 20, 30, 30), 72f));

        AssertPixel(island, 10, 10, 0, 255, 0, 255);
        AssertPixel(island, 19, 19, 0, 255, 0, 255);
        AssertPixel(island, 20, 10, 0, 0, 0, 0);
        AssertPixel(island, 9, 10, 0, 0, 0, 0);
    }

    // ------------------------------------------------------------------ the other kinds of request

    [TestMethod]
    public void RangeOfASingleDrawingCommand_RendersThatCommandAlone()
    {
        using var rig = new Rig();
        var builder = new DisplayListBuilder(new SizeF(100f, 80f));
        Fill(builder, 0, 0, 100, 80, s_red);
        Fill(builder, 20, 20, 40, 40, s_green);
        DisplayList page = builder.Build();
        int second = Find(page, PowerSharp.Graphics.Commands.Opcode.FillPath, Find(page, PowerSharp.Graphics.Commands.Opcode.FillPath) + 1);

        using RasterIsland island = rig.Render(IslandRequest.ForCommandRange(page, second, 1, new RectangleF(10, 10, 40, 40), 72f));

        AssertPixel(island, 15, 15, 0, 255, 0, 255);
        AssertPixel(island, 5, 5, 0, 0, 0, 0, "The red page fill before the command is not part of the island.");
    }

    [TestMethod]
    public void WholePage_WithBackground_RendersTheBackgroundAndEveryCommand()
    {
        using var rig = new Rig();
        var builder = new DisplayListBuilder(new SizeF(100f, 80f), new PageInfo(PowerSharp.Graphics.PageKind.Slide, 0, "Slide 1"), s_red);
        Fill(builder, 10, 10, 50, 40, s_blue);
        OpaqueLayer(builder, s_green);
        DisplayList page = builder.Build();

        using RasterIsland island = rig.Render(IslandRequest.ForPage(page, new RectangleF(0, 0, 100, 80), 72f));

        Assert.AreEqual(new Size2I(100, 80), island.PixelSize);
        AssertPixel(island, 90, 70, 255, 0, 0, 255, "The page background.");
        AssertPixel(island, 12, 12, 0, 0, 255, 255, "A command before the layer.");
        AssertPixel(island, 55, 30, 0, 255, 0, 255, "The layer, over the background.");
    }

    [TestMethod]
    public void WholePage_WithATransparentBackgroundRequest_LeavesTheBackgroundOut()
    {
        using var rig = new Rig();
        var builder = new DisplayListBuilder(new SizeF(100f, 80f), new PageInfo(PowerSharp.Graphics.PageKind.Slide, 0, "Slide 1"), s_red);
        Fill(builder, 10, 10, 50, 40, s_blue);
        DisplayList page = builder.Build();

        using RasterIsland island = rig.Render(IslandRequest.ForCommandRange(page, 0, page.CommandCount, new RectangleF(0, 0, 100, 80), 72f, IslandBackground.Transparent));

        AssertPixel(island, 90, 70, 0, 0, 0, 0);
        AssertPixel(island, 12, 12, 0, 0, 255, 255);
    }

    [TestMethod]
    public void SubListRequest_RendersTheSubListUnderTheDeviceTransformAlone()
    {
        using var rig = new Rig();
        var builder = new DisplayListBuilder(new SizeF(100f, 80f));
        DisplayListBuilder sub = builder.BeginSubList();
        Fill(sub, 10, 10, 30, 30, s_green);
        SubListId subId = sub.EndSubList();
        Fill(builder, 0, 0, 100, 80, s_red);
        DisplayList page = builder.Build();

        using RasterIsland island = rig.Render(IslandRequest.ForSubList(page, subId, new RectangleF(0, 0, 50, 50), 72f));

        AssertPixel(island, 20, 20, 0, 255, 0, 255);
        AssertPixel(island, 40, 40, 0, 0, 0, 0);
    }

    [TestMethod]
    public void EmptyRange_GivesATransparentIsland()
    {
        using var rig = new Rig();
        var builder = new DisplayListBuilder(new SizeF(100f, 80f));
        Fill(builder, 0, 0, 100, 80, s_red);
        DisplayList page = builder.Build();

        using RasterIsland island = rig.Render(IslandRequest.ForCommandRange(page, 1, 0, new RectangleF(0, 0, 10, 10), 72f));

        Assert.AreEqual(new Size2I(10, 10), island.PixelSize);
        Assert.IsTrue(island.Image.Pixels[..(island.Image.Stride * 10)].IndexOfAnyExcept((byte)0) < 0);
    }

    // ------------------------------------------------------------------ the grid

    [TestMethod]
    public void FractionalBounds_At300Dpi_SnapOutwardToTheGridAndThePlacementIsOnIt()
    {
        using var rig = new Rig();
        var builder = new DisplayListBuilder(new SizeF(200f, 150f));
        OpaqueLayer(builder, s_blue);
        DisplayList page = builder.Build();
        (int first, int count) = LayerRange(page);
        var bounds = new RectangleF(10.1f, 20.3f, 50.2f, 30.4f);

        using RasterIsland island = rig.Render(IslandRequest.ForCommandRange(page, first, count, bounds, 300f));

        // float64: 10.1f × 300 ÷ 72 = 42.08 → 42; 20.3f → 84.58 → 84; right 60.3f → 251.25 → 252; bottom 50.7f → 211.25 → 212.
        Assert.AreEqual(new Size2I(210, 128), island.PixelSize);
        Assert.AreEqual(300f, island.Dpi);
        RectangleF placement = island.Placement;
        Assert.AreEqual(42.0, Math.Floor((double)placement.Left * 300 / 72));
        Assert.AreEqual(84.0, Math.Floor((double)placement.Top * 300 / 72));
        Assert.AreEqual(252.0, Math.Ceiling((double)placement.Right * 300 / 72));
        Assert.AreEqual(212.0, Math.Ceiling((double)placement.Bottom * 300 / 72));
        Assert.AreEqual(42.0 * 72 / 300, placement.Left, 1e-4);
        Assert.AreEqual(210.0 * 72 / 300, placement.Width, 1e-4);
        Assert.AreEqual(128.0 * 72 / 300, placement.Height, 1e-4);
    }

    [TestMethod]
    public void Island_OfAPlannedBounds_HasTheSizeAndPlacementOfThoseBounds()
    {
        using var rig = new Rig();
        var builder = new DisplayListBuilder(new SizeF(300f, 200f));
        ShadowedLayer(builder, 61.37f, 40.91f, 40.2f, 30.6f);
        DisplayList page = builder.Build();
        var planned = IslandBounds.ForCommand(page, Find(page, PowerSharp.Graphics.Commands.Opcode.PushLayer), false, 300f, 1L << 26);
        Assert.IsFalse(planned.IsEmpty);
        var request = IslandRequest.ForCommandRange(page, planned.CommandIndex, planned.EndIndex - planned.CommandIndex + 1, planned.Bounds, planned.Dpi, planned.Background);

        using RasterIsland island = rig.Render(request);

        Assert.AreEqual(planned.PixelSize, island.PixelSize);
        Assert.AreEqual(planned.Bounds, island.Placement);
        Assert.AreEqual(planned.Dpi, island.Dpi);
    }

    // ------------------------------------------------------------------ invalid requests and limits

    [TestMethod]
    public void RangeThatStartsAtAClosingCommand_Throws()
    {
        using var rig = new Rig();
        var builder = new DisplayListBuilder(new SizeF(100f, 80f));
        OpaqueLayer(builder, s_blue);
        DisplayList page = builder.Build();
        int pop = Find(page, PowerSharp.Graphics.Commands.Opcode.PopLayer);

        ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() => rig.Render(IslandRequest.ForCommandRange(page, pop, 1, new RectangleF(0, 0, 50, 50), 72f)));

        StringAssert.Contains(exception.Message, "PopLayer");
        StringAssert.Contains(exception.Message, pop.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    [TestMethod]
    public void RangeThatEndsBeforeTheMatchingPopLayer_Throws()
    {
        using var rig = new Rig();
        var builder = new DisplayListBuilder(new SizeF(100f, 80f));
        OpaqueLayer(builder, s_blue);
        DisplayList page = builder.Build();
        int push = Find(page, PowerSharp.Graphics.Commands.Opcode.PushLayer);

        ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() => rig.Render(IslandRequest.ForCommandRange(page, push, 2, new RectangleF(0, 0, 50, 50), 72f)));

        StringAssert.Contains(exception.Message, "open");
    }

    [TestMethod]
    public void RangeThatStartsInsideTheLayerAndClosesIt_Throws()
    {
        using var rig = new Rig();
        var builder = new DisplayListBuilder(new SizeF(100f, 80f));
        OpaqueLayer(builder, s_blue);
        DisplayList page = builder.Build();
        int push = Find(page, PowerSharp.Graphics.Commands.Opcode.PushLayer);

        _ = Assert.ThrowsExactly<ArgumentException>(() => rig.Render(IslandRequest.ForCommandRange(page, push + 1, page.CommandCount - push - 1, new RectangleF(0, 0, 50, 50), 72f)));
    }

    [TestMethod]
    public void IndexOutsideThePage_ThrowsWhenTheRequestIsCreated()
    {
        var builder = new DisplayListBuilder(new SizeF(100f, 80f));
        OpaqueLayer(builder, s_blue);
        DisplayList page = builder.Build();

        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => IslandRequest.ForCommandRange(page, page.CommandCount, 1, new RectangleF(0, 0, 50, 50), 72f));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => IslandRequest.ForCommandRange(page, 0, 1, default, 72f));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => IslandRequest.ForCommandRange(page, 0, 1, new RectangleF(0, 0, float.NaN, 5), 72f));
    }

    [TestMethod]
    public void NullRequest_Throws()
    {
        using var rig = new Rig();

        _ = Assert.ThrowsExactly<ArgumentNullException>(() => rig.Render(null!));
    }

    [TestMethod]
    public void CancelledToken_Throws()
    {
        using var rig = new Rig();
        var builder = new DisplayListBuilder(new SizeF(100f, 80f));
        OpaqueLayer(builder, s_blue);
        DisplayList page = builder.Build();
        (int first, int count) = LayerRange(page);
        using var source = new CancellationTokenSource();
        source.Cancel();

        _ = Assert.ThrowsExactly<OperationCanceledException>(() => rig.Render(IslandRequest.ForCommandRange(page, first, count, new RectangleF(0, 0, 50, 50), 72f), source.Token));
    }

    [TestMethod]
    public void IslandAboveMaxRasterIslandPixels_RendersAtALowerResolutionWithPS0510()
    {
        using var rig = new Rig(static options => options with { Limits = RasterLimits.Default with { MaxRasterIslandPixels = 1_000 } });
        var builder = new DisplayListBuilder(new SizeF(100f, 80f));
        OpaqueLayer(builder, s_blue);
        DisplayList page = builder.Build();
        (int first, int count) = LayerRange(page);

        // 50 x 50 pixels at 72 dpi is 2,500 pixels, above 1,000 (T25.06.04 has the details of the reduction).
        using RasterIsland island = rig.Render(IslandRequest.ForCommandRange(page, first, count, new RectangleF(0, 0, 50, 50), 72f));

        Assert.IsTrue(island.Dpi < 72f);
        Assert.IsTrue(island.PixelSize.PixelCount <= 1_000);
        Assert.AreEqual("PS0510", rig.Sink.Diagnostics.Single().Code.Value);
    }

    [TestMethod]
    public void BoundsFarFromThePageOrigin_Throw()
    {
        using var rig = new Rig();
        var builder = new DisplayListBuilder(new SizeF(100f, 80f));
        OpaqueLayer(builder, s_blue);
        DisplayList page = builder.Build();
        (int first, int count) = LayerRange(page);

        _ = Assert.ThrowsExactly<ArgumentException>(() => rig.Render(IslandRequest.ForCommandRange(page, first, count, new RectangleF(1e9f, 0, 50, 50), 72f)));
    }

    [TestMethod]
    public void RepeatedRenders_ReturnTheirSurfacesToTheBudget()
    {
        using var rig = new Rig();
        var builder = new DisplayListBuilder(new SizeF(100f, 80f));
        ShadowedLayer(builder, 30f, 20f, 40f, 30f);
        DisplayList page = builder.Build();
        (int first, int count) = LayerRange(page);
        var request = IslandRequest.ForCommandRange(page, first, count, new RectangleF(10, 5, 80, 70), 72f);

        byte[]? firstPixels = null;
        for (int i = 0; i < 3; i++)
        {
            using RasterIsland island = rig.Render(request);
            byte[] pixels = island.Image.Pixels.ToArray();
            firstPixels ??= pixels;
            CollectionAssert.AreEqual(firstPixels, pixels, "The same request gives the same bytes.");
        }

        Assert.IsFalse(rig.Sink.Count > 0, "A render within the limits reports nothing.");
    }

    // ------------------------------------------------------------------ the surface hand-over

    [TestMethod]
    public void SurfaceDetach_HandsOverTheBufferAndTheSurfaceIsNoLongerTracked()
    {
        using var budget = new ResourceBudget(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()), CancellationToken.None);
        using var pool = new SurfacePool(budget);
        Surface surface = pool.Rent(5, 3);
        surface.Fill(1, 2, 3, 4);
        int stride = surface.StrideBytes;

        using RentedBuffer<byte> buffer = surface.Detach();

        Assert.AreEqual(0, pool.OutstandingCount);
        Assert.IsTrue(surface.IsDisposed);
        Assert.AreEqual(stride * 3, buffer.Length);
        CollectionAssert.AreEqual(new byte[] { 1, 2, 3, 4 }, buffer.Span.Slice(stride + 8, 4).ToArray());
        surface.Dispose();
        CollectionAssert.AreEqual(new byte[] { 1, 2, 3, 4 }, buffer.Span.Slice(stride + 8, 4).ToArray(), "Disposing the surface after the hand-over leaves the buffer alone.");
        _ = Assert.ThrowsExactly<ObjectDisposedException>(() => surface.Detach());
    }
}
