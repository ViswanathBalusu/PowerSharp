// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Security.Cryptography;
using PowerSharp.Imaging.Processing;
using PowerSharp.Imaging.Processing.Simd;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Testing;

namespace PowerSharp.Imaging.Tests.Processing;

/// <summary>
/// Tests of the separable resampling with fixed-point weights (T14.12.03, FR-IMG-581, TR-IMG-018): the contribution tables against
/// hand-computed weights and a brute-force reading of spec 14 section 6.11.2, the weight sums, identity and constant images, the scalar
/// and vector paths, and golden outputs of every filter on a test chart, checked against a reference written from the spec text.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-581")]
public sealed class ResamplerTests
{
    private static readonly ResampleFilter[] s_filters =
    [
        ResampleFilter.Nearest,
        ResampleFilter.Box,
        ResampleFilter.Triangle,
        ResampleFilter.CatmullRom,
        ResampleFilter.MitchellNetravali,
        ResampleFilter.Lanczos3,
    ];

    private static readonly ResampleFilter[] s_kernelFilters = s_filters[1..];

    // ------------------------------------------------------------------ contribution tables

    [TestMethod]
    public void Table_HandComputedWeights_Triangle_Halving()
    {
        // s = 0.5, R = 2: the interior output i sees x = -0.75, -0.25, 0.25, 0.75, weights 0.25, 0.75, 0.75, 0.25 over 2.
        var table = ContributionTable.Create(ResampleFilter.Triangle, 8, 4);
        AssertRow(table, 1, 1, [2048, 6144, 6144, 2048]);
        AssertRow(table, 2, 3, [2048, 6144, 6144, 2048]);

        // Output 0 loses j = -1 to the edge: 0.75, 0.75, 0.25 over 1.75 quantize to 7022, 7022, 2341, which sum to 16,385;
        // the residue -1 goes to the first of the largest weights.
        AssertRow(table, 0, 0, [7021, 7022, 2341]);

        // The mirror image quantizes to 2341, 7022, 7022, and the residue again goes to the first of the largest, so the table is not
        // mirror-symmetric to the unit.
        AssertRow(table, 3, 5, [2341, 7021, 7022]);
    }

    [TestMethod]
    public void Table_HandComputedWeights_CatmullRom_Doubling()
    {
        // n_in 4, n_out 8, output 3: c = 1.25, x = -1.25, -0.25, 0.75, 1.75; k = -0.0703125, 0.8671875, 0.2265625, -0.0234375 (sum 1).
        var table = ContributionTable.Create(ResampleFilter.CatmullRom, 4, 8);
        AssertRow(table, 3, 0, [-1152, 14208, 3712, -384]);
    }

    [TestMethod]
    public void Table_HandComputedWeights_Mitchell_SameSize_IsNotTheIdentity()
    {
        // (B, C) = (1/3, 1/3): k(0) = 8/9, k(1) = 1/18, k(2) = 0. Interior: 910.2, 14,563.6, 910.2 round to 910, 14,564, 910 (sum 16,384).
        var table = ContributionTable.Create(ResampleFilter.MitchellNetravali, 5, 5);
        Assert.IsFalse(table.IsIdentity);
        AssertRow(table, 2, 1, [910, 14564, 910]);

        // At the edge 8/9 and 1/18 over 17/18: 16/17 and 1/17, 15,420.2 and 963.8, which round to 15,420 and 964.
        AssertRow(table, 0, 0, [15420, 964]);
        AssertRow(table, 4, 3, [964, 15420]);
    }

    [TestMethod]
    public void Table_HandComputedWeights_Lanczos3_And_Box_Halving_AreEqualPairs()
    {
        foreach (ResampleFilter filter in new[] { ResampleFilter.Box, ResampleFilter.Lanczos3 })
        {
            var table = ContributionTable.Create(filter, 2, 1);
            AssertRow(table, 0, 0, [8192, 8192]);
        }
    }

    [TestMethod]
    public void Table_Box_RangeWhoseEndsLieOnTheBoxEdge_TakesTheNearestSample()
    {
        // n_in 2, n_out 3, output 1: c = 0.5, R = 0.5, the contributors 0 and 1 are both at |x| = 0.5, where the box is 0.
        var table = ContributionTable.Create(ResampleFilter.Box, 2, 3);
        AssertRow(table, 0, 0, [16384]);
        AssertRow(table, 1, 1, [16384]);
        AssertRow(table, 2, 1, [16384]);
    }

    [TestMethod]
    public void Table_Nearest_TakesTheSampleUnderTheCentre()
    {
        // floor((2i + 1) n_in / (2 n_out)): 7 to 3 gives 1, 3, 5; 3 to 7 gives 0, 0, 1, 1, 1, 2, 2.
        AssertStarts(ContributionTable.Create(ResampleFilter.Nearest, 7, 3), [1, 3, 5]);
        AssertStarts(ContributionTable.Create(ResampleFilter.Nearest, 3, 7), [0, 0, 1, 1, 1, 2, 2]);
    }

    [TestMethod]
    public void Table_EverySizePair_WeightsSumTo16384_StayInTheSource_AndAreTrimmed()
    {
        foreach (ResampleFilter filter in s_filters)
        {
            foreach ((int sourceLength, int destinationLength) in SizePairs())
            {
                var table = ContributionTable.Create(filter, sourceLength, destinationLength);
                Assert.AreEqual(destinationLength, table.Length);
                for (int i = 0; i < destinationLength; i++)
                {
                    ReadOnlySpan<int> weights = table.GetWeights(i);
                    int start = table.GetStart(i);
                    string where = $"{filter} {sourceLength} -> {destinationLength}, output {i}";
                    Assert.IsGreaterThanOrEqualTo(1, weights.Length, where);
                    Assert.IsGreaterThanOrEqualTo(0, start, where);
                    Assert.IsLessThanOrEqualTo(sourceLength, start + weights.Length, where);
                    Assert.AreNotEqual(0, weights[0], where);
                    Assert.AreNotEqual(0, weights[^1], where);
                    int sum = 0;
                    int absoluteSum = 0;
                    foreach (int weight in weights)
                    {
                        sum += weight;
                        absoluteSum += Math.Abs(weight);
                    }

                    Assert.AreEqual(16384, sum, where);

                    // The bound that keeps the vertical sums (at most 32,640 times this) inside 32-bit integers with a margin of two.
                    Assert.IsLessThanOrEqualTo(2 * 16384, absoluteSum, where);
                }
            }
        }
    }

    [TestMethod]
    public void Table_EverySizePair_MatchesTheBruteForceReadingOfTheSpec()
    {
        foreach (ResampleFilter filter in s_filters)
        {
            foreach ((int sourceLength, int destinationLength) in SizePairs())
            {
                var table = ContributionTable.Create(filter, sourceLength, destinationLength);
                (int Start, int[] Weights)[] expected = ReferenceTable(filter, sourceLength, destinationLength);
                for (int i = 0; i < destinationLength; i++)
                {
                    string where = $"{filter} {sourceLength} -> {destinationLength}, output {i}";
                    Assert.AreEqual(expected[i].Start, table.GetStart(i), where);
                    CollectionAssert.AreEqual(expected[i].Weights, table.GetWeights(i).ToArray(), where);
                }
            }
        }
    }

    [TestMethod]
    public void Table_SameSize_IsTheIdentity_ForEveryInterpolatingFilter()
    {
        foreach (ResampleFilter filter in s_filters)
        {
            foreach (int length in new[] { 1, 2, 3, 17, 640 })
            {
                var table = ContributionTable.Create(filter, length, length);
                Assert.AreEqual(filter != ResampleFilter.MitchellNetravali || length == 1, table.IsIdentity, $"{filter}, {length}");
            }
        }
    }

    [TestMethod]
    public void Table_InvalidArguments_Throw()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => ContributionTable.Create(ResampleFilter.Box, 0, 4));
        Assert.Throws<ArgumentOutOfRangeException>(() => ContributionTable.Create(ResampleFilter.Box, 4, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => ContributionTable.Create((ResampleFilter)42, 4, 4));
    }

    // ------------------------------------------------------------------ images

    [TestMethod]
    public void Resample_SameSize_InterpolatingFilters_CopyTheSourceExactly()
    {
        Random random = TestRandom.Create();
        foreach (PixelFormat format in new[] { PixelFormat.Rgba32, PixelFormat.Rgba64, PixelFormat.Gray8, PixelFormat.Cmyk32 })
        {
            using RasterImage source = RandomImage(random, 13, 9, format);
            foreach (ResampleFilter filter in s_filters)
            {
                if (filter == ResampleFilter.MitchellNetravali)
                {
                    continue;
                }

                using RasterImage result = Resampler.Resample(source, 13, 9, filter);
                Assert.AreEqual(format, result.PixelFormat);
                CollectionAssert.AreEqual(Bytes(source), Bytes(result), $"{filter}, {format}");
            }
        }
    }

    [TestMethod]
    public void Resample_SameSize_Mitchell_SmoothsButKeepsAConstantImage()
    {
        using RasterImage constant = ConstantImage(7, 5, PixelFormat.Rgba32Premultiplied, [90, 40, 10, 200]);
        using RasterImage result = Resampler.Resample(constant, 7, 5, ResampleFilter.MitchellNetravali);
        CollectionAssert.AreEqual(Bytes(constant), Bytes(result));

        using RasterImage chart = TestChart(9, 7);
        using RasterImage smoothed = Resampler.Resample(chart, 9, 7, ResampleFilter.MitchellNetravali);
        CollectionAssert.AreNotEqual(Bytes(chart), Bytes(smoothed));
    }

    [TestMethod]
    public void Resample_ConstantImage_StaysConstant_ForEveryFilterAndSize()
    {
        (PixelFormat Format, byte[] Pixel)[] cases =
        [
            (PixelFormat.Rgba32Premultiplied, [90, 40, 10, 200]),
            (PixelFormat.Rgba32Premultiplied, [0, 0, 0, 0]),
            (PixelFormat.Bgra32Premultiplied, [255, 255, 255, 255]),
            (PixelFormat.Rgba32, [12, 200, 77, 255]),
            (PixelFormat.Rgb24, [255, 0, 128]),
            (PixelFormat.Gray8, [173]),
        ];
        foreach ((PixelFormat format, byte[] pixel) in cases)
        {
            using RasterImage source = ConstantImage(11, 6, format, pixel);
            foreach (ResampleFilter filter in s_filters)
            {
                foreach ((int width, int height) in new[] { (3, 2), (11, 6), (30, 17), (1, 1), (5, 40) })
                {
                    using RasterImage result = Resampler.Resample(source, width, height, filter);
                    using RasterImage expected = ConstantImage(width, height, format, pixel);
                    CollectionAssert.AreEqual(Bytes(expected), Bytes(result), $"{format} {filter} {width}x{height}");
                }
            }
        }
    }

    [TestMethod]
    public void Resample_SinglePixelSource_ReplicatesTheEdge()
    {
        using RasterImage source = ConstantImage(1, 1, PixelFormat.Rgba32Premultiplied, [30, 60, 90, 120]);
        foreach (ResampleFilter filter in s_filters)
        {
            using RasterImage result = Resampler.Resample(source, 6, 4, filter);
            using RasterImage expected = ConstantImage(6, 4, PixelFormat.Rgba32Premultiplied, [30, 60, 90, 120]);
            CollectionAssert.AreEqual(Bytes(expected), Bytes(result), filter.ToString());
        }
    }

    [TestMethod]
    public void Resample_StraightAlpha_IsFilteredPremultiplied_SoTransparentColourDoesNotBleed()
    {
        // Opaque red next to transparent green, halved with the box: premultiplied (127.5, 0, 0, 127.5) rounds to (128, 0, 0, 128),
        // which is straight red at alpha 128; filtering straight samples would have mixed in half the green.
        using var source = RasterImage.Create(2, 1, PixelFormat.Rgba32);
        new byte[] { 255, 0, 0, 255, 0, 255, 0, 0 }.CopyTo(source.GetRowSpan(0));

        using RasterImage result = Resampler.Resample(source, 1, 1, ResampleFilter.Box);

        CollectionAssert.AreEqual(new byte[] { 255, 0, 0, 128 }, result.GetRowSpan(0).ToArray());
    }

    [TestMethod]
    public void Resample_Overshoot_IsClampedAndColourNeverExceedsAlpha()
    {
        // A hard edge upsampled with Lanczos3 rings above 255 and below 0, and the colour of a premultiplied pixel can pass its alpha.
        using var source = RasterImage.Create(6, 1, PixelFormat.Rgba32Premultiplied);
        new byte[] { 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255 }.CopyTo(source.GetRowSpan(0));

        using RasterImage result = Resampler.Resample(source, 23, 1, ResampleFilter.Lanczos3);

        ReadOnlySpan<byte> row = result.GetRowSpan(0);
        bool sawIntermediate = false;
        for (int x = 0; x < 23; x++)
        {
            byte alpha = row[(4 * x) + 3];
            sawIntermediate |= alpha is > 0 and < 255;
            for (int c = 0; c < 3; c++)
            {
                Assert.IsLessThanOrEqualTo(alpha, row[(4 * x) + c]);
            }
        }

        Assert.IsTrue(sawIntermediate);
    }

    [TestMethod]
    public void Resample_EveryLevelEqualsScalar_OnRandomImages_EveryFilterAndSize()
    {
        Random random = TestRandom.Create();
        (int Width, int Height)[] sizes = [(1, 1), (3, 2), (7, 5), (16, 9), (31, 23), (45, 12), (64, 64), (5, 70)];
        foreach (PixelFormat format in new[] { PixelFormat.Rgba32Premultiplied, PixelFormat.Rgba32, PixelFormat.Rgb24, PixelFormat.Rgba64 })
        {
            using RasterImage source = RandomImage(random, 37, 21, format);
            foreach (ResampleFilter filter in s_filters)
            {
                foreach ((int width, int height) in sizes)
                {
                    using RasterImage scalar = Resampler.Resample(source, width, height, filter, default, SimdLevel.Scalar);
                    foreach (SimdLevel level in SimdLevels.All)
                    {
                        using RasterImage other = Resampler.Resample(source, width, height, filter, default, level);
                        CollectionAssert.AreEqual(Bytes(scalar), Bytes(other), $"{format} {filter} {width}x{height} {level}");
                    }
                }
            }
        }
    }

    [TestMethod]
    public void Kernels_EveryLevelEqualsScalar_OnRandomAndExtremeInputs()
    {
        Random random = TestRandom.Create();
        for (int round = 0; round < 200; round++)
        {
            int sourceLength = random.Next(1, 40);
            int destinationLength = random.Next(1, 40);
            var table = ContributionTable.Create(s_kernelFilters[round % s_kernelFilters.Length], sourceLength, destinationLength);
            byte[] pixels = new byte[4 * sourceLength];
            random.NextBytes(pixels);
            ushort[] scalar = new ushort[4 * destinationLength];
            Resampler.HorizontalPass(pixels, scalar, table, SimdLevel.Scalar);
            foreach (SimdLevel level in SimdLevels.All)
            {
                ushort[] other = new ushort[4 * destinationLength];
                Resampler.HorizontalPass(pixels, other, table, level);
                CollectionAssert.AreEqual(scalar, other, $"horizontal, round {round}, {level}");
            }

            // The vertical pass: random taps, the extreme and negative weights of the cubic and Lanczos lobes, rows with padding.
            int length = 4 * random.Next(1, 30);
            int stride = length + random.Next(0, 9);
            int firstRow = random.Next(0, 4);
            int[] weights = new int[random.Next(1, 7)];
            for (int k = 0; k < weights.Length; k++)
            {
                weights[k] = random.Next(-4000, 12000);
            }

            ushort[] rows = new ushort[(firstRow + weights.Length) * stride];
            for (int i = 0; i < rows.Length; i++)
            {
                rows[i] = (ushort)random.Next(0, 32641);
            }

            byte[] bytesScalar = new byte[length];
            Resampler.VerticalRow(rows, stride, firstRow, weights, bytesScalar, length, SimdLevel.Scalar);
            AssertVerticalReference(rows, stride, firstRow, weights, length, bytesScalar);
            foreach (SimdLevel level in SimdLevels.All)
            {
                byte[] bytesOther = new byte[length];
                Resampler.VerticalRow(rows, stride, firstRow, weights, bytesOther, length, level);
                CollectionAssert.AreEqual(bytesScalar, bytesOther, $"vertical, round {round}, {level}");
            }
        }
    }

    [TestMethod]
    public void VerticalRow_RoundsHalvesUp_ClampsAndLowersColourToAlpha_OnEveryLevel()
    {
        // One unit of the result is 2^21 and a weight of 16,384 is one, so an intermediate of 128 × v gives the sum v × 2^21.
        // The first pixel: 10.5 rounds up to 11, just below it to 10, 0 stays, 255 stays. The second has alpha 100: 200 is lowered to
        // it, 50 and 0 stay.
        ushort[] row = [1344, 1343, 0, 32640, 25600, 6400, 0, 12800];
        byte[] expected = [11, 10, 0, 255, 100, 50, 0, 100];
        foreach (SimdLevel level in SimdLevels.All)
        {
            byte[] result = new byte[8];
            Resampler.VerticalRow(row, 8, 0, [16384], result, 8, level);
            CollectionAssert.AreEqual(expected, result, level.ToString());

            // A negative sum clamps to 0, a sum above 255 to 255 (then the colour is lowered to the alpha, also 255).
            Resampler.VerticalRow(row, 8, 0, [-16384], result, 8, level);
            CollectionAssert.AreEqual(new byte[8], result, level.ToString());
            ushort[] bright = [32640, 32640, 0, 32640, 32640, 32640, 0, 32640];
            Resampler.VerticalRow(bright, 8, 0, [40000], result, 8, level);
            CollectionAssert.AreEqual(new byte[] { 255, 255, 0, 255, 255, 255, 0, 255 }, result, level.ToString());
        }
    }

    [TestMethod]
    public void VerticalRow_ShortBuffers_Throw()
    {
        ushort[] rows = new ushort[16];
        byte[] result = new byte[8];
        Assert.ThrowsExactly<ArgumentException>(() => Resampler.VerticalRow(rows, 8, 0, [8192, 8192, 1], result, 8, SimdLevel.Scalar));
        Assert.ThrowsExactly<ArgumentException>(() => Resampler.VerticalRow(rows, 8, 0, [16384], new byte[7], 8, SimdLevel.Scalar));
        Assert.ThrowsExactly<ArgumentException>(() => Resampler.VerticalRow(rows, 8, 0, [], result, 8, SimdLevel.Vector256));
        Assert.ThrowsExactly<ArgumentException>(() => Resampler.VerticalRow(rows, 6, 0, [16384], result, 8, SimdLevel.Vector256));
    }

    private static void AssertVerticalReference(ushort[] rows, int stride, int firstRow, int[] weights, int length, byte[] actual)
    {
        // A reading of the rule in 64-bit arithmetic: the sum of the weighted samples, plus half, floored to a multiple of 2^21.
        for (int i = 0; i < length; i += 4)
        {
            long[] value = new long[4];
            for (int c = 0; c < 4; c++)
            {
                long sum = 0;
                for (int k = 0; k < weights.Length; k++)
                {
                    sum += (long)weights[k] * rows[((firstRow + k) * stride) + i + c];
                }

                value[c] = Math.Clamp((sum + (1L << 20)) >> 21, 0, 255);
            }

            for (int c = 0; c < 3; c++)
            {
                Assert.AreEqual((byte)Math.Min(value[c], value[3]), actual[i + c], $"sample {i + c}");
            }

            Assert.AreEqual((byte)value[3], actual[i + 3], $"alpha {i + 3}");
        }
    }
    [TestMethod]
    public void Resample_GoldenChart_EqualsTheReference_AndThes_goldenHashes()
    {
        using RasterImage chart = TestChart(29, 19);
        byte[] chartBytes = Bytes(chart);
        (int Width, int Height)[] sizes = [(11, 7), (47, 31), (13, 40)];
        var hashes = new List<string>();
        foreach (ResampleFilter filter in s_filters)
        {
            foreach ((int width, int height) in sizes)
            {
                using RasterImage result = Resampler.Resample(chart, width, height, filter);
                byte[] actual = Bytes(result);
                byte[] expected = ReferenceResample(chartBytes, 29, 19, width, height, filter);
                CollectionAssert.AreEqual(expected, actual, $"{filter} {width}x{height}");
                hashes.Add($"{filter} {width}x{height} {Convert.ToHexStringLower(SHA256.HashData(actual))}");
            }
        }

        CollectionAssert.AreEqual(s_goldenHashes, hashes, string.Join(Environment.NewLine, hashes));
    }

    [TestMethod]
    public void Resample_IndexedSource_NearestKeepsTheIndices_OtherFiltersGiveRgba32()
    {
        using var source = RasterImage.Create(4, 2, PixelFormat.Indexed2);
        source.GetRowSpan(0)[0] = 0b00_01_10_11;
        source.GetRowSpan(1)[0] = 0b11_10_01_00;
        byte[] palette = [255, 0, 0, 255, 0, 255, 0, 255, 0, 0, 255, 255, 255, 255, 255, 128];

        using RasterImage nearest = Resampler.Resample(source, 8, 2, ResampleFilter.Nearest);
        Assert.AreEqual(PixelFormat.Indexed2, nearest.PixelFormat);
        CollectionAssert.AreEqual(new byte[] { 0b00_00_01_01, 0b10_10_11_11 }, nearest.GetRowSpan(0).ToArray());
        CollectionAssert.AreEqual(new byte[] { 0b11_11_10_10, 0b01_01_00_00 }, nearest.GetRowSpan(1).ToArray());

        using RasterImage filtered = Resampler.Resample(source, 2, 1, ResampleFilter.Box, palette);
        Assert.AreEqual(PixelFormat.Rgba32, filtered.PixelFormat);
        Assert.Throws<ArgumentException>(() => Resampler.Resample(source, 2, 1, ResampleFilter.Box));

        // The same size with an interpolating filter is an exact copy, which needs no palette.
        using RasterImage copy = Resampler.Resample(source, 4, 2, ResampleFilter.Lanczos3);
        Assert.AreEqual(PixelFormat.Indexed2, copy.PixelFormat);
        CollectionAssert.AreEqual(Bytes(source), Bytes(copy));
    }

    [TestMethod]
    public void Resample_Nearest_SubByteAndWideFormats_CopyThePixelUnderTheCentre()
    {
        using var source = RasterImage.Create(3, 1, PixelFormat.Indexed1);
        source.GetRowSpan(0)[0] = 0b101_00000;
        using RasterImage result = Resampler.Resample(source, 7, 1, ResampleFilter.Nearest);

        // Sources 0, 0, 1, 1, 1, 2, 2 are 1, 1, 0, 0, 0, 1, 1.
        Assert.AreEqual((byte)0b1100011_0, result.GetRowSpan(0)[0]);

        using var wide = RasterImage.Create(2, 1, PixelFormat.Rgba64);
        byte[] pixels = [1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16];
        pixels.CopyTo(wide.GetRowSpan(0));
        using RasterImage doubled = Resampler.Resample(wide, 4, 1, ResampleFilter.Nearest);
        CollectionAssert.AreEqual(pixels[..8].Concat(pixels[..8]).Concat(pixels[8..]).Concat(pixels[8..]).ToArray(), doubled.GetRowSpan(0).ToArray());
    }

    [TestMethod]
    public void Resample_WideSource_IsFilteredAt8Bits_AndScaledBackBy257()
    {
        Random random = TestRandom.Create();
        using RasterImage source = RandomImage(random, 9, 7, PixelFormat.Rgba64);
        using RasterImage result = Resampler.Resample(source, 4, 3, ResampleFilter.CatmullRom);

        Assert.AreEqual(PixelFormat.Rgba64, result.PixelFormat);
        for (int y = 0; y < 3; y++)
        {
            ReadOnlySpan<byte> row = result.GetRowSpan(y);
            for (int i = 0; i < row.Length; i += 2)
            {
                Assert.AreEqual(0, (row[i] | (row[i + 1] << 8)) % 257);
            }
        }
    }

    [TestMethod]
    public void Resample_Result_KeepsProfileAndMetadata_AndScalesTheResolution()
    {
        using var source = RasterImage.Create(100, 10, PixelFormat.Rgb24);
        source.SetDpi(300, 150);
        source.SetProfile(new byte[] { 1, 2, 3 });
        var metadata = new ImageMetadata { Orientation = ExifOrientation.Rotate90 };
        source.SetMetadata(metadata);

        using RasterImage result = Resampler.Resample(source, 50, 30, ResampleFilter.Triangle);

        Assert.AreEqual(150.0, result.DpiX);
        Assert.AreEqual(450.0, result.DpiY);
        CollectionAssert.AreEqual(new byte[] { 1, 2, 3 }, result.Profile.ToArray());
        Assert.AreSame(metadata, result.Metadata);
    }

    [TestMethod]
    public void Resample_InvalidArguments_Throw()
    {
        using var source = RasterImage.Create(4, 4, PixelFormat.Rgba32);
        Assert.Throws<ArgumentNullException>(() => Resampler.Resample(null!, 2, 2));
        Assert.Throws<ArgumentOutOfRangeException>(() => Resampler.Resample(source, 0, 2));
        Assert.Throws<ArgumentOutOfRangeException>(() => Resampler.Resample(source, 2, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => Resampler.Resample(source, 2, 2, (ResampleFilter)42));
        var disposed = RasterImage.Create(4, 4, PixelFormat.Rgba32);
        disposed.Dispose();
        Assert.Throws<ObjectDisposedException>(() => Resampler.Resample(disposed, 2, 2));
    }

    // ------------------------------------------------------------------ goldens

    /// <summary>The SHA-256 of the result rows of the test chart; each is also checked against <see cref="ReferenceResample"/> above.</summary>
    private static readonly string[] s_goldenHashes =
    [
        "Nearest 11x7 d3af771e699b26a512e6eaf1c18198a6e9a7cfdc9ce9ab5c1e21c44c21cd1092",
        "Nearest 47x31 cffe7a937c7fcacd6fe7a041972b50fc2f17edf2292834b94b7d260e0f796f85",
        "Nearest 13x40 fddbbac320dfd107520aef9fead9e06d1a93bf578c55e16c7d0c7724c41f2331",
        "Box 11x7 263c9ef7d2c234da8be8310af165a3259ea431709dea3a539e6427037784338f",
        "Box 47x31 cffe7a937c7fcacd6fe7a041972b50fc2f17edf2292834b94b7d260e0f796f85",
        "Box 13x40 d9d4e1e107b6b5eab4fc55f0560a42e85b2d30a45ee6738262a6db7616aea555",
        "Triangle 11x7 7f32ab15beb56ad948844d4010b5816fd7e345b6605b40db904770c9c3c85dab",
        "Triangle 47x31 c8985481e6d4d5ab98f1a2cac0c2988887469ef3d47fe7a803ce54eed9430b06",
        "Triangle 13x40 a430318266fcf4f5ce9a02eb3b93499484605354d57a5e3085a8ba2a397b7aaa",
        "CatmullRom 11x7 f1aa5e5a8037e7b40a25e9c71f5aeea9a0e925eaa31ac40a60cf41eeda4161e2",
        "CatmullRom 47x31 8cba4081700bb3a8eff01bb8214820241bd6ebff1bdffe28543df328957d398c",
        "CatmullRom 13x40 d5d4d04003766efcbdcd20fbc3df609ac76bf3ebb4ad00cd0fe23592c491bdee",
        "MitchellNetravali 11x7 11f804d0ae19cac8e266e502997a59f3bcf43d6a16a7ac4be5d552c96f97833a",
        "MitchellNetravali 47x31 d0049275852ae8d6fb3c65c59bf5b451916890d37cb7fbe6ddff59dcd0e98479",
        "MitchellNetravali 13x40 fd2839b3fe5f7bb2dc4cb62caeac77823ace3dce27716e3fd820603bf711659b",
        "Lanczos3 11x7 cde9a0c1e0b91d763569d048bcb4a4d9e2aa865cbc02c9a145707c970192344c",
        "Lanczos3 47x31 57e4c30f55780aaf441aae7d4186ef0b6bd665bfab6518ca5a7ebb5cb9eb5ae9",
        "Lanczos3 13x40 937137e73c63b4ff7907e86ba33c30cb747ca9c5b1f90d9c39b9e7e5d5491847",
    ];

    // ------------------------------------------------------------------ reference implementation, from the text of spec 14 section 6.11.2

    private static IEnumerable<(int SourceLength, int DestinationLength)> SizePairs()
    {
        for (int sourceLength = 1; sourceLength <= 24; sourceLength++)
        {
            for (int destinationLength = 1; destinationLength <= 24; destinationLength++)
            {
                yield return (sourceLength, destinationLength);
            }
        }

        yield return (1000, 7);
        yield return (7, 1000);
        yield return (4096, 3);
        yield return (1920, 1080);
        yield return (3840, 1920);
        yield return (333, 1000);
        yield return (1000, 333);
    }

    private static double ReferenceKernel(ResampleFilter filter, double x)
    {
        double t = Math.Abs(x);
        switch (filter)
        {
            case ResampleFilter.Box:
                return t < 0.5 ? 1 : 0;
            case ResampleFilter.Triangle:
                return Math.Max(0, 1 - t);
            case ResampleFilter.CatmullRom:
                return Cubic(t, 0, 0.5);
            case ResampleFilter.MitchellNetravali:
                return Cubic(t, 1.0 / 3, 1.0 / 3);
            default:
                return t >= 3 ? 0 : Sinc(t) * Sinc(t / 3);
        }

        static double Sinc(double v)
        {
            return v == 0 ? 1 : DeterministicMath.Sin(Math.PI * v) / (Math.PI * v);
        }

        static double Cubic(double v, double b, double c)
        {
            if (v < 1)
            {
                return (((12 - (9 * b) - (6 * c)) * v * v * v) + ((-18 + (12 * b) + (6 * c)) * v * v) + (6 - (2 * b))) / 6;
            }

            if (v < 2)
            {
                return (((-b - (6 * c)) * v * v * v) + (((6 * b) + (30 * c)) * v * v) + (((-12 * b) - (48 * c)) * v) + ((8 * b) + (24 * c))) / 6;
            }

            return 0;
        }
    }

    /// <summary>
    /// The contributors of every output by brute force: every j whose distance from the centre is within the support (decided on the
    /// exact rationals c = ((2i + 1) n_in - n_out) ÷ (2 n_out) and R = r × max(n_in, n_out) ÷ n_out), clipped to the source.
    /// </summary>
    private static (int Start, int[] Weights)[] ReferenceTable(ResampleFilter filter, int sourceLength, int destinationLength)
    {
        var table = new (int Start, int[] Weights)[destinationLength];
        long twiceRadius = filter switch
        {
            ResampleFilter.Box => 1,
            ResampleFilter.Triangle => 2,
            ResampleFilter.CatmullRom or ResampleFilter.MitchellNetravali => 4,
            _ => 6,
        };
        for (int i = 0; i < destinationLength; i++)
        {
            int nearest = (int)Math.Floor((i + 0.5) * sourceLength / destinationLength);
            if (filter == ResampleFilter.Nearest)
            {
                table[i] = (nearest, [16384]);
                continue;
            }

            long centreTimesTwoOut = (((2L * i) + 1) * sourceLength) - destinationLength;
            var indices = new List<int>();
            var raw = new List<double>();
            for (int j = 0; j < sourceLength; j++)
            {
                // |j - c| <= R  <=>  |2 n_out j - (2i + 1) n_in + n_out| <= 2r max(n_in, n_out).
                if (Math.Abs((2L * destinationLength * j) - centreTimesTwoOut) <= twiceRadius * Math.Max(sourceLength, destinationLength))
                {
                    // (j - c) × min(1, s) as one rational, (2 n_out j - (2i + 1) n_in + n_out) × min(n_in, n_out) ÷ (2 n_out n_in), rounded
                    // once: computing c first and then the difference rounds twice, which puts box edges such as 7 -> 6 at 0.49999...
                    double distance = (double)(((2L * destinationLength * j) - centreTimesTwoOut) * Math.Min(sourceLength, destinationLength)) / (2.0 * destinationLength * sourceLength);
                    indices.Add(j);
                    raw.Add(ReferenceKernel(filter, distance));
                }
            }

            double sum = raw.Sum();
            if (sum <= 0)
            {
                table[i] = (nearest, [16384]);
                continue;
            }

            int[] quantized = raw.Select(w => (int)Math.Round(w / sum * 16384, MidpointRounding.AwayFromZero)).ToArray();
            int largest = Array.IndexOf(quantized, quantized.Max());
            quantized[largest] += 16384 - quantized.Sum();
            int first = Array.FindIndex(quantized, w => w != 0);
            int last = Array.FindLastIndex(quantized, w => w != 0);
            table[i] = (indices[first], quantized[first..(last + 1)]);
        }

        return table;
    }

    /// <summary>Resamples premultiplied R, G, B, A bytes with the reference tables, the horizontal pass first.</summary>
    private static byte[] ReferenceResample(byte[] source, int sourceWidth, int sourceHeight, int width, int height, ResampleFilter filter)
    {
        (int Start, int[] Weights)[] columns = ReferenceTable(filter, sourceWidth, width);
        (int Start, int[] Weights)[] rows = ReferenceTable(filter, sourceHeight, height);
        int[,,] intermediate = new int[sourceHeight, width, 4];
        for (int y = 0; y < sourceHeight; y++)
        {
            for (int x = 0; x < width; x++)
            {
                for (int c = 0; c < 4; c++)
                {
                    long sum = 0;
                    for (int k = 0; k < columns[x].Weights.Length; k++)
                    {
                        sum += (long)columns[x].Weights[k] * source[(((y * sourceWidth) + columns[x].Start + k) * 4) + c];
                    }

                    // The value times 128, rounded half up, in 0..255 x 128.
                    intermediate[y, x, c] = (int)Math.Clamp(Math.Floor((sum / 128.0) + 0.5), 0, 255 * 128);
                }
            }
        }

        byte[] result = new byte[width * height * 4];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                int[] pixel = new int[4];
                for (int c = 0; c < 4; c++)
                {
                    long sum = 0;
                    for (int k = 0; k < rows[y].Weights.Length; k++)
                    {
                        sum += (long)rows[y].Weights[k] * intermediate[rows[y].Start + k, x, c];
                    }

                    pixel[c] = (int)Math.Clamp(Math.Floor((sum / (16384.0 * 128)) + 0.5), 0, 255);
                }

                for (int c = 0; c < 4; c++)
                {
                    result[(((y * width) + x) * 4) + c] = (byte)(c == 3 ? pixel[3] : Math.Min(pixel[c], pixel[3]));
                }
            }
        }

        return result;
    }

    // ------------------------------------------------------------------ helpers

    private static void AssertRow(ContributionTable table, int index, int start, int[] weights)
    {
        Assert.AreEqual(start, table.GetStart(index), $"start of output {index}");
        CollectionAssert.AreEqual(weights, table.GetWeights(index).ToArray(), $"weights of output {index}: {string.Join(", ", table.GetWeights(index).ToArray())}");
    }

    private static void AssertStarts(ContributionTable table, int[] starts)
    {
        for (int i = 0; i < starts.Length; i++)
        {
            Assert.AreEqual(starts[i], table.GetStart(i), $"output {i}");
            Assert.AreEqual(1, table.GetWeights(i).Length);
            Assert.AreEqual(16384, table.GetWeights(i)[0]);
        }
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

    private static RasterImage ConstantImage(int width, int height, PixelFormat format, byte[] pixel)
    {
        var image = RasterImage.Create(width, height, format);
        for (int y = 0; y < height; y++)
        {
            Span<byte> row = image.GetRowSpan(y);
            for (int x = 0; x < width; x++)
            {
                pixel.CopyTo(row.Slice(x * pixel.Length));
            }
        }

        return image;
    }

    /// <summary>A random image; premultiplied formats get valid pixels (colour at most alpha).</summary>
    private static RasterImage RandomImage(Random random, int width, int height, PixelFormat format)
    {
        var image = RasterImage.Create(width, height, format);
        for (int y = 0; y < height; y++)
        {
            Span<byte> row = image.GetRowSpan(y);
            random.NextBytes(row);
            if (format == PixelFormat.Rgba32Premultiplied)
            {
                Premultiply.ApplyRow(row, row);
            }
        }

        return image;
    }

    /// <summary>
    /// A premultiplied chart: 4 × 4 cells of saturated colours, a gray ramp in the rows 8 to 11, and alpha that falls from the left to
    /// the right in the lower rows, so that hard edges, gradients and translucency are all filtered.
    /// </summary>
    private static RasterImage TestChart(int width, int height)
    {
        byte[][] colours = [[255, 0, 0], [0, 255, 0], [0, 0, 255], [255, 255, 0], [0, 255, 255], [255, 0, 255], [255, 255, 255], [0, 0, 0]];
        var image = RasterImage.Create(width, height, PixelFormat.Rgba32Premultiplied);
        for (int y = 0; y < height; y++)
        {
            Span<byte> row = image.GetRowSpan(y);
            for (int x = 0; x < width; x++)
            {
                byte[] colour = colours[((x / 4) + (3 * (y / 4))) % colours.Length];
                byte red = colour[0];
                byte green = colour[1];
                byte blue = colour[2];
                byte alpha = 255;
                if (y is >= 8 and < 12)
                {
                    red = green = blue = (byte)(x * 255 / (width - 1));
                }
                else if (y >= 12)
                {
                    alpha = (byte)(255 - (x * 255 / (width - 1)));
                }

                row[4 * x] = Premultiply.Apply(red, alpha);
                row[(4 * x) + 1] = Premultiply.Apply(green, alpha);
                row[(4 * x) + 2] = Premultiply.Apply(blue, alpha);
                row[(4 * x) + 3] = alpha;
            }
        }

        return image;
    }
}
