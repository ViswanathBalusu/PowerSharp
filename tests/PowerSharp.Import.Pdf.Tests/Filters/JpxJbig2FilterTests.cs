// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.Import.Pdf.Codecs.Jbig2;
using PowerSharp.Import.Pdf.Filters;
using PowerSharp.Import.Pdf.Images;
using PowerSharp.Import.Pdf.Syntax;
using PowerSharp.Import.Pdf.Tests.Fixtures;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Filters;

/// <summary>Tests of <see cref="JpxFilter"/> and <see cref="Jbig2Filter"/> behind the pipeline and as images of a page (T31.10.07).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-068")]
[Requirement("FR-IMP-069")]
public sealed class JpxJbig2FilterTests
{
    private const string Jpx = "<< /Filter /JPXDecode >>";
    private const string Jbig2 = "<< /Filter /JBIG2Decode >>";

    private static PdfImageSamples? Decode(FilterTestContext context, string stream, byte[] data, string image = "<< >>")
    {
        PdfDecodedData input = context.Pipeline.DecodeImageData(context.Dictionary(stream), data);
        Assert.AreEqual(0, context.Count("PS3105"));
        return context.Pipeline.DecodeSamples(input, context.Dictionary(image));
    }

    private static PdfImageSamples Decode(byte[] data, string image = "<< >>")
    {
        var context = new FilterTestContext();
        PdfImageSamples? samples = Decode(context, Jpx, data, image);
        Assert.IsNotNull(samples);
        AssertClean(context);
        return samples;
    }

    private static void AssertClean(FilterTestContext context)
    {
        foreach (string code in (string[])["PS3105", "PS3106", "PS3119"])
        {
            Assert.AreEqual(0, context.Count(code), code);
        }
    }

    // One row of pixels, without loss.
    private static byte[] Row(int[] depths, params int[][] pixels)
    {
        return new JpxEncoder { Right = pixels.Length, Bottom = 1, Components = [.. depths.Select(static depth => new JpxTestComponent(depth))] }.Encode((c, x, _) => pixels[x][c]);
    }

    private static string Hex(ReadOnlyMemory<byte> data)
    {
        return Convert.ToHexString(data.Span);
    }

    [TestMethod]
    public void Jpx_CodestreamWithoutFile()
    {
        PdfImageSamples samples = Decode(JpxAnnexJ.Codestream);

        Assert.AreEqual((1, 9, 1, 8), (samples.Width, samples.Height, samples.Components, samples.BitsPerComponent));
        Assert.AreEqual(PdfSampleColor.FromDictionary, samples.Color);
        Assert.AreEqual(1, samples.ReducedBy);
        Assert.AreSequenceEqual(JpxAnnexJ.Samples.Select(static value => (byte)value).ToArray(), samples.Data.ToArray());
    }

    [TestMethod]
    public void Jpx_OpacityFollowsSMaskInData()
    {
        // The opacity is the first channel, and blue comes before red.
        byte[] file = JpxEncoder.File(
            Row([8, 8, 8, 8], [200, 3, 2, 1], [100, 6, 5, 4]),
            JpxEncoder.Color(16),
            JpxEncoder.Box("cdef", [0, 4, 0, 0, 0, 1, 0, 0, 0, 1, 0, 0, 0, 3, 0, 2, 0, 0, 0, 2, 0, 3, 0, 0, 0, 1]));

        PdfImageSamples ignored = Decode(file);
        Assert.AreEqual((3, PdfSampleColor.Srgb, 0), (ignored.Components, ignored.Color, ignored.Alpha.Length));
        Assert.AreEqual("010203040506", Hex(ignored.Data));

        PdfImageSamples plain = Decode(file, "<< /SMaskInData 1 >>");
        Assert.AreEqual(("010203040506", "C864", false), (Hex(plain.Data), Hex(plain.Alpha), plain.AlphaPremultiplied));
        Assert.IsTrue(Decode(file, "<< /SMaskInData 2 >>").AlphaPremultiplied);
        Assert.IsTrue(Decode(file, "<< /SMaskInData 7 >>").Alpha.IsEmpty);
    }

    [TestMethod]
    public void Jpx_PaletteAndIndexedColorSpace()
    {
        byte[] file = JpxEncoder.File(
            Row([2], [1], [0], [3]),
            JpxEncoder.Color(16),
            JpxEncoder.Box("pclr", [0, 2, 3, 7, 7, 7, 10, 11, 12, 20, 21, 22]),
            JpxEncoder.Box("cmap", [0, 0, 1, 0, 0, 0, 1, 1, 0, 0, 1, 2]));

        // An index past the end takes the last entry.
        Assert.AreEqual("1415160A0B0C141516", Hex(Decode(file).Data));

        PdfImageSamples indices = Decode(file, "<< /ColorSpace [/Indexed /DeviceRGB 3 <00>] >>");
        Assert.AreEqual((1, 8, PdfSampleColor.FromDictionary), (indices.Components, indices.BitsPerComponent, indices.Color));
        Assert.AreEqual("010003", Hex(indices.Data));
    }

    [TestMethod]
    public void Jpx_DepthsAreScaled()
    {
        Assert.AreEqual("00FF55", Hex(Decode(Row([2], [0], [3], [1])).Data));

        // One component above 8 bits gives 16 bits for all: 4095 of 12 bits is 65535, and 128 of 8 bits is 0x8080.
        PdfImageSamples wide = Decode(Row([12, 8, 16], [4095, 128, 258]));
        Assert.AreEqual((3, 16), (wide.Components, wide.BitsPerComponent));
        Assert.AreEqual("FFFF80800102", Hex(wide.Data));
    }

    [TestMethod]
    public void Jpx_SyccBecomesSrgb()
    {
        // Gray stays gray. Y 100, Cb 128 + 50 and Cr 128 - 20: 100 - 28.04, 100 - 17.2065 + 14.2828, 100 + 88.6.
        PdfImageSamples samples = Decode(JpxEncoder.File(Row([8, 8, 8], [77, 128, 128], [100, 178, 108]), JpxEncoder.Color(18)));
        Assert.AreEqual(PdfSampleColor.Srgb, samples.Color);
        Assert.AreSequenceEqual<byte>([77, 77, 77, 72, 97, 189], samples.Data.ToArray());
    }

    [TestMethod]
    public void Jpx_IccProfileIsReturned()
    {
        PdfImageSamples samples = Decode(JpxEncoder.File(Row([8], [9]), JpxEncoder.Box("colr", [2, 0, 0, 1, 2, 3])));
        Assert.AreEqual((PdfSampleColor.Icc, "010203"), (samples.Color, Hex(samples.IccProfile)));
    }

    [TestMethod]
    public void Jpx_AboveThePixelLimit_IsReduced()
    {
        var context = new FilterTestContext(new PdfImportLimits { MaxImagePixels = 300 });
        PdfImageSamples? samples = Decode(context, Jpx, new JpxEncoder { Right = 60, Bottom = 40 }.Encode(static (_, _, _) => 90));

        Assert.IsNotNull(samples);
        Assert.AreEqual((15, 10, 4), (samples.Width, samples.Height, samples.ReducedBy));
        Assert.IsTrue(samples.Data.Span.IndexOfAnyExcept((byte)90) < 0);
        Assert.AreEqual((1, 0), (context.Count("PS3119"), context.Count("PS3106")));
    }

    [TestMethod]
    public void Damage_IsReported()
    {
        byte[] picture = new JpxEncoder { Right = 60, Bottom = 40, Layers = 3 }.Encode(static (_, x, y) => (x * y) & 0xFF);
        foreach ((string filter, byte[] data, bool any) in ((string, byte[], bool)[])[
            (Jpx, [], false), (Jpx, [1, 2, 3], false), (Jpx, picture[..^200], true), (Jpx, JpxAnnexJ.Codestream[..60], false),
            (Jbig2, [], false), (Jbig2, [1, 2, 3], false), (Jbig2, Jbig2AnnexH.Page(3), true)])
        {
            var context = new FilterTestContext();
            PdfImageSamples? samples = Decode(context, filter, data);
            Assert.AreEqual(any, samples is not null, $"{filter} {data.Length}");
            Assert.AreEqual(1, context.Count("PS3106"));
        }
    }

    [TestMethod]
    public void Jbig2_FarAboveThePixelLimit_KeepsTheRowsThatFit()
    {
        var context = new FilterTestContext(new PdfImportLimits { MaxImagePixels = 32 * 10 / Jbig2Work.Oversize });
        byte[] data = [.. Jbig2Encoder.Page(0, 32, 40), .. Jbig2Encoder.Segment(1, 38, 1, [], Jbig2Encoder.GenericData(Picture.Sample(32, 40, 1), 0, 0, 0))];
        PdfImageSamples? samples = Decode(context, Jbig2, data);
        Assert.IsNotNull(samples);
        Assert.AreEqual((32, 10), (samples.Width, samples.Height));
        Assert.AreEqual((1, 0), (context.Count("PS3119"), context.Count("PS3106")));
    }

    [TestMethod]
    public void Page_JpxWithOpacity()
    {
        byte[] file = JpxEncoder.File(
            Row([8, 8, 8, 8], [1, 2, 3, 200], [4, 5, 6, 100]),
            JpxEncoder.Color(16),
            JpxEncoder.Box("cdef", [0, 4, 0, 0, 0, 0, 0, 1, 0, 1, 0, 0, 0, 2, 0, 2, 0, 0, 0, 3, 0, 3, 0, 1, 0, 0]));

        Assert.AreEqual("010203C8 04050664", PdfImageRun.PixelsOf("/Width 2 /Height 1 /Filter /JPXDecode /SMaskInData 1", file));
        Assert.AreEqual("010203FF 040506FF", PdfImageRun.PixelsOf("/Width 2 /Height 1 /Filter /JPXDecode", file));
    }

    [TestMethod]
    public void Page_JpxAboveThePixelLimit_IsReducedOnce()
    {
        byte[] data = new JpxEncoder { Right = 60, Bottom = 40 }.Encode(static (_, _, _) => 90);
        using var run = new PdfImageRun("/I5 Do", new PdfImportLimits { MaxImagePixels = 300 }, ("<< /Subtype /Image /Width 60 /Height 40 /Filter /JPXDecode >>", data));
        StoredImage image = run.Store();

        Assert.AreEqual((15, 10, false), (image.Width, image.Height, image.IsPlaceholder));
        Assert.StartsWith("5A5A5AFF 5A5A5AFF", run.Pixels(image));
        run.Content.AssertReported(("PS3119", 1));
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(2)]
    public void Page_Jbig2_WithGlobals_IsReducedAsAWhole(int factor)
    {
        const string Entries = "<< /Subtype /Image /Width 64 /Height 56 /BitsPerComponent 1 /ColorSpace /DeviceGray /Filter /JBIG2Decode /DecodeParms << /JBIG2Globals 6 0 R >> >>";
        var limits = new PdfImportLimits { MaxImagePixels = 64 * 56 / (factor * factor) };
        using var run = new PdfImageRun("/I5 Do", limits, (Entries, Jbig2AnnexH.Page(1)), ("<< >>", Jbig2AnnexH.Page(0)));
        StoredImage image = run.Store();
        Assert.AreEqual((64 / factor, 56 / factor), (image.Width, image.Height));

        // Each pixel is the mean of a square of the figure.
        var figure = Picture.Parse(Jbig2AnnexH.FigureH1);
        string[][] rows = [.. run.Pixels(image).Split('/').Select(static row => row.Split(' '))];
        for (int i = 0; i < image.Width * image.Height; i++)
        {
            (int x, int y) = (i % image.Width, i / image.Width);
            int black = Enumerable.Range(0, factor * factor).Sum(j => figure[(x * factor) + (j % factor), (y * factor) + (j / factor)]);
            Assert.AreEqual(255 - (255.0 * black / (factor * factor)), Convert.FromHexString(rows[y][x])[0], 0.75, $"{x} {y}");
        }

        run.Content.AssertReported(factor == 1 ? [] : [("PS3119", 1)]);
    }

    [TestMethod]
    [DataRow("JPXDecode")]
    [DataRow("JBIG2Decode")]
    public void Page_WhatTheDecodersDoNotCover_IsAPlaceholder(string filter)
    {
        // A codestream that needs part 2 of JPEG 2000, and a JBIG2 stream without a page.
        byte[] data = filter == "JPXDecode" ? JpxAnnexJ.Codestream : Jbig2AnnexH.Page(0);
        const int Capabilities = 6;
        data[Capabilities] |= filter == "JPXDecode" ? (byte)0x80 : (byte)0;
        using var run = new PdfImageRun("/I5 Do", null, ($"<< /Subtype /Image /Width 1 /Height 9 /BitsPerComponent 8 /ColorSpace /DeviceGray /Filter /{filter} >>", data));
        StoredImage image = run.Store();

        Assert.IsTrue(image.IsPlaceholder);
        Assert.AreEqual(ImageFallbacks.AlternateText, image.AlternateText);
        run.Content.AssertReported(("PS3106", 1), ("PS3113", 1));
    }

    [TestMethod]
    public void Jbig2_GlobalsAreDecodedByTheCaller()
    {
        var context = new FilterTestContext();
        byte[] encoded = FilterTestContext.Zlib(Jbig2AnnexH.Page(0));
        var globals = new PdfStream(context.Dictionary("<< /Filter /FlateDecode >>"), 0, encoded.Length);
        var pipeline = new FilterPipeline(
            context.Guard,
            context.Limits,
            value => value is PdfReference ? globals : value ?? PdfNull.Instance,
            stream => context.Pipeline.Decode(stream.Dictionary, encoded).Data);
        PdfDecodedData input = pipeline.DecodeImageData(
            context.Dictionary("<< /Filter [/JBIG2Decode] /DecodeParms [<< /JBIG2Globals 5 0 R >>] >>"), Jbig2AnnexH.Page(1));
        PdfImageSamples? samples = pipeline.DecodeSamples(input, PdfDictionary.Empty);

        Assert.IsNotNull(samples);
        AssertClean(context);
        Assert.AreEqual((64, 56, 1, 1), (samples.Width, samples.Height, samples.Components, samples.BitsPerComponent));

        // JBIG2 has 1 for black, and PDF 0.
        Assert.AreSequenceEqual(Picture.Parse(Jbig2AnnexH.FigureH1).Packed().Select(static value => (byte)~value).ToArray(), samples.Data.ToArray());
    }
}
