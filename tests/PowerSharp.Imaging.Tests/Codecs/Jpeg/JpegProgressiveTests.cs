// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Imaging.Codecs;
using PowerSharp.Imaging.Codecs.Jpeg;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Testing;

namespace PowerSharp.Imaging.Tests.Codecs.Jpeg;

/// <summary>
/// Tests of the progressive JPEG decoder (T14.03.03, FR-IMG-251, FR-IMG-253): progressive twins of the baseline corpus, written by
/// <see cref="TestProgressiveEncoder"/> from the coefficients that <see cref="TestBaselineEncoder"/> coded, must decode to exactly the
/// samples of their baseline twins, and to a double-precision reference decode of the coefficients a decoder holds after any number of
/// scans within 1 of 255. Hand-coded streams check DC and AC refinement bit by bit; restart intervals, broken progressions, truncated
/// and corrupt data check the damage rules (FR-IMG-254, FR-IMG-263).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-253")]
public sealed class JpegProgressiveTests
{
    private static readonly string[] s_corrupt = ["PS1402"];

    private sealed record Decoded(byte[][] Planes, (int Width, int Height)[] Sizes, string[] Codes, string? DamageReason);

    private static Decoded Decode(byte[] file)
    {
        var sink = new CollectingDiagnosticsSink();
        using var request = DecodeRequest.Create(new DecodeOptions { Diagnostics = sink }, CancellationToken.None);
        using JpegDecodedFrame frame = JpegScanDecoder.Decode(file, request);
        byte[][] planes = new byte[frame.PlaneCount][];
        var sizes = new (int, int)[frame.PlaneCount];
        for (int i = 0; i < frame.PlaneCount; i++)
        {
            RasterImage plane = frame.GetPlane(i);
            Assert.AreEqual(PixelFormat.Gray8, plane.PixelFormat);
            sizes[i] = (plane.Width, plane.Height);
            planes[i] = new byte[plane.Width * plane.Height];
            for (int y = 0; y < plane.Height; y++)
            {
                plane.GetRowSpan(y).CopyTo(planes[i].AsSpan(y * plane.Width));
            }
        }

        return new Decoded(planes, sizes, [.. sink.Diagnostics.Select(static d => d.Code.Value)], frame.DamageReason);
    }

    private static void AssertFails(byte[] file, string code)
    {
        var sink = new CollectingDiagnosticsSink();
        using var request = DecodeRequest.Create(new DecodeOptions { Diagnostics = sink }, CancellationToken.None);
        ImageDecodeException exception = Assert.ThrowsExactly<ImageDecodeException>(() => JpegScanDecoder.Decode(file, request));
        Assert.AreEqual(code, exception.Code.Value);
        CollectionAssert.AreEqual(new[] { code }, sink.Diagnostics.Select(static d => d.Code.Value).ToArray());
    }

    // The same pictures as the baseline tests: smooth gradients, edges and noise, different per component.
    private static Func<int, int, int> Picture(int seed)
    {
        return (x, y) =>
        {
            int noise = (int)((((uint)x * 73856093u) ^ ((uint)y * 19349663u) ^ ((uint)seed * 83492791u)) % 41) - 20;
            double wave = 70 * Math.Sin((x + (3 * seed)) / 4.0) * Math.Cos((y - seed) / 6.0);
            int edge = ((x / 11) + (y / 7) + seed) % 3 == 0 ? 40 : -20;
            return Math.Clamp(128 + (int)wave + noise + edge, 0, 255);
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
                Picture(i))),
        ];
    }

    private static TestProgressiveScan[] Script(string name, int components)
    {
        return name switch
        {
            "standard" => TestProgressiveEncoder.StandardScript(components),
            "spectral" => TestProgressiveEncoder.SpectralOnlyScript(components),
            _ => TestProgressiveEncoder.DeepApproximationScript(components),
        };
    }

    private static (TestBaselineEncoder Source, TestEncodedImage Baseline, TestProgressiveEncoder Encoder) Twins(
        int width,
        int height,
        string sampling,
        string script,
        int restartInterval = 0,
        int[][]? baselineScans = null)
    {
        TestComponent[] components = Components(sampling);
        var source = new TestBaselineEncoder { Width = width, Height = height, Components = components, Scans = baselineScans, RestartInterval = restartInterval };
        TestEncodedImage baseline = source.Encode();
        var encoder = new TestProgressiveEncoder { Source = source, Image = baseline, Script = Script(script, components.Length), RestartInterval = restartInterval };
        return (source, baseline, encoder);
    }

    private static void AssertWithinOne(byte[][] expected, Decoded actual, string? context = null)
    {
        Assert.HasCount(expected.Length, actual.Planes);
        for (int c = 0; c < expected.Length; c++)
        {
            Assert.HasCount(expected[c].Length, actual.Planes[c], context);
            int worst = 0;
            int at = -1;
            for (int i = 0; i < expected[c].Length; i++)
            {
                int difference = Math.Abs(expected[c][i] - actual.Planes[c][i]);
                if (difference > worst)
                {
                    worst = difference;
                    at = i;
                }
            }

            Assert.IsLessThanOrEqualTo(1, worst, string.Create(CultureInfo.InvariantCulture, $"{context} component {c}: largest difference {worst} at sample {at} of a plane {actual.Sizes[c].Width} wide"));
        }
    }

    // The samples of each component inside its own size (the padding blocks are coded differently by the two processes).
    private static void AssertSameImageSamples(TestBaselineEncoder source, Decoded expected, Decoded actual, string context)
    {
        int maxH = source.Components.Max(static c => c.Horizontal);
        int maxV = source.Components.Max(static c => c.Vertical);
        for (int c = 0; c < source.Components.Length; c++)
        {
            int width = ((source.Width * source.Components[c].Horizontal) + maxH - 1) / maxH;
            int height = ((source.Height * source.Components[c].Vertical) + maxV - 1) / maxV;
            Assert.AreEqual(expected.Sizes[c], actual.Sizes[c], context);
            int stride = actual.Sizes[c].Width;
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    int index = (y * stride) + x;
                    if (expected.Planes[c][index] != actual.Planes[c][index])
                    {
                        Assert.Fail(string.Create(CultureInfo.InvariantCulture, $"{context} component {c} differs at ({x}, {y}): baseline {expected.Planes[c][index]}, progressive {actual.Planes[c][index]}"));
                    }
                }
            }
        }
    }

    // ---- Progressive twins of the baseline corpus ----

    [TestMethod]
    [DataRow(37, 21, "1x1", "standard")]
    [DataRow(8, 8, "1x1", "deep")]
    [DataRow(1, 1, "2x2,1x1,1x1", "standard")]
    [DataRow(45, 33, "2x2,1x1,1x1", "standard")]
    [DataRow(45, 33, "2x2,1x1,1x1", "spectral")]
    [DataRow(45, 33, "2x2,1x1,1x1", "deep")]
    [DataRow(50, 19, "2x1,1x1,1x1", "standard")]
    [DataRow(16, 30, "1x2,1x1,1x1", "deep")]
    [DataRow(61, 17, "4x1,1x1,1x1", "standard")]
    [DataRow(29, 23, "3x1,1x1,1x1", "spectral")]
    [DataRow(31, 26, "1x1,1x1,1x1", "standard")]
    [DataRow(33, 40, "1x1,1x1,1x1,1x1", "standard")]
    [DataRow(35, 26, "2x2,1x1,1x1,2x2", "deep")]
    [DataRow(23, 19, "2x2,1x2,2x1", "standard")]
    [DataRow(40, 12, "1x1,2x2,1x1", "spectral")]
    [Requirement("FR-IMG-251")]
    [Requirement("TR-IMG-003")]
    public void Decode_ProgressiveTwinOfABaselineImage_HasIdenticalSamples(int width, int height, string sampling, string script)
    {
        (TestBaselineEncoder source, TestEncodedImage baseline, TestProgressiveEncoder encoder) = Twins(width, height, sampling, script);
        TestProgressiveImage progressive = encoder.Encode();

        Decoded expected = Decode(baseline.Bytes);
        Decoded actual = Decode(progressive.Bytes);

        AssertSameImageSamples(source, expected, actual, $"{sampling} {script}");
        AssertWithinOne(TestBaselineEncoder.ReferencePlanes(encoder.Expected(encoder.Script.Length)), actual, $"{sampling} {script}");
        Assert.IsEmpty(actual.Codes);
        Assert.IsNull(actual.DamageReason);
    }

    [TestMethod]
    [DataRow("standard")]
    [DataRow("spectral")]
    [DataRow("deep")]
    public void Decode_TwinOfABaselineImageWithOneScanPerComponent_HasIdenticalSamples(string script)
    {
        (TestBaselineEncoder source, TestEncodedImage baseline, TestProgressiveEncoder encoder) = Twins(43, 27, "2x1,1x2,1x1", script, baselineScans: [[0], [1], [2]]);

        Decoded expected = Decode(baseline.Bytes);
        Decoded actual = Decode(encoder.Encode().Bytes);

        AssertSameImageSamples(source, expected, actual, script);
        Assert.IsEmpty(actual.Codes);
    }

    /// <summary>A flat picture with a few edges: most bands are empty, so first and refinement scans code long EOB runs.</summary>
    [TestMethod]
    [DataRow("standard")]
    [DataRow("deep")]
    public void Decode_LongEndOfBandRuns_HaveIdenticalSamples(string script)
    {
        var source = new TestBaselineEncoder
        {
            Width = 160,
            Height = 96,
            Components = [new TestComponent(1, 1, 1, 0, 0, 0, static (x, y) => 90 + (x / 40 * 30) + (x == 97 && y > 50 ? 80 : 0))],
        };
        TestEncodedImage baseline = source.Encode();
        var encoder = new TestProgressiveEncoder { Source = source, Image = baseline, Script = Script(script, 1) };
        TestProgressiveImage progressive = encoder.Encode();
        Assert.IsGreaterThan(16, progressive.LongestFirstEobRun);
        Assert.IsGreaterThan(16, progressive.LongestRefinementEobRun);

        Decoded expected = Decode(baseline.Bytes);
        Decoded actual = Decode(progressive.Bytes);

        AssertSameImageSamples(source, expected, actual, script);
        Assert.IsEmpty(actual.Codes);
    }

    [TestMethod]
    [DataRow(1, "standard")]
    [DataRow(3, "deep")]
    [DataRow(7, "standard")]
    [DataRow(5, "spectral")]
    [Requirement("FR-IMG-254")]
    public void Decode_RestartIntervals_ResetPredictorsAndEobRunsAndGiveIdenticalSamples(int interval, string script)
    {
        (TestBaselineEncoder source, TestEncodedImage baseline, TestProgressiveEncoder encoder) = Twins(80, 48, "2x2,1x1,1x1", script, interval);
        TestProgressiveImage progressive = encoder.Encode();
        Assert.IsTrue(progressive.RestartOffsets.All(static offsets => offsets.Count > 0));

        Decoded expected = Decode(baseline.Bytes);
        Decoded actual = Decode(progressive.Bytes);

        AssertSameImageSamples(source, expected, actual, script);
        Assert.IsEmpty(actual.Codes);
    }

    // ---- Annex G bit by bit ----

    /// <summary>
    /// One 8 × 8 block, quantization value k + 1 at zigzag position k. DC first (Al = 1): category 1, bit 1 (+1, so DC = 2). AC first
    /// 1–63 (Al = 1): run 0 size 1 bit 1 (k = 1 is +2), run 1 size 1 bit 0 (k = 3 is −2), EOB. AC refinement 1–63 (Ah = 1, Al = 0):
    /// symbol run 0 size 1 with sign 1 and the correction bit 1 of k = 1 (k = 1 becomes 3, k = 2 is +1); symbol run 1 size 1 with sign
    /// 0 and the correction bit 0 of k = 3 (k = 3 stays −2, k = 4 is skipped, k = 5 is −1); EOB0. DC refinement: bit 1 (DC = 3).
    /// </summary>
    [TestMethod]
    public void Decode_HandCodedRefinementScans_GiveTheCoefficientsOfAnnexG()
    {
        // DC table of K.3.1: category 1 is 010. AC table: 00 = EOB0, 01 = 0x01, 100 = 0x02, 101 = 0x11. Padding bits are ones.
        byte[] file = JpegBytes.Concat(
            JpegBytes.Soi,
            JpegBytes.Dqt(0),
            JpegBytes.Sof(JpegBytes.Sof2, 8, 8, 8, JpegBytes.Component(1, 1, 1, 0)),
            JpegBytes.DcTable(),
            JpegBytes.AcTable(),
            JpegBytes.Sos(0, 0, 0, 1, (1, 0, 0)),
            [0b0101_1111],
            JpegBytes.Sos(1, 63, 0, 1, (1, 0, 0)),
            [0b0111_0100, 0b0111_1111],
            JpegBytes.Sos(1, 63, 1, 0, (1, 0, 0)),
            [0b0111_1010, 0b0001_1111],
            JpegBytes.Sos(0, 0, 1, 0, (1, 0, 0)),
            [0xFF, 0x00],
            JpegBytes.Eoi);

        Decoded decoded = Decode(file);

        double[] natural = new double[64];
        natural[0] = 3 * 1;
        natural[1] = 3 * 2;
        natural[8] = 1 * 3;
        natural[16] = -2 * 4;
        natural[2] = -1 * 6;
        AssertWithinOne([TestBaselineEncoder.ReferenceSamples(natural)], decoded);
        Assert.IsEmpty(decoded.Codes);
    }

    /// <summary>
    /// Two blocks (16 × 8), DC 0. AC first 1–2 (Al = 1): block 0 codes +1 at k = 1 (stored as 2), then EOB1 with bit 0, a run of two
    /// bands that ends block 0 and covers block 1. AC refinement 1–2 (Ah = 1, Al = 0): EOB1 with bit 0 (both blocks), followed by the
    /// correction bits of the coefficients with a non-zero history in the run, here only k = 1 of block 0: 1, which makes it 3.
    /// </summary>
    [TestMethod]
    public void Decode_HandCodedEndOfBandRunsAcrossBlocks_RefineOnlyTheNonZeroHistory()
    {
        // AC table: 00 = EOB0, 01 = EOB1, 100 = 0x01, 101 = 0x11. DC table of K.3.1: category 0 is 00. Padding bits are ones.
        byte[] counts = [0, 2, 2, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0];
        byte[] symbols = [0x00, 0x10, 0x01, 0x11];

        byte[] file = JpegBytes.Concat(
            JpegBytes.Soi,
            JpegBytes.Dqt(0),
            JpegBytes.Sof(JpegBytes.Sof2, 8, 16, 8, JpegBytes.Component(1, 1, 1, 0)),
            JpegBytes.DcTable(),
            JpegBytes.Dht(true, 0, counts, symbols),
            JpegBytes.Sos(0, 0, 0, 0, (1, 0, 0)),
            [0b0000_1111],
            JpegBytes.Sos(1, 2, 0, 1, (1, 0, 0)),
            [0b1001_0101],
            JpegBytes.Sos(1, 2, 1, 0, (1, 0, 0)),
            [0b0101_1111],
            JpegBytes.Eoi);

        Decoded decoded = Decode(file);

        double[] first = new double[64];
        first[1] = 3 * 2;
        byte[] left = TestBaselineEncoder.ReferenceSamples(first);
        byte[] right = TestBaselineEncoder.ReferenceSamples(new double[64]);
        byte[] expected = new byte[16 * 8];
        for (int y = 0; y < 8; y++)
        {
            Array.Copy(left, y * 8, expected, y * 16, 8);
            Array.Copy(right, y * 8, expected, (y * 16) + 8, 8);
        }

        AssertWithinOne([expected], decoded);
        Assert.IsEmpty(decoded.Codes);
    }

    // ---- Damage ----

    [TestMethod]
    [DataRow(1)]
    [DataRow(4)]
    [DataRow(9)]
    [Requirement("FR-IMG-263")]
    public void Decode_TruncatedBetweenScans_GivesTheCoefficientsOfTheScansReadWithPs1402(int scans)
    {
        (_, _, TestProgressiveEncoder encoder) = Twins(45, 33, "2x2,1x1,1x1", "standard");
        TestProgressiveImage progressive = encoder.Encode();
        byte[] file = progressive.Bytes[..progressive.ScanOffsets[scans]];

        Decoded decoded = Decode(file);

        AssertWithinOne(TestBaselineEncoder.ReferencePlanes(encoder.Expected(scans)), decoded, scans.ToString(CultureInfo.InvariantCulture));
        CollectionAssert.AreEqual(s_corrupt, decoded.Codes);
        Assert.IsNotNull(decoded.DamageReason);
    }

    [TestMethod]
    [Requirement("FR-IMG-263")]
    public void Decode_TruncatedInsideTheFirstScan_KeepsTheBlocksBeforeTheCutWithPs1402()
    {
        (_, _, TestProgressiveEncoder encoder) = Twins(80, 48, "1x1", "standard");
        TestProgressiveImage progressive = encoder.Encode();
        int start = progressive.ScanOffsets[0];
        int end = progressive.ScanOffsets[1];
        byte[] file = progressive.Bytes[..((start + end) / 2)];

        Decoded decoded = Decode(file);

        CollectionAssert.AreEqual(s_corrupt, decoded.Codes);
        Assert.IsTrue(decoded.Planes[0].Any(static sample => sample != 128));
        Assert.IsTrue(decoded.Planes[0][^8..].All(static sample => sample == 128));
    }

    [TestMethod]
    [DataRow(2)]
    [DataRow(6)]
    [Requirement("FR-IMG-263")]
    [Requirement("FR-IMG-254")]
    public void Decode_CorruptIntervalOfARefinementScan_KeepsItsBlocksAtTheEarlierScansAndDecodesTheRest(int marker)
    {
        (_, _, TestProgressiveEncoder encoder) = Twins(80, 48, "1x1", "standard", 2);
        TestProgressiveImage progressive = encoder.Encode();
        int last = encoder.Script.Length - 1;
        int offset = progressive.RestartOffsets[last][marker] + 2;
        byte[] file = [.. progressive.Bytes.AsSpan(0, offset), 0xFF, 0x00, 0xFF, 0x00, .. progressive.Bytes.AsSpan(offset)];

        Decoded decoded = Decode(file);

        HashSet<(int, int, int)> lost = [.. Enumerable.Range((marker + 1) * 2, 2).SelectMany(mcu => progressive.McuBlocks[last][mcu])];
        TestEncodedImage expected = encoder.Expected(encoder.Script.Length, (scan, c, column, row) => scan == last && lost.Contains((c, column, row)));
        AssertWithinOne(TestBaselineEncoder.ReferencePlanes(expected), decoded);
        CollectionAssert.AreEqual(s_corrupt, decoded.Codes);
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(5)]
    [Requirement("FR-IMG-254")]
    public void Decode_MissingRestartMarkerInAnAcScan_DecodesTheFollowingDataAsTheNextIntervalWithPs1402(int marker)
    {
        (TestBaselineEncoder source, TestEncodedImage baseline, TestProgressiveEncoder encoder) = Twins(80, 48, "1x1", "standard", 2);
        TestProgressiveImage progressive = encoder.Encode();
        int offset = progressive.RestartOffsets[1][marker];
        byte[] file = [.. progressive.Bytes.AsSpan(0, offset), .. progressive.Bytes.AsSpan(offset + 2)];

        Decoded decoded = Decode(file);

        AssertSameImageSamples(source, Decode(baseline.Bytes), decoded, "missing marker");
        CollectionAssert.AreEqual(s_corrupt, decoded.Codes);
    }

    [TestMethod]
    public void Decode_RefinementWithoutAFirstScan_IsSkippedWithPs1402()
    {
        (TestBaselineEncoder source, TestEncodedImage baseline, _) = Twins(24, 16, "1x1", "spectral");
        var encoder = new TestProgressiveEncoder
        {
            Source = source,
            Image = baseline,
            Script = [new([0], 0, 0, 0, 0), new([0], 1, 63, 0, 0), new([0], 1, 63, 1, 0), new([0], 1, 63, 0, 0), new([0], 0, 0, 1, 0)],
        };

        Decoded decoded = Decode(encoder.Encode().Bytes);

        AssertSameImageSamples(source, Decode(baseline.Bytes), decoded, "skipped scans");
        CollectionAssert.AreEqual(s_corrupt, decoded.Codes);
        Assert.IsNotNull(decoded.DamageReason);
    }

    [TestMethod]
    public void Decode_AcScanBeforeTheDcScan_IsDecodedWithPs1402()
    {
        (TestBaselineEncoder source, TestEncodedImage baseline, _) = Twins(24, 16, "1x1", "spectral");
        var encoder = new TestProgressiveEncoder { Source = source, Image = baseline, Script = [new([0], 1, 63, 0, 0), new([0], 0, 0, 0, 0)] };

        Decoded decoded = Decode(encoder.Encode().Bytes);

        AssertSameImageSamples(source, Decode(baseline.Bytes), decoded, "AC first");
        CollectionAssert.AreEqual(s_corrupt, decoded.Codes);
    }

    [TestMethod]
    public void Decode_ComponentWithoutScans_StaysMidGrayWithPs1402()
    {
        (TestBaselineEncoder source, TestEncodedImage baseline, _) = Twins(24, 16, "1x1,1x1,1x1", "spectral");
        var encoder = new TestProgressiveEncoder
        {
            Source = source,
            Image = baseline,
            Script = [new([0, 1], 0, 0, 0, 0), new([0], 1, 63, 0, 0), new([1], 1, 63, 0, 0)],
        };

        Decoded decoded = Decode(encoder.Encode().Bytes);

        AssertWithinOne(TestBaselineEncoder.ReferencePlanes(encoder.Expected(3)), decoded);
        Assert.IsTrue(decoded.Planes[2].All(static sample => sample == 128));
        CollectionAssert.AreEqual(s_corrupt, decoded.Codes);
    }

    /// <summary>Damaged streams decode partially or fail with <see cref="ImageDecodeException"/>; nothing else escapes.</summary>
    [TestMethod]
    [DataRow("standard")]
    [DataRow("deep")]
    [Requirement("FR-IMG-263")]
    public void Decode_RandomlyDamagedStreams_DecodeOrFailWithImageDecodeExceptionOnly(string script)
    {
        (_, _, TestProgressiveEncoder encoder) = Twins(40, 24, "2x2,1x1,1x1", script, 3);
        byte[] original = encoder.Encode().Bytes;
        var random = new Random(1403);
        for (int round = 0; round < 300; round++)
        {
            byte[] file = [.. original];
            int changes = 1 + random.Next(8);
            for (int i = 0; i < changes; i++)
            {
                int at = random.Next(2, file.Length);
                file[at] = random.Next(4) == 0 ? (byte)0xFF : (byte)random.Next(256);
            }

            if (random.Next(5) == 0)
            {
                file = file[..random.Next(2, file.Length)];
            }

            try
            {
                using var request = DecodeRequest.Create(new DecodeOptions(), CancellationToken.None);
                using JpegDecodedFrame frame = JpegScanDecoder.Decode(file, request);
                Assert.IsGreaterThan(0, frame.PlaneCount);
            }
            catch (ImageDecodeException)
            {
                // Refused or nothing decodable: the documented failure.
            }
        }
    }

    [TestMethod]
    [Requirement("FR-IMG-263")]
    public void Decode_NoBlockDecodes_FailsWithPs1402()
    {
        byte[] file = JpegBytes.Concat(
            JpegBytes.Soi,
            JpegBytes.Dqt(0),
            JpegBytes.Sof(JpegBytes.Sof2, 8, 8, 8, JpegBytes.Component(1, 1, 1, 0)),
            JpegBytes.DcTable(),
            JpegBytes.Sos(0, 0, 0, 0, (1, 0, 0)),
            [0xFF, 0x00, 0xFF, 0x00],
            JpegBytes.Eoi);

        AssertFails(file, "PS1402");
    }

    [TestMethod]
    [DataRow(0xC2, 12)]
    [DataRow(0xCA, 8)]
    public void Decode_ProgressiveFrameOutsideItsProcess_FailsWithPs1404(int marker, int precision)
    {
        byte[] file = JpegBytes.Concat(
            JpegBytes.Soi,
            JpegBytes.Dqt(0),
            JpegBytes.Sof((byte)marker, precision, 8, 8, JpegBytes.Component(1, 1, 1, 0)),
            JpegBytes.DcTable(),
            JpegBytes.Sos(0, 0, 0, 0, (1, 0, 0)),
            [0x00],
            JpegBytes.Eoi);

        AssertFails(file, "PS1404");
    }

    [TestMethod]
    public void Decode_CancelledToken_Throws()
    {
        (_, _, TestProgressiveEncoder encoder) = Twins(24, 16, "1x1", "standard");
        byte[] file = encoder.Encode().Bytes;
        using var source = new CancellationTokenSource();
        source.Cancel();
        using var request = DecodeRequest.Create(new DecodeOptions(), source.Token);

        Assert.ThrowsExactly<OperationCanceledException>(() => JpegScanDecoder.Decode(file, request));
    }
}
