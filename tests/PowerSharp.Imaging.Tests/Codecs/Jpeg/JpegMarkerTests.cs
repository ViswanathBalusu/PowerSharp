// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Imaging.Codecs;
using PowerSharp.Imaging.Codecs.Jpeg;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Testing;

namespace PowerSharp.Imaging.Tests.Codecs.Jpeg;

/// <summary>
/// Tests of the JPEG marker parser (T14.03.01, FR-IMG-250): the marker structure of T.81 annex B with fill bytes and byte stuffing, the
/// frame, scan, quantization, Huffman, restart interval, arithmetic conditioning and DNL segments, unknown markers, damage after the
/// frame header, and what fails before it. The streams are built byte by byte with <see cref="JpegBytes"/>. Metadata segments are in
/// <see cref="JpegMetadataTests"/>, the Huffman table in <see cref="JpegHuffmanTableTests"/>.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-250")]
public sealed class JpegMarkerTests
{
    private sealed record ReadResult(
        JpegFrame Frame,
        List<JpegScan> Scans,
        JpegReadEnd End,
        string? Reason,
        long? EndOffset,
        string? Damage,
        long? DamageOffset,
        QuantizationTable?[] Quantization,
        HuffmanTable?[] DcTables,
        HuffmanTable?[] AcTables,
        int RestartInterval,
        JpegArithmeticConditioning Conditioning);

    private static ReadResult ReadAll(byte[] file, CollectingDiagnosticsSink? sink = null, DecodeOptions? options = null)
    {
        using var request = DecodeRequest.Create(options ?? new DecodeOptions { Diagnostics = sink }, CancellationToken.None);
        var reader = new JpegMarkerReader(file, request);
        List<JpegScan> scans = [];
        while (reader.TryReadScan(out JpegScan? scan))
        {
            scans.Add(scan!);
        }

        // Once the reader stopped it stays stopped.
        Assert.IsFalse(reader.TryReadScan(out JpegScan? again));
        Assert.IsNull(again);
        return new ReadResult(
            reader.Frame,
            scans,
            reader.End,
            reader.EndReason,
            reader.EndOffset,
            reader.DamageReason,
            reader.DamageOffset,
            [reader.GetQuantizationTable(0), reader.GetQuantizationTable(1), reader.GetQuantizationTable(2), reader.GetQuantizationTable(3)],
            [reader.GetHuffmanTable(false, 0), reader.GetHuffmanTable(false, 1), reader.GetHuffmanTable(false, 2), reader.GetHuffmanTable(false, 3)],
            [reader.GetHuffmanTable(true, 0), reader.GetHuffmanTable(true, 1), reader.GetHuffmanTable(true, 2), reader.GetHuffmanTable(true, 3)],
            reader.RestartInterval,
            reader.ArithmeticConditioning);
    }

    private static ImageDecodeException AssertFails(byte[] file, string code)
    {
        var sink = new CollectingDiagnosticsSink();
        ImageDecodeException exception = Assert.ThrowsExactly<ImageDecodeException>(() => ReadAll(file, sink));
        Assert.AreEqual(code, exception.Code.Value);
        Assert.AreEqual(ImageFormat.Jpeg, exception.Format);
        CollectionAssert.AreEqual(new[] { code }, sink.Diagnostics.Select(static d => d.Code.Value).ToArray());
        return exception;
    }

    private static byte[] FileOf(byte[] frame, params byte[][] more)
    {
        return JpegBytes.Concat(JpegBytes.Soi, JpegBytes.Dqt(0), JpegBytes.Dqt(1), frame, JpegBytes.DcTable(0), JpegBytes.DcTable(1), JpegBytes.AcTable(0), JpegBytes.AcTable(1), JpegBytes.Concat(more), JpegBytes.Eoi);
    }

    private static byte[] GrayFrame(byte marker = JpegBytes.Sof0, int width = 8, int height = 8)
    {
        return JpegBytes.Sof(marker, 8, width, height, JpegBytes.Component(1, 1, 1, 0));
    }

    private static byte[] ColorFrame(int width, int height, int h0, int v0, byte marker = JpegBytes.Sof0)
    {
        return JpegBytes.Sof(marker, 8, width, height, JpegBytes.Component(1, h0, v0, 0), JpegBytes.Component(2, 1, 1, 1), JpegBytes.Component(3, 1, 1, 1));
    }

    // ---- SOI, EOI and the walk ----

    [TestMethod]
    public void Constructor_MinimalBaselineFile_ReadsTheFrameAndTheScan()
    {
        byte[] file = JpegBytes.BaselineGray();

        ReadResult result = ReadAll(file);

        Assert.AreEqual(JpegBytes.Sof0, result.Frame.Marker);
        Assert.AreEqual(8, result.Frame.Precision);
        Assert.AreEqual(8, result.Frame.Width);
        Assert.AreEqual(8, result.Frame.Height);
        Assert.AreEqual(1, result.Frame.Components.Length);
        Assert.IsTrue(result.Frame.IsBaseline);
        Assert.IsTrue(result.Frame.IsSequential);
        Assert.IsFalse(result.Frame.IsProgressive);
        Assert.IsFalse(result.Frame.IsArithmetic);
        Assert.AreEqual(JpegReadEnd.Complete, result.End);
        Assert.IsNull(result.Reason);
        Assert.IsNull(result.EndOffset);
        Assert.IsNull(result.Damage);
        Assert.HasCount(1, result.Scans);
        JpegScan scan = result.Scans[0];
        Assert.AreEqual(0, scan.Index);
        int headerLength = file.Length - JpegBytes.Entropy.Length - 2;
        Assert.AreEqual(headerLength, scan.EntropyOffset);
        Assert.AreEqual(JpegBytes.Entropy.Length, scan.EntropyLength);
        CollectionAssert.AreEqual(JpegBytes.Entropy, file.AsSpan(scan.EntropyOffset, scan.EntropyLength).ToArray());
        Assert.AreEqual(headerLength - JpegBytes.SequentialSos(1).Length, scan.Offset);
        Assert.IsFalse(scan.IsInterleaved);
        Assert.AreEqual(0, scan.SpectralStart);
        Assert.AreEqual(63, scan.SpectralEnd);
        Assert.AreEqual(0, scan.ApproximationHigh);
        Assert.AreEqual(0, scan.ApproximationLow);
        Assert.AreEqual(0, scan.RestartInterval);
        Assert.AreEqual(1, scan.McusPerLine);
        Assert.AreEqual(1, scan.McusPerColumn);
    }

    [TestMethod]
    public void Constructor_StreamDoesNotStartWithSoi_FailsWithPs1402AtOffsetZero()
    {
        byte[] file = JpegBytes.BaselineGray();
        file[1] = 0xD9;

        ImageDecodeException exception = AssertFails(file, "PS1402");

        Assert.AreEqual(0L, exception.Offset);
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(2)]
    public void Constructor_StreamIsTooShort_FailsWithPs1402(int length)
    {
        byte[] file = JpegBytes.BaselineGray().AsSpan(0, length).ToArray();

        AssertFails(file, "PS1402");
    }

    [TestMethod]
    public void Constructor_EoiBeforeTheFrameHeader_FailsWithPs1402()
    {
        byte[] file = JpegBytes.Concat(JpegBytes.Soi, JpegBytes.Dqt(0), JpegBytes.Eoi);

        ImageDecodeException exception = AssertFails(file, "PS1402");

        Assert.AreEqual(JpegBytes.Soi.Length + JpegBytes.Dqt(0).Length, exception.Offset);
    }

    [TestMethod]
    public void Constructor_ScanBeforeTheFrameHeader_FailsWithPs1402()
    {
        byte[] file = JpegBytes.Concat(JpegBytes.Soi, JpegBytes.Dqt(0), JpegBytes.SequentialSos(1), JpegBytes.Entropy, JpegBytes.Eoi);

        AssertFails(file, "PS1402");
    }

    [TestMethod]
    public void Constructor_DataEndsBeforeTheFrameHeader_FailsWithPs1402()
    {
        byte[] file = JpegBytes.Concat(JpegBytes.Soi, JpegBytes.Dqt(0));

        AssertFails(file, "PS1402");
    }

    [TestMethod]
    public void Constructor_DataEndsInsideASegmentBeforeTheFrameHeader_FailsWithPs1402()
    {
        byte[] file = JpegBytes.Concat(JpegBytes.Soi, JpegBytes.Dqt(0).AsSpan(0, 30).ToArray());

        AssertFails(file, "PS1402");
    }

    [TestMethod]
    public void TryReadScan_TrailingBytesAfterEoi_AreIgnored()
    {
        byte[] file = JpegBytes.Concat(JpegBytes.BaselineGray(), [0x00, 0x13, 0xFF, 0xDA, 0xFF, 0xDB, 0x01]);

        ReadResult result = ReadAll(file);

        Assert.AreEqual(JpegReadEnd.Complete, result.End);
        Assert.HasCount(1, result.Scans);
        Assert.IsNull(result.Damage);
    }

    [TestMethod]
    public void TryReadScan_FillBytesBeforeMarkers_AreSkipped()
    {
        // Annex B.1.1.2: any marker may be preceded by any number of 0xFF fill bytes.
        byte[] file = JpegBytes.Concat(
            JpegBytes.Soi,
            [0xFF, 0xFF, 0xFF],
            JpegBytes.Dqt(0),
            [0xFF],
            JpegBytes.Sof(JpegBytes.Sof0, 8, 8, 8, JpegBytes.Component(1, 1, 1, 0)),
            [0xFF, 0xFF],
            JpegBytes.DcTable(),
            JpegBytes.AcTable(),
            [0xFF, 0xFF, 0xFF, 0xFF],
            JpegBytes.SequentialSos(1),
            JpegBytes.Entropy,
            [0xFF, 0xFF, 0xFF],
            JpegBytes.Eoi);

        ReadResult result = ReadAll(file);

        Assert.AreEqual(JpegReadEnd.Complete, result.End);
        Assert.IsNull(result.Damage);
        Assert.HasCount(1, result.Scans);
        Assert.AreEqual(JpegBytes.Entropy.Length, result.Scans[0].EntropyLength, "Fill bytes before the EOI marker are not entropy-coded data.");
        Assert.IsNotNull(result.Quantization[0]);
        Assert.IsNotNull(result.DcTables[0]);
        Assert.IsNotNull(result.AcTables[0]);
    }

    [TestMethod]
    public void TryReadScan_EntropyDataWithStuffingAndRestartMarkers_EndsAtTheNextMarker()
    {
        // FF 00 is a stuffed byte, FF D0 to FF D7 are restart markers; both belong to the entropy-coded segment (annex B.1.1.5, F.1.2.3).
        byte[] entropy = [0xFF, 0x00, 0xFF, 0xD0, 0x01, 0xFF, 0xD7, 0xFF, 0x00, 0xFF, 0xFF, 0x00, 0x02];
        byte[] file = JpegBytes.BaselineGray(entropy);

        ReadResult result = ReadAll(file);

        Assert.AreEqual(entropy.Length, result.Scans[0].EntropyLength);
    }

    [TestMethod]
    public void TryReadScan_EntropyDataEndsAtADifferentMarker_TheNextScanFollows()
    {
        byte[] file = JpegBytes.ProgressiveGray();

        ReadResult result = ReadAll(file);

        Assert.AreEqual(JpegReadEnd.Complete, result.End);
        Assert.HasCount(4, result.Scans);
        int[] lengths = [.. result.Scans.Select(static s => s.EntropyLength)];
        Assert.IsTrue(lengths.AsSpan().SequenceEqual([2, 1, 3, 1]), string.Join(",", lengths));
        for (int i = 0; i < result.Scans.Count; i++)
        {
            Assert.AreEqual(i, result.Scans[i].Index);
        }
    }

    [TestMethod]
    public void FindEntropyEnd_CoversTheShapesOfTheEnd()
    {
        Assert.AreEqual(3, JpegMarkerReader.FindEntropyEnd([1, 2, 3, 0xFF, 0xD9], 0));
        Assert.AreEqual(3, JpegMarkerReader.FindEntropyEnd([1, 2, 3, 0xFF, 0xFF, 0xFF, 0xD9], 0), "The first fill byte starts the end.");
        Assert.AreEqual(5, JpegMarkerReader.FindEntropyEnd([1, 0xFF, 0x00, 0xFF, 0xD3, 0xFF, 0xDA], 1), "Stuffing and RST3 are skipped.");
        Assert.AreEqual(4, JpegMarkerReader.FindEntropyEnd([1, 2, 3, 4], 0), "No marker: the end of the data.");
        Assert.AreEqual(3, JpegMarkerReader.FindEntropyEnd([1, 2, 3, 0xFF], 0), "A lone 0xFF at the end is not data.");
        Assert.AreEqual(3, JpegMarkerReader.FindEntropyEnd([1, 2, 3, 0xFF, 0xFF], 0), "Only fill bytes at the end.");
        Assert.AreEqual(7, JpegMarkerReader.FindEntropyEnd([1, 0xFF, 0xFF, 0x00, 2, 3, 4, 0xFF, 0xC4], 0), "FF FF 00 is a stuffed byte after a fill byte.");
        Assert.AreEqual(0, JpegMarkerReader.FindEntropyEnd([0xFF, 0xD9], 0));
        Assert.AreEqual(2, JpegMarkerReader.FindEntropyEnd([0xFF, 0xD9], 2));
    }

    [TestMethod]
    public void TryReadScan_BytesBetweenSegments_AreSkippedAndRecordedAsDamage()
    {
        byte[] file = JpegBytes.Concat(
            JpegBytes.Soi,
            JpegBytes.Dqt(0),
            [0x00, 0x00, 0x13],
            JpegBytes.Sof(JpegBytes.Sof0, 8, 8, 8, JpegBytes.Component(1, 1, 1, 0)),
            JpegBytes.DcTable(),
            JpegBytes.AcTable(),
            JpegBytes.SequentialSos(1),
            JpegBytes.Entropy,
            JpegBytes.Eoi);

        ReadResult result = ReadAll(file);

        Assert.AreEqual(JpegReadEnd.Complete, result.End);
        Assert.HasCount(1, result.Scans);
        Assert.IsNotNull(result.Damage);
        Assert.AreEqual((long)(JpegBytes.Soi.Length + JpegBytes.Dqt(0).Length), result.DamageOffset);
    }

    [TestMethod]
    public void TryReadScan_SecondSoiAndStrayRestartMarkers_AreSkipped()
    {
        byte[] file = JpegBytes.Concat(
            JpegBytes.Soi,
            JpegBytes.Dqt(0),
            JpegBytes.Soi,
            [0xFF, 0xD3, 0xFF, 0x01],
            JpegBytes.Sof(JpegBytes.Sof0, 8, 8, 8, JpegBytes.Component(1, 1, 1, 0)),
            JpegBytes.DcTable(),
            JpegBytes.AcTable(),
            JpegBytes.SequentialSos(1),
            JpegBytes.Entropy,
            JpegBytes.Eoi);

        ReadResult result = ReadAll(file);

        Assert.AreEqual(JpegReadEnd.Complete, result.End);
        Assert.HasCount(1, result.Scans);
        Assert.IsNotNull(result.Damage, "A second SOI is damage; a stray RST or TEM is not.");
        Assert.AreEqual((long)(JpegBytes.Soi.Length + JpegBytes.Dqt(0).Length), result.DamageOffset);
    }

    [TestMethod]
    public void TryReadScan_EoiBeforeAnyScan_CompletesWithoutScans()
    {
        byte[] file = JpegBytes.Concat(JpegBytes.Soi, JpegBytes.Dqt(0), JpegBytes.Sof(JpegBytes.Sof0, 8, 8, 8, JpegBytes.Component(1, 1, 1, 0)), JpegBytes.Eoi);

        ReadResult result = ReadAll(file);

        Assert.AreEqual(JpegReadEnd.Complete, result.End);
        Assert.IsEmpty(result.Scans);
    }

    // ---- Unknown and skipped markers ----

    [TestMethod]
    [DataRow(0x02)]
    [DataRow(0x7F)]
    [DataRow(0xBF)]
    [DataRow(0xC8)]
    [DataRow(0xDF)]
    [DataRow(0xE5)]
    [DataRow(0xEF)]
    [DataRow(0xF0)]
    [DataRow(0xF5)]
    [DataRow(0xFD)]
    public void TryReadScan_UnknownReservedAndExtensionMarkers_AreSkippedByLength(int marker)
    {
        byte[] file = JpegBytes.Concat(
            JpegBytes.Soi,
            JpegBytes.Segment((byte)marker, 0xFF, 0xD9, 0xFF, 0xDA, 1, 2, 3),
            JpegBytes.Dqt(0),
            JpegBytes.Sof(JpegBytes.Sof0, 8, 8, 8, JpegBytes.Component(1, 1, 1, 0)),
            JpegBytes.Segment((byte)marker),
            JpegBytes.DcTable(),
            JpegBytes.AcTable(),
            JpegBytes.SequentialSos(1),
            JpegBytes.Entropy,
            JpegBytes.Segment((byte)marker, 9, 9),
            JpegBytes.Eoi);

        ReadResult result = ReadAll(file);

        Assert.AreEqual(JpegReadEnd.Complete, result.End);
        Assert.IsNull(result.Damage);
        Assert.HasCount(1, result.Scans);
        Assert.AreEqual(JpegBytes.Entropy.Length, result.Scans[0].EntropyLength);
    }

    [TestMethod]
    public void TryReadScan_TemAndRestartMarkersWithoutSegments_AreSkipped()
    {
        byte[] file = JpegBytes.Concat(
            JpegBytes.Soi,
            [0xFF, 0x01],
            JpegBytes.Dqt(0),
            JpegBytes.Sof(JpegBytes.Sof0, 8, 8, 8, JpegBytes.Component(1, 1, 1, 0)),
            JpegBytes.DcTable(),
            JpegBytes.AcTable(),
            [0xFF, 0x01],
            JpegBytes.SequentialSos(1),
            JpegBytes.Entropy,
            JpegBytes.Eoi);

        ReadResult result = ReadAll(file);

        Assert.AreEqual(JpegReadEnd.Complete, result.End);
        Assert.IsNull(result.Damage);
        Assert.HasCount(1, result.Scans);
    }

    [TestMethod]
    public void Constructor_HierarchicalStream_FailsWithPs1404()
    {
        byte[] file = JpegBytes.Concat(JpegBytes.Soi, JpegBytes.Segment(0xDE, 8, 0, 8, 0, 8, 1, 1, 0x11, 0), JpegBytes.Dqt(0), GrayFrame(0xC5), JpegBytes.Eoi);

        AssertFails(file, "PS1404");
    }

    // ---- SOFn ----

    [TestMethod]
    [DataRow(0xC0, "baseline")]
    [DataRow(0xC1, "extended")]
    [DataRow(0xC2, "progressive")]
    [DataRow(0xC3, "lossless")]
    [DataRow(0xC5, "differential")]
    [DataRow(0xC6, "differential progressive")]
    [DataRow(0xC7, "differential lossless")]
    [DataRow(0xC9, "arithmetic")]
    [DataRow(0xCA, "arithmetic progressive")]
    [DataRow(0xCB, "arithmetic lossless")]
    [DataRow(0xCD, "differential arithmetic")]
    [DataRow(0xCE, "differential arithmetic progressive")]
    [DataRow(0xCF, "differential arithmetic lossless")]
    public void Constructor_EveryFrameMarker_SetsTheProcessFlags(int marker, string process)
    {
        byte[] file = JpegBytes.Concat(JpegBytes.Soi, JpegBytes.Dqt(0), GrayFrame((byte)marker), JpegBytes.Eoi);

        ReadResult result = ReadAll(file);

        JpegFrame frame = result.Frame;
        Assert.AreEqual((byte)marker, frame.Marker, process);
        Assert.AreEqual(process.Contains("progressive", StringComparison.Ordinal), frame.IsProgressive, process);
        Assert.AreEqual(process.Contains("lossless", StringComparison.Ordinal), frame.IsLossless, process);
        Assert.AreEqual(process.Contains("arithmetic", StringComparison.Ordinal), frame.IsArithmetic, process);
        Assert.AreEqual(process.Contains("differential", StringComparison.Ordinal), frame.IsDifferential, process);
        Assert.AreEqual(!frame.IsProgressive && !frame.IsLossless, frame.IsSequential, process);
        Assert.AreEqual(marker == 0xC0, frame.IsBaseline, process);
    }

    [TestMethod]
    [DataRow(8, 0xC0, true)]
    [DataRow(12, 0xC0, true)]
    [DataRow(12, 0xC1, true)]
    [DataRow(12, 0xC2, true)]
    [DataRow(7, 0xC0, false)]
    [DataRow(16, 0xC1, false)]
    [DataRow(0, 0xC2, false)]
    [DataRow(2, 0xC3, true)]
    [DataRow(16, 0xC3, true)]
    [DataRow(1, 0xC3, false)]
    [DataRow(17, 0xCB, false)]
    public void Constructor_Precision_IsCheckedPerProcess(int precision, int marker, bool valid)
    {
        byte[] file = JpegBytes.Concat(JpegBytes.Soi, JpegBytes.Sof((byte)marker, precision, 8, 8, JpegBytes.Component(1, 1, 1, 0)), JpegBytes.Eoi);

        if (valid)
        {
            Assert.AreEqual(precision, ReadAll(file).Frame.Precision);
        }
        else
        {
            AssertFails(file, "PS1402");
        }
    }

    [TestMethod]
    public void Constructor_FrameDimensions_AreReadFromTheHeader()
    {
        byte[] file = JpegBytes.Concat(JpegBytes.Soi, GrayFrame(JpegBytes.Sof0, 65535, 65535), JpegBytes.Eoi);

        JpegFrame frame = ReadAll(file).Frame;

        Assert.AreEqual(65535, frame.Width);
        Assert.AreEqual(65535, frame.Height);
        Assert.AreEqual(8192, frame.McusPerLine);
        Assert.AreEqual(8192, frame.McusPerColumn);
        Assert.AreEqual(65535, frame.Components[0].Width);
        Assert.AreEqual(8192, frame.Components[0].BlocksPerLine);
    }

    [TestMethod]
    public void Constructor_WidthZero_FailsWithPs1402()
    {
        byte[] file = JpegBytes.Concat(JpegBytes.Soi, GrayFrame(JpegBytes.Sof0, 0, 8), JpegBytes.Eoi);

        AssertFails(file, "PS1402");
    }

    [TestMethod]
    public void Constructor_ComponentCountZero_FailsWithPs1402()
    {
        byte[] file = JpegBytes.Concat(JpegBytes.Soi, JpegBytes.Sof(JpegBytes.Sof0, 8, 8, 8), JpegBytes.Eoi);

        AssertFails(file, "PS1402");
    }

    [TestMethod]
    [DataRow(2)]
    [DataRow(5)]
    [DataRow(255)]
    public void Constructor_UnsupportedComponentCount_FailsWithPs1404(int count)
    {
        byte[][] components = [.. Enumerable.Range(1, count).Select(static i => JpegBytes.Component((byte)i, 1, 1, 0))];
        byte[] file = JpegBytes.Concat(JpegBytes.Soi, JpegBytes.Sof(JpegBytes.Sof0, 8, 8, 8, components), JpegBytes.Eoi);

        AssertFails(file, "PS1404");
    }

    [TestMethod]
    [DataRow(1, 2)]
    [DataRow(3, 1)]
    [DataRow(1, 0)]
    public void Constructor_ComponentCountThatDoesNotMatchTheLength_FailsWithPs1402(int declared, int present)
    {
        byte[] body = [8, 0, 8, 0, 8, (byte)declared, .. Enumerable.Range(0, present).SelectMany(static i => JpegBytes.Component((byte)(i + 1), 1, 1, 0))];
        byte[] file = JpegBytes.Concat(JpegBytes.Soi, JpegBytes.Segment(JpegBytes.Sof0, body), JpegBytes.Eoi);

        AssertFails(file, "PS1402");
    }

    [TestMethod]
    [DataRow(0, 1)]
    [DataRow(5, 1)]
    [DataRow(1, 0)]
    [DataRow(1, 5)]
    [DataRow(15, 15)]
    public void Constructor_SamplingFactorOutsideOneToFour_FailsWithPs1402(int horizontal, int vertical)
    {
        byte[] file = JpegBytes.Concat(JpegBytes.Soi, JpegBytes.Sof(JpegBytes.Sof0, 8, 8, 8, [1, (byte)((horizontal << 4) | vertical), 0]), JpegBytes.Eoi);

        AssertFails(file, "PS1402");
    }

    [TestMethod]
    public void Constructor_QuantizationSelectorAboveThree_FailsWithPs1402()
    {
        byte[] file = JpegBytes.Concat(JpegBytes.Soi, JpegBytes.Sof(JpegBytes.Sof0, 8, 8, 8, JpegBytes.Component(1, 1, 1, 4)), JpegBytes.Eoi);

        AssertFails(file, "PS1402");
    }

    [TestMethod]
    public void Constructor_SecondFrameHeaderAfterTheFirstScan_EndsTheReadAsCorrupt()
    {
        byte[] file = FileOf(GrayFrame(), JpegBytes.SequentialSos(1), JpegBytes.Entropy, GrayFrame());

        ReadResult result = ReadAll(file);

        Assert.HasCount(1, result.Scans);
        Assert.AreEqual(JpegReadEnd.Corrupt, result.End);
        Assert.IsNotNull(result.Reason);
        Assert.IsNotNull(result.EndOffset);
    }

    [TestMethod]
    public void Constructor_SecondFrameHeaderBeforeTheFirstScan_EndsTheReadAsCorrupt()
    {
        byte[] file = FileOf(GrayFrame(), GrayFrame(), JpegBytes.SequentialSos(1), JpegBytes.Entropy);

        ReadResult result = ReadAll(file);

        Assert.IsEmpty(result.Scans);
        Assert.AreEqual(JpegReadEnd.Corrupt, result.End);
    }

    // ---- Frame geometry ----

    [TestMethod]
    public void Frame_ColorWith420Sampling_HasTheGeometryOfAnnexA()
    {
        byte[] file = JpegBytes.BaselineYCbCr();

        JpegFrame frame = ReadAll(file).Frame;

        Assert.AreEqual(2, frame.MaxHorizontalSampling);
        Assert.AreEqual(2, frame.MaxVerticalSampling);
        Assert.AreEqual(3, frame.McusPerLine);
        Assert.AreEqual(2, frame.McusPerColumn);
        JpegComponent y = frame.Components[0];
        Assert.AreEqual(new JpegComponent(0, 1, 2, 2, 0, 33, 17, 5, 3, 6, 4), y);
        JpegComponent cb = frame.Components[1];
        Assert.AreEqual(new JpegComponent(1, 2, 1, 1, 1, 17, 9, 3, 2, 3, 2), cb);
        Assert.AreEqual(3, frame.Components[2].Id);
    }

    [TestMethod]
    [DataRow(1, 1, 24, 8, 3, 1)]
    [DataRow(3, 1, 24, 8, 1, 1)]
    [DataRow(4, 1, 33, 9, 2, 2)]
    [DataRow(2, 1, 17, 17, 2, 3)]
    [DataRow(1, 2, 17, 17, 3, 2)]
    [DataRow(4, 4, 100, 100, 4, 4)]
    public void Frame_SamplingFactors_GiveTheMcusAndTheComponentSizes(int h, int v, int width, int height, int mcusPerLine, int mcusPerColumn)
    {
        // Non-power-of-two ratios (3:1) and every factor 1 to 4 are allowed (FR-IMG-252); the chroma components are 1 x 1.
        byte[] file = JpegBytes.Concat(JpegBytes.Soi, ColorFrame(width, height, h, v), JpegBytes.Eoi);

        JpegFrame frame = ReadAll(file).Frame;

        Assert.AreEqual(h, frame.MaxHorizontalSampling);
        Assert.AreEqual(v, frame.MaxVerticalSampling);
        Assert.AreEqual(mcusPerLine, frame.McusPerLine);
        Assert.AreEqual(mcusPerColumn, frame.McusPerColumn);
        Assert.AreEqual(width, frame.Components[0].Width);
        Assert.AreEqual((width + (h - 1)) / h, frame.Components[1].Width);
        Assert.AreEqual((height + (v - 1)) / v, frame.Components[1].Height);
        Assert.AreEqual(mcusPerLine * h, frame.Components[0].PaddedBlocksPerLine);
        Assert.AreEqual(mcusPerLine, frame.Components[1].PaddedBlocksPerLine);
    }

    [TestMethod]
    public void Frame_NonInterleavedScanOfAComponent_CountsItsOwnBlocks()
    {
        byte[] file = FileOf(
            ColorFrame(33, 17, 2, 2),
            JpegBytes.SequentialSos(1),
            JpegBytes.Entropy,
            JpegBytes.SequentialSos(2),
            JpegBytes.Entropy);

        ReadResult result = ReadAll(file);

        Assert.HasCount(2, result.Scans);
        Assert.AreEqual(5, result.Scans[0].McusPerLine);
        Assert.AreEqual(3, result.Scans[0].McusPerColumn);
        Assert.AreEqual(3, result.Scans[1].McusPerLine);
        Assert.AreEqual(2, result.Scans[1].McusPerColumn);
    }

    [TestMethod]
    public void Frame_InterleavedScan_CountsTheMcusOfTheFrame()
    {
        ReadResult result = ReadAll(JpegBytes.BaselineYCbCr());

        JpegScan scan = result.Scans.Single();
        Assert.IsTrue(scan.IsInterleaved);
        Assert.AreEqual(3, scan.Components.Length);
        Assert.AreEqual(3, scan.McusPerLine);
        Assert.AreEqual(2, scan.McusPerColumn);
        Assert.AreEqual(1, scan.Components[1].DcSelector);
        Assert.AreEqual(1, scan.Components[1].AcSelector);
    }

    // ---- DNL ----

    [TestMethod]
    public void Constructor_HeightZero_TakesTheHeightFromTheDnlSegmentAfterTheFirstScan()
    {
        byte[] file = FileOf(GrayFrame(JpegBytes.Sof0, 24, 0), JpegBytes.SequentialSos(1), JpegBytes.Entropy, JpegBytes.Dnl(40));

        ReadResult result = ReadAll(file);

        Assert.AreEqual(40, result.Frame.Height);
        Assert.AreEqual(5, result.Frame.McusPerColumn);
        Assert.AreEqual(5, result.Frame.Components[0].BlocksPerColumn);
        Assert.AreEqual(JpegReadEnd.Complete, result.End);
        Assert.HasCount(1, result.Scans);
        Assert.AreEqual(JpegBytes.Entropy.Length, result.Scans[0].EntropyLength);
    }

    [TestMethod]
    public void Constructor_HeightZeroWithTablesBetween_FindsTheDnl()
    {
        byte[] file = JpegBytes.Concat(
            JpegBytes.Soi,
            JpegBytes.Dqt(0),
            GrayFrame(JpegBytes.Sof0, 8, 0),
            JpegBytes.Com("x"),
            JpegBytes.DcTable(),
            JpegBytes.AcTable(),
            JpegBytes.SequentialSos(1),
            JpegBytes.Entropy,
            [0xFF, 0xFF],
            JpegBytes.Dnl(9),
            JpegBytes.Eoi);

        Assert.AreEqual(9, ReadAll(file).Frame.Height);
    }

    [TestMethod]
    public void Constructor_HeightZeroWithoutDnl_FailsWithPs1402()
    {
        byte[] file = FileOf(GrayFrame(JpegBytes.Sof0, 8, 0), JpegBytes.SequentialSos(1), JpegBytes.Entropy);

        AssertFails(file, "PS1402");
    }

    [TestMethod]
    public void Constructor_HeightZeroAndDnlOfZero_FailsWithPs1402()
    {
        byte[] file = FileOf(GrayFrame(JpegBytes.Sof0, 8, 0), JpegBytes.SequentialSos(1), JpegBytes.Entropy, JpegBytes.Dnl(0));

        AssertFails(file, "PS1402");
    }

    [TestMethod]
    public void Constructor_HeightZeroAndTheDataEndsInTheFirstScan_FailsWithPs1402()
    {
        byte[] file = JpegBytes.Concat(JpegBytes.Soi, JpegBytes.Dqt(0), GrayFrame(JpegBytes.Sof0, 8, 0), JpegBytes.DcTable(), JpegBytes.AcTable(), JpegBytes.SequentialSos(1), [1, 2, 3]);

        AssertFails(file, "PS1402");
    }

    [TestMethod]
    public void Constructor_DnlAfterAFrameWithAHeight_IsIgnored()
    {
        byte[] file = FileOf(GrayFrame(), JpegBytes.SequentialSos(1), JpegBytes.Entropy, JpegBytes.Dnl(99));

        ReadResult result = ReadAll(file);

        Assert.AreEqual(8, result.Frame.Height);
        Assert.AreEqual(JpegReadEnd.Complete, result.End);
    }

    [TestMethod]
    public void TryReadScan_DnlWithTheWrongLength_EndsTheReadAsCorrupt()
    {
        byte[] file = FileOf(GrayFrame(), JpegBytes.SequentialSos(1), JpegBytes.Entropy, JpegBytes.Segment(0xDC, 0, 1, 2));

        ReadResult result = ReadAll(file);

        Assert.HasCount(1, result.Scans);
        Assert.AreEqual(JpegReadEnd.Corrupt, result.End);
    }

    // ---- DQT ----

    [TestMethod]
    public void TryReadScan_QuantizationTable8Bit_IsKeptInZigzagAndNaturalOrder()
    {
        ReadResult result = ReadAll(JpegBytes.BaselineGray());

        QuantizationTable table = result.Quantization[0]!;
        Assert.AreEqual(8, table.PrecisionBits);
        Assert.AreEqual(64, table.Zigzag.Length);
        for (int k = 0; k < 64; k++)
        {
            Assert.AreEqual(k + 1, table.Zigzag[k]);
        }

        // Zigzag entry 2 is natural position 8 (row 1, column 0); entry 3 is position 16.
        Assert.AreEqual(3, table.Natural[8]);
        Assert.AreEqual(4, table.Natural[16]);
        Assert.AreEqual(64, table.Natural[63]);
        Assert.AreEqual(1, table.Natural[0]);
        Assert.AreEqual(2, table.Natural[1]);
        Assert.IsNull(result.Quantization[1]);
    }

    [TestMethod]
    public void TryReadScan_QuantizationTable16Bit_ReadsBigEndianValues()
    {
        byte[] file = JpegBytes.Concat(JpegBytes.Soi, JpegBytes.Dqt(2, sixteenBit: true), GrayFrame(), JpegBytes.Eoi);

        QuantizationTable table = ReadAll(file).Quantization[2]!;

        Assert.AreEqual(16, table.PrecisionBits);
        Assert.AreEqual(300, table.Zigzag[0]);
        Assert.AreEqual(300 * 64, table.Zigzag[63]);
        Assert.AreEqual(300 * 3, table.Natural[8]);
    }

    [TestMethod]
    public void TryReadScan_SeveralQuantizationTablesInOneSegment_AreAllDefined()
    {
        byte[] file = JpegBytes.Concat(
            JpegBytes.Soi,
            JpegBytes.Segment(0xDB, [.. JpegBytes.DqtTable(0), .. JpegBytes.DqtTable(3, sixteenBit: true), .. JpegBytes.DqtTable(1, first: 10)]),
            GrayFrame(),
            JpegBytes.Eoi);

        ReadResult result = ReadAll(file);

        Assert.AreEqual(8, result.Quantization[0]!.PrecisionBits);
        Assert.AreEqual(16, result.Quantization[3]!.PrecisionBits);
        Assert.AreEqual(10, result.Quantization[1]!.Zigzag[0]);
        Assert.IsNull(result.Quantization[2]);
    }

    [TestMethod]
    [DataRow(0x20)]
    [DataRow(0x04)]
    [DataRow(0x14)]
    public void TryReadScan_QuantizationTableWithABadPrecisionOrSlot_FailsBeforeTheFrame(int header)
    {
        byte[] body = JpegBytes.DqtTable(0);
        body[0] = (byte)header;
        byte[] file = JpegBytes.Concat(JpegBytes.Soi, JpegBytes.Segment(0xDB, body), GrayFrame(), JpegBytes.Eoi);

        AssertFails(file, "PS1402");
    }

    [TestMethod]
    public void TryReadScan_QuantizationTableThatEndsEarly_FailsBeforeTheFrame()
    {
        byte[] body = JpegBytes.DqtTable(0);
        byte[] file = JpegBytes.Concat(JpegBytes.Soi, JpegBytes.Segment(0xDB, body.AsSpan(0, 40).ToArray()), GrayFrame(), JpegBytes.Eoi);

        AssertFails(file, "PS1402");
    }

    [TestMethod]
    public void TryReadScan_QuantizationTableRedefinedBetweenScans_EachScanKeepsItsOwn()
    {
        byte[] file = FileOf(
            ColorFrame(8, 8, 1, 1),
            JpegBytes.SequentialSos(1),
            JpegBytes.Entropy,
            JpegBytes.Dqt(0, first: 100),
            JpegBytes.SequentialSos(1),
            JpegBytes.Entropy);

        ReadResult result = ReadAll(file);

        Assert.HasCount(2, result.Scans);
        Assert.AreEqual(1, result.Scans[0].Components[0].Quantization!.Zigzag[0]);
        Assert.AreEqual(100, result.Scans[1].Components[0].Quantization!.Zigzag[0]);
        Assert.AreEqual(100, result.Quantization[0]!.Zigzag[0]);
    }

    // ---- DHT ----

    [TestMethod]
    public void TryReadScan_HuffmanTables_AreKeptPerClassAndSlot()
    {
        ReadResult result = ReadAll(JpegBytes.BaselineYCbCr());

        Assert.IsNotNull(result.DcTables[0]);
        Assert.IsNotNull(result.DcTables[1]);
        Assert.IsNotNull(result.AcTables[0]);
        Assert.IsNotNull(result.AcTables[1]);
        Assert.IsNull(result.DcTables[2]);
        Assert.IsNull(result.AcTables[3]);
        Assert.AreEqual(12, result.DcTables[0]!.SymbolCount);
        Assert.AreEqual(4, result.AcTables[0]!.SymbolCount);
        Assert.AreSame(result.DcTables[1], result.Scans[0].Components[1].DcTable);
        Assert.AreSame(result.AcTables[1], result.Scans[0].Components[2].AcTable);
    }

    [TestMethod]
    public void TryReadScan_SeveralHuffmanTablesInOneSegment_AreAllDefined()
    {
        byte[] file = JpegBytes.Concat(
            JpegBytes.Soi,
            JpegBytes.Dqt(0),
            JpegBytes.Segment(0xC4, [.. JpegBytes.DhtTable(false, 0, JpegBytes.DcCounts, JpegBytes.DcSymbols), .. JpegBytes.DhtTable(true, 2, JpegBytes.AcCounts, JpegBytes.AcSymbols)]),
            GrayFrame(),
            JpegBytes.Eoi);

        ReadResult result = ReadAll(file);

        Assert.IsNotNull(result.DcTables[0]);
        Assert.IsNotNull(result.AcTables[2]);
        Assert.IsNull(result.AcTables[0]);
    }

    [TestMethod]
    public void TryReadScan_OverFullHuffmanTable_FailsBeforeTheFrame()
    {
        // Three codes of one bit cannot be a prefix code (annex C): the table is over-full.
        byte[] counts = [3, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0];
        byte[] file = JpegBytes.Concat(JpegBytes.Soi, JpegBytes.Dqt(0), JpegBytes.Dht(false, 0, counts, [0, 1, 2]), GrayFrame(), JpegBytes.Eoi);

        AssertFails(file, "PS1402");
    }

    [TestMethod]
    public void TryReadScan_OverFullHuffmanTableAfterTheFrame_EndsTheReadAsCorrupt()
    {
        byte[] counts = [0, 5, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0];
        byte[] file = JpegBytes.Concat(
            JpegBytes.Soi,
            JpegBytes.Dqt(0),
            GrayFrame(),
            JpegBytes.DcTable(),
            JpegBytes.AcTable(),
            JpegBytes.SequentialSos(1),
            JpegBytes.Entropy,
            JpegBytes.Dht(true, 0, counts, [0, 1, 2, 3, 4]),
            JpegBytes.SequentialSos(1),
            JpegBytes.Entropy,
            JpegBytes.Eoi);

        ReadResult result = ReadAll(file);

        Assert.HasCount(1, result.Scans);
        Assert.AreEqual(JpegReadEnd.Corrupt, result.End);
        Assert.Contains("over-full", result.Reason!);
        Assert.AreEqual(4, result.AcTables[0]!.SymbolCount, "The valid table stays in the slot.");
    }

    [TestMethod]
    [DataRow(0x20)]
    [DataRow(0x04)]
    [DataRow(0x15)]
    public void TryReadScan_HuffmanTableWithABadClassOrSlot_FailsBeforeTheFrame(int header)
    {
        byte[] body = JpegBytes.DhtTable(false, 0, JpegBytes.DcCounts, JpegBytes.DcSymbols);
        body[0] = (byte)header;
        byte[] file = JpegBytes.Concat(JpegBytes.Soi, JpegBytes.Segment(0xC4, body), GrayFrame(), JpegBytes.Eoi);

        AssertFails(file, "PS1402");
    }

    [TestMethod]
    public void TryReadScan_HuffmanTableWithTooFewSymbolBytes_FailsBeforeTheFrame()
    {
        byte[] body = JpegBytes.DhtTable(false, 0, JpegBytes.DcCounts, JpegBytes.DcSymbols);
        byte[] file = JpegBytes.Concat(JpegBytes.Soi, JpegBytes.Segment(0xC4, body.AsSpan(0, body.Length - 3).ToArray()), GrayFrame(), JpegBytes.Eoi);

        AssertFails(file, "PS1402");
    }

    [TestMethod]
    public void TryReadScan_HuffmanTableHeaderThatEndsEarly_FailsBeforeTheFrame()
    {
        byte[] file = JpegBytes.Concat(JpegBytes.Soi, JpegBytes.Segment(0xC4, 0x00, 1, 2, 3), GrayFrame(), JpegBytes.Eoi);

        AssertFails(file, "PS1402");
    }

    [TestMethod]
    public void TryReadScan_HuffmanTableOfMoreThan256Symbols_FailsBeforeTheFrame()
    {
        byte[] counts = [255, 255, 255, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0];
        byte[] file = JpegBytes.Concat(JpegBytes.Soi, JpegBytes.Dht(true, 0, counts, new byte[765]), GrayFrame(), JpegBytes.Eoi);

        AssertFails(file, "PS1402");
    }

    // ---- DRI ----

    [TestMethod]
    public void TryReadScan_RestartInterval_IsTheValueInEffectAtEachScan()
    {
        byte[] file = FileOf(
            ColorFrame(8, 8, 1, 1),
            JpegBytes.SequentialSos(1),
            JpegBytes.Entropy,
            JpegBytes.Dri(7),
            JpegBytes.SequentialSos(2),
            JpegBytes.Entropy,
            JpegBytes.Dri(0),
            JpegBytes.SequentialSos(3),
            JpegBytes.Entropy);

        ReadResult result = ReadAll(file);

        int[] intervals = [.. result.Scans.Select(static s => s.RestartInterval)];
        Assert.IsTrue(intervals.AsSpan().SequenceEqual([0, 7, 0]), string.Join(",", intervals));
        Assert.AreEqual(0, result.RestartInterval);
    }

    [TestMethod]
    public void TryReadScan_RestartIntervalOfTheLargestValue_IsKept()
    {
        byte[] file = FileOf(GrayFrame(), JpegBytes.Dri(65535), JpegBytes.SequentialSos(1), JpegBytes.Entropy);

        Assert.AreEqual(65535, ReadAll(file).Scans[0].RestartInterval);
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(3)]
    public void TryReadScan_RestartIntervalSegmentOfTheWrongLength_FailsBeforeTheFrame(int length)
    {
        byte[] file = JpegBytes.Concat(JpegBytes.Soi, JpegBytes.Segment(0xDD, new byte[length]), GrayFrame(), JpegBytes.Eoi);

        AssertFails(file, "PS1402");
    }

    // ---- DAC ----

    [TestMethod]
    public void TryReadScan_ArithmeticConditioning_IsParsedAndDefaultsHold()
    {
        byte[] file = JpegBytes.Concat(
            JpegBytes.Soi,
            JpegBytes.Dqt(0),
            JpegBytes.Segment(0xCC, 0x00, 0x42, 0x11, 0x2F, 0x13, 0x14),
            GrayFrame(0xC9),
            JpegBytes.Eoi);

        JpegArithmeticConditioning conditioning = ReadAll(file).Conditioning;

        Assert.AreEqual(2, conditioning.DcLower[0]);
        Assert.AreEqual(4, conditioning.DcUpper[0]);
        Assert.AreEqual(0x2F, conditioning.AcKx[1]);
        Assert.AreEqual(0, conditioning.DcLower[3]);
        Assert.AreEqual(1, conditioning.DcUpper[3]);
        Assert.AreEqual(5, conditioning.AcKx[2]);
        Assert.AreEqual(0x14, conditioning.AcKx[3]);
    }

    [TestMethod]
    [DataRow(new byte[] { 0x00, 0x42, 0x01 })]
    [DataRow(new byte[] { 0x04, 0x11 })]
    [DataRow(new byte[] { 0x20, 0x11 })]
    [DataRow(new byte[] { 0x00, 0x24 })]
    [DataRow(new byte[] { 0x10, 0x00 })]
    [DataRow(new byte[] { 0x10, 0x40 })]
    public void TryReadScan_InvalidArithmeticConditioning_FailsBeforeTheFrame(byte[] body)
    {
        byte[] file = JpegBytes.Concat(JpegBytes.Soi, JpegBytes.Segment(0xCC, body), GrayFrame(0xC9), JpegBytes.Eoi);

        AssertFails(file, "PS1402");
    }

    [TestMethod]
    public void TryReadScan_ArithmeticFrame_NeedsNoHuffmanTables()
    {
        byte[] file = JpegBytes.Concat(JpegBytes.Soi, JpegBytes.Dqt(0), GrayFrame(0xC9), JpegBytes.SequentialSos(1), JpegBytes.Entropy, JpegBytes.Eoi);

        ReadResult result = ReadAll(file);

        Assert.HasCount(1, result.Scans);
        Assert.IsNull(result.Scans[0].Components[0].DcTable);
        Assert.IsNull(result.Scans[0].Components[0].AcTable);
        Assert.IsNotNull(result.Scans[0].Components[0].Quantization);
    }

    // ---- SOS ----

    [TestMethod]
    public void TryReadScan_SequentialScanParameters_AreNormalized()
    {
        byte[] file = FileOf(GrayFrame(), JpegBytes.Sos(5, 9, 3, 2, (1, 0, 0)), JpegBytes.Entropy);

        JpegScan scan = ReadAll(file).Scans.Single();

        Assert.AreEqual(0, scan.SpectralStart);
        Assert.AreEqual(63, scan.SpectralEnd);
        Assert.AreEqual(0, scan.ApproximationHigh);
        Assert.AreEqual(0, scan.ApproximationLow);
    }

    [TestMethod]
    public void TryReadScan_ProgressiveScans_KeepTheirSpectralSelectionAndApproximation()
    {
        ReadResult result = ReadAll(JpegBytes.ProgressiveGray());

        (int Ss, int Se, int Ah, int Al)[] actual = [.. result.Scans.Select(static s => (s.SpectralStart, s.SpectralEnd, s.ApproximationHigh, s.ApproximationLow))];
        CollectionAssert.AreEqual(new[] { (0, 0, 0, 1), (1, 5, 0, 2), (1, 63, 2, 1), (0, 0, 1, 0) }, actual);
        Assert.IsNotNull(result.Scans[0].Components[0].DcTable);
        Assert.IsNull(result.Scans[0].Components[0].AcTable);
        Assert.IsNull(result.Scans[1].Components[0].DcTable);
        Assert.IsNotNull(result.Scans[1].Components[0].AcTable);
        Assert.IsNull(result.Scans[3].Components[0].DcTable, "A DC refinement scan has no Huffman codes.");
        Assert.IsNull(result.Scans[3].Components[0].AcTable);
    }

    [TestMethod]
    [DataRow(0, 63, 0, 0, "DC scan with an AC band")]
    [DataRow(0, 1, 0, 0, "DC scan with an AC band of 2")]
    [DataRow(5, 4, 0, 0, "Ss above Se")]
    [DataRow(1, 64, 0, 0, "Se above 63")]
    [DataRow(1, 63, 0, 14, "Al above 13")]
    [DataRow(1, 63, 14, 13, "Ah above 13")]
    [DataRow(1, 63, 2, 2, "refinement that does not reduce the bit position")]
    [DataRow(1, 63, 3, 1, "refinement by two bits")]
    [DataRow(0, 0, 2, 0, "refinement with Al 0 and Ah 2")]
    public void TryReadScan_InvalidProgressiveScan_EndsTheReadAsCorrupt(int ss, int se, int ah, int al, string why)
    {
        byte[] file = FileOf(GrayFrame(JpegBytes.Sof2), JpegBytes.Sos(0, 0, 0, 1, (1, 0, 0)), JpegBytes.Entropy, JpegBytes.Sos(ss, se, ah, al, (1, 0, 0)), JpegBytes.Entropy);

        ReadResult result = ReadAll(file);

        Assert.HasCount(1, result.Scans, why);
        Assert.AreEqual(JpegReadEnd.Corrupt, result.End, why);
        Assert.IsNotNull(result.Reason, why);
    }

    [TestMethod]
    public void TryReadScan_ProgressiveAcScanWithSeveralComponents_EndsTheReadAsCorrupt()
    {
        byte[] file = FileOf(ColorFrame(8, 8, 1, 1, JpegBytes.Sof2), JpegBytes.Sos(1, 5, 0, 0, (1, 0, 0), (2, 0, 0)), JpegBytes.Entropy);

        ReadResult result = ReadAll(file);

        Assert.IsEmpty(result.Scans);
        Assert.AreEqual(JpegReadEnd.Corrupt, result.End);
    }

    [TestMethod]
    public void TryReadScan_ProgressiveDcScanInterleavingComponents_IsAccepted()
    {
        byte[] file = FileOf(ColorFrame(16, 16, 2, 2, JpegBytes.Sof2), JpegBytes.Sos(0, 0, 0, 0, (1, 0, 0), (2, 1, 1), (3, 1, 1)), JpegBytes.Entropy);

        JpegScan scan = ReadAll(file).Scans.Single();

        Assert.AreEqual(3, scan.Components.Length);
        Assert.AreEqual(1, scan.McusPerLine);
    }

    [TestMethod]
    public void TryReadScan_LosslessScan_KeepsThePredictorAndNeedsOnlyTheDcTable()
    {
        byte[] file = JpegBytes.Concat(
            JpegBytes.Soi,
            GrayFrame(JpegBytes.Sof0 + 3, 20, 10),
            JpegBytes.DcTable(),
            JpegBytes.Sos(4, 0, 0, 2, (1, 0, 0)),
            JpegBytes.Entropy,
            JpegBytes.Eoi);

        ReadResult result = ReadAll(file);

        JpegScan scan = result.Scans.Single();
        Assert.AreEqual(4, scan.SpectralStart);
        Assert.AreEqual(2, scan.ApproximationLow);
        Assert.AreEqual(20, scan.McusPerLine);
        Assert.AreEqual(10, scan.McusPerColumn);
        Assert.IsNotNull(scan.Components[0].DcTable);
        Assert.IsNull(scan.Components[0].AcTable);
        Assert.IsNull(scan.Components[0].Quantization);
    }

    [TestMethod]
    public void TryReadScan_LosslessPredictorAboveSeven_EndsTheReadAsCorrupt()
    {
        byte[] file = JpegBytes.Concat(JpegBytes.Soi, GrayFrame(JpegBytes.Sof0 + 3), JpegBytes.DcTable(), JpegBytes.Sos(8, 0, 0, 0, (1, 0, 0)), JpegBytes.Entropy, JpegBytes.Eoi);

        Assert.AreEqual(JpegReadEnd.Corrupt, ReadAll(file).End);
    }

    [TestMethod]
    public void TryReadScan_ComponentIdsOfTheScan_AreMatchedToTheFrameInAnyOrder()
    {
        byte[] file = FileOf(ColorFrame(8, 8, 1, 1), JpegBytes.Sos(0, 63, 0, 0, (3, 1, 1), (1, 0, 0), (2, 1, 1)), JpegBytes.Entropy);

        JpegScan scan = ReadAll(file).Scans.Single();

        int[] indexes = [.. scan.Components.ToArray().Select(static c => c.Component.Index)];
        Assert.IsTrue(indexes.AsSpan().SequenceEqual([2, 0, 1]), string.Join(",", indexes));
    }

    [TestMethod]
    public void TryReadScan_DuplicateComponentIdsInTheFrame_AreMatchedOneByOne()
    {
        byte[] frame = JpegBytes.Sof(JpegBytes.Sof0, 8, 8, 8, JpegBytes.Component(1, 1, 1, 0), JpegBytes.Component(1, 1, 1, 0), JpegBytes.Component(1, 1, 1, 0));
        byte[] file = FileOf(frame, JpegBytes.Sos(0, 63, 0, 0, (1, 0, 0), (1, 0, 0), (1, 0, 0)), JpegBytes.Entropy);

        JpegScan scan = ReadAll(file).Scans.Single();

        int[] indexes = [.. scan.Components.ToArray().Select(static c => c.Component.Index)];
        Assert.IsTrue(indexes.AsSpan().SequenceEqual([0, 1, 2]), string.Join(",", indexes));
    }

    [TestMethod]
    public void TryReadScan_ScanNamingAnUnknownOrRepeatedComponent_EndsTheReadAsCorrupt()
    {
        byte[] unknown = FileOf(ColorFrame(8, 8, 1, 1), JpegBytes.Sos(0, 63, 0, 0, (9, 0, 0)), JpegBytes.Entropy);
        byte[] repeated = FileOf(ColorFrame(8, 8, 1, 1), JpegBytes.Sos(0, 63, 0, 0, (1, 0, 0), (1, 0, 0)), JpegBytes.Entropy);

        Assert.AreEqual(JpegReadEnd.Corrupt, ReadAll(unknown).End);
        Assert.AreEqual(JpegReadEnd.Corrupt, ReadAll(repeated).End);
    }

    [TestMethod]
    public void TryReadScan_ScanWithMoreComponentsThanTheFrame_EndsTheReadAsCorrupt()
    {
        byte[] file = FileOf(GrayFrame(), JpegBytes.Sos(0, 63, 0, 0, (1, 0, 0), (2, 0, 0)), JpegBytes.Entropy);

        Assert.AreEqual(JpegReadEnd.Corrupt, ReadAll(file).End);
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(5)]
    public void TryReadScan_ScanWithAnInvalidComponentCount_EndsTheReadAsCorrupt(int count)
    {
        byte[] body = [(byte)count, 1, 0, 0, 63, 0];
        byte[] file = FileOf(GrayFrame(), JpegBytes.Segment(0xDA, body), JpegBytes.Entropy);

        Assert.AreEqual(JpegReadEnd.Corrupt, ReadAll(file).End);
    }

    [TestMethod]
    public void TryReadScan_ScanHeaderWhoseLengthDoesNotMatchTheCount_EndsTheReadAsCorrupt()
    {
        byte[] file = FileOf(GrayFrame(), JpegBytes.Segment(0xDA, 1, 1, 0, 0, 63, 0, 0), JpegBytes.Entropy);

        Assert.AreEqual(JpegReadEnd.Corrupt, ReadAll(file).End);
    }

    [TestMethod]
    [DataRow(0x40)]
    [DataRow(0x04)]
    public void TryReadScan_EntropyTableSelectorAboveThree_EndsTheReadAsCorrupt(int selectors)
    {
        byte[] file = FileOf(GrayFrame(), JpegBytes.Segment(0xDA, 1, 1, (byte)selectors, 0, 63, 0), JpegBytes.Entropy);

        Assert.AreEqual(JpegReadEnd.Corrupt, ReadAll(file).End);
    }

    [TestMethod]
    public void TryReadScan_InterleavedScanWithMoreThanTenDataUnits_EndsTheReadAsCorrupt()
    {
        // 4 × 2 + 1 + 1 = 10 is the limit of annex B.2.3; 3 × 3 + 1 + 1 = 11 is over it.
        byte[] within = FileOf(ColorFrame(32, 16, 4, 2), JpegBytes.Sos(0, 63, 0, 0, (1, 0, 0), (2, 1, 1), (3, 1, 1)), JpegBytes.Entropy);
        byte[] over = FileOf(ColorFrame(24, 24, 3, 3), JpegBytes.Sos(0, 63, 0, 0, (1, 0, 0), (2, 1, 1), (3, 1, 1)), JpegBytes.Entropy);
        byte[] alone = FileOf(ColorFrame(24, 24, 3, 3), JpegBytes.SequentialSos(1), JpegBytes.Entropy);

        Assert.AreEqual(JpegReadEnd.Complete, ReadAll(within).End);
        Assert.AreEqual(JpegReadEnd.Corrupt, ReadAll(over).End);
        Assert.AreEqual(JpegReadEnd.Complete, ReadAll(alone).End, "A scan of one component has no limit.");
    }

    [TestMethod]
    public void TryReadScan_ScanWithoutItsQuantizationTable_EndsTheReadAsCorrupt()
    {
        byte[] file = JpegBytes.Concat(JpegBytes.Soi, JpegBytes.Dqt(1), GrayFrame(), JpegBytes.DcTable(), JpegBytes.AcTable(), JpegBytes.SequentialSos(1), JpegBytes.Entropy, JpegBytes.Eoi);

        ReadResult result = ReadAll(file);

        Assert.IsEmpty(result.Scans);
        Assert.AreEqual(JpegReadEnd.Corrupt, result.End);
        Assert.Contains("quantization", result.Reason!);
    }

    [TestMethod]
    public void TryReadScan_SequentialScanWithoutItsHuffmanTables_EndsTheReadAsCorrupt()
    {
        byte[] noDc = JpegBytes.Concat(JpegBytes.Soi, JpegBytes.Dqt(0), GrayFrame(), JpegBytes.AcTable(), JpegBytes.SequentialSos(1), JpegBytes.Entropy, JpegBytes.Eoi);
        byte[] noAc = JpegBytes.Concat(JpegBytes.Soi, JpegBytes.Dqt(0), GrayFrame(), JpegBytes.DcTable(), JpegBytes.SequentialSos(1), JpegBytes.Entropy, JpegBytes.Eoi);
        byte[] wrongSlot = JpegBytes.Concat(JpegBytes.Soi, JpegBytes.Dqt(0), GrayFrame(), JpegBytes.DcTable(1), JpegBytes.AcTable(), JpegBytes.SequentialSos(1), JpegBytes.Entropy, JpegBytes.Eoi);

        foreach (byte[] file in new[] { noDc, noAc, wrongSlot })
        {
            ReadResult result = ReadAll(file);
            Assert.IsEmpty(result.Scans);
            Assert.AreEqual(JpegReadEnd.Corrupt, result.End);
            Assert.Contains("Huffman", result.Reason!);
        }
    }

    [TestMethod]
    public void TryReadScan_ProgressiveScanNeedsOnlyTheTablesItCodesWith()
    {
        // The first DC scan needs no AC table, a DC refinement scan none at all, an AC scan no DC table.
        byte[] file = JpegBytes.Concat(
            JpegBytes.Soi,
            JpegBytes.Dqt(0),
            GrayFrame(JpegBytes.Sof2),
            JpegBytes.DcTable(),
            JpegBytes.Sos(0, 0, 0, 1, (1, 0, 3)),
            JpegBytes.Entropy,
            JpegBytes.Sos(0, 0, 1, 0, (1, 3, 3)),
            JpegBytes.Entropy,
            JpegBytes.AcTable(),
            JpegBytes.Sos(1, 63, 0, 0, (1, 3, 0)),
            JpegBytes.Entropy,
            JpegBytes.Eoi);

        ReadResult result = ReadAll(file);

        Assert.HasCount(3, result.Scans);
        Assert.AreEqual(JpegReadEnd.Complete, result.End);
    }

    // ---- Truncation and damage after the frame header (FR-IMG-193) ----

    [TestMethod]
    public void TryReadScan_DataEndsInsideTheEntropyData_DeliversTheScanAndTheNextReadIsTruncated()
    {
        byte[] full = JpegBytes.BaselineGray();
        byte[] file = full.AsSpan(0, full.Length - 2 - 5).ToArray();

        ReadResult result = ReadAll(file);

        Assert.HasCount(1, result.Scans);
        Assert.AreEqual(JpegBytes.Entropy.Length - 5, result.Scans[0].EntropyLength);
        Assert.AreEqual(file.Length, result.Scans[0].EntropyOffset + result.Scans[0].EntropyLength);
        Assert.AreEqual(JpegReadEnd.Truncated, result.End);
        Assert.AreEqual((long)file.Length, result.EndOffset);
        Assert.IsNotNull(result.Reason);
    }

    [TestMethod]
    public void TryReadScan_DataEndsAfterTheEntropyDataWithoutEoi_IsTruncated()
    {
        byte[] full = JpegBytes.BaselineGray();
        byte[] file = full.AsSpan(0, full.Length - 2).ToArray();

        ReadResult result = ReadAll(file);

        Assert.HasCount(1, result.Scans);
        Assert.AreEqual(JpegBytes.Entropy.Length, result.Scans[0].EntropyLength);
        Assert.AreEqual(JpegReadEnd.Truncated, result.End);
    }

    [TestMethod]
    public void TryReadScan_DataEndsInsideAScanHeader_IsTruncatedWithTheEarlierScansKept()
    {
        byte[] file = JpegBytes.ProgressiveGray();
        int lastScan = file.AsSpan().LastIndexOf(new byte[] { 0xFF, 0xDA });
        byte[] cut = file.AsSpan(0, lastScan + 6).ToArray();

        ReadResult result = ReadAll(cut);

        Assert.HasCount(3, result.Scans);
        Assert.AreEqual(JpegReadEnd.Truncated, result.End);
    }

    [TestMethod]
    public void TryReadScan_SegmentLengthBelowTwo_EndsTheReadAsCorrupt()
    {
        byte[] file = FileOf(GrayFrame(), JpegBytes.SequentialSos(1), JpegBytes.Entropy, JpegBytes.SegmentDeclaring(0xFE, 1, 1, 2, 3));

        ReadResult result = ReadAll(file);

        Assert.HasCount(1, result.Scans);
        Assert.AreEqual(JpegReadEnd.Corrupt, result.End);
    }

    [TestMethod]
    public void TryReadScan_SegmentLengthBeyondTheData_EndsTheReadAsTruncated()
    {
        byte[] file = FileOf(GrayFrame(), JpegBytes.SequentialSos(1), JpegBytes.Entropy, JpegBytes.SegmentDeclaring(0xFE, 60000, 1, 2, 3));

        ReadResult result = ReadAll(file);

        Assert.HasCount(1, result.Scans);
        Assert.AreEqual(JpegReadEnd.Truncated, result.End);
        Assert.AreEqual((long)file.Length, result.EndOffset);
    }

    [TestMethod]
    public void TryReadScan_BadSegmentAfterTheFrame_EndsTheReadWithoutAnException()
    {
        byte[] file = FileOf(GrayFrame(), JpegBytes.SequentialSos(1), JpegBytes.Entropy, JpegBytes.Segment(0xDD, 1), JpegBytes.SequentialSos(1), JpegBytes.Entropy);

        ReadResult result = ReadAll(file);

        Assert.HasCount(1, result.Scans);
        Assert.AreEqual(JpegReadEnd.Corrupt, result.End);
        Assert.IsNotNull(result.EndOffset);
    }

    // ---- Robustness ----

    [TestMethod]
    public void Reader_EveryPrefixOfEveryStream_EitherFailsWithADecodeExceptionOrStopsCleanly()
    {
        byte[][] files = [JpegBytes.BaselineGray(), JpegBytes.BaselineYCbCr(), JpegBytes.ProgressiveGray()];

        foreach (byte[] file in files)
        {
            for (int length = 0; length <= file.Length; length++)
            {
                byte[] prefix = file.AsSpan(0, length).ToArray();
                try
                {
                    ReadResult result = ReadAll(prefix);
                    Assert.AreNotEqual(JpegReadEnd.None, result.End, "The read ends with a reason: " + length);
                    AssertScansInside(prefix, result);
                }
                catch (ImageDecodeException)
                {
                    // The prefix ends before the frame header.
                }
            }
        }
    }

    [TestMethod]
    public void Reader_RandomlyDamagedStreams_NeverThrowAnythingButADecodeExceptionAndKeepScansInsideTheData()
    {
        byte[][] files = [JpegBytes.BaselineGray(), JpegBytes.BaselineYCbCr(), JpegBytes.ProgressiveGray()];
        var random = new Random(20260114);
        int parsed = 0;
        for (int round = 0; round < 6000; round++)
        {
            byte[] file = (byte[])files[round % files.Length].Clone();
            int changes = 1 + random.Next(4);
            for (int i = 0; i < changes; i++)
            {
                int position = random.Next(file.Length);
                file[position] = random.Next(3) == 0 ? (byte)0xFF : (byte)random.Next(256);
            }

            try
            {
                ReadResult result = ReadAll(file);
                AssertScansInside(file, result);
                parsed++;
            }
            catch (ImageDecodeException)
            {
                // Damage before the frame header, or an unsupported frame.
            }
        }

        Assert.IsGreaterThan(1000, parsed, "Most damaged streams still parse up to the damage.");
    }

    private static void AssertScansInside(byte[] file, ReadResult result)
    {
        int previousEnd = 0;
        foreach (JpegScan scan in result.Scans)
        {
            Assert.IsGreaterThanOrEqualTo(previousEnd, scan.EntropyOffset);
            Assert.IsGreaterThanOrEqualTo(0, scan.EntropyLength);
            Assert.IsLessThanOrEqualTo(file.Length, scan.EntropyOffset + scan.EntropyLength);
            previousEnd = scan.EntropyOffset + scan.EntropyLength;
        }

        Assert.IsGreaterThanOrEqualTo(1, result.Frame.Height);
        Assert.IsGreaterThanOrEqualTo(1, result.Frame.Width);
    }

    [TestMethod]
    public void Reader_ManySegments_LooksAtCancellation()
    {
        byte[] file = JpegBytes.Concat(JpegBytes.Soi, JpegBytes.Concat([.. Enumerable.Repeat(JpegBytes.Com("x"), 3000)]), JpegBytes.Dqt(0), GrayFrame(), JpegBytes.Eoi);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        Assert.ThrowsExactly<OperationCanceledException>(() =>
        {
            using var request = DecodeRequest.Create(new DecodeOptions(), cancellation.Token);
            var reader = new JpegMarkerReader(file, request);
            Assert.IsNotNull(reader.Frame);
        });
    }

    [TestMethod]
    public void Constructor_NullRequest_Throws()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => _ = new JpegMarkerReader(JpegBytes.BaselineGray(), null!));
    }

    [TestMethod]
    public void Reader_LargeInputWithManyEmptySegments_StaysLinear()
    {
        // 200,000 empty application segments: the reader must not allocate per segment or go quadratic.
        byte[] file = JpegBytes.Concat(JpegBytes.Soi, JpegBytes.Concat([.. Enumerable.Repeat(JpegBytes.App(5), 200_000)]), JpegBytes.Dqt(0), GrayFrame(), JpegBytes.Eoi);
        var watch = System.Diagnostics.Stopwatch.StartNew();

        ReadResult result = ReadAll(file);

        Assert.AreEqual(JpegReadEnd.Complete, result.End);
        Assert.IsLessThan(5000, watch.ElapsedMilliseconds);
    }
}
