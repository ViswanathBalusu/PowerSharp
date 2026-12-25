// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using System.Numerics;
using System.Threading;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Effects;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Raster.Execution;
using PowerSharp.Rendering.Raster.Paints;
using PowerSharp.Rendering.Raster.Surfaces;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Rendering.Tests.Raster.Paints;

/// <summary>
/// The memory of pattern tiles (FR-RAS-023, FR-RAS-137, FR-DIA-163): a small output renders the parts of a large tile that it shows, with
/// the pixels of the whole tile, and the layers and nested tiles of a page count against its limits together.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-RAS-137")]
public sealed class PatternTilePartsTests
{
    private const int TileWidth = 1500;
    private const int TileHeight = 1200;
    private const long MiB = 1024 * 1024;

    // Compares the parts of the tile of the first fill with the whole tile.
    private sealed class PartsProbe : CommandExecutor
    {
        private bool _done;

        internal int ComparedParts { get; private set; }

        internal override void FillPath(RenderContext context, FillPathView command)
        {
            if (_done)
            {
                return;
            }

            _done = true;
            Assert.IsTrue(context.Page!.Resources.Paints.TryGet(command.Paint, out Paint? paint));
            var pattern = (PatternPaint)paint!;
            foreach (bool flip in (bool[])[false, true])
            {
                Assert.IsTrue(context.Patterns.TryGetTile(context, pattern, TileWidth, TileHeight, flip, flip, out PatternTile? whole));
                Surface expected = whole!.Whole!;
                byte[] pixels = expected.Bytes.ToArray();
                int stride = expected.StrideBytes;

                // Four parts around the seam of the tile, and one range of rows in the middle.
                foreach (TileCoverage wrap in (TileCoverage[])
                    [
                        TileCoverage.OfWrap(new LayerRect(0, 0, 300, 100), 100, 60, TileWidth, TileHeight),
                        TileCoverage.OfWrap(new LayerRect(0, 0, 4000, 9), 0, -580, TileWidth, TileHeight),
                    ])
                {
                    Assert.AreNotEqual(default, wrap);
                    Assert.IsTrue(context.Patterns.TryGetTile(context, pattern, TileWidth, TileHeight, flip, flip, out PatternTile? parts, wrap));
                    Assert.IsNull(parts!.Whole, "The tile was drawn whole.");
                    foreach (LayerRect part in wrap.Parts(TileWidth, TileHeight))
                    {
                        Compare(parts, part, pixels, stride);
                    }
                }

                var shape = new SampledArea(1, 1, 1.0, 0.0, 0.0, 1.0);
                var cells = TileCoverage.OfSampled(TileWidth, TileHeight, shape);
                Assert.IsTrue(cells.IsCells);
                Assert.IsTrue(context.Patterns.TryGetTile(context, pattern, TileWidth, TileHeight, flip, flip, out PatternTile? sampled, cells));
                Assert.IsNull(sampled!.Whole, "The tile was drawn whole.");
                Compare(sampled, new LayerRect(0, 0, TileWidth, TileHeight), pixels, stride);
            }
        }

        private void Compare(PatternTile tile, LayerRect part, byte[] pixels, int stride)
        {
            ComparedParts++;
            for (int y = part.Top; y < part.Bottom; y++)
            {
                for (int x = part.Left; x < part.Right;)
                {
                    ReadOnlySpan<byte> run = tile.GetRun(x, y, part.Right - x);
                    if (!run.SequenceEqual(pixels.AsSpan((y * stride) + (x * 4), run.Length)))
                    {
                        Assert.Fail(FormattableString.Invariant($"The run of {run.Length / 4} pixels at ({x}, {y}) of part {part} differs from the whole tile."));
                    }

                    x += run.Length / 4;
                }
            }
        }
    }

    // A gradient that a materializer gives at a fixed small size, so that the tile is a resampled image.
    private sealed class SmallImage(ResourceBudget budget, bool exact) : IImageMaterializer
    {
        public MaterializedImage Materialize(ImageResource image, Size2I targetPixelSize, CancellationToken cancellationToken = default)
        {
            Size2I size = exact ? targetPixelSize : new Size2I(37, 23);
            RentedBuffer<byte> buffer = budget.Buffers.Rent<byte>(size.Width * 4 * size.Height);
            Span<byte> bytes = buffer.Span;
            for (int i = 0; i < bytes.Length; i += 4)
            {
                int x = i / 4 % size.Width;
                int y = i / 4 / size.Width;
                (bytes[i], bytes[i + 1], bytes[i + 2], bytes[i + 3]) = ((byte)(x * 5), (byte)(y * 9), (byte)(x ^ y), 255);
            }

            return new MaterializedImage(buffer, size, size.Width * 4);
        }
    }

    private static Path Polygon(params ReadOnlySpan<Vector2> points)
    {
        var builder = new PathBuilder();
        _ = builder.MoveTo(points[0]);
        foreach (Vector2 point in points[1..])
        {
            _ = builder.LineTo(point);
        }

        return builder.Close().ToPath();
    }

    private static Path Box(float left, float top, float right, float bottom)
    {
        return Polygon(new Vector2(left, top), new Vector2(right, top), new Vector2(right, bottom), new Vector2(left, bottom));
    }

    private static PaintId Solid(DisplayListBuilder builder, float r, float g, float b, float a)
    {
        return builder.AddPaint(new SolidPaint(new ColorF(r, g, b, a)));
    }

    // Slanted, translucent shapes over the whole tile, 100 x 80 in tile space, so that every part has antialiased edges.
    private static void Shapes(DisplayListBuilder list)
    {
        for (int i = 0; i < 7; i++)
        {
            float x = (i * 15f) - 4f;
            list.FillPath(
                list.AddPath(Polygon(new Vector2(x, -3f), new Vector2(x + 11.3f, 17.7f), new Vector2(x + 2.1f, 83f), new Vector2(x - 5.9f, 41f))),
                Solid(list, i / 7f, 0.4f, 1f - (i / 7f), 0.3f + (i * 0.1f)));
        }

        list.FillPath(list.AddPath(Polygon(new Vector2(-9f, 33f), new Vector2(120f, 38.7f), new Vector2(110f, 45f))), Solid(list, 0.1f, 0.9f, 0.2f, 0.7f));
    }

    private static SubListId SubList(DisplayListBuilder builder, Action<DisplayListBuilder> draw)
    {
        DisplayListBuilder list = builder.BeginSubList();
        draw(list);
        return list.EndSubList();
    }

    private static void Layered(DisplayListBuilder list, LayerParams layer)
    {
        list.FillPath(list.AddPath(Box(-1f, 10f, 101f, 55f)), Solid(list, 0.9f, 0.8f, 0.1f, 0.6f));
        list.PushLayer(layer);
        Shapes(list);
        list.PopLayer();
    }

    private static LayerParams WithEffect(Effect effect)
    {
        return new LayerParams(0.8f, isolated: true, effects: EffectStack.Create(effect), bounds: new RectangleF(6f, 5f, 85f, 66f));
    }

    private static void Draw(DisplayListBuilder list, string content)
    {
        var shade = new ColorF(0.2f, 0f, 0.4f, 0.8f);
        switch (content)
        {
            case "shapes":
                Shapes(list);
                break;
            case "clip":
                list.PushClip(list.AddPath(Polygon(new Vector2(3f, 2f), new Vector2(97f, 22f), new Vector2(60f, 79f))));
                Shapes(list);
                list.PopClip();
                break;
            case "layer":
                Layered(list, new LayerParams(0.6f, isolated: true, bounds: new RectangleF(3.3f, 2.2f, 90f, 70f)));
                break;
            case "group":
                Layered(list, new LayerParams(0.6f, BlendMode.Multiply));
                break;
            case "operator":
                Layered(list, new LayerParams(0.7f, composite: CompositeOperator.Xor));
                break;
            case "nested":
                list.PushLayer(new LayerParams(0.9f, bounds: new RectangleF(2f, 2f, 95f, 75f)));
                Layered(list, new LayerParams(0.6f, BlendMode.Luminosity, bounds: new RectangleF(8f, 9f, 70f, 60f)));
                list.PopLayer();
                break;
            case "alpha mask":
                Layered(list, new LayerParams(1f, isolated: true, mask: SoftMask.CreateAlpha(SubList(list, Shapes)), bounds: new RectangleF(6f, 5f, 85f, 66f)));
                break;
            case "luminosity mask":
                Layered(list, new LayerParams(1f, mask: SoftMask.CreateLuminosity(SubList(list, Shapes))));
                break;
            case "blur":
                Layered(list, WithEffect(new BlurEffect(2.5f, growBounds: true)));
                break;
            case "contained blur":
                Layered(list, WithEffect(new BlurEffect(0.7f, growBounds: false)));
                break;
            case "soft edge":
                Layered(list, WithEffect(new SoftEdgeEffect(3f)));
                break;
            case "glow":
                Layered(list, WithEffect(new GlowEffect(shade, 3f)));
                break;
            case "inner shadow":
                Layered(list, WithEffect(new InnerShadowEffect(shade, 2f, 2f, 0.7f)));
                break;
            case "outer shadow":
                Layered(list, WithEffect(new OuterShadowEffect(shade, 2f, 2.5f, 0.7f)));
                break;
            case "masked soft edge":
                Layered(
                    list,
                    new LayerParams(
                        1f,
                        isolated: true,
                        mask: SoftMask.CreateAlpha(SubList(list, Shapes)),
                        effects: EffectStack.Create(new SoftEdgeEffect(2f)),
                        bounds: new RectangleF(6f, 5f, 85f, 66f)));
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(content), content, "No such content.");
        }
    }

    private static DisplayList Page(float width, float height, Func<DisplayListBuilder, PaintId> paint)
    {
        var builder = new DisplayListBuilder(new SizeF(width, height));
        PaintId id = paint(builder);
        builder.FillPath(builder.AddPath(Box(0f, 0f, width, height)), id);
        return builder.Build();
    }

    private static PaintId Pattern(DisplayListBuilder builder, Action<DisplayListBuilder> draw, RectangleF tile, Matrix3x2? transform = null)
    {
        return builder.AddPaint(PatternPaint.FromSubList(SubList(builder, draw), tile, transform));
    }

    private static ResourceBudget Budget(CollectingDiagnosticsSink sink, long bytes)
    {
        return new ResourceBudget(ResourceLimits.Server with { MemoryBudgetBytes = bytes }, new DiagnosticsReporter(sink), CancellationToken.None);
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)] // It renders the content whole and in twelve parts, seconds for an effect on an idle machine.
    [DataRow("shapes")]
    [DataRow("clip")]
    [DataRow("layer")]
    [DataRow("group")]
    [DataRow("operator")]
    [DataRow("nested")]
    [DataRow("alpha mask")]
    [DataRow("luminosity mask")]
    [DataRow("blur")]
    [DataRow("contained blur")]
    [DataRow("soft edge")]
    [DataRow("glow")]
    [DataRow("inner shadow")]
    [DataRow("outer shadow")]
    [DataRow("masked soft edge")]
    public void ThePartsOfATile_HaveThePixelsOfTheWholeTile(string content)
    {
        using ResourceBudget budget = Budget(new CollectingDiagnosticsSink(), 1024 * MiB);
        using var pool = new SurfacePool(budget);
        var context = new RenderContext(pool, pool.Rent(8, 8), budget, RasterLimits.Default);
        var probe = new PartsProbe();

        probe.RenderToSurface(Page(8f, 8f, b => Pattern(b, list => Draw(list, content), new RectangleF(0f, 0f, 100f, 80f))), context);

        Assert.AreEqual(12, probe.ComparedParts);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void ThePartsOfAnImageTile_HaveThePixelsOfTheWholeTile(bool exact)
    {
        using ResourceBudget budget = Budget(new CollectingDiagnosticsSink(), 1024 * MiB);
        using var pool = new SurfacePool(budget);
        var context = new RenderContext(pool, pool.Rent(8, 8), budget, RasterLimits.Default) { ImageMaterializer = new SmallImage(budget, exact) };
        var probe = new PartsProbe();

        probe.RenderToSurface(
            Page(
                8f,
                8f,
                b =>
                {
                    ImageId image = b.AddImage(ImageResource.CreateRaster(BlobId.Compute("tile parts"u8), ImageFormat.Png, new Size2I(37, 23), 72f, 72f));
                    return b.AddPaint(PatternPaint.FromImage(image, new RectangleF(0f, 0f, 100f, 80f), null));
                }),
            context);

        Assert.AreEqual(12, probe.ComparedParts);
    }

    // The outputs that used to need 2 to 4 GiB: a tile of about 30,000 x 30,000 pixels under a page of 32,768 x 3 or 2 pixels.
    [TestMethod]
    [DoNotParallelize]
    [Requirement("FR-RAS-023")]
    [DataRow("shapes", 0f, 3, 64)]
    [DataRow("layer", 0f, 2, 64)]
    [DataRow("alpha mask", 0f, 2, 64)]
    [DataRow("shapes", 0.6f, 3, 256)]
    [DataRow("layer", 0.6f, 2, 256)]
    public void ASmallOutput_AllocatesLittleForALargeTile(string content, float angle, int height, int mostMiB)
    {
        var sink = new CollectingDiagnosticsSink();
        using ResourceBudget budget = Budget(sink, mostMiB * MiB);
        using var pool = new SurfacePool(budget);
        Surface target = pool.Rent(32_768, height);
        var context = new RenderContext(pool, target, budget, RasterLimits.Default);
        DisplayList page = Page(32_768f, height, b => Pattern(b, list => Draw(list, content), new RectangleF(0f, 0f, 100f, 80f), Matrix3x2.CreateTranslation(0f, -20f) * Matrix3x2.CreateScale(300f, 370f) * Matrix3x2.CreateRotation(angle)));
        long before = GC.GetAllocatedBytesForCurrentThread();

        new CommandExecutor().RenderToSurface(page, context);

        Assert.IsLessThanOrEqualTo(mostMiB * MiB, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.IsEmpty(sink.Diagnostics);
        Assert.IsTrue(target.Bytes.ContainsAnyExcept((byte)0), "Nothing was drawn.");
    }

    [TestMethod]
    public void ATileThatHasToBeDrawnWhole_IsDrawnAtALowerResolutionForAFewPixels()
    {
        var sink = new CollectingDiagnosticsSink();
        using ResourceBudget budget = Budget(sink, 1024 * MiB);
        using var pool = new SurfacePool(budget);
        Surface target = pool.Rent(8_000, 2);
        var context = new RenderContext(pool, target, budget, RasterLimits.Default);
        var reflection = new OuterShadowEffect(new ColorF(0f, 0f, 1f, 1f), 0f, 0f, 0f, scaleX: 0.5f, scaleY: 0.5f);
        DisplayList page = Page(
            8_000f,
            2f,
            b => Pattern(
                b,
                list =>
                {
                    // The left half is red; the layer of the scaled shadow draws nothing over it.
                    list.FillPath(list.AddPath(Box(0f, -1f, 50f, 101f)), Solid(list, 1f, 0f, 0f, 1f));
                    list.PushLayer(new LayerParams(1f, isolated: true, effects: EffectStack.Create(reflection), bounds: new RectangleF(0f, 0f, 1f, 1f)));
                    list.PopLayer();
                },
                new RectangleF(0f, 0f, 100f, 100f),
                Matrix3x2.CreateScale(80f)));

        new CommandExecutor().RenderToSurface(page, context);

        Diagnostic diagnostic = sink.Diagnostics.Single();
        Assert.AreEqual("PS2502", diagnostic.Code.Value);
        Assert.AreEqual("pattern drawn at a lower resolution", diagnostic.Arguments.Single(a => a.Key == "action").Value);
        Assert.AreEqual("255,0,0,255", string.Join(',', target.GetPixels(2_000, 0, 1).ToArray()));
        Assert.AreEqual("0,0,0,0", string.Join(',', target.GetPixels(6_000, 1, 1).ToArray()));
    }

    [TestMethod]
    [Requirement("FR-RAS-023")]
    public void TheLayersOfAPageAndOfItsTiles_CountTogether()
    {
        var sink = new CollectingDiagnosticsSink();
        using ResourceBudget budget = Budget(sink, 64 * MiB);
        using var pool = new SurfacePool(budget);
        var context = new RenderContext(pool, pool.Rent(100, 100), budget, RasterLimits.Default with { MaxRasterLayerPixels = 15_000 });
        var builder = new DisplayListBuilder(new SizeF(100f, 100f));
        PaintId paint = Pattern(
            builder,
            list =>
            {
                list.PushLayer(new LayerParams(0.5f, isolated: true));
                Shapes(list);
                list.PopLayer();
            },
            new RectangleF(0f, 0f, 100f, 100f));
        builder.PushLayer(new LayerParams(0.5f, isolated: true));
        builder.FillPath(builder.AddPath(Box(0f, 0f, 100f, 100f)), paint);
        builder.PopLayer();

        new CommandExecutor().RenderToSurface(builder.Build(), context);

        Diagnostic diagnostic = sink.Diagnostics.Single();
        Assert.AreEqual("PS2502", diagnostic.Code.Value);
        Assert.AreEqual("20000", diagnostic.Arguments.Single(a => a.Key == "observed").Value);
        Assert.AreEqual(0L, context.Layers.LivePixels);
    }

    [TestMethod]
    [DataRow(3, 0)]
    [DataRow(2, 1)]
    public void NestedTiles_CountAsSubLists(int limit, int skipped)
    {
        var sink = new CollectingDiagnosticsSink();
        using ResourceBudget budget = Budget(sink, 64 * MiB);
        using var pool = new SurfacePool(budget);
        Surface target = pool.Rent(10, 10);
        var context = new RenderContext(pool, target, budget, RasterLimits.Default with { MaxRasterLayerDepth = limit });
        var tile = new RectangleF(0f, 0f, 10f, 10f);
        void Fill(DisplayListBuilder list, PaintId paint)
        {
            list.FillPath(list.AddPath(Box(0f, 0f, 10f, 10f)), paint);
        }

        DisplayList page = Page(
            10f,
            10f,
            b => Pattern(b, one => Fill(one, Pattern(one, two => Fill(two, Pattern(two, three => Fill(three, Solid(three, 1f, 0f, 0f, 1f)), tile)), tile)), tile));

        new CommandExecutor().RenderToSurface(page, context);

        Assert.AreEqual(skipped, sink.Diagnostics.Count(d => d.Code.Value == "PS2502"));
        Assert.AreEqual(skipped == 0 ? 255 : 0, target.GetPixels(5, 5, 1)[3]);
    }

    // The mask of a layer whose effect grows it used to be drawn from the corner of the grown content instead of that of the layer.
    [TestMethod]
    [Requirement("FR-RAS-205")]
    public void TheMaskOfALayerThatAGlowGrows_StaysInPlace()
    {
        using ResourceBudget budget = Budget(new CollectingDiagnosticsSink(), 64 * MiB);
        using var pool = new SurfacePool(budget);
        Surface target = pool.Rent(60, 60);
        var context = new RenderContext(pool, target, budget, RasterLimits.Default);
        var builder = new DisplayListBuilder(new SizeF(60f, 60f));
        SubListId mask = SubList(builder, list => list.FillPath(list.AddPath(Box(-10f, -10f, 30f, 70f)), Solid(list, 1f, 1f, 1f, 1f)));
        builder.PushLayer(
            new LayerParams(
                1f,
                isolated: true,
                mask: SoftMask.CreateAlpha(mask),
                effects: EffectStack.Create(new GlowEffect(new ColorF(0f, 0f, 1f, 1f), 12f)),
                bounds: new RectangleF(20f, 20f, 20f, 20f)));
        builder.FillPath(builder.AddPath(Box(20f, 20f, 40f, 40f)), Solid(builder, 1f, 0f, 0f, 1f));
        builder.PopLayer();

        new CommandExecutor().RenderToSurface(builder.Build(), context);

        Assert.AreEqual("255,0,0,255", string.Join(',', target.GetPixels(21, 30, 1).ToArray()));
        Assert.AreEqual("255,0,0,255", string.Join(',', target.GetPixels(29, 30, 1).ToArray()));
        Assert.AreEqual("0,0,0,0", string.Join(',', target.GetPixels(30, 30, 1).ToArray()));
        Assert.AreEqual("0,0,0,0", string.Join(',', target.GetPixels(42, 30, 1).ToArray()));
        Assert.IsGreaterThan(0, target.GetPixels(17, 30, 1)[2], "The glow left of the layer is inside the mask.");
    }

    [TestMethod]
    [Requirement("FR-RAS-023")]
    public void ASurfaceWithAWindow_KeepsAndChargesItsWindowOnly()
    {
        using ResourceBudget budget = Budget(new CollectingDiagnosticsSink(), 1 * MiB);
        using var pool = new SurfacePool(budget);

        using Surface surface = pool.Rent(30_000, 30_000, new LayerRect(29_990, 100, 30_000, 104));

        Assert.IsTrue(surface.IsWindowed);
        Assert.IsLessThan(1024L, budget.GetCharged(LimitIds.MemoryBudgetBytes));
        surface.GetPixels(29_999, 103, 1).Fill(7);
        Assert.AreEqual(7, surface.Bytes[(3 * surface.StrideBytes) + 36]);
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => surface.GetPixels(29_989, 100, 1).Length);
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => surface.GetPixels(29_999, 100, 2).Length);
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => surface.GetPixels(29_990, 104, 1).Length);
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => surface.GetRow(100).Length);
        _ = Assert.ThrowsExactly<ArgumentException>(() => pool.Rent(10, 10, new LayerRect(5, 5, 11, 6)));
    }
}
