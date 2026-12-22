// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using PowerSharp.Graphics;
using PowerSharp.Imaging;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Raster.Output.Encoding;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Raster.Output;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-RAS-322")]
[Requirement("SR-RAS-007")]
public sealed class RasterEncoderTests
{
    private static RenderedImage Render(RasterOptions? options = null, IDiagnosticsSink? sink = null)
    {
        DisplayList page = OutputPages.Page(20f, 10f, new ColorF(1f, 1f, 1f, 1f), (new RectangleF(3f, 2f, 9.5f, 5f), new ColorF(0.8f, 0.1f, 0f, 1f)));
        return new ManagedRasterBackend(new RasterBackendOptions { Diagnostics = sink }).Render(page, options);
    }

    private static string KindOf(ReadOnlySpan<byte> file)
    {
        return file[0] == 0x89 ? "PNG" : file[0] == 0xFF && file[1] == 0xD8 ? "JPEG" : "other";
    }

    [TestMethod]
    [DataRow("a.png", RasterFormat.Png)]
    [DataRow("a.JPG", RasterFormat.Jpeg)]
    [DataRow("a.jpeg", RasterFormat.Jpeg)]
    [DataRow("a.b.Bmp", RasterFormat.Bmp)]
    [DataRow("a.gif", RasterFormat.Gif)]
    [DataRow("a.tif", RasterFormat.Tiff)]
    [DataRow("a.TIFF", RasterFormat.Tiff)]
    [DataRow("a.webp", RasterFormat.WebP)]
    public void Extensions(string path, RasterFormat expected)
    {
        Assert.AreEqual(expected, RasterEncoder.FormatOf(path));
    }

    [TestMethod]
    [DataRow("picture.xyz")]
    [DataRow("picture")]
    public void AnUnknownExtension_ListsTheKnownOnes(string path)
    {
        using RenderedImage image = Render();
        ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() => image.Save(path));
        Assert.Contains(".png, .jpg, .jpeg, .bmp, .gif, .tif, .tiff and .webp", exception.Message);
        Assert.IsFalse(File.Exists(path));
    }

    [TestMethod]
    public void Precedence_IsArgumentThenOptionsThenExtension()
    {
        string directory = Directory.CreateTempSubdirectory("powersharp-").FullName;
        try
        {
            string path = Path.Combine(directory, "slide.jpg");
            using RenderedImage plain = Render();
            using RenderedImage set = Render(new RasterOptions { Format = RasterFormat.Png });
            using RenderedImage copied = Render(new RasterOptions { Format = RasterFormat.Png } with { Dpi = 72f });

            Assert.AreEqual("PNG", KindOf(plain.Encode().Span));
            Assert.AreEqual("JPEG", KindOf(set.Encode(RasterFormat.Jpeg).Span));
            plain.Save(path);
            Assert.AreEqual("JPEG", KindOf(File.ReadAllBytes(path)));
            set.Save(path);
            Assert.AreEqual("PNG", KindOf(File.ReadAllBytes(path)));
            copied.Save(path);
            Assert.AreEqual("PNG", KindOf(File.ReadAllBytes(path)));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [TestMethod]
    public void Options_ReachTheEncoders()
    {
        var options = new RasterOptions { PngCompression = CompressionLevel.SmallestSize, JpegQuality = 37 };
        PngEncoderOptions png = PngOutput.CreateOptions(options, RasterPixelFormat.Rgb24, 150f);
        Assert.AreEqual((CompressionLevel.SmallestSize, PngColorMode.Rgb, (double?)150.0), (png.Level, png.ColorMode, png.Dpi));
        JpegEncoderOptions jpeg = JpegOutput.CreateOptions(options, 150f);
        Assert.AreEqual((37, ChromaSubsampling.Yuv420, (double?)150.0), (jpeg.Quality, jpeg.Subsampling, jpeg.Dpi));
        Assert.IsNull(RasterEncoder.FileDpi(0.5f));
    }

    [TestMethod]
    public void Encode_IsWhatSaveWrites_AndTheStreamStaysOpen()
    {
        using RenderedImage image = Render();
        using var stream = new MemoryStream();
        image.Save(stream);
        Assert.IsTrue(stream.CanWrite);
        CollectionAssert.AreEqual(stream.ToArray(), image.Encode().ToArray());
    }

    [TestMethod]
    public void TwoRenders_GiveTheSameFiles()
    {
        // The library has no clock to replace here: nothing in the path from the page to the file takes a time.
        foreach (RasterFormat format in new[] { RasterFormat.Png, RasterFormat.Jpeg })
        {
            using RenderedImage first = Render();
            using RenderedImage second = Render();
            CollectionAssert.AreEqual(first.Encode(format).ToArray(), second.Encode(format).ToArray());
        }
    }

    [TestMethod]
    public void WebP_IsWrittenWithoutLoss()
    {
        using RenderedImage image = Render();

        using var webp = RasterImage.Decode(image.Encode(RasterFormat.WebP).Span);
        using var png = RasterImage.Decode(image.Encode(RasterFormat.Png).Span);

        Assert.AreEqual(png.Width, webp.Width);
        Assert.AreEqual(png.Height, webp.Height);
        // Each codec keeps the alpha channel only as far as it needs it, so the colors are compared through both layouts.
        int pngBytes = png.PixelFormat == PixelFormat.Rgb24 ? 3 : 4;
        int webpBytes = webp.PixelFormat == PixelFormat.Rgb24 ? 3 : 4;
        for (int y = 0; y < png.Height; y++)
        {
            for (int x = 0; x < png.Width; x++)
            {
                CollectionAssert.AreEqual(png.GetRowSpan(y).Slice(x * pngBytes, 3).ToArray(), webp.GetRowSpan(y).Slice(x * webpBytes, 3).ToArray());
            }
        }
    }

    [TestMethod]
    public void AfterDispose_Throws()
    {
        RenderedImage image = Render();
        image.Dispose();
        _ = Assert.ThrowsExactly<ObjectDisposedException>(() => image.Encode());
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => image.Save((Stream)null!));
    }
}
