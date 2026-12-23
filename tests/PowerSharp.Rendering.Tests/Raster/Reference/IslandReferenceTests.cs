// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using System.Threading;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Backends;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Raster;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Raster.Reference;

/// <summary>Raster islands against the render of the whole page (T25.14.06, TR-RAS-007).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-RAS-007")]
public sealed class IslandReferenceTests
{
    private const int Side = 64;

    [TestMethod]
    public void AnIslandWithItsBackdrop_IsThatPartOfThePage()
    {
        DisplayList page = Page(out int first, out int count);
        var bounds = new RectangleF(8, 8, 32, 32);

        using RasterIsland island = Render(IslandRequest.ForCommandRange(page, first, count, bounds, 72f, IslandBackground.Backdrop));

        AssertCrop(RasterScene.Render(page, Side, Side), island, 8, 8);
    }

    [TestMethod]
    public void FourIslands_TileAGradientWithoutSeams()
    {
        DisplayList page = Page(out _, out _);
        byte[] full = RasterScene.Render(page, Side, Side);

        for (int i = 0; i < 4; i++)
        {
            int x = (i % 2) * 32;
            int y = (i / 2) * 32;
            using RasterIsland island = Render(IslandRequest.ForPage(page, new RectangleF(x, y, 32, 32), 72f));

            AssertCrop(full, island, x, y);
        }
    }

    [TestMethod]
    public void AnIslandAboveTheLimit_IsDrawnAtALowerResolution_AndSaysSo()
    {
        DisplayList page = Page(out int first, out int count);
        var sink = new CollectingDiagnosticsSink();
        var options = new RasterBackendOptions { Limits = RasterLimits.Default with { MaxRasterIslandPixels = 400 }, Diagnostics = sink };

        using RasterIsland island = ((IRasterIslandRenderer)new ManagedRasterBackend(options)).Render(
            IslandRequest.ForCommandRange(page, first, count, new RectangleF(8, 8, 32, 32), 72f), CancellationToken.None);

        Assert.IsLessThan(72f, island.Dpi);
        Assert.IsLessThanOrEqualTo(400L, island.PixelSize.PixelCount);
        Assert.AreEqual("PS0510", sink.Diagnostics[0].Code.Value);
    }

    // A gradient over the page and a multiply layer on it; the range is that of the layer.
    private static DisplayList Page(out int first, out int count)
    {
        var builder = new DisplayListBuilder(new SizeF(Side, Side));
        var stops = GradientStops.Create([new GradientStop(0f, new ColorF(1f, 0f, 0f, 1f)), new GradientStop(1f, new ColorF(0f, 0.3f, 1f, 1f))]);
        builder.FillPath(builder.AddPath(Box(0, 0, Side, Side)), builder.AddPaint(new LinearGradientPaint(new PointF(0.3f, 1.1f), new PointF(63.1f, 50.7f), stops)));
        first = 1;
        var bounds = new RectangleF(8, 8, 32, 32);
        builder.PushLayer(new LayerParams(1f, BlendMode.Multiply, isolated: true, bounds: bounds));
        builder.FillPath(builder.AddPath(Box(8, 8, 40, 40)), builder.AddPaint(new SolidPaint(new ColorF(1f, 1f, 0f, 1f))));
        builder.PopLayer();
        count = 3;
        return builder.Build();
    }

    private static PowerSharp.Graphics.Paths.Path Box(float left, float top, float right, float bottom)
    {
        return new PathBuilder().MoveTo(new Vector2(left, top)).LineTo(new Vector2(right, top)).LineTo(new Vector2(right, bottom))
            .LineTo(new Vector2(left, bottom)).Close().ToPath();
    }

    private static RasterIsland Render(IslandRequest request)
    {
        return ((IRasterIslandRenderer)new ManagedRasterBackend()).Render(request, CancellationToken.None);
    }

    private static void AssertCrop(byte[] full, RasterIsland island, int left, int top)
    {
        Assert.AreEqual((32, 32), (island.PixelSize.Width, island.PixelSize.Height));
        for (int y = 0; y < 32; y++)
        {
            CollectionAssert.AreEqual(
                full.AsSpan((((top + y) * Side) + left) * 4, 32 * 4).ToArray(),
                island.Image.Pixels.Slice(y * island.Image.Stride, 32 * 4).ToArray(),
                FormattableString.Invariant($"row {y} of the island at ({left}, {top})"));
        }
    }
}
