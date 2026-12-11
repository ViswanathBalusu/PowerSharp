// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Text;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Testing;
using static PowerSharp.Primitives.Tests.ImageFixtures;

namespace PowerSharp.Primitives.Tests;

/// <summary>
/// Bounds of the header readers (FR-IMG-172, FR-IMG-176, T14.07.02, T14.07.03): reads stay inside the byte limits, every
/// truncation and mutation of every fixture ends without an exception and with the same answer from the span and the
/// seekable stream, and the span path allocates only its result.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class SniffBoundsTests
{
    private static readonly SniffOptions s_small = new() { MaxFrames = 8, MaxTiffPages = 8, MaxIfdEntries = 64, MaxScanBytes = 128 * 1024 };

    /// <summary>One fixture for every reader and for the main variants of each, small enough to truncate byte by byte.</summary>
    internal static IEnumerable<(string Name, byte[] Bytes)> Corpus()
    {
        yield return ("png", PngImage(640, 480, 8, 6, 0, PngPhys(2835, 2835, 1), PngActl(3), PngCicp(16), PngChunk("iCCP", [1, 0, 0, 7]), PngChunk("eXIf", Tiff(false, false, 1, TagShort(false, 0x0112, 6)))));
        yield return ("png-interlaced-palette", PngImage(10, 10, 4, 3, 1, PngChunk("tRNS", 255)));
        yield return ("jpeg", JpegImage(JpegJfif(1, 72, 72), JpegExif(false, TagShort(false, 0x0112, 3), TagRational(false, 0x011A, 72, 1)), JpegIcc(), JpegAdobe(1), JpegFrame(0xC2, 8, 100, 50, 3)));
        yield return ("jpeg-exif-be", JpegImage(JpegExif(true, TagShort(true, 0x0112, 8), TagRational(true, 0x011A, 300, 1), TagRational(true, 0x011B, 300, 1), TagShort(true, 0x0128, 2)), JpegFrame(0xC0, 8, 9, 9, 1)));
        yield return ("gif", GifImage(40, 30, 4, transparent: true, interlaced: true, localTable: true));
        yield return ("bmp-40", BmpImage(40, 64, -32, 24, 0, 3780, 3780));
        yield return ("bmp-124", BmpImage(124, 8, 8, 32, 3, 0, 0, 0xFF000000));
        yield return ("bmp-12", BmpImage(12, 8, 8, 8));
        yield return ("tiff-le", TiffRgb(false, false, 3, 600, 400, TagRational(false, 282, 300, 1), TagRational(false, 283, 300, 1), TagShort(false, 296, 2), TagShort(false, 274, 6)));
        yield return ("tiff-be", TiffRgb(true, false, 2, 600, 400, TagRational(true, 282, 300, 1), TagShort(true, 296, 3)));
        yield return ("bigtiff", TiffRgb(false, true, 2, 600, 400, TagRational(false, 282, 300, 1)));
        yield return ("ico", IconImage(1, (16, 16, 8), (48, 48, 32), (256, 256, 32)));
        yield return ("cur", IconImage(2, (32, 32, 0)));
        yield return ("webp-lossy", WebPLossyImage(123, 45));
        yield return ("webp-lossless", WebPLosslessImage(100, 200, alpha: true));
        yield return ("webp-extended", WebPExtendedImage(64, 64, flags: 0x02 | 0x08 | 0x20, animationFrames: 3, exif: Tiff(false, false, 1, TagShort(false, 0x0112, 8))));
        yield return ("avif", IsoImage("avif", 1, [IsoIspe(160, 120), IsoIspe(4000, 3000), IsoPixi(3, 10), IsoColrNclx(16, 9), IsoIrot(1), IsoImir(0), IsoAlphaAux()], IsoAssociation(2, 1), IsoAssociation(1, 2, 3, 4, 5, 6)));
        yield return ("heic", IsoImage("heic", 1, [IsoIspe(1000, 500), IsoColrIcc()], IsoAssociation(1, 1, 2)));
        yield return ("jxl", JxlCodestream(100_000, 700, orientation: 6, animated: true));
        yield return ("jxl-container", JxlContainer(JxlCodestream(256, 128)));
        yield return ("jxl-partial", JxlContainer(JxlCodestream(256, 128), partial: true));
        yield return ("jxr", Mutate(Mutate(Tiff(false, false, 1, TagLong(false, 0xBC80, 800), TagLong(false, 0xBC81, 600), TagFloat(0xBC82, 300f)), 2, 0xBC), 3, 0x01));
        yield return ("emf", EmfHeader([0, 0, 199, 99], [0, 0, 10_000, 5_000], 1920, 1080, 508, 286, 508_000, 286_000));
        yield return ("wmf-placeable", WmfPlaceableImage(0, 0, 2880, 1440, 1440));
        yield return ("wmf-standard", WmfRecords((0x0103, [8]), (0x020C, [500, 1000])));
        yield return ("svg", Encoding.UTF8.GetBytes("<?xml version=\"1.0\"?><!DOCTYPE svg><svg xmlns=\"http://www.w3.org/2000/svg\" width=\"10cm\" height=\"5cm\" viewBox=\"0 0 10 5\"><rect/></svg>"));
        yield return ("svg-utf16", Utf16("<svg width=\"100\" height=\"50\"/>", bigEndian: true, bom: true));
        yield return ("svgz", Gzip("<svg width=\"100\" height=\"50\"><rect width=\"1\" height=\"1\"/></svg>"));
        yield return ("pict", Pict(0));
        yield return ("pict-file", Pict(512));
    }

    [TestMethod]
    [Requirement("FR-IMG-171")]
    public void Corpus_EveryFixture_IsIdentifiedWithTheSameResultByEveryEntryPoint()
    {
        foreach ((string name, byte[] bytes) in Corpus())
        {
            ImageInfo? info = SniffHarness.Identify(bytes);

            Assert.IsNotNull(info, name);
            Assert.AreEqual(ImageSniffer.DetectFormat(bytes), info.Format, name);
        }
    }

    [TestMethod]
    [Requirement("FR-IMG-176")]
    public void Prefixes_OfEveryFixture_NeverThrowAndSpanAndSeekableStreamAgree()
    {
        foreach ((string name, byte[] bytes) in Corpus())
        {
            for (int length = 0; length <= bytes.Length; length++)
            {
                byte[] prefix = bytes[..length];
                ImageInfo? fromSpan = SniffHarness.Span(prefix);
                Assert.AreEqual(fromSpan, SniffHarness.Stream(prefix, seekable: true), name + " prefix " + length);
                _ = SniffHarness.Stream(prefix, seekable: false);
                if (fromSpan is not null)
                {
                    Assert.AreEqual(ImageSniffer.DetectFormat(prefix), fromSpan.Format, name + " prefix " + length);
                }
            }
        }
    }

    [TestMethod]
    [Requirement("FR-IMG-176")]
    public void Mutations_OfEveryFixture_NeverThrowAndSpanAndSeekableStreamAgree()
    {
        Random random = TestRandom.CreateWithSeed(20_261_212);
        foreach ((string name, byte[] bytes) in Corpus())
        {
            for (int round = 0; round < 300; round++)
            {
                byte[] mutated = (byte[])bytes.Clone();
                int changes = 1 + random.Next(4);
                for (int i = 0; i < changes; i++)
                {
                    int index = random.Next(mutated.Length);
                    mutated[index] = random.Next(3) switch
                    {
                        0 => 0x00,
                        1 => 0xFF,
                        _ => (byte)random.Next(256),
                    };
                }

                ImageInfo? fromSpan = SniffHarness.Span(mutated, s_small);
                Assert.AreEqual(fromSpan, SniffHarness.Stream(mutated, seekable: true, s_small), name + " round " + round);
                _ = SniffHarness.Stream(mutated, seekable: false, s_small);
            }
        }
    }

    [TestMethod]
    [Requirement("FR-IMG-176")]
    public void RandomBytesBehindEverySignature_NeverThrow()
    {
        Random random = TestRandom.CreateWithSeed(7_654_321);
        foreach ((string name, byte[] bytes) in Corpus())
        {
            int signature = Math.Min(bytes.Length, 12);
            for (int round = 0; round < 100; round++)
            {
                byte[] noise = new byte[random.Next(1, 4096)];
                random.NextBytes(noise);
                bytes.AsSpan(0, Math.Min(signature, noise.Length)).CopyTo(noise);
                ImageInfo? fromSpan = SniffHarness.Span(noise, s_small);
                Assert.AreEqual(fromSpan, SniffHarness.Stream(noise, seekable: true, s_small), name + " round " + round);
                _ = SniffHarness.Stream(noise, seekable: false, s_small);
            }
        }
    }

    [TestMethod]
    [Requirement("FR-IMG-172")]
    public void StreamReads_StayWithin64KiBForEveryFormatExceptTheSkippingOnes()
    {
        foreach ((string name, byte[] bytes) in Corpus())
        {
            foreach (bool seekable in new[] { true, false })
            {
                using ReadCountingStream stream = new(bytes, seekable);
                _ = ImageSniffer.TryIdentify(stream, out _);
                Assert.IsTrue(stream.BytesRead <= 64 * 1024, name + " read " + stream.BytesRead);
                Assert.IsTrue(stream.BytesRead <= bytes.Length, name);
            }
        }
    }

    [TestMethod]
    [Requirement("FR-IMG-172")]
    public void StreamReads_OfHeadersBeyondTheWindow_AreSmallWhenTheStreamSeeks()
    {
        // A PNG whose density chunk follows 300,000 bytes of profile: found by seeking over the profile, not by reading it.
        byte[] png = PngImage(50, 60, 8, 2, 0, PngChunk("iCCP", new byte[300_000]), PngPhys(2835, 2835, 1));

        ImageInfo seeking = SniffHarness.Read(png, streamMayDiffer: true);
        Assert.AreEqual(72.009, seeking.DpiX, 0.001);

        using ReadCountingStream seekable = new(png, seekable: true);
        Assert.IsTrue(ImageSniffer.TryIdentify(seekable, out ImageInfo? viaSeek));
        Assert.AreEqual(seeking, viaSeek);
        Assert.IsTrue(seekable.BytesRead < 8 * 1024, "read " + seekable.BytesRead);

        // Without seeking, the budget of 64 KiB ends the walk: the size is known, the density is not.
        using ReadCountingStream forward = new(png, seekable: false);
        Assert.IsTrue(ImageSniffer.TryIdentify(forward, out ImageInfo? viaRead));
        Assert.AreEqual(50, viaRead.PixelWidth);
        Assert.AreEqual(0.0, viaRead.DpiX);
        Assert.IsTrue(forward.BytesRead <= 64 * 1024, "read " + forward.BytesRead);
    }

    [TestMethod]
    [Requirement("FR-IMG-172")]
    public void StreamPosition_OfASeekableStream_IsRestored()
    {
        byte[] data = Concat(new byte[17], JpegImage(JpegFrame(0xC0, 8, 4, 4, 3)));
        using MemoryStream stream = new(data);
        stream.Position = 17;

        Assert.IsTrue(ImageSniffer.TryIdentify(stream, out ImageInfo? info));
        Assert.AreEqual(4, info.PixelWidth);
        Assert.AreEqual(17, stream.Position);

        // Offsets in the image are relative to where the stream was.
        stream.Position = 3;
        Assert.IsFalse(ImageSniffer.TryIdentify(stream, out _));
        Assert.AreEqual(3, stream.Position);
    }

    [TestMethod]
    [Requirement("FR-IMG-172")]
    public void StreamArguments_AreChecked()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => ImageSniffer.TryIdentify((Stream)null!, out _));
        using MemoryStream closed = new();
        closed.Dispose();
        Assert.ThrowsExactly<ArgumentException>(() => ImageSniffer.TryIdentify(closed, out _));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = new SniffOptions { MaxFrames = 0 });
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = new SniffOptions { MaxTiffPages = -1 });
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = new SniffOptions { MaxIfdEntries = 0 });
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = new SniffOptions { MaxScanBytes = 100 });
    }

    [TestMethod]
    [Requirement("FR-IMG-176")]
    public void SpanPath_AllocatesOnlyTheResult()
    {
        // ImageInfo is about 100 bytes; anything near a buffer or a boxed value would show.
        foreach ((string name, byte[] bytes) in Corpus())
        {
            for (int warmUp = 0; warmUp < 3; warmUp++)
            {
                _ = ImageSniffer.TryIdentify(bytes, out _);
            }

            long before = GC.GetAllocatedBytesForCurrentThread();
            bool identified = ImageSniffer.TryIdentify(bytes, out ImageInfo? info);
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

            Assert.IsTrue(identified, name);
            Assert.IsNotNull(info, name);
            Assert.IsTrue(allocated <= 160, name + " allocated " + allocated);
        }
    }

    [TestMethod]
    [Requirement("FR-IMG-176")]
    public void SpanPath_AllocatesNothingWhenTheAnswerIsNo()
    {
        byte[][] rejects =
        [
            [],
            new byte[100],
            PngImage(0, 0, 8, 2, 0),
            JpegImage(JpegFrame(0xC0, 8, 0, 0, 3)),
            Mutate(WebPLossyImage(10, 10), 23, 0),
            Encoding.UTF8.GetBytes("<html><svg/></html>"),
            Concat([0x49, 0x49, 0x2A, 0x00], U32(false, 4)),
        ];

        foreach (byte[] bytes in rejects)
        {
            _ = ImageSniffer.TryIdentify(bytes, out _);
            long before = GC.GetAllocatedBytesForCurrentThread();
            bool identified = ImageSniffer.TryIdentify(bytes, out ImageInfo? info);
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

            Assert.IsFalse(identified);
            Assert.IsNull(info);
            Assert.AreEqual(0, allocated);
        }
    }

    [TestMethod]
    [Requirement("FR-IMG-172")]
    public void IconDirectory_WithManyEntries_IsBoundedByTheDataNotByTheCount()
    {
        // 65,535 entries declared, 3 present: the reader stops at the end of the data.
        byte[] ico = IconImage(1, (16, 16, 8), (32, 32, 8), (64, 64, 8));
        BinaryPrimitives.WriteUInt16LittleEndian(ico.AsSpan(4), 65_535);
        for (int i = 0; i < 3; i++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(ico.AsSpan(6 + (16 * i) + 12), 2_000_000);
        }

        ImageInfo? info = SniffHarness.Identify(ico);
        Assert.IsNotNull(info);
        Assert.AreEqual(64, info.PixelWidth);
    }
}
