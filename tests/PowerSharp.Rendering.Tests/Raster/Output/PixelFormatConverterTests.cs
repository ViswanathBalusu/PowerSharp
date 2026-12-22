// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Threading;
using PowerSharp.Imaging;
using PowerSharp.Rendering.Raster.Output.PostProcessing;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Raster.Output;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-RAS-300")]
[Requirement("FR-RAS-301")]
public sealed class PixelFormatConverterTests
{
    private static byte[] Convert(ArraySurface surface, PixelFormat format, bool opaque)
    {
        using RasterImage image = PixelFormatConverter.Convert(surface, format, opaque, 96, 96, null, CancellationToken.None);
        return OutputPages.Bytes(image);
    }

    [TestMethod]
    public void Rgba32_UnpremultipliesEveryPairWithRounding()
    {
        var surface = new ArraySurface(256, 256);
        for (int a = 0; a < 256; a++)
        {
            for (int c = 0; c <= a; c++)
            {
                int o = ((a * 256) + c) * 4;
                (surface.Bytes[o], surface.Bytes[o + 2], surface.Bytes[o + 3]) = ((byte)c, (byte)a, (byte)a);
            }
        }

        byte[] straight = Convert(surface, PixelFormat.Rgba32, opaque: false);

        for (int a = 0; a < 256; a++)
        {
            for (int c = 0; c <= a; c++)
            {
                int o = ((a * 256) + c) * 4;
                int expected = a == 0 ? 0 : System.Math.Min(255, ((c * 255) + (a / 2)) / a);
                Assert.AreEqual((expected, 0, a == 0 ? 0 : 255, a), (straight[o], straight[o + 1], straight[o + 2], straight[o + 3]), $"{c} at alpha {a}");
            }
        }
    }

    [TestMethod]
    public void Gray8_OfThePrimariesAndMidGrey()
    {
        // (77 x 255 + 128) >> 8 = 77, (150 x 255 + 128) >> 8 = 149, (29 x 255 + 128) >> 8 = 29.
        var surface = ArraySurface.Of(5, 255, 0, 0, 255, 0, 255, 0, 255, 0, 0, 255, 255, 128, 128, 128, 255, 255, 255, 255, 255);
        CollectionAssert.AreEqual(new byte[] { 77, 149, 29, 128, 255 }, Convert(surface, PixelFormat.Gray8, opaque: true));
    }

    [TestMethod]
    public void Rgb24_OfAFlattenedTransparentSurface_IsWhite()
    {
        var surface = new ArraySurface(2, 1);
        Assert.IsTrue(AlphaFlattener.Flatten(surface, new Primitives.Colors.Rgba32(255, 255, 255, 255)));
        Assert.IsFalse(AlphaFlattener.Flatten(surface, new Primitives.Colors.Rgba32(0, 0, 0, 255)), "It is opaque now.");
        CollectionAssert.AreEqual(new byte[] { 255, 255, 255, 255, 255, 255 }, Convert(surface, PixelFormat.Rgb24, opaque: true));
    }

    [TestMethod]
    public void TheResolution_IsKept()
    {
        using RasterImage image = PixelFormatConverter.Convert(new ArraySurface(1, 1), PixelFormat.Rgba32, false, 150, 75, null, CancellationToken.None);
        Assert.AreEqual((150.0, 75.0), (image.DpiX, image.DpiY));
    }
}
