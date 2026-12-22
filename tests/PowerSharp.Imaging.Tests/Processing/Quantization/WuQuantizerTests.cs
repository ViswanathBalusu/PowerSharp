// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Threading;
using PowerSharp.Imaging.Processing.Quantization;
using PowerSharp.Primitives.Colors;
using PowerSharp.Testing;

namespace PowerSharp.Imaging.Tests.Processing.Quantization;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-590")]
public sealed class WuQuantizerTests
{
    [TestMethod]
    public void AtMostMaxColours_MapLosslessly_EvenWithinOneHistogramCell()
    {
        // The first three colours share one 5-bit cell.
        Rgba32[] pixels = [new(1, 2, 3, 255), new(2, 2, 3, 255), new(7, 7, 7, 255), new(250, 0, 9, 255), new(1, 2, 3, 255)];
        using RasterImage source = Image(pixels);

        using IndexedImage result = WuQuantizer.Quantize(source, 4);

        Assert.AreEqual(4, result.PaletteCount);
        AssertPixels(pixels, result);
    }

    [TestMethod]
    public void AFullPaletteOfColours_IsKeptExactly()
    {
        var pixels = new Rgba32[256];
        for (int i = 0; i < pixels.Length; i++)
        {
            pixels[i] = new Rgba32((byte)i, (byte)(255 - i), 7, 255);
        }

        using RasterImage source = Image(pixels);

        using IndexedImage result = WuQuantizer.Quantize(source);

        Assert.AreEqual(256, result.PaletteCount);
        AssertPixels(pixels, result);
    }

    [TestMethod]
    public void MoreColours_ThePaletteHoldsTheBoxMeans_InCreationOrder()
    {
        // Two clusters on the red axis: the older box keeps the dark one. Its mean is (10 + 3 × 20) ÷ 4 = 17.5, rounded to 18.
        using RasterImage source = Image(
            [new(240, 0, 0, 255), new(10, 0, 0, 255), new(20, 0, 0, 255), new(20, 0, 0, 255), new(20, 0, 0, 255), new(200, 0, 0, 255)]);

        using IndexedImage result = WuQuantizer.Quantize(source, 2);

        Assert.AreEqual(2, result.PaletteCount);
        Assert.AreEqual(new Rgba32(18, 0, 0, 255), result.GetColor(0));
        Assert.AreEqual(new Rgba32(220, 0, 0, 255), result.GetColor(1));
        CollectionAssert.AreEqual(new byte[] { 1, 0, 0, 0, 0, 1 }, result.Indices.GetRowSpan(0).ToArray());
    }

    [TestMethod]
    public void TheNextSplit_IsTheOneThatReducesTheVarianceMost()
    {
        // Red 0 and 255 are cut apart first. Then the green pair (100 apart) gains more than the blue pair (40 apart).
        using RasterImage source = Image(
            [new(0, 0, 0, 255), new(0, 100, 0, 255), new(255, 0, 0, 255), new(255, 0, 40, 255)]);

        using IndexedImage result = WuQuantizer.Quantize(source, 3);

        Assert.AreEqual(new Rgba32(0, 0, 0, 255), result.GetColor(0));
        Assert.AreEqual(new Rgba32(255, 0, 20, 255), result.GetColor(1));
        Assert.AreEqual(new Rgba32(0, 100, 0, 255), result.GetColor(2));
    }

    [TestMethod]
    public void APhotograph_UsesEveryEntry_MapsToTheNearest_AndGivesTheGoldenPalette()
    {
        using RasterImage source = Photograph();

        using IndexedImage result = WuQuantizer.Quantize(source, 16);
        using IndexedImage again = WuQuantizer.Quantize(source, 16);

        Assert.AreEqual(16, result.PaletteCount);
        CollectionAssert.AreEqual(result.Palette.ToArray(), again.Palette.ToArray());
        double error = 0;
        for (int y = 0; y < source.Height; y++)
        {
            ReadOnlySpan<byte> row = source.GetRowSpan(y);
            for (int x = 0; x < source.Width; x++)
            {
                int nearest = 0;
                int distance = int.MaxValue;
                for (int i = 0; i < result.PaletteCount; i++)
                {
                    Rgba32 c = result.GetColor(i);
                    int d = Square(row[x * 3] - c.R) + Square(row[(x * 3) + 1] - c.G) + Square(row[(x * 3) + 2] - c.B);
                    if (d < distance)
                    {
                        (nearest, distance) = (i, d);
                    }
                }

                Assert.AreEqual(nearest, result.Indices.GetRowSpan(y)[x]);
                error += distance;
            }
        }

        // 16 entries over two smooth ramps: far below the error of one mean colour.
        Assert.IsLessThan(1500, error / (source.Width * source.Height));
        Assert.AreEqual("156DE545E7BEAEB2", Convert.ToHexString(SHA256.HashData(result.Palette.Span))[..16]);
    }

    [TestMethod]
    public void WithAThreshold_AlphaIsBinarized_AndTheTransparentEntryIsLast()
    {
        using RasterImage source = Image([new(10, 20, 30, 127), new(10, 20, 30, 128), new(99, 99, 99, 0)]);

        using IndexedImage result = WuQuantizer.Quantize(source, 8, alphaThreshold: 128);

        Assert.AreEqual(2, result.PaletteCount);
        Assert.AreEqual(new Rgba32(10, 20, 30, 255), result.GetColor(0));
        Assert.AreEqual(new Rgba32(0, 0, 0, 0), result.GetColor(1));
        CollectionAssert.AreEqual(new byte[] { 1, 0, 1 }, result.Indices.GetRowSpan(0).ToArray());
    }

    [TestMethod]
    public void WithAThreshold_TheTransparentEntryCountsInMaxColours()
    {
        using RasterImage source = Image([new(0, 0, 0, 255), new(128, 0, 0, 255), new(255, 0, 0, 255), new(0, 0, 0, 0)]);

        using IndexedImage result = WuQuantizer.Quantize(source, 3, alphaThreshold: 128);

        Assert.AreEqual(3, result.PaletteCount);
        Assert.AreEqual(new Rgba32(0, 0, 0, 0), result.GetColor(2));
        Assert.AreEqual(2, result.Indices.GetRowSpan(0)[3]);
    }

    [TestMethod]
    public void WithoutAThreshold_AlphaIsKeptPerEntry()
    {
        Rgba32[] few = [new(10, 20, 30, 1), new(10, 20, 30, 128), new(10, 20, 30, 255), new(0, 0, 0, 0)];
        using RasterImage source = Image(few);
        using IndexedImage exact = WuQuantizer.Quantize(source, 4);
        AssertPixels(few, exact);

        // Four colours for three entries: a box entry has the mean alpha of its pixels.
        using RasterImage many = Image([new(0, 0, 0, 100), new(1, 0, 0, 200), new(255, 0, 0, 40), new(0, 0, 0, 0)]);
        using IndexedImage result = WuQuantizer.Quantize(many, 3);
        Assert.AreEqual(new Rgba32(1, 0, 0, 150), result.GetColor(0));
        Assert.AreEqual(new Rgba32(255, 0, 0, 40), result.GetColor(1));
        Assert.AreEqual(new Rgba32(0, 0, 0, 0), result.GetColor(2));
    }

    [TestMethod]
    public void AFullyTransparentImage_HasOneEntry()
    {
        using RasterImage source = Image([new(1, 2, 3, 0), new(4, 5, 6, 0)]);

        using IndexedImage result = WuQuantizer.Quantize(source, 256, alphaThreshold: 128);

        Assert.AreEqual(1, result.PaletteCount);
        Assert.AreEqual(new Rgba32(0, 0, 0, 0), result.GetColor(0));
    }

    [TestMethod]
    public void BadArguments_AreRejected_AndCancellationStops()
    {
        using RasterImage source = Image([new(1, 2, 3, 255)]);
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => WuQuantizer.Quantize(source, 1));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => WuQuantizer.Quantize(source, 257));
        _ = Assert.Throws<OperationCanceledException>(() => WuQuantizer.Quantize(source, cancellationToken: new CancellationToken(true)));
    }

    private static int Square(int value)
    {
        return value * value;
    }

    private static RasterImage Image(Rgba32[] pixels)
    {
        var image = RasterImage.Create(pixels.Length, 1, PixelFormat.Rgba32);
        Span<byte> row = image.GetRowSpan(0);
        for (int i = 0; i < pixels.Length; i++)
        {
            (row[i * 4], row[(i * 4) + 1], row[(i * 4) + 2], row[(i * 4) + 3]) = (pixels[i].R, pixels[i].G, pixels[i].B, pixels[i].A);
        }

        return image;
    }

    private static void AssertPixels(Rgba32[] expected, IndexedImage actual)
    {
        for (int i = 0; i < expected.Length; i++)
        {
            Assert.AreEqual(expected[i], actual.GetColor(actual.Indices.GetRowSpan(0)[i]), $"pixel {i}");
        }
    }

    // Two smooth ramps with a little integer noise, as a sky over ground.
    private static RasterImage Photograph()
    {
        var image = RasterImage.Create(96, 64, PixelFormat.Rgb24);
        for (int y = 0; y < 64; y++)
        {
            Span<byte> row = image.GetRowSpan(y);
            for (int x = 0; x < 96; x++)
            {
                int noise = ((x * 7) + (y * 13)) % 11;
                bool sky = y < 32;
                row[x * 3] = (byte)(sky ? 40 + x + noise : 90 + (x / 2) + noise);
                row[(x * 3) + 1] = (byte)(sky ? 90 + (2 * y) + noise : 160 - y + noise);
                row[(x * 3) + 2] = (byte)(sky ? 200 + noise : 30 + x + noise);
            }
        }

        return image;
    }
}


