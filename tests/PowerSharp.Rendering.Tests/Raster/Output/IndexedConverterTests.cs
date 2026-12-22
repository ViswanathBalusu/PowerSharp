// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading;
using PowerSharp.Imaging;
using PowerSharp.Imaging.Processing;
using PowerSharp.Rendering.Raster.Output.PostProcessing;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Raster.Output;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-RAS-302")]
public sealed class IndexedConverterTests
{
    private static readonly int[] s_alphas = [0, 127, 128, 255];

    private static RasterImage Rgba(int width, int height, Func<int, int, (int R, int G, int B, int A)> pixel)
    {
        var image = RasterImage.Create(width, height, PixelFormat.Rgba32, 150, 150, null);
        for (int y = 0; y < height; y++)
        {
            Span<byte> row = image.GetRowSpan(y);
            for (int x = 0; x < width; x++)
            {
                (int r, int g, int b, int a) = pixel(x, y);
                (row[x * 4], row[(x * 4) + 1], row[(x * 4) + 2], row[(x * 4) + 3]) = ((byte)r, (byte)g, (byte)b, (byte)a);
            }
        }

        return image;
    }

    private static byte[] Expand(ConvertedPixels pixels)
    {
        using RasterImage rgba = PixelConverter.Convert(pixels.Image, PixelFormat.Rgba32, pixels.Palette.Span);
        return OutputPages.Bytes(rgba);
    }

    [TestMethod]
    [DataRow(PixelFormat.Indexed8, 256)]
    [DataRow(PixelFormat.Indexed4, 16)]
    public void ManyColours_FitThePalette_AndTheResultIsRepeatable(PixelFormat format, int colours)
    {
        using RasterImage source = Rgba(64, 63, static (x, y) => (x * 4, y * 4, (x + y) * 2, 255));
        ConvertedPixels first = IndexedConverter.Quantize(source, format, DitherKind.FloydSteinberg, false, CancellationToken.None);
        ConvertedPixels second = IndexedConverter.Quantize(source, format, DitherKind.FloydSteinberg, false, CancellationToken.None);
        using (first.Image)
        using (second.Image)
        {
            Assert.AreEqual(format, first.Image.PixelFormat);
            Assert.IsLessThanOrEqualTo(colours * 4, first.Palette.Length);
            Assert.AreEqual(150.0, first.Image.DpiX);
            Assert.IsTrue(first.Palette.Span.SequenceEqual(second.Palette.Span));
            CollectionAssert.AreEqual(OutputPages.Bytes(first.Image), OutputPages.Bytes(second.Image));
        }
    }

    [TestMethod]
    [DataRow(DitherKind.None)]
    [DataRow(DitherKind.FloydSteinberg)]
    public void SixteenColours_AreKeptExactly_AtAnOddWidth(DitherKind dither)
    {
        using RasterImage source = Rgba(7, 5, static (x, y) => ((x + (y * 7)) % 16 * 17, 3, 200, 255));
        ConvertedPixels result = IndexedConverter.Quantize(source, PixelFormat.Indexed4, dither, false, CancellationToken.None);
        using (result.Image)
        {
            CollectionAssert.AreEqual(OutputPages.Bytes(source), Expand(result));
        }
    }

    [TestMethod]
    public void Dithering_ChangesQuantizedPixels()
    {
        using RasterImage source = Rgba(64, 64, static (x, y) => (x * 4, x * 4, y * 4, 255));
        ConvertedPixels plain = IndexedConverter.Quantize(source, PixelFormat.Indexed4, DitherKind.None, false, CancellationToken.None);
        ConvertedPixels dithered = IndexedConverter.Quantize(source, PixelFormat.Indexed4, DitherKind.Bayer8x8, false, CancellationToken.None);
        using (plain.Image)
        using (dithered.Image)
        {
            Assert.IsTrue(plain.Palette.Span.SequenceEqual(dithered.Palette.Span));
            CollectionAssert.AreNotEqual(OutputPages.Bytes(plain.Image), OutputPages.Bytes(dithered.Image));
        }
    }

    [TestMethod]
    public void Transparency_IsOneEntry_FromAlpha128()
    {
        using RasterImage source = Rgba(4, 1, static (x, _) => (10, 20, 30, s_alphas[x]));
        ConvertedPixels result = IndexedConverter.Quantize(source, PixelFormat.Indexed8, DitherKind.None, true, CancellationToken.None);
        using (result.Image)
        {
            CollectionAssert.AreEqual(new byte[] { 10, 20, 30, 255, 0, 0, 0, 0 }, result.Palette.ToArray());
            CollectionAssert.AreEqual(new byte[] { 1, 1, 0, 0 }, OutputPages.Bytes(result.Image));
        }
    }

    [TestMethod]
    public void Grays_GetTheGreyPalette()
    {
        using RasterImage gray = OutputPages.Gray(3, 1, static (x, _) => (byte)(x * 100));
        ConvertedPixels result = IndexedConverter.FromGray(gray);
        using (result.Image)
        {
            Assert.AreEqual(1024, result.Palette.Length);
            CollectionAssert.AreEqual(new byte[] { 0, 0, 0, 255, 100, 100, 100, 255, 200, 200, 200, 255 }, Expand(result));
        }
    }
}
