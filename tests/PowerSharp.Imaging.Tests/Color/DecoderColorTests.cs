// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Linq;
using PowerSharp.Imaging.Tests.Codecs.Jpeg;
using PowerSharp.Imaging.Tests.Codecs.Png;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Imaging.Tests.Color;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-616")]
[Requirement("FR-IMG-617")]
public sealed class DecoderColorTests
{
    // Gamma 2.2 with the colorants of a wide gamut (Adobe RGB (1998)), and the sRGB curve with those of Display P3.
    private static byte[] AdobeRgb => IccTestProfile.Corpus().Single(static p => p.Name == "v2-gamma").Data;

    private static byte[] DisplayP3 => IccTestProfile.Corpus().Single(static p => p.Name == "v4-para3").Data;

    private static byte[] Broken
    {
        get
        {
            // The first tag lies outside the profile.
            byte[] data = AdobeRgb;
            data[132 + 4] = 0x7F;
            return data;
        }
    }

    private static RasterImage Uniform(PixelFormat format, params byte[] pixel)
    {
        var image = RasterImage.Create(16, 16, format);
        for (int y = 0; y < 16; y++)
        {
            Span<byte> row = image.GetRowSpan(y);
            for (int i = 0; i < row.Length; i++)
            {
                row[i] = pixel[i % pixel.Length];
            }
        }

        return image;
    }

    private static byte[] File(bool png, PixelFormat format, byte[] pixel, byte[] profile)
    {
        using RasterImage image = Uniform(format, pixel);
        using var output = new MemoryStream();
        image.Encode(output, png ? new PngEncoderOptions(format == PixelFormat.Gray8 ? PngColorMode.Gray : PngColorMode.Auto, WriteSrgbChunk: false) : new JpegEncoderOptions(Quality: 100, Subsampling: ChromaSubsampling.Yuv444));
        byte[] file = output.ToArray();
        return png
            ? PngTestChunks.InsertAfterHeader(file, PngTestChunks.Iccp(profile))
            : [.. file.AsSpan(0, 2), .. JpegBytes.IccSegment(1, 1, profile), .. file.AsSpan(2)];
    }

    private static RasterImage Decode(byte[] file, ColorConversion color, CollectingDiagnosticsSink sink, PixelFormat? format = null)
    {
        return RasterImage.Decode(file, new DecodeOptions { Color = color, Diagnostics = sink, PreferredFormat = format });
    }

    private static void AssertPixel(RasterImage image, double tolerance, params byte[] expected)
    {
        Span<byte> row = image.GetRowSpan(7);
        int size = image.PixelFormat.GetBytesPerPixel();
        for (int c = 0; c < expected.Length; c++)
        {
            Assert.AreEqual(expected[c], row[(5 * size) + c], tolerance, $"component {c} of {Convert.ToHexString(row.Slice(5 * size, size))}");
        }
    }

    // The expected colours are those of MatrixTrcTests, which come from Little CMS.
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void ToSrgb_ConvertsThePixels(bool png)
    {
        var sink = new CollectingDiagnosticsSink();
        byte[] pixel = [0xC8, 0x96, 0x64];

        using RasterImage adobe = Decode(File(png, PixelFormat.Rgb24, pixel, AdobeRgb), ColorConversion.ToSrgb, sink);
        using RasterImage p3 = Decode(File(png, PixelFormat.Rgb24, pixel, DisplayP3), ColorConversion.ToSrgb, sink, PixelFormat.Rgba32);

        AssertPixel(adobe, png ? 1 : 3, 0xD9, 0x97, 0x61);
        AssertPixel(p3, png ? 1 : 3, 0xD1, 0x93, 0x5B, 0xFF);
        Assert.IsNull(adobe.Profile);
        CollectionAssert.AreEqual(AdobeRgb, adobe.Metadata.IccProfile.ToArray());
        Assert.IsEmpty(sink.Diagnostics);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void KeepProfile_LeavesThePixelsAndAttachesTheProfile(bool png)
    {
        var sink = new CollectingDiagnosticsSink();

        using RasterImage image = Decode(File(png, PixelFormat.Rgb24, [0xC8, 0x96, 0x64], DisplayP3), ColorConversion.KeepProfile, sink);

        AssertPixel(image, png ? 0 : 2, 0xC8, 0x96, 0x64);
        CollectionAssert.AreEqual(DisplayP3, image.Profile!.Data.ToArray());
        Assert.IsEmpty(sink.Diagnostics);
    }

    [TestMethod]
    [DataRow(true, ColorConversion.ToSrgb, 1)]
    [DataRow(true, ColorConversion.KeepProfile, 1)]
    [DataRow(true, ColorConversion.None, 0)]
    [DataRow(false, ColorConversion.ToSrgb, 1)]
    [DataRow(false, ColorConversion.KeepProfile, 1)]
    [DataRow(false, ColorConversion.None, 0)]
    public void ABrokenProfile_IsIgnoredWithPS1407(bool png, ColorConversion color, int reports)
    {
        var sink = new CollectingDiagnosticsSink();

        using RasterImage image = Decode(File(png, PixelFormat.Rgb24, [0xC8, 0x96, 0x64], Broken), color, sink);

        AssertPixel(image, png ? 0 : 2, 0xC8, 0x96, 0x64);
        Assert.IsNull(image.Profile);
        Assert.AreEqual(reports, sink.Diagnostics.Count(static d => d.Code.Value == "PS1407"));
        Assert.HasCount(reports, sink.Diagnostics);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AGrayFile_ConvertsThroughAGrayProfileOnly(bool png)
    {
        // Gamma 461 / 256: gray 0x80 is 0x92 in sRGB (MatrixTrcTests).
        byte[] profile = IccTestProfile.Gray(IccTestProfile.Curve(461), "XYZ ", 2);
        var sink = new CollectingDiagnosticsSink();
        byte[] file = File(png, PixelFormat.Gray8, [0x80], profile);

        using RasterImage gray = Decode(file, ColorConversion.ToSrgb, sink, PixelFormat.Gray8);
        using RasterImage rgba = Decode(file, ColorConversion.ToSrgb, sink, PixelFormat.Rgba32);

        AssertPixel(gray, 1, 0x92);
        AssertPixel(rgba, 1, 0x92, 0x92, 0x92, 0xFF);
        Assert.IsEmpty(sink.Diagnostics);

        using RasterImage mismatch = Decode(File(png, PixelFormat.Gray8, [0x80], AdobeRgb), ColorConversion.ToSrgb, sink);
        AssertPixel(mismatch, 1, 0x80);
        Assert.AreEqual("PS1407", sink.Diagnostics.Single().Code.Value);
    }

    [TestMethod]
    public void ASixteenBitPng_ConvertsAtItsDepth()
    {
        var sink = new CollectingDiagnosticsSink();

        using RasterImage image = Decode(File(true, PixelFormat.Rgb48, [0x34, 0xC8, 0x12, 0x96, 0x56, 0x64], AdobeRgb), ColorConversion.ToSrgb, sink);

        Assert.AreEqual(PixelFormat.Rgb48, image.PixelFormat);
        Span<byte> row = image.GetRowSpan(0);
        Assert.AreEqual(0xD9, row[1], 1.0);
        Assert.AreEqual(0x97, row[3], 1.0);
        Assert.AreEqual(0x61, row[5], 1.0);
        Assert.IsEmpty(sink.Diagnostics);
    }

    [TestMethod]
    public void AnSrgbProfile_ChangesNothing()
    {
        var sink = new CollectingDiagnosticsSink();

        using RasterImage image = Decode(File(true, PixelFormat.Rgb24, [1, 2, 3], IccProfile.SrgbV2.Data.ToArray()), ColorConversion.ToSrgb, sink);

        AssertPixel(image, 0, 1, 2, 3);
        Assert.IsEmpty(sink.Diagnostics);
    }
}
