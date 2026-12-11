// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Testing;

namespace PowerSharp.Imaging.Tests.Codecs.Png;

/// <summary>
/// Tests of the colour chunks, the metadata chunks and the resolution of the PNG decoder (T14.02.06): the precedence cICP, iCCP, sRGB,
/// gAMA; gAMA beyond 1 % of 45455; HDR tone mapping with mDCV and cLLI; pHYs; tEXt, zTXt and iTXt within the text limit; eXIf
/// (FR-IMG-218..222, FR-IMG-701). The files are built by <see cref="PngTestImage"/> and <see cref="PngTestChunks"/>. The sample files
/// of the W3C Third Edition suite (TR-IMG-002) are not in the corpus, so synthetic files stand in for them.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-218")]
public sealed class PngColorTests
{
    private static readonly string[] s_ps1403 = ["PS1403"];

    private static readonly string[] s_ps1404 = ["PS1404"];

    private static readonly string[] s_ps1407 = ["PS1407"];

    private static readonly string[] s_ps1415 = ["PS1415"];

    private static readonly string[] s_ps1416 = ["PS1416"];

    private static RasterImage Decode(byte[] file, CollectingDiagnosticsSink? sink = null, DecodeOptions? options = null)
    {
        options ??= new DecodeOptions();
        return RasterImage.Decode(file, options with { Diagnostics = sink });
    }

    private static string[] Codes(CollectingDiagnosticsSink sink)
    {
        return [.. sink.Diagnostics.Select(static diagnostic => diagnostic.Code.Value)];
    }

    // A gray image of one row with the given 8-bit samples.
    private static PngTestImage GrayRow(params int[] values)
    {
        var image = new PngTestImage(values.Length, 1, 0, 8);
        values.CopyTo(image.Samples[0], 0);
        return image;
    }

    private static byte[] Gray8(byte[] file, DecodeOptions? options = null, CollectingDiagnosticsSink? sink = null)
    {
        using RasterImage image = Decode(file, sink, options);
        Assert.AreEqual(PixelFormat.Gray8, image.PixelFormat);
        return image.GetRowSpan(0).ToArray();
    }

    // The sample that a 16-bit gray pixel of 32768 decodes to when the file has a gAMA chunk of that value (no rounding to 8 bits hides a small change).
    private static int Gray16Sample(uint gamma)
    {
        var source = new PngTestImage(1, 1, 0, 16);
        source.Samples[0][0] = 32_768;
        using RasterImage image = Decode(PngTestChunks.InsertAfterHeader(source.Encode(), PngTestChunks.Gama(gamma)));
        Assert.AreEqual(PixelFormat.Gray16, image.PixelFormat);
        return System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(image.GetRowSpan(0));
    }

    private static PngTestImage RgbPixel(int red, int green, int blue)
    {
        var image = new PngTestImage(1, 1, 2, 8);
        image.Samples[0][0] = red;
        image.Samples[0][1] = green;
        image.Samples[0][2] = blue;
        return image;
    }

    private static byte[] Ramp(byte[]? first, params byte[][] chunks)
    {
        int[] values = [.. Enumerable.Range(0, 16).Select(static index => index * 17)];
        byte[] file = GrayRow(values).Encode();
        return PngTestChunks.InsertAfterHeader(file, first is null ? chunks : [first, .. chunks]);
    }

    private static double SrgbEncode(double linear)
    {
        return linear <= 0.0031308 ? 12.92 * linear : (1.055 * Math.Pow(linear, 1 / 2.4)) - 0.055;
    }

    // ---- gAMA (FR-IMG-219) ----

    [TestMethod]
    [Requirement("FR-IMG-219")]
    public void Gamma_Linear_AppliesTheSrgbCurve()
    {
        byte[] file = PngTestChunks.InsertAfterHeader(GrayRow(0, 64, 128, 255).Encode(), PngTestChunks.Gama(100_000));

        byte[] pixels = Gray8(file);

        Assert.AreEqual(0, pixels[0]);
        Assert.AreEqual(255, pixels[3]);
        foreach (int index in new[] { 1, 2 })
        {
            int expected = (int)Math.Round(255 * SrgbEncode(index * 64 / 255.0));
            Assert.AreEqual(expected, pixels[index], 1, "sample " + index);
        }
    }

    [TestMethod]
    [Requirement("FR-IMG-219")]
    public void Gamma_WithinOnePercentOfSrgb_LeavesThePixels()
    {
        foreach (uint gamma in new uint[] { 45_455, 45_900, 45_010, 45_020 })
        {
            Assert.AreEqual(32_768, Gray16Sample(gamma), "gamma " + gamma);
        }
    }

    [TestMethod]
    [Requirement("FR-IMG-219")]
    public void Gamma_JustBeyondOnePercent_IsApplied()
    {
        // |45000 - 45455| is 1.001 % of 45455; |45910 - 45455| is 1.001 % too.
        foreach (uint gamma in new uint[] { 45_000, 45_910 })
        {
            Assert.AreNotEqual(32_768, Gray16Sample(gamma), "gamma " + gamma);
        }
    }

    [TestMethod]
    [Requirement("FR-IMG-219")]
    public void Gamma_OptionOff_LeavesThePixels()
    {
        byte[] file = PngTestChunks.InsertAfterHeader(GrayRow(0, 64, 128, 255).Encode(), PngTestChunks.Gama(100_000));

        CollectionAssert.AreEqual(new byte[] { 0, 64, 128, 255 }, Gray8(file, new DecodeOptions { ApplyPngGamma = false }));
    }

    [TestMethod]
    [Requirement("FR-IMG-219")]
    public void ColorNone_LeavesThePixelsWhateverTheChunks()
    {
        byte[] file = PngTestChunks.InsertAfterHeader(GrayRow(0, 64, 128, 255).Encode(), PngTestChunks.Gama(100_000), PngTestChunks.Cicp(1, 8));

        CollectionAssert.AreEqual(new byte[] { 0, 64, 128, 255 }, Gray8(file, new DecodeOptions { Color = ColorConversion.None }));
    }

    [TestMethod]
    [Requirement("FR-IMG-219")]
    public void Gamma_ZeroOrWrongLength_IsIgnoredWithPS1404()
    {
        var sink = new CollectingDiagnosticsSink();
        byte[] file = PngTestChunks.InsertAfterHeader(GrayRow(128).Encode(), PngTestChunks.Gama(0), PngBytes.Chunk("cHRM", new byte[3]));

        CollectionAssert.AreEqual(new byte[] { 128 }, Gray8(file, sink: sink));
        CollectionAssert.AreEqual(s_ps1404, Codes(sink));
    }

    [TestMethod]
    [Requirement("FR-IMG-219")]
    public void Chromaticities_Alone_AreIgnored()
    {
        byte[] chrm = PngBytes.Chunk("cHRM", new byte[32]);
        byte[] file = PngTestChunks.InsertAfterHeader(RgbPixel(200, 50, 50).Encode(), chrm);

        using RasterImage image = Decode(file);

        CollectionAssert.AreEqual(new byte[] { 200, 50, 50 }, image.GetRowSpan(0).ToArray());
    }

    // ---- Precedence (FR-IMG-218) ----

    [TestMethod]
    public void Srgb_OverridesGamma()
    {
        byte[] file = PngTestChunks.InsertAfterHeader(GrayRow(128).Encode(), PngTestChunks.Srgb(), PngTestChunks.Gama(100_000));

        CollectionAssert.AreEqual(new byte[] { 128 }, Gray8(file));
    }

    [TestMethod]
    public void Profile_OverridesSrgbAndGamma_AndIsExposed()
    {
        byte[] profile = PngTestChunks.Profile("GRAY");
        var sink = new CollectingDiagnosticsSink();
        byte[] file = PngTestChunks.InsertAfterHeader(GrayRow(128).Encode(), PngTestChunks.Iccp(profile), PngTestChunks.Srgb(), PngTestChunks.Gama(100_000));

        using RasterImage image = Decode(file, sink);

        CollectionAssert.AreEqual(new byte[] { 128 }, image.GetRowSpan(0).ToArray());
        CollectionAssert.AreEqual(profile, image.Metadata.IccProfile.ToArray());
        // Converting through the profile waits for the ICC transform of S14.14: the pixels stay and PS1407 says so.
        CollectionAssert.AreEqual(s_ps1407, Codes(sink));
        Assert.IsTrue(image.Profile.IsEmpty);
    }

    [TestMethod]
    public void Profile_KeepProfile_AttachesTheProfile()
    {
        byte[] profile = PngTestChunks.Profile();
        var sink = new CollectingDiagnosticsSink();
        byte[] file = PngTestChunks.InsertAfterHeader(RgbPixel(1, 2, 3).Encode(), PngTestChunks.Iccp(profile));

        using RasterImage image = Decode(file, sink, new DecodeOptions { Color = ColorConversion.KeepProfile });

        CollectionAssert.AreEqual(profile, image.Profile.ToArray());
        CollectionAssert.AreEqual(new byte[] { 1, 2, 3 }, image.GetRowSpan(0).ToArray());
        Assert.AreEqual(0, sink.Diagnostics.Count);
    }

    [TestMethod]
    public void Profile_NotAProfile_IsIgnoredWithPS1407_AndGammaDecides()
    {
        var sink = new CollectingDiagnosticsSink();
        byte[] bogus = PngTestChunks.Iccp(new byte[200]);
        byte[] file = PngTestChunks.InsertAfterHeader(GrayRow(128).Encode(), bogus, PngTestChunks.Gama(100_000));

        byte[] pixels = Gray8(file, sink: sink);

        Assert.AreNotEqual(128, pixels[0]);
        CollectionAssert.AreEqual(s_ps1407, Codes(sink));
    }

    [TestMethod]
    [Requirement("FR-IMG-701")]
    public void Profile_AboveTheLimit_IsDroppedWithPS1416_WithoutInflatingItAll()
    {
        var sink = new CollectingDiagnosticsSink();
        byte[] big = PngTestChunks.Profile(length: 8 * 1024 * 1024);
        byte[] file = PngTestChunks.InsertAfterHeader(GrayRow(128).Encode(), PngTestChunks.Iccp(big));

        using RasterImage image = Decode(file, sink, new DecodeOptions { Limits = new ImageLimits { MaxIccBytes = 4096 } });

        CollectionAssert.AreEqual(s_ps1416, Codes(sink));
        Assert.IsTrue(image.Metadata.IccProfile.IsEmpty);
    }

    [TestMethod]
    public void Cicp_OverridesProfileSrgbAndGamma()
    {
        // sRGB primaries and transfer: the pixels are sRGB, whatever the gamma says.
        byte[] file = PngTestChunks.InsertAfterHeader(
            GrayRow(128).Encode(),
            PngTestChunks.Cicp(1, 13),
            PngTestChunks.Iccp(PngTestChunks.Profile("GRAY")),
            PngTestChunks.Gama(100_000));
        var sink = new CollectingDiagnosticsSink();

        CollectionAssert.AreEqual(new byte[] { 128 }, Gray8(file, sink: sink));
        Assert.AreEqual(0, sink.Diagnostics.Count);
    }

    [TestMethod]
    public void Cicp_Bt2020Primaries_ConvertToSrgb()
    {
        byte[] plain = RgbPixel(200, 50, 50).Encode();
        byte[] file = PngTestChunks.InsertAfterHeader(plain, PngTestChunks.Cicp(9, 13));

        using RasterImage image = Decode(file);

        byte[] pixel = image.GetRowSpan(0).ToArray();
        CollectionAssert.AreNotEqual(new byte[] { 200, 50, 50 }, pixel);
        Assert.IsGreaterThan(pixel[1], pixel[0]);
    }

    [TestMethod]
    public void Cicp_LinearTransfer_IsEncodedWithTheSrgbCurve()
    {
        byte[] file = PngTestChunks.InsertAfterHeader(GrayRow(128).Encode(), PngTestChunks.Cicp(1, 8));

        byte[] pixels = Gray8(file);

        Assert.AreEqual((int)Math.Round(255 * SrgbEncode(128 / 255.0)), pixels[0], 1);
    }

    [TestMethod]
    public void Cicp_NotRgbFullRange_IsIgnoredWithPS1404()
    {
        var sink = new CollectingDiagnosticsSink();
        byte[] file = PngTestChunks.InsertAfterHeader(GrayRow(128).Encode(), PngTestChunks.Cicp(1, 8, matrix: 1), PngTestChunks.Gama(100_000));

        byte[] pixels = Gray8(file, sink: sink);

        // The gamma takes over, not the linear transfer of the cICP.
        Assert.AreEqual((int)Math.Round(255 * SrgbEncode(128 / 255.0)), pixels[0], 1);
        CollectionAssert.AreEqual(s_ps1404, Codes(sink));
    }

    [TestMethod]
    public void Cicp_UnknownTransferOrPrimaries_IsIgnoredWithPS1404()
    {
        foreach (byte[] chunk in new[] { PngTestChunks.Cicp(1, 4), PngTestChunks.Cicp(3, 13) })
        {
            var sink = new CollectingDiagnosticsSink();
            byte[] file = PngTestChunks.InsertAfterHeader(GrayRow(128).Encode(), chunk);

            CollectionAssert.AreEqual(new byte[] { 128 }, Gray8(file, sink: sink));
            CollectionAssert.AreEqual(s_ps1404, Codes(sink));
        }
    }

    // ---- HDR (FR-IMG-220) ----

    [TestMethod]
    [Requirement("FR-IMG-220")]
    [DataRow((byte)16)]
    [DataRow((byte)18)]
    public void Hdr_ToneMapsToSdr_AndKeepsBlackAndWhite(byte transfer)
    {
        byte[] file = Ramp(PngTestChunks.Cicp(1, transfer));

        byte[] pixels = Gray8(file);

        Assert.AreEqual(0, pixels[0]);
        Assert.IsGreaterThanOrEqualTo(250, pixels[^1], "white");
        for (int index = 1; index < pixels.Length; index++)
        {
            Assert.IsGreaterThanOrEqualTo(pixels[index - 1], pixels[index], "monotone at " + index);
        }

        CollectionAssert.AreNotEqual(Enumerable.Range(0, 16).Select(static index => (byte)(index * 17)).ToArray(), pixels);
    }

    [TestMethod]
    [Requirement("FR-IMG-220")]
    public void Hdr_MasteringPeak_ChangesTheRollOff()
    {
        byte[] low = Gray8(Ramp(PngTestChunks.Cicp(1, 16), PngTestChunks.Mdcv(1000, 0)));
        byte[] high = Gray8(Ramp(PngTestChunks.Cicp(1, 16), PngTestChunks.Mdcv(4000, 0)));

        bool darker = false;
        for (int index = 0; index < low.Length; index++)
        {
            Assert.IsLessThanOrEqualTo(low[index], high[index], "pixel " + index);
            darker |= high[index] < low[index];
        }

        Assert.IsTrue(darker);
    }

    [TestMethod]
    [Requirement("FR-IMG-220")]
    public void Hdr_ContentLightLevel_CapsThePeak()
    {
        byte[] mastered = Gray8(Ramp(PngTestChunks.Cicp(1, 16), PngTestChunks.Mdcv(4000, 0)));
        byte[] capped = Gray8(Ramp(PngTestChunks.Cicp(1, 16), PngTestChunks.Mdcv(4000, 0), PngTestChunks.Clli(1000, 400)));
        byte[] plain = Gray8(Ramp(PngTestChunks.Cicp(1, 16), PngTestChunks.Mdcv(1000, 0)));

        CollectionAssert.AreNotEqual(mastered, capped);
        CollectionAssert.AreEqual(plain, capped);
    }

    [TestMethod]
    [Requirement("FR-IMG-220")]
    public void Hdr_ClipMode_DiffersFromTheEetf()
    {
        byte[] eetf = Gray8(Ramp(PngTestChunks.Cicp(1, 16), PngTestChunks.Mdcv(4000, 0)));
        byte[] clip = Gray8(Ramp(PngTestChunks.Cicp(1, 16), PngTestChunks.Mdcv(4000, 0)), new DecodeOptions { ToneMapping = HdrToneMapping.Clip });

        CollectionAssert.AreNotEqual(eetf, clip);
        Assert.AreEqual(255, clip[^1]);
        for (int index = 1; index < clip.Length; index++)
        {
            Assert.IsGreaterThanOrEqualTo(clip[index - 1], clip[index]);
        }
    }

    // ---- pHYs (FR-IMG-221) ----

    [TestMethod]
    [Requirement("FR-IMG-221")]
    public void Phys_Metre_SetsTheDpi()
    {
        byte[] file = PngTestChunks.InsertAfterHeader(GrayRow(1).Encode(), PngTestChunks.Phys(11_811, 5_906, 1));

        using RasterImage image = Decode(file);

        Assert.AreEqual(300.0, image.DpiX, 0.01);
        Assert.AreEqual(150.0, image.DpiY, 0.02);
    }

    [TestMethod]
    [Requirement("FR-IMG-221")]
    public void Phys_UnknownUnit_LeavesTheDefaultDpi()
    {
        byte[] file = PngTestChunks.InsertAfterHeader(GrayRow(1).Encode(), PngTestChunks.Phys(1, 2, 0));

        using RasterImage image = Decode(file);

        Assert.AreEqual(96.0, image.DpiX);
        Assert.AreEqual(96.0, image.DpiY);
    }

    [TestMethod]
    [Requirement("FR-IMG-221")]
    public void Phys_OutOfRange_IsUnspecifiedWithPS1415()
    {
        var sink = new CollectingDiagnosticsSink();
        byte[] file = PngTestChunks.InsertAfterHeader(GrayRow(1).Encode(), PngTestChunks.Phys(1, 0xFFFFFFFF, 1));

        using RasterImage image = Decode(file, sink);

        Assert.AreEqual(96.0, image.DpiX);
        Assert.AreEqual(96.0, image.DpiY);
        CollectionAssert.AreEqual(s_ps1415, Codes(sink));
    }

    // ---- Text (FR-IMG-221, FR-IMG-701) ----

    [TestMethod]
    [Requirement("FR-IMG-221")]
    public void Text_AllThreeKinds_AreExposedInFileOrder()
    {
        byte[] file = PngTestChunks.InsertAfterHeader(
            GrayRow(1).Encode(),
            PngTestChunks.Text("Title", "Plain"),
            PngTestChunks.Ztxt("Comment", System.Text.Encoding.Latin1.GetBytes("Packed text")),
            PngTestChunks.Itxt("Author", "de", "Verfasser", "Zoë ✓", compressed: false),
            PngTestChunks.Itxt("Description", string.Empty, string.Empty, "Squeezed ✓", compressed: true),
            PngTestChunks.Text("Title", "Again"));

        using RasterImage image = Decode(file);

        ImageTextEntry[] entries = [.. image.Metadata.TextEntries];
        CollectionAssert.AreEqual(
            new[]
            {
                new ImageTextEntry("Title", "Plain"),
                new ImageTextEntry("Comment", "Packed text"),
                new ImageTextEntry("Author", "Zoë ✓", "de"),
                new ImageTextEntry("Description", "Squeezed ✓"),
                new ImageTextEntry("Title", "Again"),
            },
            entries);
    }

    [TestMethod]
    [Requirement("FR-IMG-221")]
    public void Text_MalformedChunks_AreIgnoredWithPS1404()
    {
        var sink = new CollectingDiagnosticsSink();
        byte[] file = PngTestChunks.InsertAfterHeader(
            GrayRow(1).Encode(),
            PngBytes.Chunk("tEXt", [0x41, 0x42]),
            PngBytes.Chunk("tEXt", [0, 0x42]),
            PngBytes.Chunk("zTXt", [0x41, 0, 7, 1, 2, 3]),
            PngTestChunks.Text("Good", "Kept"));

        using RasterImage image = Decode(file, sink);

        CollectionAssert.AreEqual(new[] { new ImageTextEntry("Good", "Kept") }, image.Metadata.TextEntries.ToArray());
        Assert.IsTrue(Codes(sink).All(static code => code == "PS1404"));
        Assert.IsNotEmpty(Codes(sink));
    }

    [TestMethod]
    [Requirement("FR-IMG-701")]
    public void Text_CompressedBomb_StopsAtTheLimitWithPS1416()
    {
        var sink = new CollectingDiagnosticsSink();
        byte[] zeros = new byte[64 * 1024 * 1024];
        byte[] file = PngTestChunks.InsertAfterHeader(
            GrayRow(1).Encode(),
            PngTestChunks.Text("Before", "small"),
            PngTestChunks.Ztxt("Bomb", zeros),
            PngTestChunks.Text("After", "also small"));

        using RasterImage image = Decode(file, sink, new DecodeOptions { Limits = new ImageLimits { MaxDecodedTextBytes = 4096 } });

        CollectionAssert.AreEqual(
            new[] { new ImageTextEntry("Before", "small"), new ImageTextEntry("After", "also small") },
            image.Metadata.TextEntries.ToArray());
        CollectionAssert.AreEqual(s_ps1416, Codes(sink));
    }

    [TestMethod]
    [Requirement("FR-IMG-701")]
    public void Text_ManyEntries_StopAtTheLimit()
    {
        var sink = new CollectingDiagnosticsSink();
        byte[][] chunks = [.. Enumerable.Range(0, 50).Select(static index => PngTestChunks.Text("Key" + index, new string('x', 100)))];
        byte[] file = PngTestChunks.InsertAfterHeader(GrayRow(1).Encode(), chunks);

        using RasterImage image = Decode(file, sink, new DecodeOptions { Limits = new ImageLimits { MaxDecodedTextBytes = 1000 } });

        Assert.IsLessThanOrEqualTo(1000, image.Metadata.TextEntries.Sum(static entry => entry.Keyword.Length + entry.Text.Length));
        Assert.IsNotEmpty(image.Metadata.TextEntries);
        Assert.IsLessThan(50, image.Metadata.TextEntries.Count);
        CollectionAssert.AreEqual(s_ps1416, Codes(sink));
    }

    [TestMethod]
    public void Text_BadCrc_IsSkippedWithPS1403()
    {
        var sink = new CollectingDiagnosticsSink();
        byte[] file = PngTestChunks.InsertAfterHeader(
            GrayRow(1).Encode(),
            PngBytes.Chunk("tEXt", [0x41, 0, 0x42], badCrc: true),
            PngTestChunks.Text("Kept", "yes"));

        using RasterImage image = Decode(file, sink);

        CollectionAssert.AreEqual(new[] { new ImageTextEntry("Kept", "yes") }, image.Metadata.TextEntries.ToArray());
        CollectionAssert.AreEqual(s_ps1403, Codes(sink));
    }

    // ---- eXIf (FR-IMG-222) ----

    [TestMethod]
    [Requirement("FR-IMG-222")]
    [DataRow(true, (uint)6, ExifOrientation.Rotate90)]
    [DataRow(false, (uint)3, ExifOrientation.Rotate180)]
    [DataRow(true, (uint)8, ExifOrientation.Rotate270)]
    [DataRow(false, (uint)2, ExifOrientation.FlipHorizontal)]
    public void Exif_GivesTheOrientation(bool bigEndian, uint value, ExifOrientation expected)
    {
        byte[] file = PngTestChunks.InsertAfterHeader(GrayRow(1).Encode(), PngTestChunks.Exif(bigEndian, (0x0112, 3, value)));

        using RasterImage image = Decode(file);

        Assert.AreEqual(expected, image.Metadata.Orientation);
    }

    [TestMethod]
    [Requirement("FR-IMG-222")]
    public void Exif_WithoutOrientation_IsUnspecified()
    {
        using RasterImage image = Decode(GrayRow(1).Encode());

        Assert.AreEqual(ExifOrientation.Unspecified, image.Metadata.Orientation);
    }

    [TestMethod]
    [Requirement("FR-IMG-222")]
    public void Exif_Resolution_IsUsedWhenThereIsNoPhys_AndPhysWins()
    {
        byte[] exif = PngTestChunks.Exif(true, (0x011A, 5, 300), (0x011B, 5, 300), (0x0128, 3, 2));

        using (RasterImage image = Decode(PngTestChunks.InsertAfterHeader(GrayRow(1).Encode(), exif)))
        {
            Assert.AreEqual(300.0, image.DpiX, 0.001);
            Assert.AreEqual(300.0, image.DpiY, 0.001);
        }

        using RasterImage withPhys = Decode(PngTestChunks.InsertAfterHeader(GrayRow(1).Encode(), exif, PngTestChunks.Phys(2835, 2835, 1)));
        Assert.AreEqual(72.0, withPhys.DpiX, 0.01);
    }

    [TestMethod]
    [Requirement("FR-IMG-222")]
    public void Exif_Malformed_IsIgnoredWithPS1404()
    {
        var sink = new CollectingDiagnosticsSink();
        byte[] file = PngTestChunks.InsertAfterHeader(GrayRow(1).Encode(), PngBytes.Chunk("eXIf", [1, 2, 3, 4, 5, 6, 7, 8, 9, 10]));

        using RasterImage image = Decode(file, sink);

        Assert.AreEqual(ExifOrientation.Unspecified, image.Metadata.Orientation);
        CollectionAssert.AreEqual(s_ps1404, Codes(sink));
    }

    [TestMethod]
    [Requirement("FR-IMG-222")]
    public void Exif_EntriesBeyondTheLimit_AreNotRead()
    {
        var sink = new CollectingDiagnosticsSink();
        byte[] file = PngTestChunks.InsertAfterHeader(GrayRow(1).Encode(), PngTestChunks.Exif(true, (0x0100, 3, 1), (0x0101, 3, 1), (0x0112, 3, 6)));

        using RasterImage image = Decode(file, sink, new DecodeOptions { Limits = new ImageLimits { MaxIfdEntries = 2 } });

        Assert.AreEqual(ExifOrientation.Unspecified, image.Metadata.Orientation);
        Assert.AreEqual(0, sink.Diagnostics.Count);
    }
}
