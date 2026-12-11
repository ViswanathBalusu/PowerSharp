// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Imaging.Processing;
using PowerSharp.Imaging.Processing.Simd;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Imaging.Tests.Processing;

/// <summary>
/// Tests of the alpha flattening onto a background in gamma-encoded sRGB with source-over (T14.12.01, FR-IMG-584): the opaque-background
/// formula over all 8-bit colour and alpha pairs, translucent backgrounds, other source formats, scalar against vector.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-584")]
public sealed class AlphaFlattenTests
{
    private static readonly Rgba32[] s_opaqueBackgrounds =
    [
        new(0, 0, 0, 255),
        new(255, 255, 255, 255),
        new(17, 200, 99, 255),
    ];

    private static int Round255(int x)
    {
        return ((2 * x) + 255) / 510;
    }

    private static byte[] AllPairs()
    {
        // Pixel i: R = i & 255, G = R x 7, B = 255 - R and alpha i >> 8: every colour and alpha pair in each of the three samples.
        byte[] pixels = new byte[4 * 65_536];
        for (int i = 0; i < 65_536; i++)
        {
            pixels[4 * i] = (byte)i;
            pixels[(4 * i) + 1] = (byte)((i & 255) * 7);
            pixels[(4 * i) + 2] = (byte)(255 - (i & 255));
            pixels[(4 * i) + 3] = (byte)(i >> 8);
        }

        return pixels;
    }

    private static byte[] Flatten(byte[] source, PixelFormat sourceFormat, PixelFormat destinationFormat, int width, Rgba32 background, byte[]? palette, SimdLevel level)
    {
        byte[] destination = new byte[(int)destinationFormat.GetRowBytes(width)];
        AlphaFlatten.Flatten(source, sourceFormat, destination, destinationFormat, width, background, palette, null, level);
        return destination;
    }

    [TestMethod]
    public void OpaqueBackground_EveryColourAndAlpha_IsTheSourceOverFormula_ScalarAndVector()
    {
        byte[] pixels = AllPairs();
        foreach (Rgba32 background in s_opaqueBackgrounds)
        {
            int[] backgroundSamples = [background.R, background.G, background.B];
            foreach (SimdLevel level in SimdLevels.All)
            {
                byte[] rgb = Flatten(pixels, PixelFormat.Rgba32, PixelFormat.Rgb24, 65_536, background, null, level);
                byte[] rgba = Flatten(pixels, PixelFormat.Rgba32, PixelFormat.Rgba32, 65_536, background, null, level);
                for (int i = 0; i < 65_536; i++)
                {
                    int alpha = pixels[(4 * i) + 3];
                    for (int c = 0; c < 3; c++)
                    {
                        int expected = Round255((pixels[(4 * i) + c] * alpha) + (backgroundSamples[c] * (255 - alpha)));
                        if (rgb[(3 * i) + c] != expected || rgba[(4 * i) + c] != expected)
                        {
                            Assert.Fail($"{level}, background {background}: colour {pixels[(4 * i) + c]} at alpha {alpha} gave {rgb[(3 * i) + c]} / {rgba[(4 * i) + c]}, expected {expected}.");
                        }
                    }

                    Assert.AreEqual((byte)255, rgba[(4 * i) + 3], "the flattened pixel is opaque");
                }
            }
        }
    }

    [TestMethod]
    public void OpaqueBackground_AlphaExtremes_GiveTheSourceAndTheBackground()
    {
        var background = new Rgba32(10, 20, 30, 255);
        byte[] source = [200, 150, 100, 255, 200, 150, 100, 0];

        byte[] result = Flatten(source, PixelFormat.Rgba32, PixelFormat.Rgb24, 2, background, null, level: SimdLevels.Best);

        CollectionAssert.AreEqual(new byte[] { 200, 150, 100, 10, 20, 30 }, result);
    }

    [TestMethod]
    public void OpaqueBackground_HalfTransparentRedOnWhite_IsPink()
    {
        byte[] source = [255, 0, 0, 128];

        byte[] result = new byte[3];
        AlphaFlatten.FlattenRow(source, PixelFormat.Rgba32, result, PixelFormat.Rgb24, 1, new Rgba32(255, 255, 255, 255));

        // Gamma-encoded source-over: R = (255 x 128 + 255 x 127) / 255, G = B = 255 x 127 / 255.
        CollectionAssert.AreEqual(new byte[] { 255, 127, 127 }, result);
    }

    [TestMethod]
    public void TranslucentBackground_EveryColourAndAlpha_IsTheCompositeInPremultipliedForm()
    {
        var background = new Rgba32(200, 100, 50, 128);
        byte[] pixels = AllPairs();
        int[] samples = [background.R, background.G, background.B];
        foreach (SimdLevel level in SimdLevels.All)
        {
            byte[] result = Flatten(pixels, PixelFormat.Rgba32, PixelFormat.Rgba32, 65_536, background, null, level);
            for (int i = 0; i < 65_536; i++)
            {
                int alpha = pixels[(4 * i) + 3];
                int outAlpha = alpha + Round255(128 * (255 - alpha));
                Assert.AreEqual((byte)outAlpha, result[(4 * i) + 3]);
                for (int c = 0; c < 3; c++)
                {
                    int premultiplied = Round255(pixels[(4 * i) + c] * alpha) + Round255(Round255(samples[c] * 128) * (255 - alpha));
                    int expected = outAlpha == 0 ? 0 : Math.Min(255, ((premultiplied * 255) + (outAlpha / 2)) / outAlpha);
                    if (result[(4 * i) + c] != expected)
                    {
                        Assert.Fail($"{level}: colour {pixels[(4 * i) + c]} at alpha {alpha} gave {result[(4 * i) + c]}, expected {expected}.");
                    }
                }
            }
        }
    }

    [TestMethod]
    public void TranslucentBackground_OpaqueSource_StaysTheSource_AndTransparentSourceIsNearTheBackground()
    {
        var background = new Rgba32(200, 100, 50, 128);
        byte[] source = [11, 22, 33, 255, 99, 99, 99, 0];

        byte[] result = Flatten(source, PixelFormat.Rgba32, PixelFormat.Rgba32, 2, background, null, level: SimdLevels.Best);

        CollectionAssert.AreEqual(new byte[] { 11, 22, 33, 255 }, result.AsSpan(0, 4).ToArray());
        Assert.AreEqual((byte)128, result[7]);
        Assert.IsLessThanOrEqualTo(2, Math.Abs(result[4] - 200));
        Assert.IsLessThanOrEqualTo(2, Math.Abs(result[5] - 100));
        Assert.IsLessThanOrEqualTo(2, Math.Abs(result[6] - 50));
    }

    [TestMethod]
    public void OtherSources_AreUnpackedAtEightBitsThenFlattened()
    {
        Random random = TestRandom.Create();
        var background = new Rgba32(30, 140, 250, 255);
        int[] samples = [background.R, background.G, background.B];
        int width = 301;

        // Gray and alpha.
        byte[] grayAlpha = new byte[2 * width];
        random.NextBytes(grayAlpha);
        foreach (SimdLevel level in SimdLevels.All)
        {
            byte[] rgb = Flatten(grayAlpha, PixelFormat.GrayAlpha16, PixelFormat.Rgb24, width, background, null, level);
            for (int i = 0; i < width; i++)
            {
                for (int c = 0; c < 3; c++)
                {
                    Assert.AreEqual((byte)Round255((grayAlpha[2 * i] * grayAlpha[(2 * i) + 1]) + (samples[c] * (255 - grayAlpha[(2 * i) + 1]))), rgb[(3 * i) + c]);
                }
            }
        }

        // Premultiplied BGRA: unpremultiplied first, then composited.
        byte[] bgraP = new byte[4 * width];
        random.NextBytes(bgraP);
        byte[] straight = new byte[4 * width];
        PixelConverter.ConvertRow(bgraP, PixelFormat.Bgra32Premultiplied, straight, PixelFormat.Rgba32, width);
        byte[] viaStraight = Flatten(straight, PixelFormat.Rgba32, PixelFormat.Rgb24, width, background, null, level: SimdLevel.Scalar);
        byte[] direct = Flatten(bgraP, PixelFormat.Bgra32Premultiplied, PixelFormat.Rgb24, width, background, null, level: SimdLevels.Best);
        CollectionAssert.AreEqual(viaStraight, direct);

        // 16-bit: reduced to 8 bits, composited, scaled back by 257.
        byte[] rgba64 = new byte[8 * width];
        random.NextBytes(rgba64);
        byte[] rgb48 = Flatten(rgba64, PixelFormat.Rgba64, PixelFormat.Rgb48, width, background, null, level: SimdLevels.Best);
        for (int i = 0; i < width; i++)
        {
            int alpha = (((rgba64[(8 * i) + 6] | (rgba64[(8 * i) + 7] << 8)) * 255) + 32_767) / 65_535;
            for (int c = 0; c < 3; c++)
            {
                int sample = (((rgba64[(8 * i) + (2 * c)] | (rgba64[(8 * i) + (2 * c) + 1] << 8)) * 255) + 32_767) / 65_535;
                int expected = Round255((sample * alpha) + (samples[c] * (255 - alpha))) * 257;
                Assert.AreEqual(expected, rgb48[(6 * i) + (2 * c)] | (rgb48[(6 * i) + (2 * c) + 1] << 8));
            }
        }

        // Indexed: the palette gives the alpha.
        byte[] palette = [255, 0, 0, 255, 0, 255, 0, 0, 0, 0, 255, 100];
        byte[] indices = [0, 1, 2, 3];
        byte[] fromIndices = Flatten(indices, PixelFormat.Indexed8, PixelFormat.Rgb24, 4, background, palette, level: SimdLevels.Best);
        CollectionAssert.AreEqual(
            new byte[]
            {
                255, 0, 0,
                30, 140, 250,
                (byte)Round255((0 * 100) + (30 * 155)), (byte)Round255((0 * 100) + (140 * 155)), (byte)Round255((255 * 100) + (250 * 155)),
                0, 0, 0,
            },
            fromIndices);
    }

    [TestMethod]
    public void ToGray_CompositesBeforeTheLuminance()
    {
        byte[] source = [255, 255, 255, 128];
        byte[] gray = new byte[1];

        AlphaFlatten.FlattenRow(source, PixelFormat.Rgba32, gray, PixelFormat.Gray8, 1, new Rgba32(0, 0, 0, 255));

        Assert.AreEqual((byte)128, gray[0]);
    }

    [TestMethod]
    public void InPlace_SameFormat_MatchesTheOutOfPlaceResult()
    {
        Random random = TestRandom.Create();
        byte[] row = new byte[4 * 99];
        random.NextBytes(row);
        var background = new Rgba32(255, 255, 255, 255);
        byte[] expected = new byte[row.Length];
        AlphaFlatten.FlattenRow(row, PixelFormat.Rgba32, expected, PixelFormat.Rgba32, 99, background);

        AlphaFlatten.FlattenRow(row, PixelFormat.Rgba32, row, PixelFormat.Rgba32, 99, background);

        CollectionAssert.AreEqual(expected, row);
    }

    [TestMethod]
    public void IndexedDestination_ReportsPs1404_AndThrowsFeatureNotSupported()
    {
        var sink = new CollectingDiagnosticsSink();
        var reporter = new DiagnosticsReporter(sink);

        // An indexed source and destination would convert as indices; flattening makes colours, so it is refused too.
        Assert.Throws<FeatureNotSupportedException>(
            () => AlphaFlatten.FlattenRow(new byte[4], PixelFormat.Rgba32, new byte[1], PixelFormat.Indexed8, 1, new Rgba32(255, 255, 255, 255), default, reporter));
        Assert.Throws<FeatureNotSupportedException>(
            () => AlphaFlatten.FlattenRow(new byte[1], PixelFormat.Indexed8, new byte[1], PixelFormat.Indexed8, 1, new Rgba32(255, 255, 255, 255), new byte[4], reporter));

        Assert.IsTrue(sink.Diagnostics.Any(static diagnostic => diagnostic.Code.Value == "PS1404"));
    }

    [TestMethod]
    public void Image_Flatten_KeepsSizeAndResolution_AndCompositesEveryRow()
    {
        using var source = RasterImage.Create(3, 2, PixelFormat.Rgba32);
        for (int y = 0; y < 2; y++)
        {
            Span<byte> row = source.GetRowSpan(y);
            for (int x = 0; x < 3; x++)
            {
                row[4 * x] = (byte)(100 * x);
                row[(4 * x) + 1] = (byte)(100 * y);
                row[(4 * x) + 2] = 77;
                row[(4 * x) + 3] = (byte)(120 * (x + y));
            }
        }

        using RasterImage result = AlphaFlatten.Flatten(source, PixelFormat.Rgb24, new Rgba32(255, 255, 255, 255));

        Assert.AreEqual(3, result.Width);
        Assert.AreEqual(2, result.Height);
        Assert.AreEqual(PixelFormat.Rgb24, result.PixelFormat);
        Assert.AreEqual(source.DpiX, result.DpiX);
        byte[] expected = new byte[9];
        for (int y = 0; y < 2; y++)
        {
            AlphaFlatten.FlattenRow(source.GetRowSpan(y), PixelFormat.Rgba32, expected, PixelFormat.Rgb24, 3, new Rgba32(255, 255, 255, 255));
            CollectionAssert.AreEqual(expected, result.GetRowSpan(y).ToArray(), $"row {y}");
        }
    }

    [TestMethod]
    public void Image_Flatten_NullOrIndexedDestination_Throws()
    {
        using var source = RasterImage.Create(2, 2, PixelFormat.Rgba32);

        Assert.Throws<ArgumentNullException>(() => AlphaFlatten.Flatten(null!, PixelFormat.Rgb24, new Rgba32(0, 0, 0, 255)));
        Assert.Throws<FeatureNotSupportedException>(() => AlphaFlatten.Flatten(source, PixelFormat.Indexed8, new Rgba32(0, 0, 0, 255)));
    }

    [TestMethod]
    public void Row_AfterWarmUp_AllocatesNothing()
    {
        byte[] from = new byte[4 * 1000];
        byte[] to = new byte[3 * 1000];
        var background = new Rgba32(255, 255, 255, 255);
        for (int i = 0; i < 20; i++)
        {
            AlphaFlatten.FlattenRow(from, PixelFormat.Rgba32, to, PixelFormat.Rgb24, 1000, background);
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 50; i++)
        {
            AlphaFlatten.FlattenRow(from, PixelFormat.Rgba32, to, PixelFormat.Rgb24, 1000, background);
        }

        Assert.AreEqual(0L, GC.GetAllocatedBytesForCurrentThread() - before);
    }
}
