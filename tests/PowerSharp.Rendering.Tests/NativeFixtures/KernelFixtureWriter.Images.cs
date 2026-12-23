// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Numerics;
using System.Text;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Images;
using PowerSharp.Imaging;
using PowerSharp.Imaging.Processing;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Raster.Common;
using PowerSharp.Rendering.Raster.Effects;
using PowerSharp.Rendering.Raster.Images;
using PowerSharp.Rendering.Raster.Surfaces;
using PowerSharp.Rendering.Tests.Raster.Images;

namespace PowerSharp.Rendering.Tests.NativeFixtures;

/// <content>
/// Images (S26.08) and distance transforms (T26.07.04); the tests in <c>native/crates/ps-image/tests</c> and <c>native/crates/ps-compose/tests/image_cmd.rs</c> read the inputs from the files.
/// </content>
internal static partial class KernelFixtureWriter
{
    private const int ImageSide = 48;

    private static readonly (float Scale, Size2I Size)[] s_scaledImages = [(0.25f, new Size2I(131, 97)), (1f, new Size2I(31, 23)), (4f, new Size2I(9, 7))];

    /// <summary><c>sampling.txt</c>.</summary>
    public static string Sampling()
    {
        var text = new StringBuilder(64 * 1024);
        int index = 0;
        foreach ((float scale, Size2I size) in s_scaledImages)
        {
            foreach (Matrix3x2 turn in new[] { Matrix3x2.Identity, Matrix3x2.CreateRotation(0.5f), new Matrix3x2(1f, 0.15f, -0.5f, 1f, 0f, 0f) })
            {
                foreach (RectangleF part in new RectangleF[] { new(0, 0, 1, 1), new(0.21f, 0.13f, 0.5f, 0.64f) })
                {
                    foreach (ImageInterpolation mode in Enum.GetValues<ImageInterpolation>())
                    {
                        Matrix3x2 device = Matrix3x2.CreateScale(size.Width * part.Width, size.Height * part.Height) * turn * Matrix3x2.CreateScale(scale) * Matrix3x2.CreateTranslation(9.3f, 6.7f);
                        float opacity = index % 3 == 0 ? 0.6f : 1f;
                        if (mode != ImageInterpolation.HighQuality)
                        {
                            text.Append(CultureInfo.InvariantCulture, $"sample.{index} {mode} {size.Width} {size.Height} {Hex(device)} {Hex(part)} => {Sampled(mode, size, device, part):x16}\n");
                        }

                        text.Append(CultureInfo.InvariantCulture, $"draw.{index++} {mode} {size.Width} {size.Height} {Hex(device)} {Hex(part)} {Hex([opacity])} => {Drawn(mode, size, device, part, opacity):x16}\n");
                    }
                }
            }
        }

        // Both sides of the scale of one half from which smaller copies are used.
        foreach (float scale in new[] { 0.51f, 0.49f, 0.25f, 0.1f })
        {
            var size = new Size2I(131, 97);
            var whole = new RectangleF(0, 0, 1, 1);
            Matrix3x2 device = Matrix3x2.CreateScale(size.Width, size.Height) * Matrix3x2.CreateRotation(0.2f) * Matrix3x2.CreateScale(scale) * Matrix3x2.CreateTranslation(12.3f, -4.6f);
            text.Append(CultureInfo.InvariantCulture, $"draw.{index++} {ImageInterpolation.HighQuality} {size.Width} {size.Height} {Hex(device)} {Hex(whole)} {Hex([1f])} => {Drawn(ImageInterpolation.HighQuality, size, device, whole, 1f):x16}\n");
        }

        // The levels of a whole image and of a part of it, each side down to one pixel.
        index = 0;
        foreach ((Size2I size, (int X, int Y, int Width, int Height) part) in new[]
        {
            (new Size2I(32, 32), (0, 0, 32, 32)), (new Size2I(33, 17), (0, 0, 33, 17)), (new Size2I(1, 9), (0, 0, 1, 9)), (new Size2I(40, 30), (3, 5, 21, 11)),
        })
        {
            using var budget = new ResourceBudget(ResourceLimits.Server, new DiagnosticsReporter(DiagnosticsSinks.Null), CancellationToken.None);
            using var materializer = new TextureMaterializer(size);
            using MaterializedImage image = materializer.Materialize(Raster(size), size);
            using var pyramid = new MipPyramid(budget.Buffers, image, part.X, part.Y, part.Width, part.Height);
            for (int wanted = 1; wanted <= 7; wanted++)
            {
                int level = wanted;
                (ReadOnlyMemory<byte> pixels, _, int width, int height) = pyramid.Level(ref level);
                text.Append(CultureInfo.InvariantCulture, $"mip.{index++} {size.Width} {size.Height} {part.X} {part.Y} {part.Width} {part.Height} {wanted} => {level} {width} {height} {SumPixels(FnvOffset, pixels.Span[..(width * height * 4)]):x16}\n");
            }
        }

        return text.ToString();
    }

    /// <summary><c>edt.txt</c>.</summary>
    public static string DistanceTransforms()
    {
        var text = new StringBuilder(16 * 1024);
        var sequence = new Sequence(67);
        using var budget = new ResourceBudget(ResourceLimits.Server, new DiagnosticsReporter(DiagnosticsSinks.Null), CancellationToken.None);
        for (int i = 0; i < 40; i++)
        {
            // From no source at all to one in every second pixel.
            ulong odds = i == 0 ? 0 : 2 + ((ulong)i * 3);
            const int Side = 16;
            long[] grid = new long[Side * Side];
            var mask = new StringBuilder();
            for (int y = 0; y < Side; y++)
            {
                int row = 0;
                for (int x = 0; x < Side; x++)
                {
                    bool isSource = odds != 0 && sequence.Below(odds) == 0;
                    grid[(y * Side) + x] = isSource ? 0 : EuclideanDistanceTransform.Infinity;
                    row |= isSource ? 1 << x : 0;
                }

                mask.Append(CultureInfo.InvariantCulture, $"{row:x4}");
            }

            EuclideanDistanceTransform.Transform(grid, Side, Side, budget);
            ulong sum = FnvOffset;
            foreach (long distance in grid)
            {
                sum = Fnv(sum, (ulong)distance);
            }

            text.Append(CultureInfo.InvariantCulture, $"edt.{i} {mask} => {grid[0]} {sum:x16}\n");
        }

        return text.ToString();
    }

    /// <summary><c>resample.txt</c>.</summary>
    public static string Resampling()
    {
        var text = new StringBuilder(32 * 1024);
        (int Width, int Height)[] sizes =
        [
            (1, 1), (1, 7), (9, 1), (2, 2), (3, 5), (4, 4), (8, 8), (13, 9), (16, 5), (17, 31), (24, 24), (31, 17), (32, 8), (33, 33), (40, 3), (47, 29), (5, 50), (64, 40), (71, 2), (100, 75),
        ];
        int index = 0;
        foreach ((int width, int height) in sizes)
        {
            foreach (ResampleFilter filter in Enum.GetValues<ResampleFilter>())
            {
                Append(width, height, filter, (width * 2) + 3, (height * 3) - 1);
                Append(width, height, filter, System.Math.Max(1, width / 3), System.Math.Max(1, height * 2 / 5));
            }

            Append(width, height, ResampleFilter.Lanczos3, 1, 1);
            Append(width, height, ResampleFilter.Triangle, width, height);
        }

        return text.ToString();

        void Append(int width, int height, ResampleFilter filter, int toWidth, int toHeight)
        {
            using RasterImage source = TextureImage(width, height);
            using RasterImage result = Resampler.Resample(source, toWidth, toHeight, filter);
            ulong sum = FnvOffset;
            for (int y = 0; y < toHeight; y++)
            {
                sum = SumPixels(sum, result.GetRowSpan(y)[..(toWidth * 4)]);
            }

            text.Append(CultureInfo.InvariantCulture, $"resample.{index++} {width} {height} {(int)filter} {toWidth} {toHeight} => {sum:x16}\n");
        }
    }

    /// <summary><c>blur.txt</c>.</summary>
    public static string Blurs()
    {
        var text = new StringBuilder(16 * 1024);
        using var budget = new ResourceBudget(ResourceLimits.Server, new DiagnosticsReporter(DiagnosticsSinks.Null), CancellationToken.None);
        using var pool = new SurfacePool(budget);
        using Surface page = pool.Rent(1, 1);
        var context = new RenderContext(pool, page, budget, RasterLimits.Default);
        int index = 0;
        foreach (float sigma in new[] { 0.5f, 0.75f, 1f, 1.5f, 2f, 3f, 4.7f, 6.3f, 7.99f, 8f, 8.01f, 9f, 12.5f, 20f, 40f })
        {
            foreach ((int width, int height) in new[] { (24, 17), (5, 40), (70, 1), (1, 1) })
            {
                using Surface surface = pool.Rent(width, height);
                byte[] pixels = new byte[width * height * 4];
                Texture(pixels, width);
                Blur(surface, y => pixels.AsSpan(y * width * 4, width * 4), sigma);
                ulong sum = FnvOffset;
                for (int y = 0; y < height; y++)
                {
                    sum = SumPixels(sum, surface.GetRow(y)[..(width * 4)]);
                }

                text.Append(CultureInfo.InvariantCulture, $"blur.{index} {width} {height} {Hex([sigma])} => {sum:x16}\n");
            }

            // Where all rows are the same the vertical pass changes nothing, except near the ends of the image. The middle row is that of one axis alone.
            const int Width = 30;
            int reach = (int)System.Math.Ceiling(4 * sigma) + 4;
            byte[] row = new byte[Width * 4];
            Texture(row, Width);
            using Surface tall = pool.Rent(Width, (2 * reach) + 1);
            Blur(tall, _ => row, sigma);
            text.Append(CultureInfo.InvariantCulture, $"axis.{index++} {Width} 1 {Hex([sigma])} => {SumPixels(FnvOffset, tall.GetRow(reach)[..(Width * 4)]):x16}\n");
        }

        return text.ToString();

        void Blur(Surface surface, RowSource rows, float sigma)
        {
            for (int y = 0; y < surface.Height; y++)
            {
                rows(y).CopyTo(surface.GetRow(y));
            }

            var bounds = new LayerRect(0, 0, surface.Width, surface.Height);
            GaussianBlur.Blur(context, surface, bounds, surface, bounds, sigma);
        }
    }

    private delegate Span<byte> RowSource(int y);

    private static ImageResource Raster(Size2I size)
    {
        return ImageResource.CreateRaster(BlobId.Compute("texture"u8), ImageFormat.Png, size, 96, 96);
    }

    private static RasterImage TextureImage(int width, int height)
    {
        byte[] pixels = new byte[width * height * 4];
        Texture(pixels, width);
        var image = RasterImage.Create(width, height, PixelFormat.Rgba32Premultiplied);
        for (int y = 0; y < height; y++)
        {
            pixels.AsSpan(y * width * 4, width * 4).CopyTo(image.GetRowSpan(y));
        }

        return image;
    }

    private static ulong Sampled(ImageInterpolation mode, Size2I size, Matrix3x2 device, RectangleF part)
    {
        byte[] texels = new byte[size.Width * size.Height * 4];
        Texture(texels, size.Width);
        Assert.IsTrue(ImageMapping.TryCreate(device, part, size, out ImageMapping mapping));
        var grid = new TexelGrid(
            texels,
            size.Width * 4,
            new TexelAddressing(mapping.FirstColumn, mapping.LastColumn, TexelAddressMode.Clamp),
            new TexelAddressing(mapping.FirstRow, mapping.LastRow, TexelAddressMode.Clamp));
        ulong sum = FnvOffset;
        Span<byte> pixel = stackalloc byte[4];
        for (int y = 0; y < ImageSide; y++)
        {
            for (int x = 0; x < ImageSide; x++)
            {
                mapping.Map(x, y, out double u, out double v);
                Samplers.Sample(mode, in grid, u, v, pixel);
                sum = SumPixels(sum, pixel);
            }
        }

        return sum;
    }

    private static ulong Drawn(ImageInterpolation mode, Size2I size, Matrix3x2 device, RectangleF part, float opacity)
    {
        using var materializer = new TextureMaterializer(size);
        DisplayList page = ImageTestSupport.Page(ImageSide, builder => builder.DrawImage(builder.AddImage(Raster(size)), device, part, mode, opacity));
        return SumPixels(FnvOffset, ImageTestSupport.Render(page, ImageSide, materializer));
    }
}
