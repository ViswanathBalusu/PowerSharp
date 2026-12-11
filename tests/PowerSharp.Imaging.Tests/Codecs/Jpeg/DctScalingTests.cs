// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Imaging.Codecs;
using PowerSharp.Imaging.Codecs.Jpeg;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Primitives.Limits;
using PowerSharp.Testing;

namespace PowerSharp.Imaging.Tests.Codecs.Jpeg;

/// <summary>
/// Tests of the DCT scaling of the JPEG decoder (T14.03.05, FR-IMG-259): the scale chosen for a target size, the reduced 4 × 4, 2 × 2 and
/// DC-only inverse DCTs against a double-precision reference, the planes and pixels that sequential and progressive frames give at 1/2,
/// 1/4 and 1/8, their closeness to a box-downscaled full decode, and the images above the limits that are decoded at a reduced size.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-259")]
public sealed class DctScalingTests
{
    private const double MinimumPsnr = 35.0;

    private static readonly string[] s_corrupt = ["PS1402"];
    private static readonly PixelFormat[] s_formats = [PixelFormat.Rgb24, PixelFormat.Rgba32];

    // ---- The choice of the scale ----

    [TestMethod]
    [DataRow(1600, 1200, 800, 600, 1)]
    [DataRow(1600, 1200, 400, 300, 2)]
    [DataRow(1600, 1200, 200, 150, 3)]
    [DataRow(1600, 1200, 100, 100, 3)]
    [DataRow(1600, 1200, 1, 1, 3)]
    [DataRow(1600, 1200, 801, 600, 0)]
    [DataRow(1600, 1200, 800, 601, 0)]
    [DataRow(1600, 1200, 1600, 1200, 0)]
    [DataRow(1600, 1200, 2000, 1500, 0)]
    [DataRow(1600, 1200, 100, 600, 1)]
    [DataRow(1600, 1200, 800, 100, 1)]
    [DataRow(1600, 1200, 799, 599, 1)]
    [DataRow(1001, 501, 501, 251, 1)]
    [DataRow(1001, 501, 251, 126, 2)]
    [DataRow(1001, 501, 126, 63, 3)]
    [DataRow(1001, 501, 502, 251, 0)]
    [DataRow(1001, 501, 251, 127, 1)]
    [DataRow(9, 9, 5, 5, 1)]
    [DataRow(9, 9, 3, 3, 2)]
    [DataRow(9, 9, 2, 2, 3)]
    [DataRow(1, 1, 1, 1, 3)]
    [DataRow(1, 1, 2, 2, 0)]
    public void ChooseShift_TakesTheLargestReductionThatStaysAtLeastTheTarget(int width, int height, int targetWidth, int targetHeight, int expected)
    {
        int shift = ScaledIdct.ChooseShift(width, height, new Size2I(targetWidth, targetHeight));

        Assert.AreEqual(expected, shift);
    }

    [TestMethod]
    public void ChooseShift_WithoutATarget_IsFullSize()
    {
        Assert.AreEqual(0, ScaledIdct.ChooseShift(4000, 3000, null));
    }

    [TestMethod]
    [DataRow(1, 0, 1)]
    [DataRow(1, 3, 1)]
    [DataRow(8, 3, 1)]
    [DataRow(9, 3, 2)]
    [DataRow(203, 1, 102)]
    [DataRow(203, 2, 51)]
    [DataRow(203, 3, 26)]
    [DataRow(65_535, 3, 8192)]
    public void ScaledSize_DividesAndRoundsUp(int value, int shift, int expected)
    {
        Assert.AreEqual(expected, ScaledIdct.ScaledSize(value, shift));
    }

    // ---- The reduced transforms ----

    // The transform of order n of the lowest n x n coefficients, scaled to keep the mean, in double precision:
    // f(x, y) = sum over u, v < n of C(u) C(v) / 4 F[v][u] cos((2x + 1) u pi / 2n) cos((2y + 1) v pi / 2n), plus 128.
    private static double[] ReducedReference(double[] natural, int side)
    {
        double[] values = new double[side * side];
        for (int y = 0; y < side; y++)
        {
            for (int x = 0; x < side; x++)
            {
                double sum = 0;
                for (int v = 0; v < side; v++)
                {
                    for (int u = 0; u < side; u++)
                    {
                        double cu = u == 0 ? Math.Sqrt(0.5) : 1.0;
                        double cv = v == 0 ? Math.Sqrt(0.5) : 1.0;
                        sum += cu * cv * natural[(v * 8) + u] * Math.Cos(((2 * x) + 1) * u * Math.PI / (2 * side)) * Math.Cos(((2 * y) + 1) * v * Math.PI / (2 * side));
                    }
                }

                values[(y * side) + x] = (sum / 4) + 128;
            }
        }

        return values;
    }

    [TestMethod]
    [DataRow(1, 4)]
    [DataRow(2, 2)]
    [DataRow(3, 1)]
    public void Transform_MatchesTheDoublePrecisionReducedTransformWithinOne(int shift, int side)
    {
        uint state = 12345u + (uint)shift;
        int[] coefficients = new int[64];
        byte[] samples = new byte[side * side];
        for (int block = 0; block < 3000; block++)
        {
            // Dequantized coefficients: large at low frequencies, small at high ones, as a JPEG block has them.
            for (int i = 0; i < 64; i++)
            {
                state = (state * 1664525u) + 1013904223u;
                int range = (block % 3) switch
                {
                    0 => 1600 / (1 + (i / 8) + (i % 8)),
                    1 => 200,
                    _ => 1 + (i == 0 ? 1000 : 40),
                };
                coefficients[i] = (int)((state >> 8) % (uint)((2 * range) + 1)) - range;
            }

            ScaledIdct.Transform(coefficients, samples, shift);

            double[] reference = ReducedReference([.. coefficients.Select(static c => (double)c)], side);
            for (int i = 0; i < samples.Length; i++)
            {
                int expected = (int)Math.Clamp(Math.Round(reference[i], MidpointRounding.AwayFromZero), 0, 255);
                Assert.IsLessThanOrEqualTo(1, Math.Abs(expected - samples[i]), string.Create(CultureInfo.InvariantCulture, $"shift {shift}, block {block}, sample {i}: {samples[i]} against {reference[i]}"));
            }
        }
    }

    [TestMethod]
    public void Transform_AtFullSize_IsTheFullInverseDct()
    {
        int[] coefficients = [.. Enumerable.Range(0, 64).Select(static i => ((i * 37) % 61) - 30)];
        byte[] expected = new byte[64];
        byte[] actual = new byte[64];
        IntegerIdct.TransformToSamples(coefficients, expected);

        ScaledIdct.Transform(coefficients, actual, 0);

        CollectionAssert.AreEqual(expected, actual);
    }

    [TestMethod]
    [DataRow(1, 4)]
    [DataRow(2, 2)]
    [DataRow(3, 1)]
    public void Transform_OfADcOnlyBlock_IsOneValueAtEveryScale(int shift, int side)
    {
        foreach (int dc in new[] { -2000, -1024, -9, 0, 7, 100, 1023, 2040 })
        {
            int[] coefficients = new int[64];
            coefficients[0] = dc;
            byte[] samples = new byte[side * side];

            ScaledIdct.Transform(coefficients, samples, shift);

            // The mean of the block is kept: the sample is 128 + DC / 8.
            int expected = (int)Math.Clamp(Math.Round(128 + (dc / 8.0), MidpointRounding.AwayFromZero), 0, 255);
            foreach (byte sample in samples)
            {
                Assert.AreEqual(IntegerIdct.TransformDcOnly(dc), sample);
                Assert.IsLessThanOrEqualTo(1, Math.Abs(expected - sample), string.Create(CultureInfo.InvariantCulture, $"DC {dc}"));
            }
        }
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    public void Transform_OfExtremeCoefficients_ClampsWithoutOverflow(int shift)
    {
        byte[] samples = new byte[(8 >> shift) * (8 >> shift)];
        foreach ((int dc, byte expected) in new[] { (int.MaxValue, (byte)255), (int.MinValue, (byte)0) })
        {
            int[] coefficients = new int[64];
            Array.Fill(coefficients, dc);

            ScaledIdct.Transform(coefficients, samples, shift);

            // Every coefficient is limited to +-8,192 first; all of them at one extreme put the corner of the block against the clamp.
            Assert.AreEqual(expected, samples[0]);
        }
    }

    [TestMethod]
    public void Transform_WithABadShiftOrShortSpans_Throws()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ScaledIdct.Transform(new int[64], new byte[64], -1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ScaledIdct.Transform(new int[64], new byte[64], 4));
        Assert.ThrowsExactly<ArgumentException>(() => ScaledIdct.Transform(new int[63], new byte[64], 1));
        Assert.ThrowsExactly<ArgumentException>(() => ScaledIdct.Transform(new int[64], new byte[15], 1));
        Assert.ThrowsExactly<ArgumentException>(() => ScaledIdct.Transform(new int[64], Array.Empty<byte>(), 3));
    }

    // ---- The test pictures ----

    // A photo-like picture: smooth gradients and waves, a soft edge and a little noise.
    private static Func<int, int, int> Photo(int seed)
    {
        return (x, y) =>
        {
            // Luma has the full swing; the chroma components (seeds above 0) swing by a quarter, as the colour of a photograph does.
            double swing = seed == 0 ? 1.0 : 0.25;
            double noise = ((int)((((uint)x * 73856093u) ^ ((uint)y * 19349663u) ^ ((uint)seed * 83492791u)) % 5u) - 2) * 0.8;
            double value = 128
                + (swing * 45 * Math.Sin((x / 17.0) + seed))
                + (swing * 35 * Math.Cos((y / 23.0) - seed))
                + (swing * 20 * Math.Sin((x + y) / 31.0))
                + (swing * 25 * Math.Tanh(((x * 0.6) + (y * 0.3) - (40 + (10 * seed))) / 4.0))
                + noise;
            return (int)Math.Clamp(Math.Round(value), 0, 255);
        };
    }

    private static TestComponent[] Components(string sampling)
    {
        string[] factors = sampling.Split(',');
        return
        [
            .. factors.Select((factor, i) => new TestComponent(
                (byte)(i + 1),
                int.Parse(factor[..1], CultureInfo.InvariantCulture),
                int.Parse(factor[2..], CultureInfo.InvariantCulture),
                i == 0 ? 0 : 1,
                i == 0 ? 0 : 1,
                i == 0 ? 0 : 1,
                Photo(i))),
        ];
    }

    private static byte[] BaselineFile(int width, int height, string sampling, byte[][]? segments = null)
    {
        byte[] encoded = new TestBaselineEncoder { Width = width, Height = height, Components = Components(sampling) }.Encode().Bytes;
        return segments is null ? encoded : JpegBytes.Concat(JpegBytes.Soi, JpegBytes.Concat(segments), encoded[2..]);
    }

    private static byte[] ProgressiveFile(int width, int height, string sampling)
    {
        var source = new TestBaselineEncoder { Width = width, Height = height, Components = Components(sampling) };
        TestEncodedImage baseline = source.Encode();
        return new TestProgressiveEncoder
        {
            Source = source,
            Image = baseline,
            Script = TestProgressiveEncoder.StandardScript(source.Components.Length),
        }.Encode().Bytes;
    }

    private static RasterImage Decode(byte[] file, Size2I? target, CollectingDiagnosticsSink? sink = null, ImageLimits? limits = null)
    {
        return RasterImage.Decode(file, new DecodeOptions { TargetSize = target, Diagnostics = sink, Limits = limits ?? ImageLimits.Default });
    }

    private static string[] Codes(CollectingDiagnosticsSink sink)
    {
        return [.. sink.Diagnostics.Select(static d => d.Code.Value)];
    }

    // ---- The planes ----

    // The expected planes at a scale: the reduced transform in double precision of every block that the encoder coded, 128 elsewhere.
    private static byte[][] ReducedPlanes(TestEncodedImage image, int shift)
    {
        int side = 8 >> shift;
        int[] natural = [0, 1, 8, 16, 9, 2, 3, 10, 17, 24, 32, 25, 18, 11, 4, 5, 12, 19, 26, 33, 40, 48, 41, 34, 27, 20, 13, 6, 7, 14, 21, 28, 35, 42, 49, 56, 57, 50, 43, 36, 29, 22, 15, 23, 30, 37, 44, 51, 58, 59, 52, 45, 38, 31, 39, 46, 53, 60, 61, 54, 47, 55, 62, 63];
        byte[][] planes = new byte[image.Blocks.Length][];
        for (int c = 0; c < planes.Length; c++)
        {
            (int columns, int rows) = image.PlaneBlocks[c];
            int width = columns * side;
            planes[c] = new byte[width * rows * side];
            Array.Fill(planes[c], (byte)128);
            ushort[] table = image.Quantization[c]!;
            foreach (((int column, int row), int[] zigzag) in image.Blocks[c])
            {
                double[] coefficients = new double[64];
                for (int k = 0; k < 64; k++)
                {
                    coefficients[natural[k]] = zigzag[k] * (double)table[k];
                }

                double[] values = ReducedReference(coefficients, side);
                for (int y = 0; y < side; y++)
                {
                    for (int x = 0; x < side; x++)
                    {
                        planes[c][(((row * side) + y) * width) + (column * side) + x] = (byte)Math.Clamp(Math.Round(values[(y * side) + x], MidpointRounding.AwayFromZero), 0, 255);
                    }
                }
            }
        }

        return planes;
    }

    private static byte[][] DecodePlanes(byte[] file, Size2I target, out int shift, out (int Width, int Height)[] sizes)
    {
        using var request = DecodeRequest.Create(new DecodeOptions { TargetSize = target }, CancellationToken.None);
        using JpegDecodedFrame frame = JpegScanDecoder.Decode(file, request);
        shift = frame.ScaleShift;
        byte[][] planes = new byte[frame.PlaneCount][];
        sizes = new (int, int)[frame.PlaneCount];
        for (int i = 0; i < planes.Length; i++)
        {
            RasterImage plane = frame.GetPlane(i);
            sizes[i] = (plane.Width, plane.Height);
            planes[i] = new byte[plane.Width * plane.Height];
            for (int y = 0; y < plane.Height; y++)
            {
                plane.GetRowSpan(y).CopyTo(planes[i].AsSpan(y * plane.Width));
            }
        }

        return planes;
    }

    [TestMethod]
    [DataRow(45, 33, "1x1", 1)]
    [DataRow(45, 33, "1x1", 2)]
    [DataRow(45, 33, "1x1", 3)]
    [DataRow(50, 38, "2x2,1x1,1x1", 1)]
    [DataRow(50, 38, "2x2,1x1,1x1", 2)]
    [DataRow(50, 38, "2x2,1x1,1x1", 3)]
    [DataRow(61, 19, "2x1,1x1,1x1", 2)]
    [DataRow(31, 26, "1x1,1x1,1x1,1x1", 1)]
    [DataRow(29, 23, "3x1,1x1,1x1", 3)]
    [DataRow(23, 19, "2x2,1x2,2x1", 2)]
    public void Decode_Baseline_GivesTheReducedTransformOfEveryBlock(int width, int height, string sampling, int shift)
    {
        var encoder = new TestBaselineEncoder { Width = width, Height = height, Components = Components(sampling) };
        TestEncodedImage image = encoder.Encode();
        int side = 8 >> shift;

        // A target just below the scaled size asks for exactly this scale.
        var target = new Size2I((width + (1 << shift) - 1) >> shift, (height + (1 << shift) - 1) >> shift);
        byte[][] actual = DecodePlanes(image.Bytes, target, out int chosen, out (int Width, int Height)[] sizes);

        Assert.AreEqual(shift, chosen);
        byte[][] expected = ReducedPlanes(image, shift);
        for (int c = 0; c < expected.Length; c++)
        {
            Assert.AreEqual((image.PlaneBlocks[c].Columns * side, image.PlaneBlocks[c].Rows * side), sizes[c]);
            Assert.HasCount(expected[c].Length, actual[c]);
            int worst = 0;
            for (int i = 0; i < expected[c].Length; i++)
            {
                worst = Math.Max(worst, Math.Abs(expected[c][i] - actual[c][i]));
            }

            Assert.IsLessThanOrEqualTo(1, worst, $"{sampling} 1/{1 << shift} component {c}");
        }
    }

    [TestMethod]
    [DataRow("1x1", 1)]
    [DataRow("2x2,1x1,1x1", 1)]
    [DataRow("2x2,1x1,1x1", 2)]
    [DataRow("2x1,1x1,1x1", 3)]
    public void Decode_Progressive_GivesTheSamePlanesAsTheSequentialTwinAtEveryScale(string sampling, int shift)
    {
        const int Width = 77;
        const int Height = 51;
        var target = new Size2I((Width + (1 << shift) - 1) >> shift, (Height + (1 << shift) - 1) >> shift);

        byte[][] sequential = DecodePlanes(BaselineFile(Width, Height, sampling), target, out int sequentialShift, out (int Width, int Height)[] sequentialSizes);
        byte[][] progressive = DecodePlanes(ProgressiveFile(Width, Height, sampling), target, out int progressiveShift, out (int Width, int Height)[] progressiveSizes);

        Assert.AreEqual(shift, sequentialShift);
        Assert.AreEqual(shift, progressiveShift);
        CollectionAssert.AreEqual(sequentialSizes, progressiveSizes);

        // Compare the samples of the components (the padding of the last blocks is not part of the image).
        int maxHorizontal = sampling.Split(',').Max(static f => int.Parse(f[..1], CultureInfo.InvariantCulture));
        int maxVertical = sampling.Split(',').Max(static f => int.Parse(f[2..], CultureInfo.InvariantCulture));
        string[] factors = sampling.Split(',');
        for (int c = 0; c < sequential.Length; c++)
        {
            int componentWidth = ((((Width * int.Parse(factors[c][..1], CultureInfo.InvariantCulture)) + maxHorizontal - 1) / maxHorizontal) + (1 << shift) - 1) >> shift;
            int componentHeight = ((((Height * int.Parse(factors[c][2..], CultureInfo.InvariantCulture)) + maxVertical - 1) / maxVertical) + (1 << shift) - 1) >> shift;
            int stride = sequentialSizes[c].Width;
            for (int y = 0; y < componentHeight; y++)
            {
                CollectionAssert.AreEqual(
                    sequential[c].AsSpan(y * stride, componentWidth).ToArray(),
                    progressive[c].AsSpan(y * stride, componentWidth).ToArray(),
                    $"{sampling} 1/{1 << shift} component {c} row {y}");
            }
        }
    }

    // ---- The images ----

    [TestMethod]
    [DataRow(203, 147, 203, 147, 203, 147)]
    [DataRow(203, 147, 1000, 1000, 203, 147)]
    [DataRow(203, 147, 102, 74, 102, 74)]
    [DataRow(203, 147, 103, 74, 203, 147)]
    [DataRow(203, 147, 101, 73, 102, 74)]
    [DataRow(203, 147, 51, 37, 51, 37)]
    [DataRow(203, 147, 50, 36, 51, 37)]
    [DataRow(203, 147, 26, 19, 26, 19)]
    [DataRow(203, 147, 5, 5, 26, 19)]
    [DataRow(203, 147, 1, 74, 102, 74)]
    [DataRow(203, 147, 1, 100, 203, 147)]
    [DataRow(8, 8, 1, 1, 1, 1)]
    [DataRow(1, 1, 1, 1, 1, 1)]
    public void Decode_WithATargetSize_IsTheSmallestScaleAtLeastTheTarget(int width, int height, int targetWidth, int targetHeight, int expectedWidth, int expectedHeight)
    {
        byte[] file = BaselineFile(width, height, "2x2,1x1,1x1");

        using RasterImage image = Decode(file, new Size2I(targetWidth, targetHeight));

        Assert.AreEqual((expectedWidth, expectedHeight), (image.Width, image.Height));
        Assert.AreEqual(PixelFormat.Rgb24, image.PixelFormat);
    }

    [TestMethod]
    public void Decode_WithoutATargetSize_IsFullSize()
    {
        byte[] file = BaselineFile(203, 147, "2x2,1x1,1x1");

        using RasterImage image = Decode(file, null);

        Assert.AreEqual((203, 147), (image.Width, image.Height));
    }

    // The mean of every block of N x N pixels of the full decode, clipped to the image, per channel.
    private static byte[] BoxDownscale(RasterImage full, int shift, int width, int height)
    {
        int factor = 1 << shift;
        int step = full.PixelFormat.GetBytesPerPixel();
        byte[] result = new byte[width * height * step];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                for (int channel = 0; channel < step; channel++)
                {
                    int sum = 0;
                    int count = 0;
                    for (int j = y * factor; j < Math.Min((y + 1) * factor, full.Height); j++)
                    {
                        ReadOnlySpan<byte> row = full.GetRowSpan(j);
                        for (int i = x * factor; i < Math.Min((x + 1) * factor, full.Width); i++)
                        {
                            sum += row[(i * step) + channel];
                            count++;
                        }
                    }

                    result[(((y * width) + x) * step) + channel] = (byte)((sum + (count / 2)) / count);
                }
            }
        }

        return result;
    }

    private static double Psnr(byte[] expected, RasterImage actual)
    {
        int step = actual.PixelFormat.GetBytesPerPixel();
        double squares = 0;
        for (int y = 0; y < actual.Height; y++)
        {
            ReadOnlySpan<byte> row = actual.GetRowSpan(y);
            for (int i = 0; i < actual.Width * step; i++)
            {
                double difference = expected[(y * actual.Width * step) + i] - row[i];
                squares += difference * difference;
            }
        }

        double mse = squares / expected.Length;
        return mse == 0 ? double.PositiveInfinity : 10 * Math.Log10(255.0 * 255.0 / mse);
    }

    [TestMethod]
    [DataRow(203, 147, "1x1", false, 1)]
    [DataRow(203, 147, "1x1", false, 2)]
    [DataRow(203, 147, "1x1", false, 3)]
    [DataRow(203, 147, "1x1", true, 2)]
    [DataRow(203, 147, "1x1,1x1,1x1", false, 1)]
    [DataRow(203, 147, "1x1,1x1,1x1", false, 2)]
    [DataRow(203, 147, "1x1,1x1,1x1", false, 3)]
    [DataRow(203, 147, "2x2,1x1,1x1", false, 1)]
    [DataRow(203, 147, "2x2,1x1,1x1", false, 2)]
    [DataRow(203, 147, "2x2,1x1,1x1", false, 3)]
    [DataRow(203, 147, "2x2,1x1,1x1", true, 1)]
    [DataRow(203, 147, "2x2,1x1,1x1", true, 3)]
    [DataRow(256, 192, "2x1,1x1,1x1", false, 2)]
    [DataRow(256, 192, "2x2,1x1,1x1", false, 3)]
    [DataRow(640, 480, "2x2,1x1,1x1", false, 1)]
    [DataRow(640, 480, "2x2,1x1,1x1", false, 2)]
    [DataRow(640, 480, "2x2,1x1,1x1", false, 3)]
    public void Decode_WithATargetSize_IsCloseToTheBoxDownscaledFullDecode(int width, int height, string sampling, bool progressive, int shift)
    {
        byte[] file = progressive ? ProgressiveFile(width, height, sampling) : BaselineFile(width, height, sampling);
        var target = new Size2I((width + (1 << shift) - 1) >> shift, (height + (1 << shift) - 1) >> shift);
        using RasterImage full = Decode(file, null);
        byte[] box = BoxDownscale(full, shift, target.Width, target.Height);

        using RasterImage scaled = Decode(file, target);

        Assert.AreEqual((target.Width, target.Height), (scaled.Width, scaled.Height));
        Assert.AreEqual(full.PixelFormat, scaled.PixelFormat);
        double psnr = Psnr(box, scaled);
        Assert.IsGreaterThanOrEqualTo(MinimumPsnr, psnr, string.Create(CultureInfo.InvariantCulture, $"{width}x{height} {sampling} {(progressive ? "progressive" : "sequential")} 1/{1 << shift}: PSNR {psnr:F2} dB"));
    }

    [TestMethod]
    public void Decode_ScaledImage_KeepsItsSizeOnThePage()
    {
        byte[] file = BaselineFile(200, 120, "1x1,1x1,1x1", [JpegBytes.Jfif(1, 96, 72)]);

        using RasterImage full = Decode(file, null);
        using RasterImage half = Decode(file, new Size2I(100, 60));
        using RasterImage eighth = Decode(file, new Size2I(25, 15));

        Assert.AreEqual(96.0, full.DpiX, 1e-9);
        Assert.AreEqual(72.0, full.DpiY, 1e-9);
        Assert.AreEqual((100, 60), (half.Width, half.Height));
        Assert.AreEqual(48.0, half.DpiX, 1e-9);
        Assert.AreEqual(36.0, half.DpiY, 1e-9);
        Assert.AreEqual((25, 15), (eighth.Width, eighth.Height));
        Assert.AreEqual(12.0, eighth.DpiX, 1e-9);
        Assert.AreEqual(9.0, eighth.DpiY, 1e-9);
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    public void Decode_ScaledPreferredFormats_GiveTheScaledSize(int shift)
    {
        byte[] file = BaselineFile(75, 43, "2x2,1x1,1x1");
        var target = new Size2I((75 + (1 << shift) - 1) >> shift, (43 + (1 << shift) - 1) >> shift);

        foreach (PixelFormat format in s_formats)
        {
            using var image = RasterImage.Decode(file, new DecodeOptions { TargetSize = target, PreferredFormat = format });

            Assert.AreEqual(format, image.PixelFormat);
            Assert.AreEqual((target.Width, target.Height), (image.Width, image.Height));
        }
    }

    [TestMethod]
    public void Decode_ScaledTruncatedData_KeepsWhatWasDecodedAndReportsPs1402()
    {
        byte[] file = BaselineFile(160, 120, "2x2,1x1,1x1");
        byte[] truncated = file[..(file.Length * 2 / 3)];
        var sink = new CollectingDiagnosticsSink();

        using RasterImage image = Decode(truncated, new Size2I(40, 30), sink);

        Assert.AreEqual((40, 30), (image.Width, image.Height));
        CollectionAssert.AreEqual(s_corrupt, Codes(sink));
        ReadOnlySpan<byte> last = image.GetRowSpan(29);
        Assert.AreEqual((128, 128, 128), (last[0], last[1], last[2]));
    }

    // ---- Images above the limits ----

    [TestMethod]
    public void Decode_AboveTheLimitsWithClamp_IsDecodedAtTheReductionThatFits()
    {
        byte[] file = BaselineFile(40, 30, "2x2,1x1,1x1");
        var sink = new CollectingDiagnosticsSink();

        // 40 x 30 = 1,200 pixels; 1/2 is 300, 1/4 is 10 x 8 = 80, which fits 100.
        using RasterImage image = Decode(file, null, sink, new ImageLimits { MaxPixels = 100 });

        Assert.AreEqual((10, 8), (image.Width, image.Height));
        CollectionAssert.Contains(Codes(sink), "PS0510");
        using RasterImage full = Decode(file, null);
        Assert.IsGreaterThanOrEqualTo(MinimumPsnr, Psnr(BoxDownscale(full, 2, 10, 8), image));
    }

    [TestMethod]
    public void Decode_AboveTheLimitsWithClampAndALargerTarget_UsesTheLargerReduction()
    {
        byte[] file = BaselineFile(40, 30, "2x2,1x1,1x1");

        using RasterImage image = Decode(file, new Size2I(5, 4), null, new ImageLimits { MaxPixels = 100 });

        Assert.AreEqual((5, 4), (image.Width, image.Height));
    }

    [TestMethod]
    public void Decode_AboveTheLimitsWithClampAndASmallerTarget_StaysWithinTheLimits()
    {
        byte[] file = BaselineFile(40, 30, "2x2,1x1,1x1");

        using RasterImage image = Decode(file, new Size2I(30, 20), null, new ImageLimits { MaxPixels = 100 });

        Assert.AreEqual((10, 8), (image.Width, image.Height));
    }

    [TestMethod]
    public void Decode_AboveTheLimitsByMoreThanOneEighth_FailsWithPs1404()
    {
        byte[] file = BaselineFile(40, 30, "1x1");
        var sink = new CollectingDiagnosticsSink();

        // 1/8 is 5 x 4 = 20 pixels, above 10.
        ImageDecodeException exception = Assert.ThrowsExactly<ImageDecodeException>(() => Decode(file, null, sink, new ImageLimits { MaxPixels = 10 }));

        Assert.AreEqual("PS1404", exception.Code.Value);
    }

    [TestMethod]
    public void Decode_AboveTheLimitsWithFail_StillThrowsResourceLimitExceeded()
    {
        byte[] file = BaselineFile(40, 30, "1x1");
        var sink = new CollectingDiagnosticsSink();

        Assert.ThrowsExactly<ResourceLimitExceededException>(() => Decode(file, new Size2I(5, 4), sink, new ImageLimits { MaxPixels = 100, Action = LimitAction.Fail }));
    }
}
