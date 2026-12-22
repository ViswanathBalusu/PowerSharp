// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Security.Cryptography;
using PowerSharp.Testing;

namespace PowerSharp.Imaging.Tests.Processing;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-594")]
public sealed class BilevelTests
{
    [TestMethod]
    public void Otsu_TwoLevels_TiesToTheLowerThreshold()
    {
        long[] histogram = new long[256];
        histogram[50] = 100;
        histogram[200] = 100;

        // Every k from 50 to 199 separates the two levels.
        Assert.AreEqual(50, ImageProcessor.OtsuThreshold(histogram));
    }

    [TestMethod]
    public void Otsu_RandomBimodalHistograms_MatchTheBetweenClassVariance()
    {
        var random = new Random(11);
        for (int run = 0; run < 50; run++)
        {
            long[] histogram = new long[256];
            for (int i = 0; i < 2000; i++)
            {
                histogram[random.Next(2) == 0 ? random.Next(20, 110) : random.Next(140, 240)]++;
            }

            int best = 0;
            double bestVariance = 0;
            for (int k = 0; k < 255; k++)
            {
                double n0 = 0, n1 = 0, s0 = 0, s1 = 0;
                for (int i = 0; i < 256; i++)
                {
                    if (i <= k)
                    {
                        (n0, s0) = (n0 + histogram[i], s0 + (i * histogram[i]));
                    }
                    else
                    {
                        (n1, s1) = (n1 + histogram[i], s1 + (i * histogram[i]));
                    }
                }

                double variance = n0 == 0 || n1 == 0 ? 0 : n0 * n1 * Math.Pow((s0 / n0) - (s1 / n1), 2);

                // Splits that differ by empty levels only have the same variance.
                if (variance > bestVariance * (1 + 1e-12))
                {
                    (best, bestVariance) = (k, variance);
                }
            }

            Assert.AreEqual(best, ImageProcessor.OtsuThreshold(histogram), $"run {run}");
        }
    }

    [TestMethod]
    public void FixedThreshold_WhiteFromTheThreshold_AndTransparentIsWhite()
    {
        using var source = RasterImage.Create(5, 1, PixelFormat.Rgba32);
        new byte[] { 127, 127, 127, 255, 128, 128, 128, 255, 0, 0, 0, 0, 0, 255, 0, 255, 255, 0, 0, 255 }.CopyTo(source.GetRowSpan(0));

        using RasterImage result = ImageProcessor.Threshold(source, new BilevelOptions());

        Assert.AreEqual(PixelFormat.Indexed1, result.PixelFormat);

        // Green has the luminance 149 and red 77.
        Assert.AreEqual(0b_0111_0000, result.GetRowSpan(0)[0]);
    }

    [TestMethod]
    public void Otsu_SplitsAnImageBetweenItsModes()
    {
        using var source = RasterImage.Create(4, 1, PixelFormat.Gray8);
        new byte[] { 10, 12, 90, 95 }.CopyTo(source.GetRowSpan(0));

        using RasterImage result = ImageProcessor.Threshold(source, new BilevelOptions { Method = BilevelMethod.Otsu });

        Assert.AreEqual(0b_0011_0000, result.GetRowSpan(0)[0]);
    }

    [TestMethod]
    [DataRow(BilevelMethod.FixedThreshold, null)]
    [DataRow(BilevelMethod.Otsu, null)]
    [DataRow(BilevelMethod.FloydSteinberg, "9E4D85F9C19D31EAB95FB8E127F1EEA5DF6FBDACDA0053675C73348F1CEF318C")]
    [DataRow(BilevelMethod.Bayer8x8, "B97286B5A7204F5395D0F7B30369843811EAAD80578FDACAA13E77BE91DC8573")]
    public void AGradient_GivesTheReferenceBits(BilevelMethod method, string? expected)
    {
        using var source = RasterImage.Create(64, 16, PixelFormat.Gray8);
        for (int y = 0; y < 16; y++)
        {
            for (int x = 0; x < 64; x++)
            {
                source.GetRowSpan(y)[x] = (byte)(x * 4);
            }
        }

        using RasterImage result = ImageProcessor.Threshold(source, new BilevelOptions { Method = method });

        byte[] bits = new byte[8 * 16];
        for (int y = 0; y < 16; y++)
        {
            result.GetRowSpan(y).CopyTo(bits.AsSpan(y * 8));
        }

        if (expected is null)
        {
            // White from level 128, x = 32. The histogram is flat over 64 levels, so Otsu splits it in half: the same result.
            byte[] row = [0, 0, 0, 0, 255, 255, 255, 255];
            for (int y = 0; y < 16; y++)
            {
                CollectionAssert.AreEqual(row, bits[(y * 8)..((y + 1) * 8)]);
            }
        }
        else
        {
            Assert.AreEqual(expected, Convert.ToHexString(SHA256.HashData(bits)));
        }
    }
}
