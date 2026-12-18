// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Blobs;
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
/// The pattern paint (T25.03.07, FR-RAS-137, spec 25 section 4.7): a tile surface of whole device pixels that repeats with integer wrap
/// for axis-aligned mappings and is sampled bilinearly with wrap for rotated ones, rendered once per (paint, device size) and kept for
/// the page. Expected pixels are worked out by hand from the tile size rules (round half up, at least 1), the integer phase of the
/// tile grid (floor(x + 1/2)) and, for the rotated mapping, from an analytic evaluation of the tile content at 4 x 4 sub-samples per pixel.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-RAS-137")]
public sealed class PatternShaderTests
{
    private static readonly Pixel s_clear = new(0, 0, 0, 0);
    private static readonly Pixel s_red = new(255, 0, 0, 255);
    private static readonly Pixel s_blue = new(0, 0, 255, 255);

    private readonly record struct Pixel(byte R, byte G, byte B, byte A);

    private sealed class Harness : IDisposable
    {
        internal Harness(int width, int height, RasterLimits? limits = null, IImageMaterializer? materializer = null, int? simdWidth = null)
        {
            Sink = new CollectingDiagnosticsSink();
            Budget = new ResourceBudget(ResourceLimits.Server, new DiagnosticsReporter(Sink), CancellationToken.None);
            Pool = new SurfacePool(Budget);
            Target = Pool.Rent(width, height);
            Context = new RenderContext(Pool, Target, Budget, limits ?? RasterLimits.Default, simd: RasterSimd.Select(simdWidth))
            {
                ImageMaterializer = materializer,
            };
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

        internal IEnumerable<Diagnostic> WithCode(string code)
        {
            return Sink.Diagnostics.Where(d => d.Code.Value == code);
        }

        public void Dispose()
        {
            Pool.Dispose();
            Budget.Dispose();
        }
    }

    // Runs the real handlers and records what the pattern cache did after each fill.
    private sealed class CacheProbeExecutor : CommandExecutor
    {
        internal List<(int Renders, int Hits, int Cached)> Counts { get; } = [];

        internal override void FillPath(RenderContext context, FillPathView command)
        {
            base.FillPath(context, command);
            PatternTileRenderer patterns = context.Patterns;
            Counts.Add((patterns.Renders, patterns.Hits, patterns.CachedCount));
        }
    }

    // Asks the shader of the first fill for a row, whole and in pieces, and checks that they agree; then draws as usual.
    private sealed class ShadeProbeExecutor(int x, int y, int count) : CommandExecutor
    {
        internal byte[] Whole { get; private set; } = [];

        internal bool? IsOpaque { get; private set; }

        internal override void FillPath(RenderContext context, FillPathView command)
        {
            if (IsOpaque is null)
            {
                Assert.IsTrue(context.Page!.Resources.Paints.TryGet(command.Paint, out Paint? paint));
                Assert.IsTrue(ShaderFactory.TryCreate(context, paint, context.State.Transform, out SpanSource source));
                ISpanShader shader = source.Shader!;
                IsOpaque = shader.IsOpaque;
                Whole = new byte[count * 4];
                shader.Shade(x, y, Whole);

                byte[] pieces = new byte[count * 4];
                int done = 0;
                int step = 1;
                while (done < count)
                {
                    int n = Math.Min(step, count - done);
                    shader.Shade(x + done, y, pieces.AsSpan(done * 4, n * 4));
                    done += n;
                    step = (step % 5) + 1;
                }

                CollectionAssert.AreEqual(Whole, pieces);
            }

            base.FillPath(context, command);
            FillRuns = context.Fills.Compositor.FillRuns;
            BlendRuns = context.Fills.Compositor.BlendRuns;
        }

        internal long FillRuns { get; private set; }

        internal long BlendRuns { get; private set; }
    }

    // A materializer that returns an image of a size and content that the test chooses, and records what it was asked for.
    private sealed class FakeMaterializer(Func<Size2I, Size2I> resultSize, Func<int, int, Size2I, Pixel> pixel) : IImageMaterializer, IDisposable
    {
        private readonly ResourceBudget _budget = new(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()), CancellationToken.None);

        internal List<Size2I> Requests { get; } = [];

        public void Dispose()
        {
            _budget.Dispose();
        }

        public MaterializedImage Materialize(ImageResource image, Size2I targetPixelSize, CancellationToken cancellationToken = default)
        {
            Requests.Add(targetPixelSize);
            Size2I size = resultSize(targetPixelSize);
            int stride = (size.Width * 4) + 8;
            RentedBuffer<byte> buffer = _budget.Buffers.Rent<byte>(stride * size.Height);
            buffer.Span.Clear();
            for (int y = 0; y < size.Height; y++)
            {
                for (int x = 0; x < size.Width; x++)
                {
                    Pixel p = pixel(x, y, size);
                    int o = (y * stride) + (x * 4);
                    buffer.Span[o] = p.R;
                    buffer.Span[o + 1] = p.G;
                    buffer.Span[o + 2] = p.B;
                    buffer.Span[o + 3] = p.A;
                }
            }

            return new MaterializedImage(buffer, size, stride);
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

    private static PaintId Solid(DisplayListBuilder builder, float r, float g, float b)
    {
        return builder.AddPaint(new SolidPaint(new ColorF(r, g, b, 1f)));
    }

    // A tile sub-list that fills the left part of the tile, from x = 0 to a right edge, with red; it reaches beyond the top and the bottom
    // of the tile, so that the rows of the tile are all full.
    private static SubListId LeftBand(DisplayListBuilder builder, float right)
    {
        DisplayListBuilder sub = builder.BeginSubList();
        sub.FillPath(sub.AddPath(Rectangle(0f, -2f, right, 30f)), Solid(sub, 1f, 0f, 0f));
        return sub.EndSubList();
    }

    private static DisplayList Page(int width, int height, Func<DisplayListBuilder, PaintId> paint, Matrix3x2? current = null, Rectangle2? fill = null)
    {
        var builder = new DisplayListBuilder(new SizeF(width, height));
        PaintId id = paint(builder);
        Rectangle2 area = fill ?? new Rectangle2(0f, 0f, width, height);
        if (current is { } transform)
        {
            builder.PushTransform(transform);
        }

        builder.FillPath(builder.AddPath(Rectangle(area.Left, area.Top, area.Right, area.Bottom)), id);
        if (current is not null)
        {
            builder.PopTransform();
        }

        return builder.Build();
    }

    private readonly record struct Rectangle2(float Left, float Top, float Right, float Bottom);

    private static PatternPaint BandPattern(DisplayListBuilder builder, float tile, float band, Matrix3x2? transform = null)
    {
        return PatternPaint.FromSubList(LeftBand(builder, band), new RectangleF(0f, 0f, tile, tile), transform);
    }

    // The columns of one 7-pixel tile of a band of half the tile: three full columns, one of about half coverage, three clear ones.
    private static void AssertSevenColumnTile(Func<int, Pixel> at, int firstColumn, int redColumns, bool mirrored)
    {
        for (int c = 0; c < 7; c++)
        {
            int column = mirrored ? 6 - c : c;
            Pixel pixel = at(firstColumn + column);
            if (c < redColumns)
            {
                Assert.AreEqual(s_red, pixel, $"column {c}");
            }
            else if (c == redColumns)
            {
                Assert.IsTrue(pixel.A is >= 127 and <= 129 && pixel.R == pixel.A && pixel.G == 0 && pixel.B == 0, $"column {c}: {pixel}");
            }
            else
            {
                Assert.AreEqual(s_clear, pixel, $"column {c}");
            }
        }
    }

    // ------------------------------------------------------------------ tile size

    [TestMethod]
    public void RoundTileSize_ChangesTheScaleByAtMostHalfAPixel()
    {
        for (double extent = 0.5; extent < 300.0; extent += 0.0137)
        {
            int size = PatternTileRenderer.RoundTileSize(extent);
            Assert.IsTrue(Math.Abs(size - extent) <= 0.5 + 1e-9, $"{extent} -> {size}");
        }

        Assert.AreEqual(7, PatternTileRenderer.RoundTileSize(7.3));
        Assert.AreEqual(8, PatternTileRenderer.RoundTileSize(7.5), "half rounds up");
        Assert.AreEqual(7, PatternTileRenderer.RoundTileSize(6.5));
        Assert.AreEqual(1, PatternTileRenderer.RoundTileSize(0.2), "a tile has at least one pixel");
        Assert.AreEqual(1, PatternTileRenderer.RoundTileSize(1.49));
    }

    // ------------------------------------------------------------------ integer wrap

    [TestMethod]
    [DataRow(0)]
    [DataRow(128)]
    public void ASevenPointThreeHatchTile_RepeatedOverHundredTiles_GivesIdenticalTilesAndNoSeam(int simdWidth)
    {
        using var harness = new Harness(700, 14, simdWidth: simdWidth);
        DisplayList page = Page(700, 14, b => b.AddPaint(BandPattern(b, 7.3f, 3.65f)));

        new CommandExecutor().RenderToSurface(page, harness.Context);

        // The tile is 7 x 7 pixels (7.3 rounded half up) and its band reaches 3.65 x 7 / 7.3 = 3.5 pixels: three full columns, one half
        // column and three clear ones, and every one of the 100 repeats is a copy of the first, seam columns included.
        for (int y = 0; y < 14; y++)
        {
            for (int tile = 0; tile < 100; tile++)
            {
                AssertSevenColumnTile(x => harness.At(x, y), tile * 7, 3, mirrored: false);
                for (int c = 0; c < 7; c++)
                {
                    Assert.AreEqual(harness.At(c, 0), harness.At((tile * 7) + c, y), $"tile {tile}, column {c}, row {y}");
                }
            }
        }
    }

    [TestMethod]
    public void TheTileGridStartsAtTheOriginRoundedHalfUpToAWholePixel()
    {
        // The pattern origin is at x = 10.49: floor(10.49 + 0.5) = 10, so tile column 0 is device column 10 and also column 3 and 17.
        using (var harness = new Harness(40, 7))
        {
            new CommandExecutor().RenderToSurface(Page(40, 7, b => b.AddPaint(BandPattern(b, 7.3f, 3.65f, Matrix3x2.CreateTranslation(10.49f, 0f)))), harness.Context);

            Assert.AreEqual(s_red, harness.At(10, 3));
            Assert.AreEqual(s_red, harness.At(3, 3));
            Assert.AreEqual(s_red, harness.At(17, 3));
            Assert.AreEqual(s_clear, harness.At(9, 3), "column 6 of the tile before");
            Assert.AreEqual(s_clear, harness.At(14, 3));
        }

        // At x = 10.5 the origin rounds up to 11.
        using (var harness = new Harness(40, 7))
        {
            new CommandExecutor().RenderToSurface(Page(40, 7, b => b.AddPaint(BandPattern(b, 7.3f, 3.65f, Matrix3x2.CreateTranslation(10.5f, 0f)))), harness.Context);

            Assert.AreEqual(s_red, harness.At(11, 3));
            Assert.AreEqual(s_clear, harness.At(10, 3));
            Assert.AreEqual(s_red, harness.At(4, 3));
        }
    }

    [TestMethod]
    public void TheTileSizeFollowsThePatternAndCurrentScale_AndRepeatsWithItsWholePixelPeriod()
    {
        // A tile of 2.45 pt under a scale of 3 is 7.35 device pixels, which is 7: the repeat has the period 7, not 7.35, so the red column 0
        // is found again at 693 and the band of the 100th tile is where the first was.
        using var harness = new Harness(700, 15);
        DisplayList page = Page(700, 15, b => b.AddPaint(BandPattern(b, 2.45f, 1.2f)), Matrix3x2.CreateScale(3f), new Rectangle2(0f, 0f, 233.4f, 5f));

        new CommandExecutor().RenderToSurface(page, harness.Context);

        for (int tile = 0; tile < 99; tile++)
        {
            for (int c = 0; c < 3; c++)
            {
                Assert.AreEqual(s_red, harness.At((tile * 7) + c, 4), $"tile {tile}, column {c}");
            }

            for (int c = 4; c < 7; c++)
            {
                Assert.AreEqual(s_clear, harness.At((tile * 7) + c, 4), $"tile {tile}, column {c}");
            }
        }
    }

    [TestMethod]
    public void ANegativeScaleMirrorsTheTile()
    {
        // Scale (-1, 1): tile space runs to the left of the origin, so tile column 0 is the one next to x = 0 on its left, and the band
        // sits in the last three columns of each tile (device columns 4, 5 and 6 of the period).
        using var harness = new Harness(70, 7);
        DisplayList page = Page(70, 7, b => b.AddPaint(BandPattern(b, 7.3f, 3.65f, Matrix3x2.CreateScale(-1f, 1f))));

        new CommandExecutor().RenderToSurface(page, harness.Context);

        for (int tile = 0; tile < 10; tile++)
        {
            AssertSevenColumnTile(x => harness.At(x, 2), tile * 7, 3, mirrored: true);
        }
    }

    [TestMethod]
    public void TheTileContentIsClippedToTheTile_AndDoesNotBleedIntoTheNeighbours()
    {
        // The sub-list fills x from 6 to 30 of an 8 x 8 tile: only the last two columns of each tile are painted.
        using var harness = new Harness(32, 8);
        DisplayList page = Page(
            32,
            8,
            b =>
            {
                DisplayListBuilder sub = b.BeginSubList();
                sub.FillPath(sub.AddPath(Rectangle(6f, 0f, 30f, 8f)), Solid(sub, 1f, 0f, 0f));
                return b.AddPaint(PatternPaint.FromSubList(sub.EndSubList(), new RectangleF(0f, 0f, 8f, 8f)));
            });

        new CommandExecutor().RenderToSurface(page, harness.Context);

        for (int x = 0; x < 32; x++)
        {
            Assert.AreEqual(x % 8 >= 6 ? s_red : s_clear, harness.At(x, 3), $"column {x}");
        }
    }

    [TestMethod]
    public void ATileThatDrawsASubListWithDrawList_PlacesItUnderItsMatrix()
    {
        using var harness = new Harness(32, 8);
        DisplayList page = Page(
            32,
            8,
            b =>
            {
                DisplayListBuilder inner = b.BeginSubList();
                inner.FillPath(inner.AddPath(Rectangle(0f, 0f, 2f, 8f)), Solid(inner, 0f, 0f, 1f));
                SubListId innerId = inner.EndSubList();
                DisplayListBuilder tile = b.BeginSubList();
                tile.DrawList(innerId, Matrix3x2.CreateTranslation(4f, 0f));
                return b.AddPaint(PatternPaint.FromSubList(tile.EndSubList(), new RectangleF(0f, 0f, 8f, 8f)));
            });

        new CommandExecutor().RenderToSurface(page, harness.Context);

        for (int x = 0; x < 32; x++)
        {
            Assert.AreEqual(x % 8 is 4 or 5 ? s_blue : s_clear, harness.At(x, 5), $"column {x}");
        }
    }

    [TestMethod]
    public void AnOpaqueTile_GivesAnOpaqueShaderThatTakesTheFillFastPath()
    {
        using var harness = new Harness(32, 8);
        var executor = new ShadeProbeExecutor(5, 2, 20);
        DisplayList page = Page(
            32,
            8,
            b =>
            {
                DisplayListBuilder sub = b.BeginSubList();
                sub.FillPath(sub.AddPath(Rectangle(0f, 0f, 4f, 8f)), Solid(sub, 1f, 0f, 0f));
                sub.FillPath(sub.AddPath(Rectangle(4f, 0f, 8f, 8f)), Solid(sub, 0f, 0f, 1f));
                return b.AddPaint(PatternPaint.FromSubList(sub.EndSubList(), new RectangleF(0f, 0f, 8f, 8f)));
            });

        executor.RenderToSurface(page, harness.Context);

        Assert.AreEqual(true, executor.IsOpaque);
        Assert.IsTrue(executor.FillRuns > 0, "an opaque shader overwrites a run of full coverage");
        Assert.AreEqual(0, executor.BlendRuns);

        // The shader of row 2 from column 5: tile columns 5, 6, 7 (blue), then 0 to 3 (red), 4 to 7 (blue) and so on.
        for (int i = 0; i < 20; i++)
        {
            int column = (5 + i) % 8;
            Pixel expected = column < 4 ? s_red : s_blue;
            Assert.AreEqual(expected, new Pixel(executor.Whole[4 * i], executor.Whole[(4 * i) + 1], executor.Whole[(4 * i) + 2], executor.Whole[(4 * i) + 3]), $"pixel {i}");
        }

        for (int x = 0; x < 32; x++)
        {
            Assert.AreEqual(x % 8 < 4 ? s_red : s_blue, harness.At(x, 0), $"column {x}");
        }
    }

    [TestMethod]
    public void TheShaderOfAWrapMappingGivesTheSameBytesForAnySegmentationOfARow()
    {
        using var harness = new Harness(64, 16);
        var executor = new ShadeProbeExecutor(-9, 3, 77);
        DisplayList page = Page(64, 16, b => b.AddPaint(BandPattern(b, 7.3f, 3.65f, Matrix3x2.CreateTranslation(2.5f, 1.25f))));

        executor.RenderToSurface(page, harness.Context);

        // Device column -9 is tile column floorMod(-9 - 3, 7) = 2 (the origin 2.5 rounds half up to 3): red, then one half column.
        Assert.AreEqual(77 * 4, executor.Whole.Length);
        Assert.AreEqual(255, executor.Whole[0]);
        Assert.AreEqual(255, executor.Whole[3]);
        Assert.AreEqual(false, executor.IsOpaque);
    }

    // ------------------------------------------------------------------ rotated and skewed mappings

    private static Pixel Reference(double x, double y, double tile, double angle)
    {
        // The pattern transform is a rotation: a device point d is p = d x R^-1 in tile space, with R = [c s; -s c] in the row-vector
        // convention. The left half of each tile is red and the right half blue.
        double c = Math.Cos(angle);
        double s = Math.Sin(angle);
        double u = (x * c) + (y * s);
        double f = u - (tile * Math.Floor(u / tile));
        return f < tile / 2.0 ? s_red : s_blue;
    }

    [TestMethod]
    public void AFortyFiveDegreePattern_MatchesAnAnalyticFourTimesSupersampledReferenceAwayFromTileEdges()
    {
        const double Tile = 24.0;
        const double Angle = Math.PI / 4.0;
        using var harness = new Harness(96, 96);
        DisplayList page = Page(
            96,
            96,
            b =>
            {
                DisplayListBuilder sub = b.BeginSubList();
                sub.FillPath(sub.AddPath(Rectangle(0f, 0f, 12f, 24f)), Solid(sub, 1f, 0f, 0f));
                sub.FillPath(sub.AddPath(Rectangle(12f, 0f, 24f, 24f)), Solid(sub, 0f, 0f, 1f));
                return b.AddPaint(PatternPaint.FromSubList(sub.EndSubList(), new RectangleF(0f, 0f, 24f, 24f), Matrix3x2.CreateRotation((float)Angle)));
            });

        new CommandExecutor().RenderToSurface(page, harness.Context);

        int interior = 0;
        int edge = 0;
        double edgeError = 0.0;
        for (int y = 0; y < 96; y++)
        {
            for (int x = 0; x < 96; x++)
            {
                // The 4 x 4 supersampled reference: the mean colour of 16 analytic samples inside the pixel.
                double red = 0.0;
                double blue = 0.0;
                for (int j = 0; j < 4; j++)
                {
                    for (int i = 0; i < 4; i++)
                    {
                        Pixel sample = Reference(x + ((i + 0.5) / 4.0), y + ((j + 0.5) / 4.0), Tile, Angle);
                        red += sample.R;
                        blue += sample.B;
                    }
                }

                var reference = new Pixel((byte)Math.Round(red / 16.0), 0, (byte)Math.Round(blue / 16.0), 255);

                // A pixel is in the interior when every point within 1.5 pixels of its centre has the colour of its centre: there the
                // four texels that the bilinear filter reads are pure, so the pattern must agree with the reference to two steps.
                bool pure = true;
                Pixel centre = Reference(x + 0.5, y + 0.5, Tile, Angle);
                for (int j = -2; j <= 2 && pure; j++)
                {
                    for (int i = -2; i <= 2 && pure; i++)
                    {
                        pure = Reference(x + 0.5 + (i * 0.75), y + 0.5 + (j * 0.75), Tile, Angle) == centre;
                    }
                }

                Pixel actual = harness.At(x, y);
                double error = Math.Max(Math.Abs(actual.R - reference.R), Math.Abs(actual.B - reference.B));
                Assert.AreEqual(255, actual.A, $"{x},{y}: the tile is opaque");
                if (pure)
                {
                    interior++;
                    Assert.IsTrue(error <= 2.0, $"{x},{y}: {actual} against {reference}");
                }
                else
                {
                    edge++;
                    edgeError += error;
                }
            }
        }

        // Most pixels are far from an edge; the pixels that are not are blurred by the bilinear filter, by design, never to a wrong colour.
        Assert.IsTrue(interior > edge, $"{interior} interior pixels, {edge} edge pixels");
        Assert.IsTrue(edgeError / edge <= 60.0, $"mean error at the edges {edgeError / edge}");
    }

    [TestMethod]
    public void ARotatedPattern_SamplesTheSameValueForAnySegmentationOfARow()
    {
        using var harness = new Harness(64, 64);
        var executor = new ShadeProbeExecutor(3, 20, 41);
        DisplayList page = Page(
            64,
            64,
            b =>
            {
                DisplayListBuilder sub = b.BeginSubList();
                sub.FillPath(sub.AddPath(Rectangle(0f, 0f, 5f, 12f)), Solid(sub, 1f, 0f, 0f));
                sub.FillPath(sub.AddPath(Rectangle(5f, 0f, 12f, 12f)), Solid(sub, 0f, 1f, 0f));
                return b.AddPaint(PatternPaint.FromSubList(sub.EndSubList(), new RectangleF(0f, 0f, 12f, 12f), new Matrix3x2(0.9f, 0.4f, -0.3f, 1.1f, 2f, 3f)));
            });

        executor.RenderToSurface(page, harness.Context);

        Assert.AreEqual(true, executor.IsOpaque);
        for (int i = 0; i < 41; i++)
        {
            Assert.IsTrue(executor.Whole[(4 * i) + 3] == 255, $"pixel {i}");
        }
    }

    [TestMethod]
    public void ARotatedTileKeepsItsSeamsInterpolated_NoPixelIsEverTransparentInAnOpaquePattern()
    {
        using var harness = new Harness(80, 80);
        DisplayList page = Page(
            80,
            80,
            b =>
            {
                DisplayListBuilder sub = b.BeginSubList();
                sub.FillPath(sub.AddPath(Rectangle(0f, 0f, 9.7f, 9.7f)), Solid(sub, 0.2f, 0.4f, 0.6f));
                return b.AddPaint(PatternPaint.FromSubList(sub.EndSubList(), new RectangleF(0f, 0f, 9.7f, 9.7f), Matrix3x2.CreateRotation(0.6f)));
            });

        new CommandExecutor().RenderToSurface(page, harness.Context);

        // One flat colour fills the tile, so wrap addressing makes every pixel, those on the seams included, that colour exactly.
        for (int y = 0; y < 80; y++)
        {
            for (int x = 0; x < 80; x++)
            {
                Assert.AreEqual(new Pixel(51, 102, 153, 255), harness.At(x, y), $"{x},{y}");
            }
        }
    }

    // ------------------------------------------------------------------ the cache

    [TestMethod]
    public void ARepeatedFill_HitsTheTileCache_AndANewDeviceSizeRendersAnotherTile()
    {
        using var harness = new Harness(64, 16);
        var builder = new DisplayListBuilder(new SizeF(64, 16));
        PaintId paint = builder.AddPaint(BandPattern(builder, 8f, 4f));
        PathId path = builder.AddPath(Rectangle(0f, 0f, 16f, 8f));
        builder.FillPath(path, paint);
        builder.PushTransform(Matrix3x2.CreateTranslation(16f, 0f));
        builder.FillPath(path, paint);
        builder.PopTransform();
        builder.PushTransform(Matrix3x2.CreateScale(2f, 1f));
        builder.FillPath(path, paint);
        builder.PopTransform();
        var executor = new CacheProbeExecutor();

        executor.RenderToSurface(builder.Build(), harness.Context);

        // The first fill renders the 8 x 8 tile; the second is the same tile at a translation, so it hits; the third is 16 x 8 pixels.
        CollectionAssert.AreEqual(new[] { (1, 0, 1), (1, 1, 1), (2, 1, 2) }, executor.Counts.ToArray());

        // The tiles went back to the pool with the page: only the target surface is still rented.
        Assert.AreEqual(1, harness.Pool.OutstandingCount);
    }

    [TestMethod]
    public void PaintsThatDifferOnlyInTheirTransform_ShareOneTile()
    {
        using var harness = new Harness(64, 16);
        var builder = new DisplayListBuilder(new SizeF(64, 16));
        SubListId band = LeftBand(builder, 4f);
        PaintId first = builder.AddPaint(PatternPaint.FromSubList(band, new RectangleF(0f, 0f, 8f, 8f)));
        PaintId second = builder.AddPaint(PatternPaint.FromSubList(band, new RectangleF(0f, 0f, 8f, 8f), Matrix3x2.CreateTranslation(3f, 0f)));
        builder.FillPath(builder.AddPath(Rectangle(0f, 0f, 16f, 8f)), first);
        builder.FillPath(builder.AddPath(Rectangle(16f, 0f, 32f, 8f)), second);
        var executor = new CacheProbeExecutor();

        executor.RenderToSurface(builder.Build(), harness.Context);

        // A different pattern transform is another paint, but the tile it needs has the same content, rectangle and device size.
        CollectionAssert.AreEqual(new[] { (1, 0, 1), (1, 1, 1) }, executor.Counts.ToArray());
        Assert.AreEqual(s_red, harness.At(0, 2));
        Assert.AreEqual(s_clear, harness.At(5, 2));
        Assert.AreEqual(s_red, harness.At(19, 2), "the origin of the second paint is at 3: column 16 + 3");
    }

    // ------------------------------------------------------------------ image tiles

    private static PaintId ImagePattern(DisplayListBuilder builder, float tile, Matrix3x2? transform = null)
    {
        ImageId image = builder.AddImage(ImageResource.CreateRaster(BlobId.Compute("pattern tile"u8), ImageFormat.Png, new Size2I(4, 4), 72f, 72f));
        return builder.AddPaint(PatternPaint.FromImage(image, new RectangleF(0f, 0f, tile, tile), transform));
    }

    // An opaque gradient of distinct values: red grows with x, green with y.
    private static Pixel Ramp(int x, int y, Size2I size)
    {
        return new Pixel((byte)(x * 30), (byte)(y * 20), 90, 255);
    }

    [TestMethod]
    public void AnImageTile_IsMaterializedAtTheDeviceSizeAndRepeated()
    {
        using var materializer = new FakeMaterializer(static size => size, Ramp);
        using var harness = new Harness(24, 16, materializer: materializer);
        DisplayList page = Page(24, 16, b => ImagePattern(b, 8f));

        new CommandExecutor().RenderToSurface(page, harness.Context);

        Assert.AreEqual(new Size2I(8, 8), materializer.Requests.Single());
        for (int y = 0; y < 16; y++)
        {
            for (int x = 0; x < 24; x++)
            {
                Assert.AreEqual(Ramp(x % 8, y % 8, new Size2I(8, 8)), harness.At(x, y), $"{x},{y}");
            }
        }
    }

    [TestMethod]
    public void AnImageTileOfAnotherSizeThanAskedFor_IsScaledOntoTheTile()
    {
        // The materializer returns a quarter of the pixels, a flat colour, so that the bilinear resample is exact whatever its weights.
        using var materializer = new FakeMaterializer(static size => new Size2I(size.Width / 2, size.Height / 2), static (x, y, size) => new Pixel(10, 20, 30, 255));
        using var harness = new Harness(16, 16, materializer: materializer);
        DisplayList page = Page(16, 16, b => ImagePattern(b, 8f));

        new CommandExecutor().RenderToSurface(page, harness.Context);

        Assert.AreEqual(new Size2I(8, 8), materializer.Requests.Single());
        for (int y = 0; y < 16; y++)
        {
            for (int x = 0; x < 16; x++)
            {
                Assert.AreEqual(new Pixel(10, 20, 30, 255), harness.At(x, y), $"{x},{y}");
            }
        }
    }

    [TestMethod]
    public void AnImageTileUnderANegativeScale_IsMirrored()
    {
        using var materializer = new FakeMaterializer(static size => size, Ramp);
        using var harness = new Harness(16, 8, materializer: materializer);
        DisplayList page = Page(16, 8, b => ImagePattern(b, 8f, Matrix3x2.CreateScale(-1f, 1f)));

        new CommandExecutor().RenderToSurface(page, harness.Context);

        // The tile covers device columns -8 to 0; its image column 0 is next to x = 0 on the left, so device column 7 shows image column 0
        // (tile column 7 of the period) and device column 0 shows image column 7.
        for (int x = 0; x < 16; x++)
        {
            Assert.AreEqual(Ramp(7 - (x % 8), 3, new Size2I(8, 8)), harness.At(x, 3), $"column {x}");
        }
    }

    [TestMethod]
    public void AnImageTileWithoutAMaterializer_DrawsNothingAndReportsPS2504()
    {
        using var harness = new Harness(16, 8);
        DisplayList page = Page(16, 8, b => ImagePattern(b, 8f));

        new CommandExecutor().RenderToSurface(page, harness.Context);

        Assert.AreEqual(s_clear, harness.At(3, 3));
        Diagnostic diagnostic = harness.WithCode("PS2504").Single();
        Assert.AreEqual(DiagnosticSeverity.Warning, diagnostic.Severity);
    }

    // ------------------------------------------------------------------ nothing, limits, the legacy factory

    [TestMethod]
    public void ASingularPaintSpace_DrawsNothing()
    {
        using var harness = new Harness(16, 8);
        var pattern = PatternPaint.FromSubList(new SubListId(0), new RectangleF(0f, 0f, 8f, 8f), Matrix3x2.CreateScale(0f, 1f));

        Assert.IsFalse(ShaderFactory.TryCreate(harness.Context, pattern, Matrix3x2.Identity, out SpanSource source));
        Assert.IsNull(source.Shader);

        // The same pattern is singular under a current transform that collapses an axis.
        var valid = PatternPaint.FromSubList(new SubListId(0), new RectangleF(0f, 0f, 8f, 8f));
        Assert.IsFalse(ShaderFactory.TryCreate(harness.Context, valid, new Matrix3x2(0f, 0f, 0f, 1f, 0f, 0f), out _));
    }

    [TestMethod]
    public void TheFactoryWithoutAContext_DrawsNoPatterns()
    {
        var pattern = PatternPaint.FromSubList(new SubListId(0), new RectangleF(0f, 0f, 8f, 8f));

        Assert.IsFalse(ShaderFactory.TryCreate(pattern, Matrix3x2.Identity, out _));
    }

    [TestMethod]
    public void ATileWithMorePixelsThanTheLayerLimit_DrawsNothingAndReportsPS2502()
    {
        using var harness = new Harness(32, 8, RasterLimits.Default with { MaxRasterLayerPixels = 40 });
        DisplayList page = Page(32, 8, b => b.AddPaint(BandPattern(b, 7.3f, 3.65f)));

        new CommandExecutor().RenderToSurface(page, harness.Context);

        for (int x = 0; x < 32; x++)
        {
            Assert.AreEqual(s_clear, harness.At(x, 2));
        }

        Diagnostic diagnostic = harness.WithCode("PS2502").Single();
        var arguments = diagnostic.Arguments.ToDictionary(static p => p.Key, static p => p.Value);
        Assert.AreEqual("MaxRasterLayerPixels", arguments["limit"]);
        Assert.AreEqual("40", arguments["configured"]);
        Assert.AreEqual("49", arguments["observed"]);
        Assert.AreEqual("7x7", arguments["tile"]);
    }

    [TestMethod]
    public void ATileWiderThanTheRenderDimensionLimit_DrawsNothingAndReportsPS2502()
    {
        using var harness = new Harness(32, 8);
        DisplayList page = Page(32, 8, b => PatternPaintOf(b, 40000f, 8f));

        new CommandExecutor().RenderToSurface(page, harness.Context);

        Assert.AreEqual(s_clear, harness.At(2, 2));
        var arguments = harness.WithCode("PS2502").Single().Arguments.ToDictionary(static p => p.Key, static p => p.Value);
        Assert.AreEqual("MaxRenderDimension", arguments["limit"]);
        Assert.AreEqual("40000", arguments["observed"]);
        Assert.AreEqual(1, harness.Pool.OutstandingCount);
    }

    [TestMethod]
    public void ATileThatIsFullyTransparent_DrawsNothing()
    {
        using var harness = new Harness(16, 8);
        DisplayList page = Page(
            16,
            8,
            b =>
            {
                DisplayListBuilder sub = b.BeginSubList();
                sub.FillPath(sub.AddPath(Rectangle(1f, 1f, 3f, 3f)), b.AddPaint(new SolidPaint(new ColorF(1f, 0f, 0f, 0f))));
                return b.AddPaint(PatternPaint.FromSubList(sub.EndSubList(), new RectangleF(0f, 0f, 8f, 8f)));
            });

        new CommandExecutor().RenderToSurface(page, harness.Context);

        Assert.AreEqual(s_clear, harness.At(2, 2));
    }

    private static PaintId PatternPaintOf(DisplayListBuilder builder, float width, float height)
    {
        return builder.AddPaint(PatternPaint.FromSubList(LeftBand(builder, 2f), new RectangleF(0f, 0f, width, height)));
    }
}
