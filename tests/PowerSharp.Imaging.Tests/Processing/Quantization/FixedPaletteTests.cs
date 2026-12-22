// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Colors;
using PowerSharp.Testing;

namespace PowerSharp.Imaging.Tests.Processing.Quantization;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-591")]
public sealed class FixedPaletteTests
{
    private static readonly QuantizeOptions s_fixed = new() { Quantizer = QuantizerKind.Fixed };

    [TestMethod]
    public void DefaultPalette_Is216WebColoursThen40Grays()
    {
        using RasterImage source = Image(new Rgba32(0, 0, 0, 255));

        using IndexedImage result = ImageProcessor.Quantize(source, s_fixed);

        Assert.AreEqual(256, result.PaletteCount);
        Assert.AreEqual(new Rgba32(0, 0, 51, 255), result.GetColor(1));
        Assert.AreEqual(new Rgba32(51, 102, 153, 255), result.GetColor(51));
        Assert.AreEqual(new Rgba32(255, 255, 255, 255), result.GetColor(215));
        Assert.AreEqual(new Rgba32(6, 6, 6, 255), result.GetColor(216));
        Assert.AreEqual(new Rgba32(249, 249, 249, 255), result.GetColor(255));
    }

    [TestMethod]
    public void DefaultPalette_MapsBoundaryColours()
    {
        // (3, 3, 3) is as far from black as from the gray 6, so the lower index wins; (128, 128, 128) is nearest to the gray 131.
        using RasterImage source = Image(new(3, 3, 3, 255), new(4, 4, 4, 255), new(128, 128, 128, 255), new(51, 102, 153, 255), new(255, 255, 255, 255));

        using IndexedImage result = ImageProcessor.Quantize(source, s_fixed);

        CollectionAssert.AreEqual(new byte[] { 0, 216, 236, 51, 215 }, result.Indices.GetRowSpan(0).ToArray());
    }

    [TestMethod]
    public void CallerPalette_TiesGoToTheLowerIndex_AlsoWithDifferentAlpha()
    {
        Rgba32[] palette = [new(2, 0, 0, 100), new(0, 0, 0, 255), new(2, 0, 0, 255)];
        using RasterImage source = Image(new(1, 0, 0, 255), new(2, 0, 0, 255), new(0, 0, 0, 255));

        using IndexedImage result = ImageProcessor.Quantize(source, s_fixed with { Palette = palette });

        CollectionAssert.AreEqual(new byte[] { 0, 0, 1 }, result.Indices.GetRowSpan(0).ToArray());
    }

    [TestMethod]
    public void TransparentPixels_GetATransparentEntry()
    {
        using RasterImage source = Image(new(255, 255, 255, 10), new(255, 255, 255, 200));

        using IndexedImage defaults = ImageProcessor.Quantize(source, s_fixed with { AlphaThreshold = 128 });
        using IndexedImage appended = ImageProcessor.Quantize(source, s_fixed with { AlphaThreshold = 128, Palette = [new(255, 255, 255, 255)] });

        CollectionAssert.AreEqual(new byte[] { 255, 215 }, defaults.Indices.GetRowSpan(0).ToArray());
        Assert.AreEqual(default, defaults.GetColor(255));
        CollectionAssert.AreEqual(new byte[] { 1, 0 }, appended.Indices.GetRowSpan(0).ToArray());
        Assert.AreEqual(2, appended.PaletteCount);
    }

    [TestMethod]
    public void RandomColours_MatchABruteForceSearch()
    {
        var random = new Random(7);
        var pixels = new Rgba32[500];
        for (int i = 0; i < pixels.Length; i++)
        {
            pixels[i] = new Rgba32((byte)random.Next(256), (byte)random.Next(256), (byte)random.Next(256), 255);
        }

        using RasterImage source = Image(pixels);
        using IndexedImage result = ImageProcessor.Quantize(source, s_fixed);

        ReadOnlySpan<byte> indices = result.Indices.GetRowSpan(0);
        for (int i = 0; i < pixels.Length; i++)
        {
            int best = 0;
            int bestDistance = int.MaxValue;
            for (int entry = 0; entry < result.PaletteCount; entry++)
            {
                Rgba32 c = result.GetColor(entry);
                int distance = Square(c.R - pixels[i].R) + Square(c.G - pixels[i].G) + Square(c.B - pixels[i].B);
                if (distance < bestDistance)
                {
                    (best, bestDistance) = (entry, distance);
                }
            }

            Assert.AreEqual(best, indices[i], pixels[i].ToString());
        }
    }

    [TestMethod]
    public void Options_AreValidated_AndTheWuQuantizerTakesNoPalette()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new QuantizeOptions { MaxColors = 1 });
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new QuantizeOptions { Palette = [] });
        using RasterImage source = Image(new Rgba32(0, 0, 0, 255));
        Assert.ThrowsExactly<ArgumentException>(() => ImageProcessor.Quantize(source, new QuantizeOptions { Palette = [default] }));
    }

    private static int Square(int value)
    {
        return value * value;
    }

    private static RasterImage Image(params Rgba32[] pixels)
    {
        var image = RasterImage.Create(pixels.Length, 1, PixelFormat.Rgba32);
        Span<byte> row = image.GetRowSpan(0);
        for (int i = 0; i < pixels.Length; i++)
        {
            (row[i * 4], row[(i * 4) + 1], row[(i * 4) + 2], row[(i * 4) + 3]) = (pixels[i].R, pixels[i].G, pixels[i].B, pixels[i].A);
        }

        return image;
    }
}
