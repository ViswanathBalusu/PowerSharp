// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Images.Effects;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Imaging.Processing;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Colors;
using PowerSharp.Testing;

namespace PowerSharp.Imaging.Tests.Materialization;

/// <summary>T14.15.01: the steps of the materializer (spec 14 section 6.13.1) against the same steps taken by hand, the bucket sizes and the padding.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class MaterializerPipelineTests
{
    [TestMethod]
    [Requirement("FR-IMG-632")]
    public void TheBucket_IsTheCroppedSizeHalvedWhileBothSidesCoverTheTarget()
    {
        using var store = new BlobStore();
        ImageResource image = Add(store, Noise(97, 41));
        var materializer = new ImageMaterializer(new ImageMaterializerOptions { Blobs = store });
        for (int width = 1; width <= 120; width += 7)
        {
            for (int height = 1; height <= 60; height += 5)
            {
                // The largest divisor 1, 2, 4, ... that leaves both sides at least as large as asked; sides are rounded up.
                int divisor = 1;
                while (97 >= width * divisor * 2 && 41 >= height * divisor * 2)
                {
                    divisor *= 2;
                }

                using MaterializedImage result = materializer.Materialize(image, new Size2I(width, height));
                Assert.AreEqual(new Size2I((97 + divisor - 1) / divisor, (41 + divisor - 1) / divisor), result.Size, $"{width}x{height}");
            }
        }
    }

    [TestMethod]
    [Requirement("FR-IMG-630")]
    [Requirement("FR-IMG-634")]
    [Requirement("RR-IMG-020")]
    public void TheResult_IsThatOfTheStepsTakenByHand()
    {
        using var store = new BlobStore();
        using RasterImage source = Noise(64, 48);
        ImageResource image = Add(store, source, new RectangleF(0.25f, 0.25f, 0.5f, 0.5f), ImageEffectChain.Create(new GrayscaleEffect()));
        using MaterializedImage result = new ImageMaterializer(new ImageMaterializerOptions { Blobs = store }).Materialize(image, new Size2I(8, 6));

        using var cropped = RasterImage.Create(32, 24, PixelFormat.Rgba32);
        for (int y = 0; y < 24; y++)
        {
            ReadOnlySpan<byte> from = source.GetRowSpan(y + 12).Slice(16 * 4, 32 * 4);
            Span<byte> to = cropped.GetRowSpan(y);
            for (int i = 0; i < to.Length; i += 4)
            {
                // As PowerPoint: the colour is read after 8-bit premultiplication, and the gray is truncated.
                int alpha = from[i + 3];
                int Read(byte channel)
                {
                    return alpha == 255 ? channel : alpha == 0 ? 0 : Math.Min((((channel * alpha) + 127) / 255) * 255 / alpha, 255);
                }

                byte gray = (byte)(((2125 * Read(from[i])) + (7154 * Read(from[i + 1])) + (721 * Read(from[i + 2]))) / 10000);
                (to[i], to[i + 1], to[i + 2], to[i + 3]) = (gray, gray, gray, from[i + 3]);
            }
        }

        using RasterImage premultiplied = PixelConverter.Convert(cropped, PixelFormat.Rgba32Premultiplied);
        using RasterImage expected = Resampler.Resample(premultiplied, 8, 6);
        Assert.AreEqual(new Size2I(8, 6), result.Size);
        for (int y = 0; y < 6; y++)
        {
            CollectionAssert.AreEqual(expected.GetRowSpan(y).ToArray(), result.Pixels.Slice(y * result.Stride, 8 * 4).ToArray(), $"row {y}");
        }
    }

    [TestMethod]
    [Requirement("FR-IMG-630")]
    public void ANegativeCrop_PadsWithTransparentPixelsOnEverySide()
    {
        using var store = new BlobStore();
        using RasterImage source = Noise(8, 4);

        // A quarter of the width and half of the height on each side: 2 columns and 2 rows.
        ImageResource image = Add(store, source, new RectangleF(-0.25f, -0.5f, 1.5f, 2f));
        using MaterializedImage result = new ImageMaterializer(new ImageMaterializerOptions { Blobs = store }).Materialize(image, new Size2I(12, 8));
        Assert.AreEqual(new Size2I(12, 8), result.Size);
        for (int y = 0; y < 8; y++)
        {
            for (int x = 0; x < 12; x++)
            {
                bool inside = x is >= 2 and < 10 && y is >= 2 and < 6;
                byte alpha = result.Pixels[(y * result.Stride) + (x * 4) + 3];
                Assert.AreEqual(inside ? source.GetRowSpan(y - 2)[((x - 2) * 4) + 3] : (byte)0, alpha, $"{x},{y}");
            }
        }
    }

    internal static RasterImage Noise(int width, int height)
    {
        var image = RasterImage.Create(width, height, PixelFormat.Rgba32);
        uint state = 1;
        for (int y = 0; y < height; y++)
        {
            Span<byte> row = image.GetRowSpan(y);
            for (int i = 0; i < row.Length; i++)
            {
                state = (state * 1_664_525) + 1_013_904_223;
                row[i] = (byte)(state >> 24);
            }
        }

        return image;
    }

    internal static ImageResource Add(BlobStore store, RasterImage image, RectangleF? crop = null, ImageEffectChain? effects = null)
    {
        using var stream = new MemoryStream();
        image.Encode(stream, new PngEncoderOptions());
        return ImageResource.CreateRaster(
            store.Add(stream.ToArray()), Graphics.Images.ImageFormat.Png, new Size2I(image.Width, image.Height), crop: crop, effects: effects);
    }
}
