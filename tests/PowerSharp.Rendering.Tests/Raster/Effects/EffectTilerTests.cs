// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using PowerSharp.Graphics.Effects;
using PowerSharp.Graphics.Layers;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Raster.Compositing;
using PowerSharp.Rendering.Raster.Effects;
using PowerSharp.Rendering.Raster.Execution;
using PowerSharp.Rendering.Raster.Layers;
using PowerSharp.Rendering.Raster.Surfaces;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Raster.Effects;

/// <summary>
/// The tiles of the effects (T25.17.03, FR-RAS-240): what they cut a rectangle into, and that every effect gives the bytes and the bounds of
/// the same effect in one piece. A fill overlay reads only the pixel that it writes and does not go through tiles.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-RAS-240")]
public sealed class EffectTilerTests
{
    private const int Width = 1000;
    private const int Height = 700;

    private static readonly ColorF s_shadow = new(0.1f, 0.2f, 0.5f, 0.8f);

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [DataRow(0, 0, 256, 256, 256, 1)]
    [DataRow(0, 0, 257, 256, 256, 2)]
    [DataRow(-300, 40, 700, 740, 256, 12)]
    [DataRow(5, 5, 6, 6, 256, 1)]
    [DataRow(5, 5, 5, 9, 256, 0)]
    [DataRow(5, 5, 9, 5, 256, 0)]
    [DataRow(-20, -30, 7, 11, 3, 126)]
    [DataRow(0, 0, 100_000, 3, int.MaxValue, 1)]
    public void TheTiles_CoverEveryPixelOnce(int left, int top, int right, int bottom, int side, int count)
    {
        var output = new LayerRect(left, top, right, bottom);
        long pixels = 0;
        var tiles = new List<LayerRect>();
        foreach (LayerRect tile in EffectTiler.Cut(output, side))
        {
            Assert.IsFalse(tile.IsEmpty);
            Assert.AreEqual(tile, GaussianBlur.Intersect(tile, output));
            Assert.IsLessThanOrEqualTo(side, tile.Width);
            Assert.IsLessThanOrEqualTo(side, tile.Height);
            foreach (LayerRect other in tiles)
            {
                Assert.IsTrue(GaussianBlur.Intersect(tile, other).IsEmpty);
            }

            tiles.Add(tile);
            pixels += (long)tile.Width * tile.Height;
        }

        Assert.HasCount(count, tiles);
        Assert.AreEqual(output.IsEmpty ? 0L : (long)output.Width * output.Height, pixels);
    }

    [TestMethod]
    public void ABorder_IsTheReachWithinTheInput_AndMakesLargeTiles()
    {
        var input = new LayerRect(0, 0, 600, 600);
        Assert.AreEqual(new LayerRect(246, 0, 522, 266), EffectTiler.WithBorder(new LayerRect(256, 0, 512, 256), 10, input));
        Assert.AreEqual(new LayerRect(502, 502, 600, 600), EffectTiler.WithBorder(new LayerRect(512, 512, 600, 600), 10, input));
        Assert.AreEqual(256, EffectTiler.SideFor(256, 64));
        Assert.AreEqual(400, EffectTiler.SideFor(256, 100));
        Assert.AreEqual(int.MaxValue, EffectTiler.SideFor(256, int.MaxValue));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => EffectTiler.Cut(input, 0));
    }

    [TestMethod]
    [DataRow("blur")]
    [DataRow("blur within the bounds")]
    [DataRow("soft edge")]
    [DataRow("glow")]
    [DataRow("outer shadow")]
    [DataRow("outer shadow, transformed")]
    [DataRow("inner shadow")]
    [DataRow("reflection")]
    [DataRow("all")]
    [Timeout(TestTimeouts.Slow)]
    public void AnEffectInTiles_HasTheBytesAndTheBoundsOfTheWhole(string name)
    {
        foreach (float radius in new[] { 0.5f, 8f, 40f, 200f })
        {
            Effect[] effects = Create(name, radius);
            (byte[] whole, LayerRect wholeBounds, double wholeTime) = Apply(effects, int.MaxValue);
            foreach (int side in new[] { EffectTiler.TileSize, 97 })
            {
                (byte[] tiled, LayerRect bounds, double time) = Apply(effects, side);

                Assert.AreEqual(wholeBounds, bounds, $"Radius {radius}, tiles of {side}.");
                int same = whole.AsSpan().CommonPrefixLength(tiled);
                Assert.AreEqual(whole.Length, same, $"Radius {radius}, tiles of {side}: pixel ({same / 4 % bounds.Width}, {same / 4 / bounds.Width}).");
                TestContext.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{name}, radius {radius}: {wholeTime:F1} ms whole, {time:F1} ms in tiles of {side}"));
            }
        }
    }

    [TestMethod]
    [DataRow(200f, 0f)]
    [DataRow(256f, 0f)]
    [DataRow(300f, 0.7f)]
    public void AShadowOffset_ThatCrossesTiles_ChangesNothing(float distance, float direction)
    {
        // The offset takes the shadow of the pixels of one tile into another one.
        Effect[] effects = [new OuterShadowEffect(s_shadow, 12f, distance, direction), new InnerShadowEffect(s_shadow, 12f, distance, direction)];

        (byte[] whole, LayerRect wholeBounds, _) = Apply(effects, int.MaxValue);
        (byte[] tiled, LayerRect bounds, _) = Apply(effects, EffectTiler.TileSize);

        Assert.AreEqual(wholeBounds, bounds);
        Assert.IsTrue(whole.AsSpan().SequenceEqual(tiled));
    }

    // Small content whose blur is wanted over a large rectangle: most tiles do not reach the content, whose left and top edges are not at 0.
    [TestMethod]
    [DataRow(1.5, 0)]
    [DataRow(1.5, 65_535)]
    [DataRow(7.9, 65_535)]
    [DataRow(20.0, 0)]
    [DataRow(20.0, 65_535)]
    public void TilesThatDoNotReachTheContent_HaveWhatIsOutside(double sigma, int outside)
    {
        using var budget = new ResourceBudget(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()), TestContext.CancellationToken);
        using var pool = new SurfacePool(budget);
        using Surface target = pool.Rent(4, 4);
        var bounds = new LayerRect(40, 300, 60, 330);
        var output = new LayerRect(30, 10, 640, 700);
        using Surface16 source = pool.Rent16(bounds.Width, bounds.Height);
        source.Samples.Fill(20_000);
        var planes = new List<ushort[]>();
        foreach (int side in new[] { int.MaxValue, EffectTiler.TileSize, 13 })
        {
            using Surface16 result = pool.Rent16(output.Width, output.Height);
            var context = new RenderContext(pool, target, budget, RasterLimits.Default) { EffectTileSize = side };
            GaussianBlur.Blur16(context, source, bounds, result, output, sigma, (ushort)outside);
            planes.Add(new ushort[output.Width * output.Height * Surface16.SamplesPerPixel]);
            for (int y = 0; y < output.Height; y++)
            {
                result.GetRow(y).CopyTo(planes[^1].AsSpan(y * output.Width * Surface16.SamplesPerPixel));
            }
        }

        Assert.AreEqual((ushort)outside, planes[0][^1]);
        Assert.AreNotEqual((ushort)outside, planes[0][((((315 - output.Top) * output.Width) + (50 - output.Left)) * Surface16.SamplesPerPixel) + 3]);
        Assert.IsTrue(planes[0].AsSpan().SequenceEqual(planes[1]));
        Assert.IsTrue(planes[0].AsSpan().SequenceEqual(planes[2]));
    }

    [TestMethod]
    public void ThePagesOfARender_TakeTilesOf256()
    {
        using var budget = new ResourceBudget(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()), TestContext.CancellationToken);
        using var pool = new SurfacePool(budget);
        using Surface target = pool.Rent(4, 4);

        Assert.AreEqual(256, new RenderContext(pool, target, budget, RasterLimits.Default).EffectTileSize);
    }

    private static Effect[] Create(string name, float radius)
    {
        var blur = new BlurEffect(radius, growBounds: true);
        var softEdge = new SoftEdgeEffect(radius);
        var glow = new GlowEffect(new ColorF(1f, 0.6f, 0f, 0.7f), radius);
        var outer = new OuterShadowEffect(s_shadow, radius, 37.4f, 0.8f);
        var inner = new InnerShadowEffect(s_shadow, radius, 21.7f, 2.4f);
        var reflection = new ReflectionEffect(radius, 0.8f, 0.1f, 0f, 1f, 6f, MathF.PI / 2f, MathF.PI / 2f, scaleY: -1f);
        return name switch
        {
            "blur" => [blur],
            "blur within the bounds" => [new BlurEffect(radius, growBounds: false)],
            "soft edge" => [softEdge],
            "glow" => [glow],
            "outer shadow" => [outer],
            "outer shadow, transformed" => [new OuterShadowEffect(s_shadow, radius, 37.4f, 0.8f, 0.9f, -0.7f, 0.5f, 0.1f, EffectAlignment.TopLeft)],
            "inner shadow" => [inner],
            "reflection" => [reflection],
            _ => [softEdge, blur, inner, reflection, outer, glow],
        };
    }

    private static (byte[] Pixels, LayerRect Bounds, double Milliseconds) Apply(Effect[] effects, int side)
    {
        using var budget = new ResourceBudget(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()), System.Threading.CancellationToken.None);
        using var pool = new SurfacePool(budget);
        using Surface target = pool.Rent(4, 4);
        var context = new RenderContext(pool, target, budget, RasterLimits.Default) { EffectTileSize = side };
        using Surface surface = Content(pool);
        var content = new LayerContent(surface, new LayerRect(-30, 45, Width - 30, Height + 45));
        var layer = new LayerParams(1f, effects: EffectStack.Create(effects));

        long start = Stopwatch.GetTimestamp();
        LayerContent result = EffectPipeline.Apply(context, in layer, content, new LayerRect(-150, -100, 1150, 1000));
        double time = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        byte[] pixels = new byte[result.Bounds.Width * result.Bounds.Height * 4];
        for (int y = 0; y < result.Bounds.Height; y++)
        {
            result.Surface.GetRow(y)[..(result.Bounds.Width * 4)].CopyTo(pixels.AsSpan(y * result.Bounds.Width * 4));
        }

        if (!ReferenceEquals(result.Surface, surface))
        {
            result.Surface.Dispose();
        }

        return (pixels, result.Bounds, time);
    }

    // Shapes over the whole surface: opaque and translucent rectangles, holes and pixels of their own.
    private static Surface Content(SurfacePool pool)
    {
        Surface surface = pool.Rent(Width, Height);
        var random = new Random(25_1703);
        for (int shape = 0; shape < 40; shape++)
        {
            int left = random.Next(Width);
            int top = random.Next(Height);
            int right = Math.Min(Width, left + 1 + random.Next(300));
            int bottom = Math.Min(Height, top + 1 + random.Next(200));
            byte alpha = (shape % 4) switch { 0 => 0, 1 => (byte)random.Next(256), _ => 255 };
            (byte red, byte green, byte blue) = ((byte)random.Next(alpha + 1), (byte)random.Next(alpha + 1), (byte)random.Next(alpha + 1));
            for (int y = top; y < bottom; y++)
            {
                SpanKernels.FillScalar(surface.GetRow(y)[(left * 4)..(right * 4)], red, green, blue, alpha);
            }
        }

        for (int i = 0; i < 300; i++)
        {
            surface.GetRow(random.Next(Height)).Slice(random.Next(Width) * 4, 4).Fill(255);
        }

        return surface;
    }
}
