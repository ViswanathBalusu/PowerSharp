// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using PowerSharp.Imaging;
using PowerSharp.Rendering.Raster.Output.PostProcessing;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Raster.Output;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-RAS-303")]
public sealed class BlackWhiteConverterTests
{
    // One character per pixel, 1 for white.
    private static (string Bits, BlackWhiteConversion? Used) Convert(RasterImage gray, BlackWhiteConversion conversion)
    {
        ConvertedPixels result = BlackWhiteConverter.Convert(gray, conversion, CancellationToken.None);
        using (result.Image)
        {
            Assert.AreEqual(PixelFormat.Indexed1, result.Image.PixelFormat);
            CollectionAssert.AreEqual(new byte[] { 0, 0, 0, 255, 255, 255, 255, 255 }, result.Palette.ToArray());
            var bits = new List<char>();
            for (int y = 0; y < gray.Height; y++)
            {
                ReadOnlySpan<byte> row = result.Image.GetRowSpan(y);
                for (int x = 0; x < gray.Width; x++)
                {
                    bits.Add(((row[x / 8] >> (7 - (x % 8))) & 1) == 1 ? '1' : '0');
                }
            }

            return (new string([.. bits]), result.BlackWhite);
        }
    }

    [TestMethod]
    [DataRow(BlackWhiteConversion.Threshold25, 64)]
    [DataRow(BlackWhiteConversion.Threshold50, 128)]
    [DataRow(BlackWhiteConversion.Threshold75, 192)]
    public void Thresholds_MakeTheirValueWhite(BlackWhiteConversion conversion, int white)
    {
        using RasterImage gray = OutputPages.Gray(2, 1, (x, _) => (byte)(white - 1 + x));
        Assert.AreEqual(("01", (BlackWhiteConversion?)conversion), Convert(gray, conversion));
    }

    [TestMethod]
    public void Otsu_SplitsTwoPeaks()
    {
        // The classes are {10, 12} and {60, 64}: a fixed threshold would make all black.
        byte[] values = [10, 12, 60, 64];
        using RasterImage gray = OutputPages.Gray(4, 1, (x, _) => values[x]);
        Assert.AreEqual("0011", Convert(gray, BlackWhiteConversion.Otsu).Bits);
        Assert.AreEqual("0000", Convert(gray, BlackWhiteConversion.Threshold50).Bits);
    }

    [TestMethod]
    [DataRow(BlackWhiteConversion.OrderedDither)]
    [DataRow(BlackWhiteConversion.FloydSteinberg)]
    public void Dithers_KeepTheMeanOfAGradient(BlackWhiteConversion conversion)
    {
        using RasterImage gray = OutputPages.Gray(64, 64, static (x, _) => (byte)(x * 255 / 63));
        string bits = Convert(gray, conversion).Bits;
        for (int quarter = 0; quarter < 4; quarter++)
        {
            int first = quarter * 16;
            double expected = Enumerable.Range(first, 16).Average(static x => x / 63.0);
            double white = Enumerable.Range(0, 64 * 64).Where(i => i % 64 >= first && i % 64 < first + 16).Average(i => bits[i] == '1' ? 1.0 : 0.0);
            Assert.AreEqual(expected, white, 0.04, $"Quarter {quarter}");
        }
    }

    [TestMethod]
    [DataRow(99, BlackWhiteConversion.Threshold50)]
    [DataRow(100, BlackWhiteConversion.FloydSteinberg)]
    public void Auto_CountsMidTones(int midTones, BlackWhiteConversion expected)
    {
        // Of 1000 pixels; 31 and 224 lie just outside of the mid-tones, 32 and 223 are the outermost of them.
        using RasterImage gray = OutputPages.Gray(100, 10, (x, y) =>
        {
            int i = (y * 100) + x;
            return i < midTones ? (byte)(i % 2 == 0 ? 32 : 223) : (byte)(i % 2 == 0 ? 31 : 224);
        });
        Assert.AreEqual(expected, Convert(gray, BlackWhiteConversion.Auto).Used);
    }
}
