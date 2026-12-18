// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using PowerSharp.Export.Pdf.Color;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Imaging;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Export.Pdf.Tests.Color;

/// <summary>
/// Tests of the CMYK JPEG policy (T27.04.03, spec 27 FR-PDF-084 and FR-PDF-153): the segments of the stream decide whether it is CMYK, whether its
/// samples are inverted (an Adobe APP14 segment) and whether it passes through, and under PDF/A a stream without a valid embedded profile is
/// decoded. The streams are assembled byte by byte from ITU-T T.81 by <see cref="CmykJpegFixture"/>; the expected colors of the visual test are
/// worked out by hand from the stored samples with the <c>/Decode</c> arithmetic of ISO 32000-2 section 7.4.1 and the naive DeviceCMYK
/// conversion, and then compared with what the decoder of <c>PowerSharp.Imaging</c> shows.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PDF-084")]
public sealed class CmykJpegPolicyTests
{
    private static byte[][] None => [];

    // ---- Inspect ----

    [TestMethod]
    public void Inspect_ReadsTheFrameOfAPlainCmykStream()
    {
        CmykJpegInfo info = CmykJpegPolicy.Inspect(CmykJpegFixture.HeaderOnly(None));

        Assert.AreEqual(new CmykJpegInfo(true, 4, 8, 0xC0, false, 0), info);
        Assert.IsTrue(info.IsCmyk);
        Assert.IsFalse(info.IsInverted);
        Assert.IsTrue(info.IsDctDecodeFrame);
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(255)]
    public void Inspect_ReadsTheAdobeTransform(int transform)
    {
        CmykJpegInfo info = CmykJpegPolicy.Inspect(CmykJpegFixture.HeaderOnly([CmykJpegFixture.Jfif(), CmykJpegFixture.Adobe(transform)]));

        Assert.AreEqual(new CmykJpegInfo(true, 4, 8, 0xC0, true, transform), info);
        Assert.IsTrue(info.IsInverted);
    }

    [TestMethod]
    public void Inspect_TheFirstAdobeSegmentCounts_AndShortOrForeignOnesAreIgnored()
    {
        byte[] shortAdobe = CmykJpegFixture.Segment(0xEE, [.. "Adobe"u8, 0, 100, 0, 0, 0, 0]);
        byte[] foreign = CmykJpegFixture.Segment(0xEE, [.. "Adobf"u8, 0, 100, 0, 0, 0, 0, 2]);

        CmykJpegInfo ignored = CmykJpegPolicy.Inspect(CmykJpegFixture.HeaderOnly([shortAdobe, foreign]));
        CmykJpegInfo first = CmykJpegPolicy.Inspect(CmykJpegFixture.HeaderOnly([shortAdobe, CmykJpegFixture.Adobe(2), CmykJpegFixture.Adobe(0)]));

        Assert.IsFalse(ignored.HasAdobe);
        Assert.IsFalse(ignored.IsInverted);
        Assert.IsTrue(first.HasAdobe);
        Assert.AreEqual(2, first.AdobeTransform);
    }

    [TestMethod]
    public void Inspect_AdobeSegmentBehindTheFirstScan_IsNotRead()
    {
        byte[] stream = CmykJpegFixture.Concat(CmykJpegFixture.HeaderOnly(None)[..^2], CmykJpegFixture.Adobe(0), [0xFF, 0xD9]);

        Assert.IsFalse(CmykJpegPolicy.Inspect(stream).HasAdobe);
    }

    [TestMethod]
    public void Inspect_SkipsFillBytesAndStuffing()
    {
        byte[] stream = CmykJpegFixture.Concat([0xFF, 0xD8, 0xFF, 0xFF, 0xFF, 0x00, 0x12], CmykJpegFixture.Adobe(2), CmykJpegFixture.Frame(0xC2, 8, 16, 16, 4), CmykJpegFixture.Segment(0xDA, 1, 1, 0, 0, 63, 0));

        CmykJpegInfo info = CmykJpegPolicy.Inspect(stream);

        Assert.AreEqual(new CmykJpegInfo(true, 4, 8, 0xC2, true, 2), info);
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(3)]
    [DataRow(4)]
    public void Inspect_ReadsTheComponentCount(int components)
    {
        CmykJpegInfo info = CmykJpegPolicy.Inspect(CmykJpegFixture.HeaderOnly(None, components: components));

        Assert.AreEqual(components, info.ComponentCount);
        Assert.AreEqual(components == 4, info.IsCmyk);
    }

    [TestMethod]
    public void Inspect_UnreadableStreams_AreNotReadableAndNotCmyk()
    {
        byte[] header = CmykJpegFixture.HeaderOnly(None);
        byte[] noFrame = CmykJpegFixture.Concat([0xFF, 0xD8], CmykJpegFixture.Adobe(0), CmykJpegFixture.Segment(0xDA, 1, 1, 0, 0, 63, 0));
        byte[] truncatedSegment = [.. header[..10]];
        byte[] lengthBeyondTheEnd = CmykJpegFixture.Concat([0xFF, 0xD8, 0xFF, 0xE0, 0xFF, 0xFF, 1, 2, 3]);
        byte[] lengthBelowTwo = CmykJpegFixture.Concat([0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x01], header[2..]);
        byte[] zeroComponents = CmykJpegFixture.Concat([0xFF, 0xD8], CmykJpegFixture.Frame(0xC0, 8, 8, 8, 0), [0xFF, 0xD9]);
        byte[] shortFrame = CmykJpegFixture.Concat([0xFF, 0xD8], CmykJpegFixture.Segment(0xC0, 8, 0, 8, 0, 8), [0xFF, 0xD9]);

        foreach ((string name, byte[] stream) in new (string, byte[])[]
        {
            ("empty", []),
            ("one byte", [0xFF]),
            ("no SOI", header[2..]),
            ("SOI only", [0xFF, 0xD8]),
            ("no frame before the scan", noFrame),
            ("truncated segment", truncatedSegment),
            ("length beyond the end", lengthBeyondTheEnd),
            ("length below two", lengthBelowTwo),
            ("zero components", zeroComponents),
            ("short frame header", shortFrame),
            ("garbage", [.. new byte[3000]]),
        })
        {
            CmykJpegInfo info = CmykJpegPolicy.Inspect(stream);

            Assert.IsFalse(info.IsReadable, name);
            Assert.IsFalse(info.IsCmyk, name);
            Assert.IsFalse(info.IsInverted, name);
            Assert.AreEqual(default, info, name);
        }
    }

    [TestMethod]
    public void Inspect_ManySegmentsBeforeTheFrame_StopsAtTheBound()
    {
        byte[] filler = CmykJpegFixture.Segment(0xFE, 1, 2, 3);
        byte[][] segments = [.. Enumerable.Repeat(filler, 5000)];

        Assert.IsFalse(CmykJpegPolicy.Inspect(CmykJpegFixture.HeaderOnly(segments)).IsReadable);
        Assert.IsTrue(CmykJpegPolicy.Inspect(CmykJpegFixture.HeaderOnly([.. Enumerable.Repeat(filler, 100)])).IsReadable);
    }

    // ---- Resolve without a profile ----

    [TestMethod]
    public void Resolve_PlainCmyk_PassesThroughAsDeviceCmykWithoutDecode()
    {
        using Harness harness = new();

        CmykJpegDecision decision = CmykJpegPolicy.Resolve(CmykJpegFixture.HeaderOnly(None), [], pdfA: false, harness.Registry);

        Assert.AreEqual(new CmykJpegDecision(CmykJpegAction.PassThrough, CmykJpegReason.None, PdfColorSpace.DeviceCmyk, false), decision);
        Assert.IsFalse(decision.NeedsDecodeArray);
        Assert.AreEqual(0, harness.ObjectCount());
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(2)]
    public void Resolve_AdobeCmykAndYcck_PassThroughWithTheInvertingDecodeArray(int transform)
    {
        using Harness harness = new();

        CmykJpegDecision decision = CmykJpegPolicy.Resolve(CmykJpegFixture.HeaderOnly([CmykJpegFixture.Adobe(transform)]), [], pdfA: false, harness.Registry);

        Assert.AreEqual(new CmykJpegDecision(CmykJpegAction.PassThrough, CmykJpegReason.None, PdfColorSpace.DeviceCmyk, true), decision);
        Assert.IsTrue(decision.NeedsDecodeArray);
    }

    [TestMethod]
    public void Resolve_ProgressiveAndExtendedSequential8BitFrames_PassThrough()
    {
        using Harness harness = new();

        foreach (byte marker in new byte[] { 0xC0, 0xC1, 0xC2 })
        {
            CmykJpegDecision decision = CmykJpegPolicy.Resolve(CmykJpegFixture.HeaderOnly(None, frameMarker: marker), [], pdfA: false, harness.Registry);

            Assert.AreEqual(CmykJpegAction.PassThrough, decision.Action, "marker " + marker);
        }
    }

    [TestMethod]
    [DataRow(0xC0, 12)]
    [DataRow(0xC1, 12)]
    [DataRow(0xC2, 12)]
    [DataRow(0xC3, 8)]
    [DataRow(0xC5, 8)]
    [DataRow(0xC9, 8)]
    [DataRow(0xCA, 8)]
    [DataRow(0xCF, 8)]
    public void Resolve_FramesThatDctDecodeDoesNotRead_AreDecoded(int marker, int precision)
    {
        using Harness harness = new();

        CmykJpegDecision decision = CmykJpegPolicy.Resolve(CmykJpegFixture.HeaderOnly([CmykJpegFixture.Adobe(0)], (byte)marker, precision), [], pdfA: false, harness.Registry);

        Assert.AreEqual(CmykJpegAction.Decode, decision.Action);
        Assert.AreEqual(CmykJpegReason.UnsupportedFrame, decision.Reason);
        Assert.IsNull(decision.ColorSpace);
        Assert.IsFalse(decision.NeedsDecodeArray);
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(3)]
    public void Resolve_NotFourComponents_IsNotCmyk(int components)
    {
        using Harness harness = new();

        CmykJpegDecision decision = CmykJpegPolicy.Resolve(CmykJpegFixture.HeaderOnly([CmykJpegFixture.Adobe(0)], components: components), [], pdfA: true, harness.Registry);

        Assert.AreEqual(new CmykJpegDecision(CmykJpegAction.NotCmyk, CmykJpegReason.None, null, false), decision);
        Assert.IsFalse(decision.NeedsDecodeArray);
    }

    [TestMethod]
    public void Resolve_UnreadableStream_IsNotCmyk()
    {
        using Harness harness = new();

        CmykJpegDecision decision = CmykJpegPolicy.Resolve([0xFF, 0xD8, 0xFF], [], pdfA: false, harness.Registry);

        Assert.AreEqual(CmykJpegAction.NotCmyk, decision.Action);
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(3)]
    [DataRow(4)]
    [DataRow(128)]
    public void Resolve_AdobeTransformThatFourComponentsDoNotHave_IsDecodedWithoutWritingTheProfile(int transform)
    {
        using Harness harness = new();
        byte[] profile = CmykProfile();

        CmykJpegDecision decision = CmykJpegPolicy.Resolve(CmykJpegFixture.HeaderOnly([CmykJpegFixture.Adobe(transform)]), profile, pdfA: false, harness.Registry);

        Assert.AreEqual(CmykJpegAction.Decode, decision.Action);
        Assert.AreEqual(CmykJpegReason.AmbiguousAdobeTransform, decision.Reason);
        Assert.IsNull(decision.ColorSpace);
        Assert.AreEqual(0, harness.Registry.IccProfileCount);
        Assert.AreEqual(0, harness.ObjectCount());
        Assert.AreEqual(0, harness.Sink.Count);
    }

    // ---- PDF/A ----

    [TestMethod]
    [Requirement("FR-PDF-153")]
    [DataRow(false)]
    [DataRow(true)]
    public void Resolve_PdfAWithoutAProfile_IsDecodedToSrgb(bool adobe)
    {
        using Harness harness = new();
        byte[][] segments = adobe ? [CmykJpegFixture.Adobe(0)] : None;

        CmykJpegDecision decision = CmykJpegPolicy.Resolve(CmykJpegFixture.HeaderOnly(segments), [], pdfA: true, harness.Registry);

        Assert.AreEqual(new CmykJpegDecision(CmykJpegAction.Decode, CmykJpegReason.PdfAWithoutProfile, null, adobe), decision);
        Assert.IsFalse(decision.NeedsDecodeArray);
        Assert.AreEqual(0, harness.ObjectCount());
    }

    [TestMethod]
    [Requirement("FR-PDF-153")]
    [Requirement("FR-PDF-082")]
    [DataRow(false, false)]
    [DataRow(false, true)]
    [DataRow(true, false)]
    [DataRow(true, true)]
    public void Resolve_ValidCmykProfile_PassesThroughAsIccBased(bool pdfA, bool adobe)
    {
        using Harness harness = new();
        byte[] profile = CmykProfile();
        byte[][] segments = adobe ? [CmykJpegFixture.Adobe(2)] : None;

        CmykJpegDecision decision = CmykJpegPolicy.Resolve(CmykJpegFixture.HeaderOnly(segments), profile, pdfA, harness.Registry);

        Assert.AreEqual(CmykJpegAction.PassThrough, decision.Action);
        Assert.AreEqual(CmykJpegReason.None, decision.Reason);
        Assert.AreEqual(adobe, decision.NeedsDecodeArray);
        PdfColorSpace space = decision.ColorSpace!.Value;
        Assert.AreEqual(PdfColorSpaceKind.IccBased, space.Kind);
        Assert.AreEqual(4, space.ComponentCount);
        Assert.AreEqual(space, harness.Registry.GetIccBased(profile, 4));
        Assert.AreEqual(1, harness.Registry.IccProfileCount);
        Assert.AreEqual(0, harness.Sink.Count);
    }

    [TestMethod]
    public void Resolve_ImagesWithTheSameProfile_ShareItsObjects()
    {
        using Harness harness = new();
        byte[] profile = CmykProfile();

        PdfColorSpace first = CmykJpegPolicy.Resolve(CmykJpegFixture.HeaderOnly(None), profile, pdfA: true, harness.Registry).ColorSpace!.Value;
        PdfColorSpace second = CmykJpegPolicy.Resolve(CmykJpegFixture.HeaderOnly([CmykJpegFixture.Adobe(0)]), [.. profile], pdfA: true, harness.Registry).ColorSpace!.Value;

        Assert.AreEqual(first, second);
        Assert.AreEqual(1, harness.Registry.IccProfileCount);
    }

    [TestMethod]
    [Requirement("FR-PDF-086")]
    [DataRow(false)]
    [DataRow(true)]
    public void Resolve_InvalidProfile_IsDroppedWithPS2709AndTreatedAsNone(bool pdfA)
    {
        using Harness harness = new();
        byte[] invalid = [.. CmykProfile()[..100]];

        CmykJpegDecision decision = CmykJpegPolicy.Resolve(CmykJpegFixture.HeaderOnly([CmykJpegFixture.Adobe(0)]), invalid, pdfA, harness.Registry);

        Assert.AreEqual("PS2709", harness.Sink.Diagnostics.Single().Code.ToString());
        Assert.AreEqual(0, harness.Registry.IccProfileCount);
        if (pdfA)
        {
            Assert.AreEqual(new CmykJpegDecision(CmykJpegAction.Decode, CmykJpegReason.PdfAWithoutProfile, null, true), decision);
        }
        else
        {
            Assert.AreEqual(new CmykJpegDecision(CmykJpegAction.PassThrough, CmykJpegReason.None, PdfColorSpace.DeviceCmyk, true), decision);
        }
    }

    [TestMethod]
    [Requirement("FR-PDF-086")]
    public void Resolve_ProfileOfAnotherColorModel_IsDroppedWithPS2709()
    {
        using Harness harness = new();
        byte[] rgbProfile = BuildProfile("RGB ", ["rXYZ", "gXYZ", "bXYZ", "rTRC", "gTRC", "bTRC"]);

        CmykJpegDecision decision = CmykJpegPolicy.Resolve(CmykJpegFixture.HeaderOnly(None), rgbProfile, pdfA: true, harness.Registry);

        Assert.AreEqual(CmykJpegAction.Decode, decision.Action);
        Assert.AreEqual(CmykJpegReason.PdfAWithoutProfile, decision.Reason);
        Assert.AreEqual("PS2709", harness.Sink.Diagnostics.Single().Code.ToString());
    }

    [TestMethod]
    public void Resolve_NullRegistry_Throws()
    {
        CmykJpegInfo info = CmykJpegPolicy.Inspect(CmykJpegFixture.HeaderOnly(None));

        Assert.ThrowsExactly<ArgumentNullException>(() => CmykJpegPolicy.Resolve(info, [], pdfA: false, null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => CmykJpegPolicy.WriteDecodeArray(null!));
    }

    // ---- The /Decode array ----

    [TestMethod]
    public void WriteDecodeArray_WritesTheInvertingArray()
    {
        string text = Render(static writer =>
        {
            writer.BeginDictionary();
            CmykJpegPolicy.WriteDecodeArray(writer);
            writer.EndDictionary();
        });

        Assert.AreEqual("<</Decode[1 0 1 0 1 0 1 0]>>", text);
    }

    // ---- What a viewer shows ----

    // The ink amounts of the blocks of the normal fixture (0 is no ink) and the colors that the naive DeviceCMYK conversion gives them:
    // R = (255 - C)(255 - K) / 255 rounded, worked out by hand (for example block 5: 55 x 155 / 255 = 33.4, 245 x 155 / 255 = 148.9, 165 x 155 / 255 = 100.3).
    private static readonly int[] s_cyan = [0, 255, 0, 0, 128, 200];
    private static readonly int[] s_magenta = [0, 0, 255, 0, 64, 10];
    private static readonly int[] s_yellow = [0, 0, 0, 255, 32, 90];
    private static readonly int[] s_key = [0, 0, 0, 0, 0, 100];
    private static readonly (int R, int G, int B)[] s_expected = [(255, 255, 255), (0, 255, 255), (255, 0, 255), (255, 255, 0), (127, 191, 223), (33, 149, 100)];

    [TestMethod]
    [TestCategory(TestCategories.Visual)]
    [DataRow(false)]
    [DataRow(true)]
    public void CmykJpegShowsTheSameColorsInAViewerAndInTheDecoder(bool inverted)
    {
        // The stored samples: ink amounts, or their inverses when the stream is Adobe's.
        int[][] stored = [.. new[] { s_cyan, s_magenta, s_yellow, s_key }.Select(channel => channel.Select(ink => inverted ? 255 - ink : ink).ToArray())];
        byte[] file = CmykJpegFixture.Baseline(inverted ? [CmykJpegFixture.Adobe(0)] : None, stored);
        using Harness harness = new();

        CmykJpegDecision decision = CmykJpegPolicy.Resolve(file, [], pdfA: false, harness.Registry);

        Assert.AreEqual(CmykJpegAction.PassThrough, decision.Action);
        Assert.AreEqual(PdfColorSpace.DeviceCmyk, decision.ColorSpace);
        Assert.AreEqual(inverted, decision.NeedsDecodeArray);
        double[] decode = decision.NeedsDecodeArray ? ParseDecode(Render(CmykJpegPolicy.WriteDecodeArray, inDictionary: true)) : [0, 1, 0, 1, 0, 1, 0, 1];
        using var image = RasterImage.Decode(file, new DecodeOptions { PreferredFormat = PixelFormat.Rgb24 });
        Assert.AreEqual(PixelFormat.Rgb24, image.PixelFormat);
        Assert.AreEqual(8 * s_expected.Length, image.Width);
        for (int block = 0; block < s_expected.Length; block++)
        {
            (int R, int G, int B) viewer = Viewer([stored[0][block], stored[1][block], stored[2][block], stored[3][block]], decode);
            byte[] pixel = image.GetRowSpan(4).Slice(((8 * block) + 3) * 3, 3).ToArray();

            Assert.AreEqual(s_expected[block], viewer, $"viewer, block {block}");
            Assert.AreEqual(s_expected[block], (pixel[0], pixel[1], pixel[2]), $"decoder, block {block}");
        }
    }

    [TestMethod]
    [TestCategory(TestCategories.Visual)]
    public void WithoutTheDecodeArray_AnInvertedStreamWouldShowTheNegative()
    {
        // The stored samples of pure cyan ink in an Adobe stream are (0, 255, 255, 255); read as ink amounts they are the colors of the negative.
        (int R, int G, int B) viewer = Viewer([0, 255, 255, 255], [0, 1, 0, 1, 0, 1, 0, 1]);

        Assert.AreEqual((0, 0, 0), viewer);
        Assert.AreNotEqual((0, 255, 255), viewer);
    }

    // The DeviceCMYK color of the samples that a DCTDecode image has after /Decode (ISO 32000-2 section 7.4.1: the sample s of 8 bits maps to
    // dmin + s (dmax - dmin) / 255), in 0 to 255 ink units, and the naive conversion R = (255 - C)(255 - K) / 255 rounded to the nearest integer.
    private static (int R, int G, int B) Viewer(int[] samples, double[] decode)
    {
        int[] ink = new int[4];
        for (int component = 0; component < 4; component++)
        {
            double low = decode[2 * component];
            double high = decode[(2 * component) + 1];
            ink[component] = (int)Math.Round(255 * (low + (samples[component] * (high - low) / 255)));
        }

        int Channel(int amount)
        {
            return (((255 - amount) * (255 - ink[3])) + 127) / 255;
        }

        return (Channel(ink[0]), Channel(ink[1]), Channel(ink[2]));
    }

    private static double[] ParseDecode(string text)
    {
        Match match = Regex.Match(text, @"/Decode\[([0-9 ]+)\]");
        Assert.IsTrue(match.Success, text);
        return [.. match.Groups[1].Value.Split(' ').Select(static number => double.Parse(number, CultureInfo.InvariantCulture))];
    }

    private static string Render(Action<PdfValueWriter> write, bool inDictionary = false)
    {
        using PooledBufferWriter output = new(initialCapacity: 1);
        PdfValueWriter writer = new(output);
        if (inDictionary)
        {
            writer.BeginDictionary();
        }

        write(writer);
        if (inDictionary)
        {
            writer.EndDictionary();
        }

        return Encoding.Latin1.GetString(output.WrittenSpan);
    }

    // A profile of ICC.1: the 128-byte header, the tag count, the table of (signature, offset, size) and one 20-byte XYZ element per tag.
    private static byte[] BuildProfile(string dataSpace, string[] tags, string profileClass = "mntr", string connection = "XYZ ")
    {
        const int TagDataLength = 20;
        int tableLength = 4 + (tags.Length * 12);
        int total = 128 + tableLength + (tags.Length * TagDataLength);
        byte[] bytes = new byte[total];
        BinaryPrimitives.WriteUInt32BigEndian(bytes, (uint)total);
        bytes[8] = 2;
        bytes[9] = 0x10;
        Encoding.ASCII.GetBytes(profileClass, bytes.AsSpan(12, 4));
        Encoding.ASCII.GetBytes(dataSpace, bytes.AsSpan(16, 4));
        Encoding.ASCII.GetBytes(connection, bytes.AsSpan(20, 4));
        Encoding.ASCII.GetBytes("acsp", bytes.AsSpan(36, 4));
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(128), (uint)tags.Length);
        for (int index = 0; index < tags.Length; index++)
        {
            int entry = 132 + (index * 12);
            int offset = 128 + tableLength + (index * TagDataLength);
            Encoding.ASCII.GetBytes(tags[index], bytes.AsSpan(entry, 4));
            BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(entry + 4), (uint)offset);
            BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(entry + 8), TagDataLength);
            Encoding.ASCII.GetBytes("XYZ ", bytes.AsSpan(offset, 4));
        }

        return bytes;
    }

    private static byte[] CmykProfile()
    {
        return BuildProfile("CMYK", ["A2B0"], "prtr", "Lab ");
    }

    private sealed class Harness : IDisposable
    {
        private readonly MemoryStream _memory = new();
        private readonly CountingOutput _output;
        private readonly PdfStreamWriter _streams;

        public Harness()
        {
            _output = new CountingOutput(_memory);
            Objects = new PdfObjectWriter(_output);
            _streams = new PdfStreamWriter(Objects);
            Sink = new CollectingDiagnosticsSink();
            Registry = new ColorSpaceRegistry(Objects, _streams, new DiagnosticsReporter(Sink));
        }

        public PdfObjectWriter Objects { get; }

        public CollectingDiagnosticsSink Sink { get; }

        public ColorSpaceRegistry Registry { get; }

        // The objects written so far.
        public int ObjectCount()
        {
            _output.Flush();
            return Regex.Count(Encoding.Latin1.GetString(_memory.ToArray()), @"(?:^|\n)\d+ 0 obj\n");
        }

        public void Dispose()
        {
            _streams.Dispose();
            _output.Dispose();
        }
    }
}
