// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Testing;
using static PowerSharp.Primitives.Tests.ImageFixtures;

namespace PowerSharp.Primitives.Tests;

/// <summary>
/// Header readers of the raster formats (T14.07.02, FR-IMG-171, FR-IMG-172). The fixtures are built field by field in code,
/// so every expected value is the value the fixture was built with; each case also runs through the span, the seekable
/// stream and the non-seekable stream entry points, which must agree.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class RasterSnifferTests
{
    // ---- PNG ----

    [TestMethod]
    [Requirement("FR-IMG-171")]
    public void Png_Header_GivesSizeDepthColorAndFlags()
    {
        ImageInfo info = SniffHarness.Read(PngImage(640, 480, 8, 6, 0));

        Assert.AreEqual(ImageFormat.Png, info.Format);
        Assert.AreEqual(640, info.PixelWidth);
        Assert.AreEqual(480, info.PixelHeight);
        Assert.AreEqual(8, info.BitsPerSample);
        Assert.AreEqual(4, info.SamplesPerPixel);
        Assert.AreEqual(ImageColorType.Rgba, info.ColorType);
        Assert.AreEqual(true, info.HasAlpha);
        Assert.AreEqual(1, info.FrameCount);
        Assert.IsFalse(info.IsAnimated);
        Assert.IsFalse(info.IsInterlacedOrProgressive);
        Assert.IsFalse(info.HasIccProfile);
        Assert.IsFalse(info.IsHdr);
        Assert.AreEqual(ExifOrientation.Unspecified, info.Orientation);
        Assert.IsNull(info.VectorSizePoints);
        Assert.AreEqual(0.0, info.DpiX);
        Assert.AreEqual(0.0, info.DpiY);
    }

    [TestMethod]
    [Requirement("FR-IMG-171")]
    public void Png_ColorTypes_MapToColorTypeAndSamples()
    {
        (byte Type, byte Depth, ImageColorType Color, int Samples)[] cases =
        [
            (0, 8, ImageColorType.Gray, 1),
            (0, 1, ImageColorType.Bilevel, 1),
            (2, 16, ImageColorType.Rgb, 3),
            (3, 4, ImageColorType.Palette, 1),
            (4, 8, ImageColorType.GrayAlpha, 2),
            (6, 16, ImageColorType.Rgba, 4),
        ];

        foreach ((byte type, byte depth, ImageColorType color, int samples) in cases)
        {
            ImageInfo info = SniffHarness.Read(PngImage(3, 2, depth, type, 0));
            Assert.AreEqual(color, info.ColorType, "type " + type);
            Assert.AreEqual(samples, info.SamplesPerPixel, "type " + type);
            Assert.AreEqual(depth, info.BitsPerSample, "type " + type);
        }
    }

    [TestMethod]
    [Requirement("FR-IMG-171")]
    public void Png_PhysChunk_ConvertsPixelsPerMetreToDpi()
    {
        ImageInfo info = SniffHarness.Read(PngImage(10, 10, 8, 2, 0, PngPhys(2835, 5906, 1)));

        Assert.AreEqual(72.009, info.DpiX, 0.001);
        Assert.AreEqual(150.0, info.DpiY, 0.02);
    }

    [TestMethod]
    [Requirement("FR-IMG-171")]
    public void Png_PhysChunk_UnitUnknownOrOutOfRange_IsUnspecified()
    {
        Assert.AreEqual(0.0, SniffHarness.Read(PngImage(10, 10, 8, 2, 0, PngPhys(2835, 2835, 0))).DpiX);

        // Below 1 dpi and above 100,000 dpi are unspecified (spec 14 section 6.1); an unspecified axis takes the other one.
        ImageInfo oneAxis = SniffHarness.Read(PngImage(10, 10, 8, 2, 0, PngPhys(2835, 0, 1)));
        Assert.AreEqual(72.009, oneAxis.DpiX, 0.001);
        Assert.AreEqual(72.009, oneAxis.DpiY, 0.001);
        ImageInfo huge = SniffHarness.Read(PngImage(10, 10, 8, 2, 0, PngPhys(4_000_000, 4_000_000, 1)));
        Assert.AreEqual(0.0, huge.DpiX);
        Assert.AreEqual(0.0, huge.DpiY);
    }

    [TestMethod]
    [Requirement("FR-IMG-171")]
    public void Png_AnimationControl_GivesFrameCountAndCapsIt()
    {
        byte[] apng = PngImage(16, 16, 8, 6, 0, PngActl(7));

        ImageInfo info = SniffHarness.Read(apng);
        Assert.AreEqual(7, info.FrameCount);
        Assert.IsTrue(info.IsAnimated);

        // A single-frame APNG is not an animation; a huge claim is capped at MaxFrames.
        Assert.IsFalse(SniffHarness.Read(PngImage(16, 16, 8, 6, 0, PngActl(1))).IsAnimated);
        Assert.AreEqual(1000, SniffHarness.Read(PngImage(16, 16, 8, 6, 0, PngActl(4_000_000_000))).FrameCount);
        Assert.AreEqual(3, SniffHarness.Read(apng, new SniffOptions { MaxFrames = 3 }).FrameCount);
    }

    [TestMethod]
    [Requirement("FR-IMG-171")]
    public void Png_Cicp_FlagsPqAndHlgAsHdr()
    {
        Assert.IsTrue(SniffHarness.Read(PngImage(4, 4, 16, 2, 0, PngCicp(16))).IsHdr);
        Assert.IsTrue(SniffHarness.Read(PngImage(4, 4, 16, 2, 0, PngCicp(18))).IsHdr);
        Assert.IsFalse(SniffHarness.Read(PngImage(4, 4, 8, 2, 0, PngCicp(13))).IsHdr);
    }

    [TestMethod]
    [Requirement("FR-IMG-171")]
    public void Png_ProfileChunk_SetsIccPresence()
    {
        Assert.IsTrue(SniffHarness.Read(PngImage(4, 4, 8, 2, 0, PngChunk("iCCP", [(byte)'a', 0, 0, 1, 2, 3]))).HasIccProfile);
    }

    [TestMethod]
    [Requirement("FR-IMG-171")]
    public void Png_Interlace_IsReported()
    {
        Assert.IsTrue(SniffHarness.Read(PngImage(4, 4, 8, 2, 1)).IsInterlacedOrProgressive);
    }

    [TestMethod]
    [Requirement("FR-IMG-171")]
    public void Png_Alpha_IsKnownWhenTheHeaderStatesIt()
    {
        // Colour types without an alpha channel: false once the image data starts, true with tRNS, unknown when cut before the data.
        Assert.AreEqual(false, SniffHarness.Read(PngImage(4, 4, 8, 2, 0)).HasAlpha);
        Assert.AreEqual(true, SniffHarness.Read(PngImage(4, 4, 8, 2, 0, PngChunk("tRNS", 0, 1, 0, 2, 0, 3))).HasAlpha);
        Assert.AreEqual(true, SniffHarness.Read(PngImage(4, 4, 8, 3, 0, PngChunk("tRNS", 255, 128))).HasAlpha);
        Assert.IsNull(SniffHarness.Read(PngHeaderOnly(4, 4, 8, 2)).HasAlpha);
    }

    [TestMethod]
    [Requirement("FR-IMG-171")]
    public void Png_ExifChunk_GivesOrientation()
    {
        byte[] exif = Tiff(false, false, 1, TagShort(false, 0x0112, 6));

        Assert.AreEqual(ExifOrientation.Rotate90, SniffHarness.Read(PngImage(4, 4, 8, 2, 0, PngChunk("eXIf", exif))).Orientation);
    }

    [TestMethod]
    [Requirement("FR-IMG-176")]
    public void Png_MalformedHeader_ReturnsFalse()
    {
        byte[] valid = PngImage(10, 10, 8, 2, 0);
        Assert.IsNull(SniffHarness.Identify(Mutate(valid, 11, 12)), "IHDR length");
        Assert.IsNull(SniffHarness.Identify(Mutate(valid, 12, (byte)'X')), "IHDR type");
        Assert.IsNull(SniffHarness.Identify(PngImage(0, 10, 8, 2, 0)), "zero width");
        Assert.IsNull(SniffHarness.Identify(PngImage(10, 0, 8, 2, 0)), "zero height");
        Assert.IsNull(SniffHarness.Identify(PngImage(0x80000000, 10, 8, 2, 0)), "width above 2^31 - 1");
        Assert.IsNull(SniffHarness.Identify(PngImage(10, 10, 5, 2, 0)), "bit depth 5");
        Assert.IsNull(SniffHarness.Identify(PngImage(10, 10, 4, 2, 0)), "4-bit RGB");
        Assert.IsNull(SniffHarness.Identify(PngImage(10, 10, 8, 5, 0)), "colour type 5");
        Assert.IsNull(SniffHarness.Identify(PngImage(10, 10, 8, 2, 2)), "interlace method 2");
        Assert.IsNull(SniffHarness.Identify(Mutate(valid, 26, 1)), "compression method 1");
    }

    [TestMethod]
    [Requirement("FR-IMG-172")]
    public void Png_ChunkWithHugeLength_StopsTheWalkAndKeepsTheSize()
    {
        byte[] bytes = Concat(PngHeaderOnly(9, 7, 8, 2), U32(true, 0xFFFFFFF0), Ascii("zTXt"));

        ImageInfo info = SniffHarness.Read(bytes);
        Assert.AreEqual(9, info.PixelWidth);
        Assert.AreEqual(7, info.PixelHeight);
    }

    // ---- JPEG ----

    [TestMethod]
    [Requirement("FR-IMG-171")]
    public void Jpeg_Frame_GivesSizePrecisionAndComponents()
    {
        ImageInfo info = SniffHarness.Read(JpegImage(JpegFrame(0xC0, 8, 1920, 1080, 3)));

        Assert.AreEqual(ImageFormat.Jpeg, info.Format);
        Assert.AreEqual(1920, info.PixelWidth);
        Assert.AreEqual(1080, info.PixelHeight);
        Assert.AreEqual(8, info.BitsPerSample);
        Assert.AreEqual(3, info.SamplesPerPixel);
        Assert.AreEqual(ImageColorType.YCbCr, info.ColorType);
        Assert.AreEqual(false, info.HasAlpha);
        Assert.IsFalse(info.IsInterlacedOrProgressive);
        Assert.AreEqual(1, info.FrameCount);
    }

    [TestMethod]
    [Requirement("FR-IMG-171")]
    public void Jpeg_ProgressiveFrames_AreFlagged()
    {
        foreach (byte marker in new byte[] { 0xC2, 0xC6, 0xCA, 0xCE })
        {
            Assert.IsTrue(SniffHarness.Read(JpegImage(JpegFrame(marker, 8, 10, 10, 3))).IsInterlacedOrProgressive, "SOF " + marker);
        }

        foreach (byte marker in new byte[] { 0xC0, 0xC1, 0xC3, 0xC5, 0xC9 })
        {
            Assert.IsFalse(SniffHarness.Read(JpegImage(JpegFrame(marker, 8, 10, 10, 3))).IsInterlacedOrProgressive, "SOF " + marker);
        }
    }

    [TestMethod]
    [Requirement("FR-IMG-171")]
    public void Jpeg_ComponentsAndAdobeTransform_DecideTheColorType()
    {
        Assert.AreEqual(ImageColorType.Gray, SniffHarness.Read(JpegImage(JpegFrame(0xC0, 8, 4, 4, 1))).ColorType);
        Assert.AreEqual(ImageColorType.Cmyk, SniffHarness.Read(JpegImage(JpegFrame(0xC0, 8, 4, 4, 4))).ColorType);
        Assert.AreEqual(ImageColorType.Cmyk, SniffHarness.Read(JpegImage(JpegAdobe(0), JpegFrame(0xC0, 8, 4, 4, 4))).ColorType);
        Assert.AreEqual(ImageColorType.Ycck, SniffHarness.Read(JpegImage(JpegAdobe(2), JpegFrame(0xC0, 8, 4, 4, 4))).ColorType);
        Assert.AreEqual(ImageColorType.Rgb, SniffHarness.Read(JpegImage(JpegAdobe(0), JpegFrame(0xC0, 8, 4, 4, 3))).ColorType);
        Assert.AreEqual(ImageColorType.YCbCr, SniffHarness.Read(JpegImage(JpegAdobe(1), JpegFrame(0xC0, 8, 4, 4, 3))).ColorType);
        Assert.AreEqual(ImageColorType.Rgb, SniffHarness.Read(JpegImage(JpegFrameWithIds(0xC0, 4, 4, (byte)'R', (byte)'G', (byte)'B'))).ColorType);
        Assert.AreEqual(ImageColorType.Unknown, SniffHarness.Read(JpegImage(JpegFrame(0xC0, 8, 4, 4, 2))).ColorType);
    }

    [TestMethod]
    [Requirement("FR-IMG-171")]
    public void Jpeg_JfifDensity_ConvertsUnitsToDpi()
    {
        ImageInfo inches = SniffHarness.Read(JpegImage(JpegJfif(1, 300, 200), JpegFrame(0xC0, 8, 4, 4, 3)));
        Assert.AreEqual(300.0, inches.DpiX);
        Assert.AreEqual(200.0, inches.DpiY);

        ImageInfo centimetres = SniffHarness.Read(JpegImage(JpegJfif(2, 118, 118), JpegFrame(0xC0, 8, 4, 4, 3)));
        Assert.AreEqual(299.72, centimetres.DpiX, 0.01);

        // Units 0 only states an aspect ratio.
        Assert.AreEqual(0.0, SniffHarness.Read(JpegImage(JpegJfif(0, 1, 1), JpegFrame(0xC0, 8, 4, 4, 3))).DpiX);
    }

    [TestMethod]
    [Requirement("FR-IMG-171")]
    public void Jpeg_ExifSegment_GivesOrientationAndFallbackResolution()
    {
        byte[] exif = JpegExif(false, TagShort(false, 0x0112, 8), TagRational(false, 0x011A, 240, 1), TagRational(false, 0x011B, 240, 1), TagShort(false, 0x0128, 2));

        ImageInfo info = SniffHarness.Read(JpegImage(exif, JpegFrame(0xC0, 8, 4, 4, 3)));
        Assert.AreEqual(ExifOrientation.Rotate270, info.Orientation);
        Assert.AreEqual(240.0, info.DpiX);
        Assert.AreEqual(240.0, info.DpiY);
    }

    [TestMethod]
    [Requirement("FR-IMG-171")]
    public void Jpeg_ExifBigEndianAndCentimetres_AreConverted()
    {
        byte[] exif = JpegExif(true, TagShort(true, 0x0112, 3), TagRational(true, 0x011A, 118, 1), TagRational(true, 0x011B, 118, 1), TagShort(true, 0x0128, 3));

        ImageInfo info = SniffHarness.Read(JpegImage(exif, JpegFrame(0xC0, 8, 4, 4, 3)));
        Assert.AreEqual(ExifOrientation.Rotate180, info.Orientation);
        Assert.AreEqual(299.72, info.DpiX, 0.01);

        // A resolution unit of 1 means no unit; an orientation outside 1 to 8 is unspecified.
        byte[] none = JpegExif(false, TagShort(false, 0x0112, 9), TagRational(false, 0x011A, 72, 1), TagShort(false, 0x0128, 1));
        ImageInfo unit = SniffHarness.Read(JpegImage(none, JpegFrame(0xC0, 8, 4, 4, 3)));
        Assert.AreEqual(ExifOrientation.Unspecified, unit.Orientation);
        Assert.AreEqual(0.0, unit.DpiX);
    }

    [TestMethod]
    [Requirement("FR-IMG-171")]
    public void Jpeg_JfifDensity_BeatsExifInEitherOrder()
    {
        byte[] exif = JpegExif(false, TagRational(false, 0x011A, 72, 1), TagRational(false, 0x011B, 72, 1));

        Assert.AreEqual(300.0, SniffHarness.Read(JpegImage(JpegJfif(1, 300, 300), exif, JpegFrame(0xC0, 8, 4, 4, 3))).DpiX);
        Assert.AreEqual(300.0, SniffHarness.Read(JpegImage(exif, JpegJfif(1, 300, 300), JpegFrame(0xC0, 8, 4, 4, 3))).DpiX);
    }

    [TestMethod]
    [Requirement("FR-IMG-171")]
    public void Jpeg_IccSegment_SetsProfilePresence()
    {
        Assert.IsTrue(SniffHarness.Read(JpegImage(JpegIcc(), JpegFrame(0xC0, 8, 4, 4, 3))).HasIccProfile);
        Assert.IsFalse(SniffHarness.Read(JpegImage(JpegFrame(0xC0, 8, 4, 4, 3))).HasIccProfile);
    }

    [TestMethod]
    [Requirement("FR-IMG-172")]
    public void Jpeg_LargeSegments_AreSkippedBySeekingNotRead()
    {
        // 20 segments of 60,000 bytes in front of the frame header and 20 behind it.
        List<byte[]> segments = [JpegJfif(1, 96, 96)];
        for (int i = 0; i < 20; i++)
        {
            segments.Add(JpegPadding(60_000));
        }

        segments.Add(JpegFrame(0xC0, 8, 321, 123, 3));
        for (int i = 0; i < 20; i++)
        {
            segments.Add(JpegPadding(60_000));
        }

        byte[] jpeg = JpegImage([.. segments]);

        ImageInfo info = SniffHarness.Read(jpeg);
        Assert.AreEqual(321, info.PixelWidth);
        Assert.AreEqual(123, info.PixelHeight);

        using ReadCountingStream seekable = new(jpeg, seekable: true);
        Assert.IsTrue(ImageSniffer.TryIdentify(seekable, out _));
        Assert.IsTrue(seekable.BytesRead < 64 * 1024, "read " + seekable.BytesRead + " of " + jpeg.Length);

        // A stream that cannot seek has to read the segments in front of the frame header, but not the ones behind it.
        using ReadCountingStream forward = new(jpeg, seekable: false);
        Assert.IsTrue(ImageSniffer.TryIdentify(forward, out _));
        Assert.IsTrue(forward.BytesRead >= 20 * 60_000 && forward.BytesRead < (20 * 60_000) + 10_000, "read " + forward.BytesRead + " of " + jpeg.Length);
    }

    [TestMethod]
    [Requirement("FR-IMG-172")]
    public void Jpeg_FrameBeyondTheScanBound_IsNotFound()
    {
        List<byte[]> segments = [];
        for (int i = 0; i < 4; i++)
        {
            segments.Add(JpegPadding(60_000));
        }

        segments.Add(JpegFrame(0xC0, 8, 8, 8, 3));
        byte[] jpeg = JpegImage([.. segments]);

        Assert.IsNotNull(SniffHarness.Identify(jpeg));
        Assert.IsNull(SniffHarness.Identify(jpeg, new SniffOptions { MaxScanBytes = 128 * 1024 }));
    }

    [TestMethod]
    [Requirement("FR-IMG-176")]
    public void Jpeg_MalformedStructure_ReturnsFalse()
    {
        Assert.IsNull(SniffHarness.Identify(JpegImage(JpegSegment(0xDA, [1, 2, 3]))), "scan before frame");
        Assert.IsNull(SniffHarness.Identify(JpegImage()), "end of image only");
        Assert.IsNull(SniffHarness.Identify(JpegImage(JpegFrame(0xC0, 8, 0, 10, 3))), "zero width");
        Assert.IsNull(SniffHarness.Identify(JpegImage(JpegFrame(0xC0, 8, 10, 0, 3))), "zero height");
        Assert.IsNull(SniffHarness.Identify(JpegImage(JpegFrame(0xC0, 8, 10, 10, 0))), "no components");
        Assert.IsNull(SniffHarness.Identify([0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x01]), "segment length 1");
        Assert.IsNull(SniffHarness.Identify([0xFF, 0xD8, 0xFF, 0xC0, 0x00, 0x04, 0x08, 0x00]), "frame shorter than its fields");
        Assert.IsNull(SniffHarness.Identify(Concat([0xFF, 0xD8], Filled(5000, 0xFF))), "endless fill bytes");
        Assert.IsNull(SniffHarness.Identify(Concat([0xFF, 0xD8], JpegSegment(0xE0, new byte[4]), new byte[5000])), "garbage between markers");
    }

    // ---- GIF ----

    [TestMethod]
    [Requirement("FR-IMG-171")]
    public void Gif_LogicalScreenAndFrames_AreRead()
    {
        ImageInfo info = SniffHarness.Read(GifImage(320, 200, 3));

        Assert.AreEqual(ImageFormat.Gif, info.Format);
        Assert.AreEqual(320, info.PixelWidth);
        Assert.AreEqual(200, info.PixelHeight);
        Assert.AreEqual(3, info.FrameCount);
        Assert.IsTrue(info.IsAnimated);
        Assert.AreEqual(ImageColorType.Palette, info.ColorType);
        Assert.AreEqual(8, info.BitsPerSample);
        Assert.AreEqual(1, info.SamplesPerPixel);
        Assert.AreEqual(0.0, info.DpiX);
        Assert.AreEqual(false, info.HasAlpha);
    }

    [TestMethod]
    [Requirement("FR-IMG-171")]
    public void Gif_SingleFrame_IsNotAnimated()
    {
        ImageInfo info = SniffHarness.Read(GifImage(8, 8, 1, localTable: true));

        Assert.AreEqual(1, info.FrameCount);
        Assert.IsFalse(info.IsAnimated);
    }

    [TestMethod]
    [Requirement("FR-IMG-172")]
    public void Gif_FrameCount_StopsAtMaxFrames()
    {
        byte[] gif = GifImage(8, 8, 50);

        Assert.AreEqual(50, SniffHarness.Read(gif).FrameCount);
        ImageInfo capped = SniffHarness.Read(gif, new SniffOptions { MaxFrames = 10 });
        Assert.AreEqual(10, capped.FrameCount);
        Assert.IsTrue(capped.IsAnimated);
    }

    [TestMethod]
    [Requirement("FR-IMG-171")]
    public void Gif_TransparencyAndInterlace_AreReported()
    {
        ImageInfo info = SniffHarness.Read(GifImage(8, 8, 2, transparent: true, interlaced: true));

        Assert.AreEqual(true, info.HasAlpha);
        Assert.IsTrue(info.IsInterlacedOrProgressive);

        // Without the trailer the scan cannot tell that no later frame is transparent.
        Assert.IsNull(SniffHarness.Read(GifImage(8, 8, 1, trailer: false)).HasAlpha);
    }

    [TestMethod]
    [Requirement("FR-IMG-171")]
    public void Gif_EmptyLogicalScreen_FallsBackToTheFirstFrame()
    {
        // The generated frame is 1 x 1; with no frame either, there is no size.
        ImageInfo info = SniffHarness.Read(GifImage(0, 0, 1));
        Assert.AreEqual(1, info.PixelWidth);
        Assert.AreEqual(1, info.PixelHeight);
        Assert.IsNull(SniffHarness.Identify(GifImage(0, 0, 0)));
    }

    [TestMethod]
    [Requirement("FR-IMG-176")]
    public void Gif_TruncatedHeader_ReturnsFalseAndTruncatedBlocksKeepTheSize()
    {
        byte[] gif = GifImage(40, 30, 2);

        Assert.IsNull(SniffHarness.Identify(gif[..12]));
        ImageInfo cut = SniffHarness.Read(gif[..20]);
        Assert.AreEqual(40, cut.PixelWidth);
        Assert.AreEqual(1, cut.FrameCount);
    }

    // ---- BMP ----

    [TestMethod]
    [Requirement("FR-IMG-171")]
    public void Bmp_InfoHeader_GivesSizeDepthAndResolution()
    {
        ImageInfo info = SniffHarness.Read(BmpImage(40, 640, 480, 24, 0, 3780, 3780));

        Assert.AreEqual(ImageFormat.Bmp, info.Format);
        Assert.AreEqual(640, info.PixelWidth);
        Assert.AreEqual(480, info.PixelHeight);
        Assert.AreEqual(ImageColorType.Rgb, info.ColorType);
        Assert.AreEqual(8, info.BitsPerSample);
        Assert.AreEqual(3, info.SamplesPerPixel);
        Assert.AreEqual(96.012, info.DpiX, 0.001);
        Assert.AreEqual(false, info.HasAlpha);
    }

    [TestMethod]
    [Requirement("FR-IMG-171")]
    public void Bmp_CoreAndOs2Headers_AreRead()
    {
        ImageInfo core = SniffHarness.Read(BmpImage(12, 100, 50, 8));
        Assert.AreEqual(100, core.PixelWidth);
        Assert.AreEqual(50, core.PixelHeight);
        Assert.AreEqual(ImageColorType.Palette, core.ColorType);
        Assert.AreEqual(8, core.BitsPerSample);

        ImageInfo os2 = SniffHarness.Read(BmpImage(16, 70_000, 60, 4));
        Assert.AreEqual(70_000, os2.PixelWidth);
        Assert.AreEqual(4, os2.BitsPerSample);
    }

    [TestMethod]
    [Requirement("FR-IMG-171")]
    public void Bmp_TopDownRows_GiveAPositiveHeight()
    {
        Assert.AreEqual(480, SniffHarness.Read(BmpImage(40, 640, -480, 24)).PixelHeight);
    }

    [TestMethod]
    [Requirement("FR-IMG-171")]
    public void Bmp_Alpha_FollowsTheMaskAndTheHeader()
    {
        ImageInfo mask = SniffHarness.Read(BmpImage(124, 8, 8, 32, 3, 0, 0, 0xFF000000));
        Assert.AreEqual(true, mask.HasAlpha);
        Assert.AreEqual(ImageColorType.Rgba, mask.ColorType);
        Assert.AreEqual(4, mask.SamplesPerPixel);

        Assert.AreEqual(true, SniffHarness.Read(BmpImage(40, 8, 8, 32, 6, 0, 0, 0xFF000000)).HasAlpha);
        Assert.AreEqual(false, SniffHarness.Read(BmpImage(124, 8, 8, 32, 3, 0, 0, 0)).HasAlpha);
        Assert.AreEqual(false, SniffHarness.Read(BmpImage(40, 8, 8, 32, 3)).HasAlpha);

        // Plain 32-bit RGB leaves the fourth byte unstated.
        ImageInfo plain = SniffHarness.Read(BmpImage(40, 8, 8, 32));
        Assert.IsNull(plain.HasAlpha);
        Assert.AreEqual(ImageColorType.Rgb, plain.ColorType);
    }

    [TestMethod]
    [Requirement("FR-IMG-171")]
    public void Bmp_EmbeddedJpegOrPng_HasNoColorModel()
    {
        ImageInfo info = SniffHarness.Read(BmpImage(40, 32, 32, 0, 5));

        Assert.AreEqual(32, info.PixelWidth);
        Assert.AreEqual(ImageColorType.Unknown, info.ColorType);
    }

    [TestMethod]
    [Requirement("FR-IMG-176")]
    public void Bmp_InvalidFields_ReturnFalse()
    {
        Assert.IsNull(SniffHarness.Identify(BmpImage(40, 8, 8, 24, planes: 2)), "planes 2");
        Assert.IsNull(SniffHarness.Identify(BmpImage(40, 8, 8, 7)), "7 bits per pixel");
        Assert.IsNull(SniffHarness.Identify(BmpImage(40, 8, 8, 0)), "0 bits per pixel without embedded data");
        Assert.IsNull(SniffHarness.Identify(BmpImage(40, 0, 8, 24)), "zero width");
        Assert.IsNull(SniffHarness.Identify(BmpImage(40, 8, 0, 24)), "zero height");
        Assert.IsNull(SniffHarness.Identify(BmpImage(40, -8, 8, 24)), "negative width");
        Assert.IsNull(SniffHarness.Identify(BmpImage(40, 8, int.MinValue, 24)), "height -2^31");
        Assert.IsNull(SniffHarness.Identify(BmpImage(40, 8, 8, 24)[..30]), "cut inside the header");
    }

    // ---- TIFF ----

    [TestMethod]
    [Requirement("FR-IMG-171")]
    public void Tiff_FirstDirectory_GivesSizeDepthColorAndResolution()
    {
        foreach ((bool bigEndian, bool bigTiff) in new[] { (false, false), (true, false), (false, true), (true, true) })
        {
            byte[] tiff = TiffRgb(bigEndian, bigTiff, 1, 2480, 3508, TagRational(bigEndian, 282, 300, 1), TagRational(bigEndian, 283, 300, 1), TagShort(bigEndian, 296, 2));

            ImageInfo info = SniffHarness.Read(tiff);
            string label = (bigEndian ? "MM" : "II") + (bigTiff ? " big" : " classic");
            Assert.AreEqual(ImageFormat.Tiff, info.Format, label);
            Assert.AreEqual(2480, info.PixelWidth, label);
            Assert.AreEqual(3508, info.PixelHeight, label);
            Assert.AreEqual(8, info.BitsPerSample, label);
            Assert.AreEqual(3, info.SamplesPerPixel, label);
            Assert.AreEqual(ImageColorType.Rgb, info.ColorType, label);
            Assert.AreEqual(300.0, info.DpiX, label);
            Assert.AreEqual(300.0, info.DpiY, label);
            Assert.AreEqual(1, info.FrameCount, label);
            Assert.AreEqual(false, info.HasAlpha, label);
        }
    }

    [TestMethod]
    [Requirement("FR-IMG-171")]
    public void Tiff_ResolutionUnit_ControlsTheConversion()
    {
        ImageInfo centimetres = SniffHarness.Read(TiffRgb(false, false, 1, 10, 10, TagRational(false, 282, 118, 1), TagRational(false, 283, 118, 1), TagShort(false, 296, 3)));
        Assert.AreEqual(299.72, centimetres.DpiX, 0.01);

        ImageInfo noUnit = SniffHarness.Read(TiffRgb(false, false, 1, 10, 10, TagRational(false, 282, 118, 1), TagShort(false, 296, 1)));
        Assert.AreEqual(0.0, noUnit.DpiX);

        // The unit defaults to inches.
        Assert.AreEqual(72.0, SniffHarness.Read(TiffRgb(false, false, 1, 10, 10, TagRational(false, 282, 72, 1), TagRational(false, 283, 36, 1))).DpiX);
        Assert.AreEqual(0.0, SniffHarness.Read(TiffRgb(false, false, 1, 10, 10, TagRational(false, 282, 72, 0))).DpiX);
    }

    [TestMethod]
    [Requirement("FR-IMG-171")]
    public void Tiff_PhotometricInterpretations_MapToColorTypes()
    {
        (ushort Photometric, ushort Bits, ushort Samples, ImageColorType Color)[] cases =
        [
            (0, 8, 1, ImageColorType.Gray),
            (1, 1, 1, ImageColorType.Bilevel),
            (3, 8, 1, ImageColorType.Palette),
            (5, 8, 4, ImageColorType.Cmyk),
            (6, 8, 3, ImageColorType.YCbCr),
            (8, 8, 3, ImageColorType.Lab),
            (32803, 8, 1, ImageColorType.Unknown),
        ];

        foreach ((ushort photometric, ushort bits, ushort samples, ImageColorType color) in cases)
        {
            byte[] tiff = Tiff(false, false, 1, TagLong(false, 256, 5), TagLong(false, 257, 6), TagShort(false, 258, bits), TagShort(false, 262, photometric), TagShort(false, 277, samples));
            Assert.AreEqual(color, SniffHarness.Read(tiff).ColorType, "photometric " + photometric);
        }
    }

    [TestMethod]
    [Requirement("FR-IMG-171")]
    public void Tiff_ExtraSamples_DecideAlpha()
    {
        byte[] Build(ushort extra)
        {
            return Tiff(false, false, 1, TagLong(false, 256, 5), TagLong(false, 257, 6), TagShort(false, 258, 8), TagShort(false, 262, 2), TagShort(false, 277, 4), TagShort(false, 338, extra));
        }

        ImageInfo associated = SniffHarness.Read(Build(1));
        Assert.AreEqual(true, associated.HasAlpha);
        Assert.AreEqual(ImageColorType.Rgba, associated.ColorType);
        Assert.AreEqual(4, associated.SamplesPerPixel);
        Assert.AreEqual(true, SniffHarness.Read(Build(2)).HasAlpha);
        Assert.IsNull(SniffHarness.Read(Build(0)).HasAlpha);
    }

    [TestMethod]
    [Requirement("FR-IMG-171")]
    public void Tiff_OrientationAndProfileTags_AreRead()
    {
        byte[] tiff = TiffRgb(true, false, 1, 10, 10, TagShort(true, 274, 6), TagBytes(34675, new byte[40]));

        ImageInfo info = SniffHarness.Read(tiff);
        Assert.AreEqual(ExifOrientation.Rotate90, info.Orientation);
        Assert.IsTrue(info.HasIccProfile);
    }

    [TestMethod]
    [Requirement("FR-IMG-172")]
    public void Tiff_Pages_AreCountedAlongTheChainAndCapped()
    {
        byte[] tiff = TiffRgb(false, false, 5, 10, 10);

        Assert.AreEqual(5, SniffHarness.Read(tiff).FrameCount);
        Assert.AreEqual(3, SniffHarness.Read(tiff, new SniffOptions { MaxTiffPages = 3 }).FrameCount);
        Assert.AreEqual(5, SniffHarness.Read(TiffRgb(true, true, 5, 10, 10)).FrameCount);
        Assert.IsFalse(SniffHarness.Read(tiff).IsAnimated);
    }

    [TestMethod]
    [Requirement("FR-IMG-172")]
    public void Tiff_DirectoryChainThatLoopsBack_EndsTheCount()
    {
        // The second directory names the first as its successor.
        byte[] tiff = TiffRgb(false, false, 2, 10, 10);
        int entries = BinaryPrimitives.ReadUInt16LittleEndian(tiff.AsSpan(8));
        int directorySize = 2 + (entries * 12) + 4;
        BinaryPrimitives.WriteUInt32LittleEndian(tiff.AsSpan(8 + directorySize + directorySize - 4), 8);

        Assert.AreEqual(2, SniffHarness.Read(tiff).FrameCount);
    }

    [TestMethod]
    [Requirement("FR-IMG-172")]
    public void Tiff_DirectoryAfterTheImageData_IsFoundBySeeking()
    {
        // Typical of writers that put the strips first: the directory sits far behind the 64 KiB window.
        byte[] small = Tiff(false, false, 1, TagLong(false, 256, 77), TagLong(false, 257, 55), TagShort(false, 258, 8), TagShort(false, 262, 1), TagShort(false, 277, 1));
        byte[] far = new byte[200_000 + small.Length];
        Array.Copy(small, 0, far, 0, 8);
        BinaryPrimitives.WriteUInt32LittleEndian(far.AsSpan(4), 200_000);
        Array.Copy(small, 8, far, 200_000, small.Length - 8);

        ImageInfo info = SniffHarness.Read(far, streamMayDiffer: true);
        Assert.AreEqual(77, info.PixelWidth);
        Assert.AreEqual(55, info.PixelHeight);
        Assert.AreEqual(info, SniffHarness.Stream(far, seekable: true));

        using ReadCountingStream seekable = new(far, seekable: true);
        Assert.IsTrue(ImageSniffer.TryIdentify(seekable, out _));
        Assert.IsTrue(seekable.BytesRead < 64 * 1024, "read " + seekable.BytesRead);

        // Without seeking, the directory is out of reach of the 64 KiB read budget.
        Assert.IsNull(SniffHarness.Stream(far, seekable: false));
    }

    [TestMethod]
    [Requirement("FR-IMG-176")]
    public void Tiff_MalformedDirectories_ReturnFalse()
    {
        Assert.IsNull(SniffHarness.Identify(Tiff(false, false, 1, TagLong(false, 257, 10))), "no width");
        Assert.IsNull(SniffHarness.Identify(Tiff(false, false, 1, TagLong(false, 256, 10))), "no height");
        Assert.IsNull(SniffHarness.Identify(Tiff(false, false, 1, TagLong(false, 256, 0), TagLong(false, 257, 10))), "zero width");
        Assert.IsNull(SniffHarness.Identify(Tiff(false, false, 1)), "no entries");
        Assert.IsNull(SniffHarness.Identify(Concat([0x49, 0x49, 0x2A, 0x00], U32(false, 0))), "no directory");
        Assert.IsNull(SniffHarness.Identify(Concat([0x49, 0x49, 0x2A, 0x00], U32(false, 4))), "directory inside the header");
        Assert.IsNull(SniffHarness.Identify(Concat([0x49, 0x49, 0x2A, 0x00], U32(false, 0xFFFFFFF0))), "directory beyond the data");
        Assert.IsNull(SniffHarness.Identify(Concat([0x49, 0x49, 0x2B, 0x00], U16(false, 4), U16(false, 0), U64(false, 16))), "BigTIFF offset size 4");
        Assert.IsNull(SniffHarness.Identify(Concat([0x49, 0x49, 0x2B, 0x00], U16(false, 8), U16(false, 1), U64(false, 16))), "BigTIFF reserved word");
        Assert.IsNull(SniffHarness.Identify(TiffRgb(false, false, 1, 10, 10), new SniffOptions { MaxIfdEntries = 3 }), "more entries than allowed");
        Assert.IsNull(SniffHarness.Identify(Concat([0x49, 0x49, 0x2B, 0x00], U16(false, 8), U16(false, 0), U64(false, ulong.MaxValue))), "BigTIFF offset beyond long");
    }

    // ---- ICO and CUR ----

    [TestMethod]
    [Requirement("FR-IMG-171")]
    public void Icon_LargestEntry_GivesTheSize()
    {
        ImageInfo info = SniffHarness.Read(IconImage(1, (16, 16, 8), (48, 48, 32), (32, 32, 24)));

        Assert.AreEqual(ImageFormat.Icon, info.Format);
        Assert.AreEqual(48, info.PixelWidth);
        Assert.AreEqual(48, info.PixelHeight);
        Assert.AreEqual(3, info.FrameCount);
        Assert.AreEqual(ImageColorType.Rgba, info.ColorType);
        Assert.AreEqual(true, info.HasAlpha);
        Assert.AreEqual(4, info.SamplesPerPixel);
        Assert.IsFalse(info.IsAnimated);
    }

    [TestMethod]
    [Requirement("FR-IMG-171")]
    public void Icon_ZeroSizeByte_Means256AndTiesGoToTheDeeperEntry()
    {
        ImageInfo big = SniffHarness.Read(IconImage(1, (32, 32, 32), (256, 256, 32)));
        Assert.AreEqual(256, big.PixelWidth);
        Assert.AreEqual(256, big.PixelHeight);

        ImageInfo tie = SniffHarness.Read(IconImage(1, (32, 32, 8), (32, 32, 32), (32, 32, 4)));
        Assert.AreEqual(ImageColorType.Rgba, tie.ColorType);

        ImageInfo wide = SniffHarness.Read(IconImage(1, (64, 32, 8), (40, 40, 8)));
        Assert.AreEqual(64, wide.PixelWidth);
        Assert.AreEqual(32, wide.PixelHeight);
    }

    [TestMethod]
    [Requirement("FR-IMG-171")]
    public void Cursor_Entries_GiveSizeWithoutColor()
    {
        ImageInfo info = SniffHarness.Read(IconImage(2, (32, 32, 0), (16, 16, 0)));

        Assert.AreEqual(ImageFormat.Cursor, info.Format);
        Assert.AreEqual(32, info.PixelWidth);
        Assert.AreEqual(ImageColorType.Unknown, info.ColorType);
        Assert.AreEqual(2, info.FrameCount);
    }

    [TestMethod]
    [Requirement("FR-IMG-172")]
    public void Icon_FrameCount_IsCapped()
    {
        var entries = new (int, int, int)[50];
        Array.Fill(entries, (16, 16, 8));

        Assert.AreEqual(10, SniffHarness.Read(IconImage(1, entries), new SniffOptions { MaxFrames = 10 }).FrameCount);
    }

    // ---- WebP ----

    [TestMethod]
    [Requirement("FR-IMG-171")]
    public void WebP_LossyAndLossless_GiveSizeAndAlpha()
    {
        ImageInfo lossy = SniffHarness.Read(WebPLossyImage(123, 45));
        Assert.AreEqual(ImageFormat.WebP, lossy.Format);
        Assert.AreEqual(123, lossy.PixelWidth);
        Assert.AreEqual(45, lossy.PixelHeight);
        Assert.AreEqual(false, lossy.HasAlpha);
        Assert.AreEqual(ImageColorType.Rgb, lossy.ColorType);

        ImageInfo lossless = SniffHarness.Read(WebPLosslessImage(16_384, 1, alpha: true));
        Assert.AreEqual(16_384, lossless.PixelWidth);
        Assert.AreEqual(1, lossless.PixelHeight);
        Assert.AreEqual(true, lossless.HasAlpha);
        Assert.AreEqual(ImageColorType.Rgba, lossless.ColorType);
        Assert.AreEqual(false, SniffHarness.Read(WebPLosslessImage(5, 5, alpha: false)).HasAlpha);
    }

    [TestMethod]
    [Requirement("FR-IMG-171")]
    public void WebP_ExtendedHeader_GivesCanvasSizeAndFlags()
    {
        ImageInfo info = SniffHarness.Read(WebPExtendedImage(1000, 2000, flags: 0x10 | 0x20));

        Assert.AreEqual(1000, info.PixelWidth);
        Assert.AreEqual(2000, info.PixelHeight);
        Assert.AreEqual(true, info.HasAlpha);
        Assert.IsTrue(info.HasIccProfile);
        Assert.IsFalse(info.IsAnimated);
        Assert.AreEqual(1, info.FrameCount);
        Assert.AreEqual(false, SniffHarness.Read(WebPExtendedImage(10, 10, flags: 0)).HasAlpha);
    }

    [TestMethod]
    [Requirement("FR-IMG-171")]
    public void WebP_Animation_CountsFramesUpToTheCap()
    {
        byte[] webp = WebPExtendedImage(64, 64, flags: 0x02, animationFrames: 6);

        ImageInfo info = SniffHarness.Read(webp);
        Assert.IsTrue(info.IsAnimated);
        Assert.AreEqual(6, info.FrameCount);
        Assert.AreEqual(4, SniffHarness.Read(webp, new SniffOptions { MaxFrames = 4 }).FrameCount);

        // An animation flag with no frame chunk in reach leaves the count unstated.
        ImageInfo none = SniffHarness.Read(WebPExtendedImage(64, 64, flags: 0x02));
        Assert.IsTrue(none.IsAnimated);
        Assert.AreEqual(0, none.FrameCount);
    }

    [TestMethod]
    [Requirement("FR-IMG-171")]
    public void WebP_ExifChunk_GivesOrientationAndResolutionWithOrWithoutThePrefix()
    {
        byte[] tiff = Tiff(false, false, 1, TagShort(false, 0x0112, 8), TagRational(false, 0x011A, 150, 1), TagRational(false, 0x011B, 150, 1));

        foreach (byte[] exif in new[] { tiff, Concat(Ascii("Exif\0\0"), tiff) })
        {
            ImageInfo info = SniffHarness.Read(WebPExtendedImage(10, 10, flags: 0x08, exif: exif));
            Assert.AreEqual(ExifOrientation.Rotate270, info.Orientation);
            Assert.AreEqual(150.0, info.DpiX);
        }
    }

    [TestMethod]
    [Requirement("FR-IMG-171")]
    public void WebP_AlphaChunk_MarksAlpha()
    {
        Assert.AreEqual(true, SniffHarness.Read(WebPExtendedImage(10, 10, flags: 0, alphaChunk: true)).HasAlpha);
    }

    [TestMethod]
    [Requirement("FR-IMG-176")]
    public void WebP_MalformedChunks_ReturnFalse()
    {
        Assert.IsNull(SniffHarness.Identify(Mutate(WebPLossyImage(10, 10), 23, 0x00)), "key frame start code");
        Assert.IsNull(SniffHarness.Identify(Mutate(WebPLossyImage(10, 10), 20, 0x11)), "inter frame");
        Assert.IsNull(SniffHarness.Identify(Mutate(WebPLosslessImage(10, 10, false), 20, 0x2E)), "lossless signature");
        Assert.IsNull(SniffHarness.Identify(Mutate(WebPLosslessImage(10, 10, false), 24, 0xE0)), "lossless version");
        Assert.IsNull(SniffHarness.Identify(RiffWebP(RiffChunk("ICCP", new byte[8]))), "unknown first chunk");
        Assert.IsNull(SniffHarness.Identify(WebPLossyImage(0, 10)), "zero width");
        Assert.IsNull(SniffHarness.Identify(WebPLossyImage(10, 10)[..25]), "cut inside the frame header");
    }

    // ---- AVIF and HEIC ----

    [TestMethod]
    [Requirement("FR-IMG-171")]
    public void Avif_PrimaryItemProperties_GiveSizeDepthHdrAndOrientation()
    {
        // Property 1 is the thumbnail's size, 2 to 5 belong to the primary item.
        byte[] avif = IsoImage(
            "avif",
            primaryItem: 1,
            properties: [IsoIspe(160, 120), IsoIspe(4000, 3000), IsoPixi(3, 10), IsoColrNclx(16, 9), IsoIrot(1)],
            associations: [IsoAssociation(2, 1), IsoAssociation(1, 2, 3, 4, 5)]);

        ImageInfo info = SniffHarness.Read(avif);

        Assert.AreEqual(ImageFormat.Avif, info.Format);
        Assert.AreEqual(4000, info.PixelWidth);
        Assert.AreEqual(3000, info.PixelHeight);
        Assert.AreEqual(10, info.BitsPerSample);
        Assert.AreEqual(3, info.SamplesPerPixel);
        Assert.AreEqual(ImageColorType.YCbCr, info.ColorType);
        Assert.IsTrue(info.IsHdr);
        Assert.AreEqual(ExifOrientation.Rotate270, info.Orientation);
        Assert.AreEqual(false, info.HasAlpha);
        Assert.AreEqual(1, info.FrameCount);
        Assert.IsFalse(info.IsAnimated);
    }

    [TestMethod]
    [Requirement("FR-IMG-171")]
    public void Heic_OnlyThePrimaryItemsProperties_AreUsed()
    {
        // The thumbnail is item 2; the primary item (1) points at the smaller declared size.
        byte[] heic = IsoImage(
            "heic",
            primaryItem: 1,
            properties: [IsoIspe(1000, 500), IsoIspe(4000, 3000), IsoColrIcc()],
            associations: [IsoAssociation(1, 1, 3), IsoAssociation(2, 2)]);

        ImageInfo info = SniffHarness.Read(heic);

        Assert.AreEqual(ImageFormat.Heic, info.Format);
        Assert.AreEqual(1000, info.PixelWidth);
        Assert.AreEqual(500, info.PixelHeight);
        Assert.IsTrue(info.HasIccProfile);
        Assert.IsFalse(info.IsHdr);
    }

    [TestMethod]
    [Requirement("FR-IMG-171")]
    public void Avif_RotationAndMirror_ComposeInAssociationOrder()
    {
        byte[] Build(params byte[] order)
        {
            return IsoImage("avif", 1, [IsoIspe(8, 8), IsoIrot(1), IsoImir(0)], IsoAssociation(1, [1, .. order]));
        }

        // A quarter turn anticlockwise, then a left-right mirror, is the anti-diagonal flip; the reverse order is the diagonal one.
        Assert.AreEqual(ExifOrientation.Transverse, SniffHarness.Read(Build(2, 3)).Orientation);
        Assert.AreEqual(ExifOrientation.Transpose, SniffHarness.Read(Build(3, 2)).Orientation);
        Assert.AreEqual(ExifOrientation.FlipHorizontal, SniffHarness.Read(Build(3)).Orientation);
        Assert.AreEqual(ExifOrientation.Unspecified, SniffHarness.Read(Build()).Orientation);
    }

    [TestMethod]
    [Requirement("FR-IMG-171")]
    public void Avif_WithoutAnAssociation_UsesTheLargestSize()
    {
        byte[] avif = IsoImage("avif", 1, [IsoIspe(100, 100), IsoIspe(900, 600), IsoIspe(300, 300)], IsoAssociation(9, 1));

        ImageInfo info = SniffHarness.Read(avif);
        Assert.AreEqual(900, info.PixelWidth);
        Assert.AreEqual(600, info.PixelHeight);
    }

    [TestMethod]
    [Requirement("FR-IMG-171")]
    public void Avif_AlphaAuxiliaryImage_MarksAlpha()
    {
        byte[] avif = IsoImage("avif", 1, [IsoIspe(20, 10), IsoPixi(3, 8), IsoColrNclx(13, 0), IsoAlphaAux()], IsoAssociation(1, 1, 2, 3));

        ImageInfo info = SniffHarness.Read(avif);
        Assert.AreEqual(true, info.HasAlpha);
        Assert.AreEqual(ImageColorType.Rgba, info.ColorType);
        Assert.AreEqual(4, info.SamplesPerPixel);
    }

    [TestMethod]
    [Requirement("FR-IMG-171")]
    public void Avif_ImageSequence_IsAnimatedWithoutAFrameCount()
    {
        byte[] avis = IsoImage("avis", 1, [IsoIspe(20, 10)], IsoAssociation(1, 1));

        ImageInfo info = SniffHarness.Read(avis);
        Assert.IsTrue(info.IsAnimated);
        Assert.AreEqual(0, info.FrameCount);
    }

    [TestMethod]
    [Requirement("FR-IMG-176")]
    public void IsoBmff_Malformed_ReturnsFalse()
    {
        Assert.IsNull(SniffHarness.Identify(IsoImage("avif", 1, [IsoIspe(0, 10)], IsoAssociation(1, 1))), "zero width");
        Assert.IsNull(SniffHarness.Identify(Ftyp("avif", "avif")), "no meta box");
        Assert.IsNull(SniffHarness.Identify(IsoImage("avif", 1, [IsoPixi(3, 8)], IsoAssociation(1, 1))), "no size property");
        Assert.IsNull(SniffHarness.Identify(IsoImage("avif", 1, [IsoIspe(8, 8)], IsoAssociation(1, 1))[..60]), "cut inside meta");
    }

    // ---- JPEG XL ----

    [TestMethod]
    [Requirement("FR-IMG-171")]
    public void JpegXl_SmallAndLargeSizeHeaders_GiveTheSize()
    {
        ImageInfo small = SniffHarness.Read(JxlCodestream(64, 32));
        Assert.AreEqual(ImageFormat.JpegXl, small.Format);
        Assert.AreEqual(64, small.PixelWidth);
        Assert.AreEqual(32, small.PixelHeight);
        Assert.AreEqual(ExifOrientation.Normal, small.Orientation);
        Assert.IsFalse(small.IsAnimated);

        ImageInfo large = SniffHarness.Read(JxlCodestream(100_000, 700));
        Assert.AreEqual(100_000, large.PixelWidth);
        Assert.AreEqual(700, large.PixelHeight);

        ImageInfo odd = SniffHarness.Read(JxlCodestream(101, 33));
        Assert.AreEqual(101, odd.PixelWidth);
        Assert.AreEqual(33, odd.PixelHeight);
    }

    [TestMethod]
    [Requirement("FR-IMG-171")]
    public void JpegXl_AspectRatioCodes_DeriveTheWidth()
    {
        (int Ratio, uint Width)[] cases = [(1, 90), (2, 108), (3, 120), (4, 135), (5, 160), (6, 112), (7, 180)];

        foreach ((int ratio, uint width) in cases)
        {
            ImageInfo info = SniffHarness.Read(JxlCodestream(0, 90, ratio));
            Assert.AreEqual(90, info.PixelHeight, "ratio " + ratio);
            Assert.AreEqual((int)width, info.PixelWidth, "ratio " + ratio);
        }
    }

    [TestMethod]
    [Requirement("FR-IMG-171")]
    public void JpegXl_Metadata_GivesOrientationAndAnimation()
    {
        ImageInfo info = SniffHarness.Read(JxlCodestream(64, 64, orientation: 6, animated: true));

        Assert.AreEqual(ExifOrientation.Rotate90, info.Orientation);
        Assert.IsTrue(info.IsAnimated);
        Assert.AreEqual(0, info.FrameCount);
    }

    [TestMethod]
    [Requirement("FR-IMG-171")]
    public void JpegXl_Container_FindsTheCodestreamBox()
    {
        byte[] codestream = JxlCodestream(256, 128);

        ImageInfo whole = SniffHarness.Read(JxlContainer(codestream));
        Assert.AreEqual(256, whole.PixelWidth);
        Assert.AreEqual(128, whole.PixelHeight);

        Assert.AreEqual(256, SniffHarness.Read(JxlContainer(codestream, partial: true)).PixelWidth);
    }

    [TestMethod]
    [Requirement("FR-IMG-176")]
    public void JpegXl_Malformed_ReturnsFalse()
    {
        Assert.IsNull(SniffHarness.Identify([0xFF, 0x0A]), "no size header");
        Assert.IsNull(SniffHarness.Identify([0xFF, 0x0A, 0x00, 0x00]), "size header cut before the width");
        Assert.IsNull(SniffHarness.Identify(JxlContainer([1, 2, 3, 4])), "codestream without its signature");
        Assert.IsNull(SniffHarness.Identify(JxlContainer(JxlCodestream(64, 64))[..30]), "container cut before the codestream");
    }

    // ---- JPEG XR ----

    [TestMethod]
    [Requirement("FR-IMG-171")]
    public void JpegXr_Directory_GivesSizeResolutionAndAlphaPlane()
    {
        byte[] xr = Tiff(false, false, 1, TagLong(false, 0xBC80, 800), TagLong(false, 0xBC81, 600), TagFloat(0xBC82, 300f), TagFloat(0xBC83, 300f), TagLong(false, 0xBCC2, 100));
        xr[2] = 0xBC;
        xr[3] = 0x01;

        ImageInfo info = SniffHarness.Read(xr);
        Assert.AreEqual(ImageFormat.JpegXr, info.Format);
        Assert.AreEqual(800, info.PixelWidth);
        Assert.AreEqual(600, info.PixelHeight);
        Assert.AreEqual(300.0, info.DpiX);
        Assert.AreEqual(true, info.HasAlpha);

        xr[3] = 0x02;
        Assert.IsNull(SniffHarness.Identify(xr), "unknown version");
    }
}
