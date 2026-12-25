// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Images.Effects;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paints.Evaluation;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Raster.Execution;
using PowerSharp.Rendering.Raster.Surfaces;
using PowerSharp.Rendering.Tests.Raster.Images;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Rendering.Tests.Raster.Paints;

/// <summary>
/// The image paint (T25.03.08, FR-RAS-138): the tiles of <see cref="TileMapping"/>, their alignment and mirroring, and filtering over the seams.
/// Expected texels come from the reference grid of the display list; filtered ones are weighted by hand from four of them.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-RAS-138")]
public sealed class ImagePaintShaderTests
{
    private const int PageSize = 64;
    private const int Columns = 3;
    private const int Rows = 2;

    // One texel covers four pixels, so that a tile is 12 by 8 pixels.
    private const float Texel = 4f;

    public static IEnumerable<object[]> Modes()
    {
        foreach (ImageTileMode mode in Enum.GetValues<ImageTileMode>())
        {
            yield return [mode, ImageInterpolation.Nearest];
            yield return [mode, ImageInterpolation.Bilinear];
        }
    }

    public static IEnumerable<object[]> Alignments()
    {
        foreach (ImageAlignment alignment in Enum.GetValues<ImageAlignment>())
        {
            yield return [alignment];
        }
    }

    [TestMethod]
    [DynamicData(nameof(Modes))]
    public void EveryTileMode_FollowsTheReferenceGrid(ImageTileMode mode, ImageInterpolation interpolation)
    {
        // The box is moved so that the pixels show the tiles -1, 0, 1 and 2 in both directions.
        var box = new RectangleF(0, 0, 48, 32);
        var shift = Matrix3x2.CreateTranslation(12, 8);
        byte[] pixels = Render(mode, ImageAlignment.TopLeft, box, shift, interpolation);
        AssertPixels(pixels, new TileMapping(mode, ImageAlignment.TopLeft, new RectangleF(-12, -8, 48, 32), new SizeF(Columns, Rows), Texel, Texel), box, shift, interpolation);
    }

    [TestMethod]
    [DynamicData(nameof(Alignments))]
    public void EveryAlignment_PlacesTheFirstTile(ImageAlignment alignment)
    {
        var box = new RectangleF(5, 3, 46, 42);
        foreach (ImageTileMode mode in new[] { ImageTileMode.None, ImageTileMode.FlipXY })
        {
            byte[] pixels = Render(mode, alignment, box, Matrix3x2.Identity, ImageInterpolation.Nearest);
            AssertPixels(pixels, new TileMapping(mode, alignment, box, new SizeF(Columns, Rows), Texel, Texel), box, Matrix3x2.Identity, ImageInterpolation.Nearest);
        }
    }

    [TestMethod]
    public void MirroredTiles_AreContinuousOverTheirSeams()
    {
        byte[] pixels = Render(ImageTileMode.FlipXY, ImageAlignment.TopLeft, new RectangleF(0, 0, 48, 32), Matrix3x2.Identity, ImageInterpolation.Bilinear);
        for (int i = 0; i < 32; i++)
        {
            Assert.AreEqual(ImageTestSupport.Pixel(pixels, PageSize, 11, i), ImageTestSupport.Pixel(pixels, PageSize, 12, i));
            Assert.AreEqual(ImageTestSupport.Pixel(pixels, PageSize, i, 7), ImageTestSupport.Pixel(pixels, PageSize, i, 8));
        }
    }

    [TestMethod]
    public void FarTiles_KeepTheirPlace()
    {
        // A million and one tiles away the grid still starts at a tile edge and has the parity of an odd tile.
        var shift = Matrix3x2.CreateTranslation(-12f * 1_000_001, 0);
        byte[] far = Render(ImageTileMode.FlipX, ImageAlignment.TopLeft, new RectangleF(0, 0, 48, 32), shift, ImageInterpolation.Nearest);
        byte[] near = Render(ImageTileMode.FlipX, ImageAlignment.TopLeft, new RectangleF(0, 0, 48, 32), Matrix3x2.CreateTranslation(-12, 0), ImageInterpolation.Nearest);
        Assert.AreEqual(ImageTestSupport.Pixel(near, PageSize, 6, 2), ImageTestSupport.Pixel(far, PageSize, 6, 2));
    }

    [TestMethod]
    public void MissingPixels_PaintNothingAndAreReported()
    {
        var sink = new CollectingDiagnosticsSink();
        DisplayList page = Page(ImageTileMode.Tile, ImageAlignment.TopLeft, new RectangleF(0, 0, 48, 32), Matrix3x2.Identity);
        byte[] pixels = ImageTestSupport.Render(page, PageSize, materializer: null, sink);
        Assert.IsFalse(pixels.AsSpan().ContainsAnyExcept((byte)0));
        Assert.HasCount(1, sink.Diagnostics);
        Assert.AreEqual("PS2504", sink.Diagnostics[0].Code.Value);
    }

    [TestMethod]
    public void AFillOverlayOfTheImage_IsAppliedWithThePaintOfThePage()
    {
        DisplayList page = ImageTestSupport.Page(PageSize, builder =>
        {
            PaintId overlay = builder.AddPaint(new SolidPaint(new ColorF(0, 0, 1, 1)));
            ImageId image = builder.AddImage(Image(ImageEffectChain.Create(new FillOverlayImageEffect(overlay, BlendMode.Multiply))));
            builder.FillPath(builder.AddPath(Rectangle(new RectangleF(0, 0, 12, 8))), builder.AddPaint(new ImagePaint(image, scaleX: Texel, scaleY: Texel)));
        });
        using var materializer = new TexelMaterializer();
        byte[] pixels = ImageTestSupport.Render(page, PageSize, materializer);

        // Multiplied by blue, only the blue channel of a texel stays.
        (_, _, int blue, _) = TexelColor(0, 0);
        Assert.AreEqual((0, 0, blue, 255), ImageTestSupport.Pixel(pixels, PageSize, 0, 0));
        Assert.IsTrue(materializer.Images.TrueForAll(static image => image.Effects.Count == 0));
    }

    private static void AssertPixels(byte[] pixels, TileMapping grid, RectangleF box, Matrix3x2 shift, ImageInterpolation interpolation)
    {
        for (int y = 0; y < PageSize; y++)
        {
            for (int x = 0; x < PageSize; x++)
            {
                double px = x + 0.5;
                double py = y + 0.5;
                (double R, double G, double B, double A) expected = default;
                double tx = px - shift.M31;
                double ty = py - shift.M32;
                if (px > box.Left && px < box.Right && py > box.Top && py < box.Bottom && grid.Map(tx, ty).IsCovered)
                {
                    expected = interpolation == ImageInterpolation.Nearest ? Lookup(grid, tx, ty) : Filter(grid, tx, ty);
                }

                (int R, int G, int B, int A) actual = ImageTestSupport.Pixel(pixels, PageSize, x, y);
                string at = $"({x}, {y})";
                Assert.AreEqual(expected.R, actual.R, 1.01, at);
                Assert.AreEqual(expected.G, actual.G, 1.01, at);
                Assert.AreEqual(expected.B, actual.B, 1.01, at);
                Assert.AreEqual(expected.A, actual.A, 1.01, at);
            }
        }
    }

    // The texel that the reference grid finds; beyond the edges of a single tile the nearest one inside.
    private static (double R, double G, double B, double A) Lookup(TileMapping grid, double x, double y)
    {
        if (grid.Mode == ImageTileMode.None)
        {
            x = Math.Clamp(x, grid.OriginX + 0.01, grid.OriginX + grid.TileWidth - 0.01);
            y = Math.Clamp(y, grid.OriginY + 0.01, grid.OriginY + grid.TileHeight - 0.01);
        }

        TileSample sample = grid.Map(x, y);
        (int r, int g, int b, int a) = TexelColor((int)(sample.X / Texel), (int)(sample.Y / Texel));
        return (r, g, b, a);
    }

    private static (double R, double G, double B, double A) Filter(TileMapping grid, double x, double y)
    {
        // The centre of the texel up and to the left of the point, on the grid of texels that continues over the tiles.
        double column = ((x - grid.OriginX) / Texel) - 0.5;
        double row = ((y - grid.OriginY) / Texel) - 0.5;
        double fx = column - Math.Floor(column);
        double fy = row - Math.Floor(row);
        double cx = grid.OriginX + ((Math.Floor(column) + 0.5) * Texel);
        double cy = grid.OriginY + ((Math.Floor(row) + 0.5) * Texel);
        (double R, double G, double B, double A) sum = default;
        for (int i = 0; i < 4; i++)
        {
            double weight = ((i & 1) == 0 ? 1 - fx : fx) * (i < 2 ? 1 - fy : fy);
            (double r, double g, double b, double a) = Lookup(grid, cx + ((i & 1) * Texel), cy + ((i >> 1) * Texel));
            sum = (sum.R + (r * weight), sum.G + (g * weight), sum.B + (b * weight), sum.A + (a * weight));
        }

        return sum;
    }

    private static (int R, int G, int B, int A) TexelColor(int column, int row)
    {
        return (40 + (column * 90), 30 + (row * 180), 200 - (column * 50) - (row * 40), 255);
    }

    private static byte[] Render(ImageTileMode mode, ImageAlignment alignment, RectangleF box, Matrix3x2 transform, ImageInterpolation interpolation)
    {
        using var materializer = new TexelMaterializer();
        using var budget = new ResourceBudget(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()), CancellationToken.None);
        using var pool = new SurfacePool(budget);
        using Surface target = pool.Rent(PageSize, PageSize);
        var context = new RenderContext(pool, target, budget, RasterLimits.Default, interpolationOverride: interpolation)
        {
            ImageMaterializer = materializer,
        };
        new CommandExecutor().RenderToSurface(Page(mode, alignment, box, transform), context);
        byte[] pixels = new byte[PageSize * PageSize * 4];
        for (int y = 0; y < PageSize; y++)
        {
            target.GetRow(y)[..(PageSize * 4)].CopyTo(pixels.AsSpan(y * PageSize * 4));
        }

        return pixels;
    }

    private static DisplayList Page(ImageTileMode mode, ImageAlignment alignment, RectangleF box, Matrix3x2 transform)
    {
        return ImageTestSupport.Page(PageSize, builder =>
        {
            var paint = new ImagePaint(builder.AddImage(Image()), mode, alignment, Texel, Texel, transform);
            builder.FillPath(builder.AddPath(Rectangle(box)), builder.AddPaint(paint));
        });
    }

    private static ImageResource Image(ImageEffectChain? effects = null)
    {
        // 72 DPI: one pixel is one point.
        return ImageResource.CreateRaster(BlobId.Compute("texels"u8), ImageFormat.Png, new Size2I(Columns, Rows), 72, 72, effects: effects);
    }

    private static Path Rectangle(RectangleF box)
    {
        return new PathBuilder()
            .MoveTo(new Vector2(box.Left, box.Top))
            .LineTo(new Vector2(box.Right, box.Top))
            .LineTo(new Vector2(box.Right, box.Bottom))
            .LineTo(new Vector2(box.Left, box.Bottom))
            .Close()
            .ToPath();
    }

    // Returns the image in its own size, whatever is asked for, in rows with padding.
    private sealed class TexelMaterializer : IImageMaterializer, IDisposable
    {
        private readonly ResourceBudget _budget = new(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()), CancellationToken.None);

        internal List<ImageResource> Images { get; } = [];

        public void Dispose()
        {
            _budget.Dispose();
        }

        public MaterializedImage Materialize(ImageResource image, Size2I targetPixelSize, CancellationToken cancellationToken = default)
        {
            Images.Add(image);
            const int Stride = (Columns * 4) + 8;
            RentedBuffer<byte> buffer = _budget.Buffers.Rent<byte>(Stride * Rows);
            buffer.Span.Clear();
            for (int i = 0; i < Columns * Rows; i++)
            {
                (int r, int g, int b, int a) = TexelColor(i % Columns, i / Columns);
                Span<byte> pixel = buffer.Span[((i / Columns * Stride) + (i % Columns * 4))..];
                (pixel[0], pixel[1], pixel[2], pixel[3]) = ((byte)r, (byte)g, (byte)b, (byte)a);
            }

            return new MaterializedImage(buffer, new Size2I(Columns, Rows), Stride);
        }
    }
}
