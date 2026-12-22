// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using PowerSharp.Imaging.Processing.Dithering;
using PowerSharp.Primitives.Colors;
using PowerSharp.Testing;

namespace PowerSharp.Imaging.Tests.Processing.Dithering;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-592")]
[Requirement("FR-IMG-593")]
public sealed class DitherTests
{
    private static readonly IReadOnlyList<Rgba32> s_blackAndWhite = [new(0, 0, 0, 255), new(255, 255, 255, 255)];

    [TestMethod]
    public void FloydSteinberg_AShortRow_FollowsTheWeights()
    {
        // By hand, in sixteenths: 100 → black, carries 700; 143.75 → white, carries -779; 51.3 → black, carries 359; 122.4 → black.
        CollectionAssert.AreEqual(new byte[] { 0, 1, 0, 0 }, Indices(4, 1, static (_, _) => 100, DitherKind.FloydSteinberg));
    }

    [TestMethod]
    public void FloydSteinberg_AGradient_MatchesTheReference()
    {
        // The hash is that of an independent implementation of the same arithmetic in Python.
        byte[] indices = Indices(64, 16, static (x, _) => x * 4, DitherKind.FloydSteinberg);

        Assert.AreEqual("2ADBD5A2090708BA38ADEB7FF3E56C43FA9630F672CDAEC404774AD74A62445C", Convert.ToHexString(SHA256.HashData(indices)));
    }

    [TestMethod]
    public void Bayer_TheMatrix_IsTheRecursiveBayerMatrix()
    {
        int[] firstRow = [0, 32, 8, 40, 2, 34, 10, 42];
        int[] secondRow = [48, 16, 56, 24, 50, 18, 58, 26];
        var seen = new HashSet<int>();
        for (int y = 0; y < 8; y++)
        {
            for (int x = 0; x < 8; x++)
            {
                seen.Add(BayerDither.Threshold(x, y));
            }
        }

        Assert.HasCount(64, seen);
        for (int x = 0; x < 8; x++)
        {
            Assert.AreEqual(firstRow[x], BayerDither.Threshold(x, 0));
            Assert.AreEqual(secondRow[x], BayerDither.Threshold(x, 1));
        }
    }

    [TestMethod]
    public void Bayer_AGradient_MatchesTheReference()
    {
        byte[] indices = Indices(64, 16, static (x, _) => x * 4, DitherKind.Bayer8x8);

        Assert.AreEqual("F481DBD25BC9F318775780290471124C57F8E131745732B53996886A51E96799", Convert.ToHexString(SHA256.HashData(indices)));
    }

    [TestMethod]
    [DataRow(DitherKind.FloydSteinberg, 0.01)]
    [DataRow(DitherKind.Bayer8x8, 1.0 / 64)]
    public void Dithering_KeepsTheMean(DitherKind dither, double tolerance)
    {
        foreach (int level in (int[])[0, 1, 64, 128, 191, 254, 255])
        {
            byte[] indices = Indices(64, 64, (_, _) => level, dither);
            int white = 0;
            foreach (byte index in indices)
            {
                white += index;
            }

            Assert.AreEqual(level / 255.0, white / 4096.0, tolerance, $"level {level}");
        }
    }

    [TestMethod]
    public void Dithering_WithWuColoursThatAreExact_ChangesNothing()
    {
        using RasterImage source = Gray(16, 4, static (x, _) => x % 4 * 60);

        using IndexedImage plain = ImageProcessor.Quantize(source, new QuantizeOptions());
        using IndexedImage dithered = ImageProcessor.Quantize(source, new QuantizeOptions { Dither = DitherKind.FloydSteinberg });

        for (int y = 0; y < 4; y++)
        {
            CollectionAssert.AreEqual(plain.Indices.GetRowSpan(y).ToArray(), dithered.Indices.GetRowSpan(y).ToArray());
        }
    }

    [TestMethod]
    public void TransparentPixels_AreNotDithered()
    {
        using var source = RasterImage.Create(3, 1, PixelFormat.Rgba32);
        new byte[] { 100, 100, 100, 255, 100, 100, 100, 0, 100, 100, 100, 255 }.CopyTo(source.GetRowSpan(0));
        var options = new QuantizeOptions { Quantizer = QuantizerKind.Fixed, Palette = s_blackAndWhite, AlphaThreshold = 128, Dither = DitherKind.FloydSteinberg };

        using IndexedImage result = ImageProcessor.Quantize(source, options);

        // The error of the first pixel meets the transparent one and is lost.
        CollectionAssert.AreEqual(new byte[] { 0, 2, 0 }, result.Indices.GetRowSpan(0).ToArray());
    }

    private static byte[] Indices(int width, int height, Func<int, int, int> level, DitherKind dither)
    {
        using RasterImage source = Gray(width, height, level);
        using IndexedImage result = ImageProcessor.Quantize(source, new QuantizeOptions { Quantizer = QuantizerKind.Fixed, Palette = s_blackAndWhite, Dither = dither });
        byte[] indices = new byte[width * height];
        for (int y = 0; y < height; y++)
        {
            result.Indices.GetRowSpan(y).CopyTo(indices.AsSpan(y * width));
        }

        return indices;
    }

    private static RasterImage Gray(int width, int height, Func<int, int, int> level)
    {
        var image = RasterImage.Create(width, height, PixelFormat.Gray8);
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                image.GetRowSpan(y)[x] = (byte)level(x, y);
            }
        }

        return image;
    }
}
