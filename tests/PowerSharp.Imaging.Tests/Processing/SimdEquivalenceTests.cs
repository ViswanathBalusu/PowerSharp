// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Runtime.Intrinsics;
using PowerSharp.Imaging.Codecs.Jpeg;
using PowerSharp.Imaging.Processing;
using PowerSharp.Imaging.Processing.Simd;
using PowerSharp.Primitives.Colors;
using PowerSharp.Testing;

namespace PowerSharp.Imaging.Tests.Processing;

/// <summary>
/// The equivalence harness of the vector kernels (T14.12.04, FR-IMG-582, TR-IMG-018, NFR-IMG-005): every <see cref="SimdLevel"/> is forced
/// on random and exhaustive inputs, and its bytes must equal those of the scalar path. A level above what the hardware accelerates runs
/// in software with the same code, so the 512-bit kernels are checked on every machine. Each conversion also checks that nothing is
/// written past the row.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-582")]
[Requirement("TR-IMG-018")]
public sealed class SimdEquivalenceTests
{
    private const byte Sentinel = 0xA5;

    private static readonly PixelFormat[] s_formats = [.. Enum.GetValues<PixelFormat>()];

    private static readonly ResampleFilter[] s_filters = [.. Enum.GetValues<ResampleFilter>()];

    // ------------------------------------------------------------------ the levels

    [TestMethod]
    public void Levels_AreListedNarrowestFirst_AndBestIsTheWidestAccelerated()
    {
        CollectionAssert.AreEqual(
            new[] { SimdLevel.Scalar, SimdLevel.Vector128, SimdLevel.Vector256, SimdLevel.Vector512 },
            SimdLevels.All.ToArray());
        foreach (SimdLevel level in SimdLevels.All)
        {
            Assert.IsTrue(SimdLevels.IsDefined(level));
        }

        Assert.IsFalse(SimdLevels.IsDefined((SimdLevel)4));
        Assert.IsFalse(SimdLevels.IsDefined((SimdLevel)(-1)));
        SimdLevel expected = Vector512.IsHardwareAccelerated ? SimdLevel.Vector512
            : Vector256.IsHardwareAccelerated ? SimdLevel.Vector256
            : Vector128.IsHardwareAccelerated ? SimdLevel.Vector128 : SimdLevel.Scalar;
        Assert.AreEqual(expected, SimdLevels.Best);
    }

    [TestMethod]
    public void Resample_UndefinedLevel_Throws()
    {
        using var source = RasterImage.Create(4, 4, PixelFormat.Rgba32);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Resampler.Resample(source, 2, 2, ResampleFilter.Triangle, default, (SimdLevel)9));
    }

    // ------------------------------------------------------------------ conversions

    [TestMethod]
    public void Convert_RandomRows_EveryPairWidthAndLevel_EqualsScalar_AndWritesNothingPastTheRow()
    {
        Random random = TestRandom.Create();
        byte[] palette = RandomBytes(random, 4 * 40);
        int[] widths = [0, 1, 2, 3, 4, 5, 7, 8, 9, 15, 16, 17, 31, 32, 33, 47, 63, 64, 65, 100, 255, 256, 257, 300];
        foreach (PixelFormat source in s_formats)
        {
            foreach (PixelFormat destination in s_formats)
            {
                if (!PixelConverter.CanConvert(source, destination))
                {
                    continue;
                }

                foreach (int width in widths)
                {
                    byte[] row = RandomBytes(random, (int)source.GetRowBytes(width));
                    byte[] scalar = ConvertRow(row, source, destination, width, palette, null, SimdLevel.Scalar);
                    foreach (SimdLevel level in SimdLevels.All)
                    {
                        CollectionAssert.AreEqual(scalar, ConvertRow(row, source, destination, width, palette, null, level), $"{source} to {destination}, width {width}, {level}");
                    }
                }
            }
        }
    }

    [TestMethod]
    public void Convert_WithABackground_EveryLevel_EqualsScalar()
    {
        Random random = TestRandom.Create();
        Rgba32[] backgrounds = [new(0, 0, 0, 255), new(255, 255, 255, 255), new(12, 200, 99, 255), new(12, 200, 99, 128), new(255, 0, 0, 0), new(70, 80, 90, 1)];
        PixelFormat[] sources = [PixelFormat.Rgba32, PixelFormat.Rgba32Premultiplied, PixelFormat.Bgra32Premultiplied, PixelFormat.GrayAlpha16, PixelFormat.Rgba64];
        PixelFormat[] destinations = [PixelFormat.Rgba32, PixelFormat.Rgb24, PixelFormat.Gray8, PixelFormat.Rgb48];
        foreach (Rgba32 background in backgrounds)
        {
            foreach (PixelFormat source in sources)
            {
                foreach (PixelFormat destination in destinations)
                {
                    foreach (int width in new[] { 1, 5, 16, 33, 70, 129 })
                    {
                        byte[] row = RandomBytes(random, (int)source.GetRowBytes(width));
                        byte[] scalar = ConvertRow(row, source, destination, width, [], background, SimdLevel.Scalar);
                        foreach (SimdLevel level in SimdLevels.All)
                        {
                            CollectionAssert.AreEqual(scalar, ConvertRow(row, source, destination, width, [], background, level), $"{background} {source} to {destination}, width {width}, {level}");
                        }
                    }
                }
            }
        }
    }

    [TestMethod]
    public void Premultiply_EveryColourAndAlpha_EveryLevel_EqualsScalar()
    {
        // 65,536 pixels: the colour takes every value in the first sample and the alpha every value, the others are offsets of the first.
        byte[] pixels = new byte[4 * 65_536];
        for (int i = 0; i < 65_536; i++)
        {
            byte c = (byte)(i >> 8);
            pixels[4 * i] = c;
            pixels[(4 * i) + 1] = (byte)(c + 85);
            pixels[(4 * i) + 2] = (byte)(c + 170);
            pixels[(4 * i) + 3] = (byte)i;
        }

        foreach (bool swap in new[] { false, true })
        {
            byte[] applied = new byte[pixels.Length];
            byte[] removed = new byte[pixels.Length];
            Premultiply.ApplyRow(pixels, applied, swap, SimdLevel.Scalar);
            Premultiply.RemoveRow(pixels, removed, swap, SimdLevel.Scalar);
            foreach (SimdLevel level in SimdLevels.All)
            {
                byte[] actual = new byte[pixels.Length];
                Premultiply.ApplyRow(pixels, actual, swap, level);
                CollectionAssert.AreEqual(applied, actual, $"premultiply, swap {swap}, {level}");
                Premultiply.RemoveRow(pixels, actual, swap, level);
                CollectionAssert.AreEqual(removed, actual, $"unpremultiply, swap {swap}, {level}");
            }
        }
    }

    [TestMethod]
    public void Flatten_EveryColourAndAlpha_EveryLevel_EqualsScalar()
    {
        byte[] pixels = new byte[4 * 65_536];
        for (int i = 0; i < 65_536; i++)
        {
            byte c = (byte)(i >> 8);
            pixels[4 * i] = c;
            pixels[(4 * i) + 1] = (byte)(255 - c);
            pixels[(4 * i) + 2] = (byte)(c * 3);
            pixels[(4 * i) + 3] = (byte)i;
        }

        foreach (Rgba32 background in new Rgba32[] { new(0, 0, 0, 255), new(250, 17, 128, 255), new(250, 17, 128, 200) })
        {
            byte[] scalar = new byte[pixels.Length];
            AlphaFlatten.Flatten(pixels, PixelFormat.Rgba32, scalar, PixelFormat.Rgba32, 65_536, background, [], null, SimdLevel.Scalar);
            foreach (SimdLevel level in SimdLevels.All)
            {
                byte[] actual = new byte[pixels.Length];
                AlphaFlatten.Flatten(pixels, PixelFormat.Rgba32, actual, PixelFormat.Rgba32, 65_536, background, [], null, level);
                CollectionAssert.AreEqual(scalar, actual, $"{background}, {level}");
            }
        }
    }

    [TestMethod]
    public void Premultiply_EveryLengthUpToTheWidestVectorAndPast_EveryLevel_EqualsScalar()
    {
        Random random = TestRandom.Create();
        for (int pixelCount = 0; pixelCount <= 150; pixelCount++)
        {
            byte[] row = RandomBytes(random, 4 * pixelCount);
            foreach (bool swap in new[] { false, true })
            {
                byte[] scalar = new byte[row.Length];
                Premultiply.ApplyRow(row, scalar, swap, SimdLevel.Scalar);
                byte[] scalarRemoved = new byte[row.Length];
                Premultiply.RemoveRow(row, scalarRemoved, swap, SimdLevel.Scalar);
                foreach (SimdLevel level in SimdLevels.All)
                {
                    byte[] actual = new byte[row.Length];
                    Premultiply.ApplyRow(row, actual, swap, level);
                    CollectionAssert.AreEqual(scalar, actual, $"apply, {pixelCount} pixels, swap {swap}, {level}");
                    Premultiply.RemoveRow(row, actual, swap, level);
                    CollectionAssert.AreEqual(scalarRemoved, actual, $"remove, {pixelCount} pixels, swap {swap}, {level}");

                    // In place gives the same bytes as out of place.
                    byte[] inPlace = [.. row];
                    Premultiply.ApplyRow(inPlace, inPlace, swap, level);
                    CollectionAssert.AreEqual(scalar, inPlace, $"in place, {pixelCount} pixels, swap {swap}, {level}");
                }
            }
        }
    }

    // ------------------------------------------------------------------ resampling

    [TestMethod]
    public void Resample_EveryFilterFormatAndLevel_EqualsScalar_OnSizesAroundTheVectorWidths()
    {
        Random random = TestRandom.Create();
        (int Width, int Height)[] sourceSizes = [(1, 1), (2, 9), (13, 7), (61, 37), (130, 5)];
        (int Width, int Height)[] targetSizes = [(1, 1), (3, 5), (8, 8), (9, 4), (16, 17), (33, 21), (64, 3), (65, 40), (200, 7)];
        PixelFormat[] formats = [PixelFormat.Rgba32, PixelFormat.Rgba32Premultiplied, PixelFormat.Bgra32Premultiplied, PixelFormat.Rgb24, PixelFormat.Gray8, PixelFormat.Rgba64, PixelFormat.Cmyk32];
        foreach (PixelFormat format in formats)
        {
            foreach ((int sourceWidth, int sourceHeight) in sourceSizes)
            {
                using RasterImage source = RandomImage(random, sourceWidth, sourceHeight, format);
                foreach (ResampleFilter filter in s_filters)
                {
                    foreach ((int width, int height) in targetSizes)
                    {
                        using RasterImage scalar = Resampler.Resample(source, width, height, filter, default, SimdLevel.Scalar);
                        byte[] expected = Bytes(scalar);
                        foreach (SimdLevel level in SimdLevels.All)
                        {
                            using RasterImage actual = Resampler.Resample(source, width, height, filter, default, level);
                            CollectionAssert.AreEqual(expected, Bytes(actual), $"{format} {sourceWidth}x{sourceHeight} to {width}x{height}, {filter}, {level}");
                        }
                    }
                }
            }
        }
    }

    [TestMethod]
    public void Resample_IndexedWithAPalette_EveryLevel_EqualsScalar()
    {
        Random random = TestRandom.Create();
        byte[] palette = RandomBytes(random, 4 * 16);
        using var source = RasterImage.Create(37, 11, PixelFormat.Indexed4);
        for (int y = 0; y < source.Height; y++)
        {
            random.NextBytes(source.GetRowSpan(y));
        }

        foreach (ResampleFilter filter in new[] { ResampleFilter.Triangle, ResampleFilter.Lanczos3 })
        {
            using RasterImage scalar = Resampler.Resample(source, 23, 30, filter, palette, SimdLevel.Scalar);
            foreach (SimdLevel level in SimdLevels.All)
            {
                using RasterImage actual = Resampler.Resample(source, 23, 30, filter, palette, level);
                CollectionAssert.AreEqual(Bytes(scalar), Bytes(actual), $"{filter}, {level}");
            }
        }
    }

    [TestMethod]
    public void Resample_ExtremePixels_EveryLevel_EqualsScalar()
    {
        // Pixels of 0 and 255 in every sample, as hard edges, with the cubic and Lanczos lobes overshooting both ways.
        using var source = RasterImage.Create(50, 40, PixelFormat.Rgba32);
        for (int y = 0; y < source.Height; y++)
        {
            Span<byte> row = source.GetRowSpan(y);
            for (int i = 0; i < row.Length; i++)
            {
                row[i] = (byte)(((i / 4) + (y / 3)) % 3 == 0 ? 255 : 0);
            }
        }

        foreach (ResampleFilter filter in s_filters)
        {
            foreach ((int width, int height) in new[] { (19, 13), (50, 40), (101, 77) })
            {
                using RasterImage scalar = Resampler.Resample(source, width, height, filter, default, SimdLevel.Scalar);
                foreach (SimdLevel level in SimdLevels.All)
                {
                    using RasterImage actual = Resampler.Resample(source, width, height, filter, default, level);
                    CollectionAssert.AreEqual(Bytes(scalar), Bytes(actual), $"{filter} {width}x{height} {level}");
                }
            }
        }
    }

    [TestMethod]
    public void Resample_PublicEntryPoint_EqualsTheBestLevel_AndTheScalarPath()
    {
        Random random = TestRandom.Create();
        using RasterImage source = RandomImage(random, 90, 60, PixelFormat.Rgba32);
        using RasterImage publicResult = Resampler.Resample(source, 45, 30);
        using RasterImage best = Resampler.Resample(source, 45, 30, ResampleFilter.Lanczos3, default, SimdLevels.Best);
        using RasterImage scalar = Resampler.Resample(source, 45, 30, ResampleFilter.Lanczos3, default, SimdLevel.Scalar);
        CollectionAssert.AreEqual(Bytes(scalar), Bytes(publicResult));
        CollectionAssert.AreEqual(Bytes(scalar), Bytes(best));
    }

    [TestMethod]
    public void Resample_4KTo1080p_EveryLevel_EqualsScalar()
    {
        // The size of NFR-IMG-005, at a fraction of the rows: 3840 x 36 to 1920 x 18 with a smooth noisy image.
        Random random = TestRandom.Create();
        using var source = RasterImage.Create(3840, 36, PixelFormat.Rgba32);
        for (int y = 0; y < source.Height; y++)
        {
            Span<byte> row = source.GetRowSpan(y);
            random.NextBytes(row);
        }

        using RasterImage scalar = Resampler.Resample(source, 1920, 18, ResampleFilter.Lanczos3, default, SimdLevel.Scalar);
        foreach (SimdLevel level in SimdLevels.All)
        {
            using RasterImage actual = Resampler.Resample(source, 1920, 18, ResampleFilter.Lanczos3, default, level);
            CollectionAssert.AreEqual(Bytes(scalar), Bytes(actual), level.ToString());
        }
    }

    [TestMethod]
    public void HorizontalKernels_EveryImplementation_EqualsScalar_OnRandomRowsAndExtremeWeights()
    {
        // The widest levels pick the AVX2 multiply-add kernel on this class of machine, which hides the generic 256 and 512 kernels;
        // each is called here by name. The sizes cover tables of 1 to 25 taps (so every remainder of 2 and 4 taps) and the identity.
        Random random = TestRandom.Create();
        foreach (ResampleFilter filter in Enum.GetValues<ResampleFilter>())
        {
            foreach ((int from, int to) in new[] { (64, 63), (200, 33), (96, 96), (40, 150), (301, 7), (1000, 11) })
            {
                var table = ContributionTable.Create(filter, from, to);
                foreach (bool extreme in new[] { false, true })
                {
                    byte[] row = RandomBytes(random, 4 * from);
                    if (extreme)
                    {
                        for (int i = 0; i < row.Length; i++)
                        {
                            row[i] = random.Next(2) == 0 ? (byte)0 : (byte)255;
                        }
                    }

                    ushort[] scalar = new ushort[4 * to];
                    Resampler.HorizontalPass(row, scalar, table, SimdLevel.Scalar);
                    var implementations = new (string Name, Action<ushort[]> Run)[]
                    {
                        ("128", d => ResampleSimd.Horizontal128(row, d, table)),
                        ("256", d => ResampleSimd.Horizontal256(row, d, table)),
                        ("512", d => ResampleSimd.Horizontal512(row, d, table)),
                        ("Avx2", d => ResampleSimd.HorizontalAvx2(row, d, table)),
                    };
                    foreach ((string name, Action<ushort[]> run) in implementations)
                    {
                        if (name == "Avx2" && !(System.Runtime.Intrinsics.X86.Avx2.IsSupported && table.WeightsFitInt16))
                        {
                            continue;
                        }

                        ushort[] actual = new ushort[4 * to];
                        run(actual);
                        CollectionAssert.AreEqual(scalar, actual, $"{filter} {from} to {to}, kernel {name}, extreme {extreme}");
                    }
                }
            }
        }
    }

    // ------------------------------------------------------------------ the JPEG transform

    [TestMethod]
    public void Idct_EveryLevel_EqualsScalar_OnRandomBlocksAndExtremeCoefficients()
    {
        Random random = TestRandom.Create();
        int[] coefficients = new int[64];
        int[] scalar = new int[64];
        int[] actual = new int[64];
        byte[] scalarSamples = new byte[64];
        byte[] actualSamples = new byte[64];
        for (int block = 0; block < 3_000; block++)
        {
            int range = block % 3 == 0 ? 30_000 : 2_048;
            double density = (block % 7 + 1) / 8.0;
            for (int i = 0; i < 64; i++)
            {
                coefficients[i] = random.NextDouble() < density ? random.Next(-range, range + 1) : 0;
            }

            IntegerIdct.Transform(coefficients, scalar, SimdLevel.Scalar);
            IntegerIdct.TransformToSamples(coefficients, scalarSamples, SimdLevel.Scalar);
            foreach (SimdLevel level in SimdLevels.All)
            {
                IntegerIdct.Transform(coefficients, actual, level);
                CollectionAssert.AreEqual(scalar, actual, level.ToString());
                IntegerIdct.TransformToSamples(coefficients, actualSamples, level);
                CollectionAssert.AreEqual(scalarSamples, actualSamples, level.ToString());
            }
        }
    }

    // ------------------------------------------------------------------ helpers

    /// <summary>Converts a row into a buffer with a guard of sentinel bytes after the row, which must come back unchanged.</summary>
    private static byte[] ConvertRow(byte[] source, PixelFormat sourceFormat, PixelFormat destinationFormat, int width, byte[] palette, Rgba32? background, SimdLevel level)
    {
        int rowBytes = (int)destinationFormat.GetRowBytes(width);
        byte[] destination = new byte[rowBytes + 40];
        Array.Fill(destination, Sentinel);
        PixelConverter.Convert(source, sourceFormat, destination.AsSpan(0, rowBytes), destinationFormat, width, palette, null, background, level);
        for (int i = rowBytes; i < destination.Length; i++)
        {
            if (destination[i] != Sentinel)
            {
                Assert.Fail($"{sourceFormat} to {destinationFormat}, width {width}, {level}: byte {i} past the row ({rowBytes} bytes) was written.");
            }
        }

        return destination;
    }

    private static byte[] RandomBytes(Random random, int length)
    {
        byte[] bytes = new byte[length];
        random.NextBytes(bytes);
        return bytes;
    }

    private static RasterImage RandomImage(Random random, int width, int height, PixelFormat format)
    {
        var image = RasterImage.Create(width, height, format);
        for (int y = 0; y < height; y++)
        {
            Span<byte> row = image.GetRowSpan(y);
            random.NextBytes(row);
            if (format is PixelFormat.Rgba32Premultiplied or PixelFormat.Bgra32Premultiplied)
            {
                Premultiply.ApplyRow(row, row);
            }
        }

        return image;
    }

    private static byte[] Bytes(RasterImage image)
    {
        var bytes = new List<byte>();
        for (int y = 0; y < image.Height; y++)
        {
            bytes.AddRange(image.GetRowSpan(y).ToArray());
        }

        return [.. bytes];
    }
}
