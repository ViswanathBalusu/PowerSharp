// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using PowerSharp.Imaging;
using PowerSharp.Imaging.Processing;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Raster.Output.PostProcessing;
using PowerSharp.Rendering.Raster.Output.Tiff;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Raster.Output.Tiff;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-RAS-323")]
[Requirement("FR-RAS-324")]
[Requirement("SR-RAS-005")]
[Requirement("SR-RAS-006")]
public sealed class TiffPageEncoderTests
{
    // 32 x 16 pixels: the left half black, the right half white.
    private static (byte[] File, string Codes) Encode(RasterPixelFormat pixels, TiffOutputCompression compression, RasterFormat rendered = RasterFormat.Tiff)
    {
        var sink = new CollectingDiagnosticsSink();
        using RenderedImage image = new ManagedRasterBackend(new RasterBackendOptions { Diagnostics = sink }).Render(
            OutputPages.Page(24f, 12f, new ColorF(1f, 1f, 1f, 1f), (new RectangleF(0f, 0f, 12f, 12f), new ColorF(0f, 0f, 0f, 1f))),
            new RasterOptions { Format = rendered, PixelFormat = pixels, TiffCompression = compression });
        byte[] file = image.Encode(RasterFormat.Tiff).ToArray();
        return (file, string.Join(' ', sink.Diagnostics.Select(static d => d.Code.ToString())));
    }

    // Compression 4 is Group 4 and 5 is LZW; photometric 0 is WhiteIsZero, 1 BlackIsZero and 2 RGB.
    [TestMethod]
    [DataRow(RasterPixelFormat.Rgba32, 5, 2, 4)]
    [DataRow(RasterPixelFormat.Rgb24, 5, 2, 3)]
    [DataRow(RasterPixelFormat.Gray8, 5, 1, 1)]
    [DataRow(RasterPixelFormat.Indexed1, 4, 0, 1)]
    public void DefaultCompression_AndTags(RasterPixelFormat pixels, int compression, int photometric, int samples)
    {
        (byte[] file, string codes) = Encode(pixels, TiffOutputCompression.Default);
        SortedDictionary<int, long[]> tags = TiffTestReader.Pages(file).Single();

        Assert.AreEqual("", codes);
        Assert.AreEqual((0L, 32L, 16L), (tags[254][0], tags[256][0], tags[257][0]));
        Assert.StartsWith("PowerSharp", Encoding.ASCII.GetString(Array.ConvertAll(tags[305], static value => (byte)value)));
        Assert.AreEqual((long)compression, tags[259][0]);
        Assert.AreEqual((long)photometric, tags[262][0]);
        Assert.AreEqual((long)samples, tags[277][0]);
        Assert.AreEqual((96L, 96L, 2L), (tags[282][0], tags[283][0], tags[296][0]));
        Assert.AreEqual(compression == 5, tags.TryGetValue(317, out long[]? predictor) && predictor[0] == 2);
        Assert.AreEqual(samples == 4, tags.TryGetValue(338, out long[]? extra) && extra[0] == 2);
        Assert.AreEqual(compression == 4, tags.ContainsKey(293));
        AssertPicture(file);
    }

    [TestMethod]
    [DataRow(TiffOutputCompression.None, 1)]
    [DataRow(TiffOutputCompression.PackBits, 32773)]
    [DataRow(TiffOutputCompression.Lzw, 5)]
    [DataRow(TiffOutputCompression.Deflate, 8)]
    public void Compressions_OfColourPages(TiffOutputCompression compression, int number)
    {
        (byte[] file, _) = Encode(RasterPixelFormat.Rgb24, compression);
        SortedDictionary<int, long[]> tags = TiffTestReader.Pages(file).Single();
        Assert.AreEqual((long)number, tags[259][0]);
        Assert.AreEqual(number is 5 or 8, tags.ContainsKey(317));
        AssertPicture(file);
    }

    [TestMethod]
    [DataRow(TiffOutputCompression.CcittRle, 2, RasterFormat.Tiff)]
    [DataRow(TiffOutputCompression.CcittGroup3, 3, RasterFormat.Tiff)]
    [DataRow(TiffOutputCompression.CcittGroup4, 4, RasterFormat.Tiff)]
    [DataRow(TiffOutputCompression.CcittGroup3, 3, RasterFormat.Png)]
    public void Ccitt_OfAColourPage_ConvertsAndReports(TiffOutputCompression compression, int number, RasterFormat rendered)
    {
        (byte[] file, string codes) = Encode(RasterPixelFormat.Rgb24, compression, rendered);
        SortedDictionary<int, long[]> tags = TiffTestReader.Pages(file).Single();
        Assert.AreEqual("PS2507", codes);
        Assert.AreEqual((1L, (long)number, 0L), (tags[258][0], tags[259][0], tags[262][0]));
        AssertPicture(file);
    }

    [TestMethod]
    [DataRow(RasterPixelFormat.Indexed8, 8)]
    [DataRow(RasterPixelFormat.Indexed4, 4)]
    public void IndexedPages_HaveAColourMap(RasterPixelFormat pixels, int bits)
    {
        byte[] file = Encode(pixels, TiffOutputCompression.Default).File;
        SortedDictionary<int, long[]> tags = TiffTestReader.Pages(file).Single();
        Assert.AreEqual(((long)bits, 5L, 3L, 1L), (tags[258][0], tags[259][0], tags[262][0], tags[277][0]));
        Assert.HasCount(3 << bits, tags[320]);
        AssertPicture(file);
    }

    [TestMethod]
    public void TransparentPaletteColours_AreLaidOverTheBackground()
    {
        using var image = RasterImage.Create(1, 1, PixelFormat.Indexed8);
        var pixels = new ConvertedPixels(image, new byte[] { 0, 0, 0, 0, 10, 20, 30, 255 });
        TiffEncoderOptions options = TiffPageEncoder.CreateOptions(pixels, RasterPixelFormat.Indexed8, 96f, new RasterOptions());
        Assert.AreEqual("FFFFFFFF0A141EFF", Convert.ToHexString(options.Palette.Span));
    }

    [TestMethod]
    public void PageName_IsCutBeforeTheCharacterThatDoesNotFit()
    {
        // 254 bytes, and then a character of two bytes: the name ends before it.
        string name = TiffPageEncoder.PageName(new string('a', 254) + "é" + new string('b', 44))!;
        Assert.AreEqual(new string('a', 254), name);
        Assert.AreEqual(255, Encoding.UTF8.GetByteCount(TiffPageEncoder.PageName(new string('a', 253) + "é" + "b")!));
    }

    [TestMethod]
    [DataRow("One\nTwo\u0007\u0085!", "One Two!")]
    [DataRow("\u0001", null)]
    [DataRow("", null)]
    [DataRow(null, null)]
    [DataRow("Ünï 😀", "Ünï 😀")]
    public void PageName_HasNoControlCharacters(string? title, string? expected)
    {
        Assert.AreEqual(expected, TiffPageEncoder.PageName(title));
    }

    [TestMethod]
    public void Options_AreChecked()
    {
        var raster = new TiffOptions { Compression = TiffOutputCompression.Deflate, PixelFormat = RasterPixelFormat.Gray8 }.ToRasterOptions();
        Assert.AreEqual((RasterFormat.Tiff, 96f, TiffOutputCompression.Deflate, RasterPixelFormat.Gray8), (raster.Format, raster.Dpi, raster.TiffCompression, raster.PixelFormat));
        _ = Assert.ThrowsExactly<ArgumentException>(() => new TiffOptions { Raster = null! }.ToRasterOptions());
        _ = Assert.ThrowsExactly<ArgumentException>(() => new TiffOptions { Render = null! }.ToRasterOptions());
        _ = Assert.Throws<ArgumentException>(() => new TiffOptions { Compression = (TiffOutputCompression)99 }.ToRasterOptions());
    }

    private static void AssertPicture(byte[] file)
    {
        using var decoded = RasterImage.Decode(file);
        using RasterImage rgba = PixelConverter.Convert(decoded, PixelFormat.Rgba32, default);
        ReadOnlySpan<byte> row = rgba.GetRowSpan(15);
        Assert.AreEqual(("000000FF", "FFFFFFFF"), (Convert.ToHexString(row[..4]), Convert.ToHexString(row[^4..])));
    }
}
