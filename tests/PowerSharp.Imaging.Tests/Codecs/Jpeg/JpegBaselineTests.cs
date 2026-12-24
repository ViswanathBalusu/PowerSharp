// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Imaging.Codecs;
using PowerSharp.Imaging.Codecs.Jpeg;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Primitives.Limits;
using PowerSharp.Testing;

namespace PowerSharp.Imaging.Tests.Codecs.Jpeg;

/// <summary>
/// Tests of the sequential JPEG decoder (T14.03.02, FR-IMG-251, FR-IMG-254, FR-IMG-258, FR-IMG-263): baseline and extended sequential
/// frames of 1, 3 and 4 components with any sampling factors, interleaved and not, with restart intervals, decoded into sample planes
/// that must match a double-precision reference decode of the coefficients that <see cref="TestBaselineEncoder"/> coded within 1 of 255
/// (TR-IMG-003; the corpus lists no JPEG file yet, see <see cref="JpegCorpusTests"/>); missing, stray and out-of-sequence restart
/// markers, corrupt and truncated entropy-coded data, and the frames the decoder refuses. The IDCT accuracy test of IEEE 1180-1990 is in
/// <see cref="IntegerIdctTests"/>.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-251")]
public sealed class JpegBaselineTests
{
    private static readonly string[] s_corrupt = ["PS1402"];

    private sealed record Decoded(byte[][] Planes, (int Width, int Height)[] Sizes, string[] Codes, string? DamageReason);

    private static Decoded Decode(byte[] file, DecodeOptions? options = null)
    {
        var sink = new CollectingDiagnosticsSink();
        using var request = DecodeRequest.Create(options ?? new DecodeOptions { Diagnostics = sink }, CancellationToken.None);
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

    private static ImageDecodeException AssertFails(byte[] file, string code)
    {
        var sink = new CollectingDiagnosticsSink();
        using var request = DecodeRequest.Create(new DecodeOptions { Diagnostics = sink }, CancellationToken.None);
        ImageDecodeException exception = Assert.ThrowsExactly<ImageDecodeException>(() => JpegScanDecoder.Decode(file, request));
        Assert.AreEqual(code, exception.Code.Value);
        Assert.AreEqual(ImageFormat.Jpeg, exception.Format);
        CollectionAssert.AreEqual(new[] { code }, sink.Diagnostics.Select(static d => d.Code.Value).ToArray());
        return exception;
    }

    // A deterministic picture with smooth gradients, edges and noise, different per component.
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

    // ---- Reference decodes ----

    [TestMethod]
    [DataRow(37, 21, "1x1")]
    [DataRow(8, 8, "1x1")]
    [DataRow(1, 1, "2x2,1x1,1x1")]
    [DataRow(45, 33, "2x2,1x1,1x1")]
    [DataRow(50, 19, "2x1,1x1,1x1")]
    [DataRow(16, 30, "1x2,1x1,1x1")]
    [DataRow(61, 17, "4x1,1x1,1x1")]
    [DataRow(29, 23, "3x1,1x1,1x1")]
    [DataRow(31, 26, "1x1,1x1,1x1")]
    [DataRow(33, 40, "1x1,1x1,1x1,1x1")]
    [DataRow(35, 26, "2x2,1x1,1x1,2x2")]
    [DataRow(23, 19, "2x2,1x2,2x1")]
    [DataRow(40, 12, "1x1,2x2,1x1")]
    [Requirement("TR-IMG-003")]
    public void Decode_InterleavedBaseline_MatchesTheReferenceWithinOne(int width, int height, string sampling)
    {
        TestEncodedImage image = new TestBaselineEncoder { Width = width, Height = height, Components = Components(sampling) }.Encode();

        Decoded decoded = Decode(image.Bytes);

        AssertWithinOne(TestBaselineEncoder.ReferencePlanes(image), decoded, sampling);
        Assert.IsEmpty(decoded.Codes);
        Assert.IsNull(decoded.DamageReason);
        for (int c = 0; c < decoded.Sizes.Length; c++)
        {
            Assert.AreEqual((image.PlaneBlocks[c].Columns * 8, image.PlaneBlocks[c].Rows * 8), decoded.Sizes[c]);
        }
    }

    [TestMethod]
    [DataRow("1x1,1x1,1x1")]
    [DataRow("2x2,1x1,1x1")]
    [DataRow("2x1,1x2,1x1,1x1")]
    public void Decode_OneScanPerComponent_MatchesTheReferenceAndLeavesThePaddingMidGray(string sampling)
    {
        TestComponent[] components = Components(sampling);
        TestEncodedImage image = new TestBaselineEncoder
        {
            Width = 43,
            Height = 27,
            Components = components,
            Scans = [.. Enumerable.Range(0, components.Length).Select(static c => new[] { c })],
        }.Encode();

        Decoded decoded = Decode(image.Bytes);

        AssertWithinOne(TestBaselineEncoder.ReferencePlanes(image), decoded, sampling);
        Assert.IsEmpty(decoded.Codes);
    }

    [TestMethod]
    public void Decode_ScansOfSeveralComponentsAndOfOne_MatchTheReference()
    {
        TestEncodedImage image = new TestBaselineEncoder
        {
            Width = 50,
            Height = 34,
            Components = Components("2x2,1x1,1x1"),
            Scans = [[0], [1, 2]],
        }.Encode();

        Decoded decoded = Decode(image.Bytes);

        AssertWithinOne(TestBaselineEncoder.ReferencePlanes(image), decoded);
        Assert.IsEmpty(decoded.Codes);
    }

    /// <summary>SOF1: four Huffman tables of each class, three quantization tables of which one has 16-bit entries.</summary>
    [TestMethod]
    public void Decode_ExtendedSequentialWithFourTablesAndSixteenBitQuantization_MatchesTheReference()
    {
        TestEncodedImage image = new TestBaselineEncoder
        {
            Width = 41,
            Height = 29,
            Marker = 0xC1,
            Components =
            [
                new TestComponent(1, 2, 2, 0, 3, 2, Picture(0)),
                new TestComponent(2, 1, 1, 2, 1, 3, Picture(1)),
                new TestComponent(3, 1, 1, 1, 2, 0, Picture(2)),
                new TestComponent(4, 1, 1, 2, 0, 1, Picture(3)),
            ],
            QuantizationTables = [TestBaselineEncoder.DefaultTable(), TestBaselineEncoder.DefaultTable(3), [.. Enumerable.Range(0, 64).Select(static k => (ushort)(1 + (k / 4)))], null],
            SixteenBitTables = [false, false, true, false],
        }.Encode();

        Decoded decoded = Decode(image.Bytes);

        AssertWithinOne(TestBaselineEncoder.ReferencePlanes(image), decoded);
        Assert.IsEmpty(decoded.Codes);
    }

    [TestMethod]
    public void Decode_FlatImage_UsesTheDcOnlyPathWithTheSameSamples()
    {
        TestEncodedImage image = new TestBaselineEncoder
        {
            Width = 24,
            Height = 16,
            Components = [new TestComponent(1, 1, 1, 0, 0, 0, static (x, y) => 37 + (x / 8 * 50) + (y / 8 * 20))],
        }.Encode();

        Decoded decoded = Decode(image.Bytes);

        AssertWithinOne(TestBaselineEncoder.ReferencePlanes(image), decoded);
        Assert.IsTrue(image.Blocks[0].Values.All(static block => block.Skip(1).All(static value => value == 0)));
    }

    // ---- Restart intervals (FR-IMG-254) ----

    [TestMethod]
    [DataRow(1, null)]
    [DataRow(3, null)]
    [DataRow(7, null)]
    [DataRow(2, "separate")]
    [DataRow(5, "separate")]
    [Requirement("FR-IMG-254")]
    public void Decode_RestartIntervals_MatchTheReference(int interval, string? scans)
    {
        TestEncodedImage image = new TestBaselineEncoder
        {
            Width = 80,
            Height = 48,
            Components = Components("2x2,1x1,1x1"),
            RestartInterval = interval,
            Scans = scans is null ? null : [[0], [1], [2]],
        }.Encode();
        Assert.IsNotEmpty(image.RestartOffsets);

        Decoded decoded = Decode(image.Bytes);

        AssertWithinOne(TestBaselineEncoder.ReferencePlanes(image), decoded);
        Assert.IsEmpty(decoded.Codes);
    }

    private static TestEncodedImage RestartImage()
    {
        // 15 MCUs, one per interval, so the markers wrap from RST7 to RST0.
        return new TestBaselineEncoder { Width = 80, Height = 48, Components = Components("2x2,1x1,1x1"), RestartInterval = 1 }.Encode();
    }

    private static byte[] Without(byte[] bytes, int offset, int count)
    {
        return [.. bytes.AsSpan(0, offset), .. bytes.AsSpan(offset + count)];
    }

    private static byte[] Inserting(byte[] bytes, int offset, params byte[] inserted)
    {
        return [.. bytes.AsSpan(0, offset), .. inserted, .. bytes.AsSpan(offset)];
    }

    // The expected planes when the MCUs (of the only scan) in `lost` stay mid-gray.
    private static byte[][] ReferenceWithout(TestEncodedImage image, params int[] lost)
    {
        HashSet<(int, int, int)> gray = [.. lost.SelectMany(mcu => image.McuBlocks[0][mcu])];
        return TestBaselineEncoder.ReferencePlanes(image, (c, column, row) => !gray.Contains((c, column, row)));
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(4)]
    [DataRow(7)]
    [DataRow(12)]
    [Requirement("FR-IMG-254")]
    public void Decode_MissingRestartMarker_DecodesTheFollowingDataAsTheNextIntervalWithPs1402(int marker)
    {
        TestEncodedImage image = RestartImage();
        byte[] file = Without(image.Bytes, image.RestartOffsets[marker], 2);

        Decoded decoded = Decode(file);

        AssertWithinOne(TestBaselineEncoder.ReferencePlanes(image), decoded);
        CollectionAssert.AreEqual(s_corrupt, decoded.Codes);
        Assert.IsNotNull(decoded.DamageReason);
    }

    [TestMethod]
    [DataRow(2)]
    [DataRow(9)]
    [Requirement("FR-IMG-254")]
    public void Decode_IntervalMissingWithItsMarker_LeavesItMidGrayAndResynchronizesWithPs1402(int marker)
    {
        TestEncodedImage image = RestartImage();
        byte[] file = Without(image.Bytes, image.RestartOffsets[marker], image.RestartOffsets[marker + 1] - image.RestartOffsets[marker]);

        Decoded decoded = Decode(file);

        AssertWithinOne(ReferenceWithout(image, marker + 1), decoded);
        CollectionAssert.AreEqual(s_corrupt, decoded.Codes);
    }

    [TestMethod]
    [Requirement("FR-IMG-254")]
    public void Decode_TwoIntervalsMissingWithTheirMarkers_LeavesBothMidGray()
    {
        TestEncodedImage image = RestartImage();
        byte[] file = Without(image.Bytes, image.RestartOffsets[5], image.RestartOffsets[7] - image.RestartOffsets[5]);

        Decoded decoded = Decode(file);

        AssertWithinOne(ReferenceWithout(image, 6, 7), decoded);
        CollectionAssert.AreEqual(s_corrupt, decoded.Codes);
    }

    [TestMethod]
    [DataRow(3)]
    [DataRow(8)]
    [Requirement("FR-IMG-254")]
    public void Decode_StrayMarkerFromBehind_IsSkippedWithItsDataAndPs1402(int marker)
    {
        TestEncodedImage image = RestartImage();
        byte[] file = [.. image.Bytes];
        file[image.RestartOffsets[marker] + 1] = (byte)(0xD0 + ((marker + 7) % 8));

        Decoded decoded = Decode(file);

        AssertWithinOne(ReferenceWithout(image, marker + 1), decoded);
        CollectionAssert.AreEqual(s_corrupt, decoded.Codes);
    }

    [TestMethod]
    [Requirement("FR-IMG-254")]
    public void Decode_FillBytesBeforeRestartMarkers_AreNotDamage()
    {
        TestEncodedImage image = RestartImage();
        byte[] file = image.Bytes;
        foreach (int offset in image.RestartOffsets.AsEnumerable().Reverse())
        {
            file = Inserting(file, offset, 0xFF, 0xFF);
        }

        Decoded decoded = Decode(file);

        AssertWithinOne(TestBaselineEncoder.ReferencePlanes(image), decoded);
        Assert.IsEmpty(decoded.Codes);
    }

    [TestMethod]
    [Requirement("FR-IMG-254")]
    public void Decode_SurplusBytesBeforeTheExpectedMarker_AreSkippedWithPs1402()
    {
        TestEncodedImage image = RestartImage();
        byte[] file = Inserting(image.Bytes, image.RestartOffsets[6], 0x12, 0x34, 0x56);

        Decoded decoded = Decode(file);

        AssertWithinOne(TestBaselineEncoder.ReferencePlanes(image), decoded);
        CollectionAssert.AreEqual(s_corrupt, decoded.Codes);
    }

    // ---- Damage (FR-IMG-193, FR-IMG-263) ----

    [TestMethod]
    [DataRow(1)]
    [DataRow(10)]
    [Requirement("FR-IMG-263")]
    public void Decode_CorruptIntervalWithRestarts_LeavesThatIntervalMidGrayAndDecodesTheRest(int marker)
    {
        TestEncodedImage image = RestartImage();

        // Sixteen one bits are no code of a table built per annex K.2, which reserves the all-ones code.
        byte[] file = Inserting(image.Bytes, image.RestartOffsets[marker] + 2, 0xFF, 0x00, 0xFF, 0x00);

        Decoded decoded = Decode(file);

        AssertWithinOne(ReferenceWithout(image, marker + 1), decoded);
        CollectionAssert.AreEqual(s_corrupt, decoded.Codes);
        Assert.IsNotNull(decoded.DamageReason);
    }

    [TestMethod]
    [Requirement("FR-IMG-263")]
    public void Decode_CorruptCodeInsideABlock_KeepsTheCoefficientsDecodedBeforeIt()
    {
        // DC category 2 with bits 11 (+3); AC run 0 size 1 with bit 1 (+1, k = 1); AC run 1 size 1 with bit 0 (−1, k = 3); then bits 111…
        // that are no code of the AC table. Quantization value of zigzag position k is k + 1.
        byte[] entropy = [0b0111_1011, 0b1010_1111];
        byte[] file = JpegBytes.BaselineGray(entropy);

        Decoded decoded = Decode(file);

        double[] natural = new double[64];
        natural[0] = 3 * 1;
        natural[1] = 1 * 2;
        natural[16] = -1 * 4;
        byte[] expected = TestBaselineEncoder.ReferenceSamples(natural);
        AssertWithinOne([expected], decoded);
        CollectionAssert.AreEqual(s_corrupt, decoded.Codes);
    }

    [TestMethod]
    [DataRow(0.3)]
    [DataRow(0.7)]
    [Requirement("FR-IMG-263")]
    public void Decode_TruncatedEntropyData_KeepsTheMcusBeforeTheCutAndLeavesTheRestMidGray(double fraction)
    {
        TestEncodedImage image = new TestBaselineEncoder { Width = 80, Height = 48, Components = Components("2x2,1x1,1x1") }.Encode();
        List<(int First, int Last)> mcus = image.McuBytes[0];
        int cut = mcus[(int)(mcus.Count * fraction)].First;
        byte[] file = image.Bytes[..cut];

        Decoded decoded = Decode(file);

        byte[][] reference = TestBaselineEncoder.ReferencePlanes(image);
        for (int m = 0; m < mcus.Count; m++)
        {
            bool complete = mcus[m].Last + 1 < cut;
            bool absent = mcus[m].First >= cut;
            foreach ((int c, int column, int row) in image.McuBlocks[0][m])
            {
                int width = image.PlaneBlocks[c].Columns * 8;
                for (int y = 0; y < 8; y++)
                {
                    for (int x = 0; x < 8; x++)
                    {
                        int index = ((row * 8) + y) * width + (column * 8) + x;
                        if (complete)
                        {
                            Assert.IsLessThanOrEqualTo(1, Math.Abs(reference[c][index] - decoded.Planes[c][index]));
                        }
                        else if (absent)
                        {
                            Assert.AreEqual(128, decoded.Planes[c][index]);
                        }
                    }
                }
            }
        }

        CollectionAssert.AreEqual(s_corrupt, decoded.Codes);
    }

    [TestMethod]
    [Requirement("FR-IMG-263")]
    public void Decode_NoBlockDecodes_FailsWithPs1402()
    {
        AssertFails(JpegBytes.BaselineGray([0xFF, 0x00, 0xFF, 0x00]), "PS1402");
    }

    [TestMethod]
    public void Decode_NoScan_FailsWithPs1402()
    {
        byte[] file = JpegBytes.Concat(
            JpegBytes.Soi,
            JpegBytes.Dqt(0),
            JpegBytes.Sof(JpegBytes.Sof0, 8, 8, 8, JpegBytes.Component(1, 1, 1, 0)),
            JpegBytes.DcTable(),
            JpegBytes.AcTable(),
            JpegBytes.Eoi);

        AssertFails(file, "PS1402");
    }

    [TestMethod]
    public void Decode_SecondScanOfTheSameComponent_IsSkippedWithPs1402()
    {
        TestEncodedImage image = new TestBaselineEncoder { Width = 20, Height = 12, Components = Components("1x1"), Scans = [[0], [0]] }.Encode();

        Decoded decoded = Decode(image.Bytes);

        AssertWithinOne(TestBaselineEncoder.ReferencePlanes(image), decoded);
        CollectionAssert.AreEqual(s_corrupt, decoded.Codes);
    }

    [TestMethod]
    public void Decode_ComponentWithoutScan_StaysMidGrayWithPs1402()
    {
        TestEncodedImage image = new TestBaselineEncoder { Width = 20, Height = 12, Components = Components("1x1,1x1,1x1"), Scans = [[0], [1]] }.Encode();

        Decoded decoded = Decode(image.Bytes);

        AssertWithinOne(TestBaselineEncoder.ReferencePlanes(image), decoded);
        Assert.IsTrue(decoded.Planes[2].All(static sample => sample == 128));
        CollectionAssert.AreEqual(s_corrupt, decoded.Codes);
    }

    [TestMethod]
    public void Decode_MissingEoi_IsDamageButKeepsEverySample()
    {
        TestEncodedImage image = new TestBaselineEncoder { Width = 20, Height = 12, Components = Components("1x1") }.Encode();

        Decoded decoded = Decode(image.Bytes[..^2]);

        AssertWithinOne(TestBaselineEncoder.ReferencePlanes(image), decoded);
        CollectionAssert.AreEqual(s_corrupt, decoded.Codes);
    }

    // ---- What the decoder refuses ----

    [TestMethod]
    [DataRow(0xC3, 8)]
    [DataRow(0xC3, 12)]
    [DataRow(0xCB, 8)]
    public void Decode_FrameOutsideItsProcesses_FailsWithPs1404(int marker, int precision)
    {
        byte[] file = JpegBytes.Concat(
            JpegBytes.Soi,
            JpegBytes.Dqt(0),
            JpegBytes.Sof((byte)marker, precision, 8, 8, JpegBytes.Component(1, 1, 1, 0)),
            JpegBytes.DcTable(),
            JpegBytes.AcTable(),
            JpegBytes.Sos(0, marker == 0xC2 ? 0 : 63, 0, 0, (1, 0, 0)),
            JpegBytes.Entropy,
            JpegBytes.Eoi);

        AssertFails(file, "PS1404");
    }

    [TestMethod]
    public void Decode_ImageAboveTheLimitsWithClampBeyondOneEighth_FailsWithPs1404()
    {
        // DCT scaling reaches 1/8 (DctScalingTests): 40 x 30 at 1/8 is 5 x 4 = 20 pixels, above 10.
        TestEncodedImage image = new TestBaselineEncoder { Width = 40, Height = 30, Components = Components("1x1") }.Encode();
        var sink = new CollectingDiagnosticsSink();
        using var request = DecodeRequest.Create(new DecodeOptions { Diagnostics = sink, Limits = new ImageLimits { MaxPixels = 10 } }, CancellationToken.None);

        ImageDecodeException exception = Assert.ThrowsExactly<ImageDecodeException>(() => JpegScanDecoder.Decode(image.Bytes, request));

        Assert.AreEqual("PS1404", exception.Code.Value);
    }

    [TestMethod]
    public void Decode_ImageAboveTheLimitsWithFail_ThrowsResourceLimitExceeded()
    {
        TestEncodedImage image = new TestBaselineEncoder { Width = 40, Height = 30, Components = Components("1x1") }.Encode();
        var sink = new CollectingDiagnosticsSink();
        using var request = DecodeRequest.Create(
            new DecodeOptions { Diagnostics = sink, Limits = new ImageLimits { MaxPixels = 100, Action = LimitAction.Fail } },
            CancellationToken.None);

        Assert.ThrowsExactly<ResourceLimitExceededException>(() => JpegScanDecoder.Decode(image.Bytes, request));
        Assert.IsTrue(sink.Diagnostics.Any(static d => d.Code.Value == "PS1416"));
    }

    [TestMethod]
    public void Decode_CancelledToken_Throws()
    {
        TestEncodedImage image = new TestBaselineEncoder { Width = 40, Height = 30, Components = Components("1x1") }.Encode();
        using var source = new CancellationTokenSource();
        source.Cancel();
        using var request = DecodeRequest.Create(new DecodeOptions(), source.Token);

        Assert.ThrowsExactly<OperationCanceledException>(() => JpegScanDecoder.Decode(image.Bytes, request));
    }
}
