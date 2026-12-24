// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Linq;
using PowerSharp.Imaging;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Raster.Output.Encoding;
using PowerSharp.Testing;
using SystemPath = System.IO.Path;

namespace PowerSharp.Rendering.Tests.Raster.Output;

/// <summary>WebP files of rendered pages: without loss unless a quality below 100 was set (T25.22.01).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-RAS-328")]
public sealed class WebPOutputTests
{
    private static readonly RasterOptions s_webp = new() { Format = RasterFormat.WebP, Dpi = 144f };

    [TestMethod]
    [DataRow(RasterPixelFormat.Rgb24)]
    [DataRow(RasterPixelFormat.Rgba32)]
    public void Default_KeepsEveryPixel(RasterPixelFormat pixels)
    {
        RasterOptions options = s_webp with { PixelFormat = pixels, Background = pixels == RasterPixelFormat.Rgba32 ? RasterBackground.Transparent : RasterBackground.Page };
        using RenderedImage image = Render(options);

        ReadOnlyMemory<byte> file = image.Encode();

        Assert.AreEqual("VP8L", Chunk(file.Span));
        CollectionAssert.AreEqual(Straight(image.Encode(RasterFormat.Png).Span), Straight(file.Span));
    }

    [TestMethod]
    public void AQualityBelow100_IsLossy()
    {
        using RenderedImage high = Render(s_webp with { PixelFormat = RasterPixelFormat.Rgb24, JpegQuality = 80 });
        using RenderedImage low = Render(s_webp with { PixelFormat = RasterPixelFormat.Rgb24, JpegQuality = 10 });

        ReadOnlyMemory<byte> file = high.Encode();

        Assert.AreEqual("VP8 ", Chunk(file.Span));
        byte[] exact = Straight(high.Encode(RasterFormat.Png).Span);
        byte[] lossy = Straight(file.Span);
        CollectionAssert.AreNotEqual(exact, lossy);
        Assert.IsLessThan(6.0, exact.Zip(lossy, static (a, b) => Math.Abs(a - b)).Average(), "It is still the page.");
        Assert.IsLessThan(file.Length, low.Encode().Length, "The quality reaches the encoder.");
    }

    [TestMethod]
    public void TheQualityOfJpegWhenItWasSet_IsLossyToo()
    {
        Assert.IsTrue(WebPOutput.CreateOptions(new RasterOptions()).Lossless);
        WebPEncoderOptions set = WebPOutput.CreateOptions(new RasterOptions { JpegQuality = new RasterOptions().JpegQuality });
        Assert.IsFalse(set.Lossless);
        Assert.AreEqual(90, set.Quality);
    }

    [TestMethod]
    public void Quality100_StaysLossless()
    {
        using RenderedImage image = Render(s_webp with { JpegQuality = 100 });

        ReadOnlyMemory<byte> file = image.Encode();

        Assert.AreEqual("VP8L", Chunk(file.Span));
        CollectionAssert.AreEqual(Straight(image.Encode(RasterFormat.Png).Span), Straight(file.Span));
    }

    [TestMethod]
    public void TheFlag_SurvivesACopy()
    {
        RasterOptions set = new() { JpegQuality = 80 };
        RasterOptions copy = set with { Width = 10 };

        Assert.IsTrue(copy.IsJpegQualitySet);
        Assert.IsFalse(WebPOutput.CreateOptions(copy).Lossless);
        Assert.IsFalse((new RasterOptions() with { Width = 10 }).IsJpegQualitySet);
        Assert.AreNotEqual(new RasterOptions(), new RasterOptions { JpegQuality = 90 }, "They give other WebP files.");
    }

    [TestMethod]
    [DataRow(RasterPixelFormat.Gray8, RasterBackground.Page, PixelFormat.Rgb24)]
    [DataRow(RasterPixelFormat.Indexed8, RasterBackground.Page, PixelFormat.Rgb24)]
    [DataRow(RasterPixelFormat.Indexed4, RasterBackground.Transparent, PixelFormat.Rgba32)]
    [DataRow(RasterPixelFormat.Indexed1, RasterBackground.Page, PixelFormat.Rgb24)]
    public void OtherPixelFormats_AreWidenedWithADiagnostic(RasterPixelFormat pixels, RasterBackground background, PixelFormat expected)
    {
        var sink = new CollectingDiagnosticsSink();
        using RenderedImage image = Render(s_webp with { PixelFormat = pixels, Background = background }, sink);

        using var decoded = RasterImage.Decode(image.Encode().Span);

        Assert.AreEqual(expected, decoded.PixelFormat);
        Assert.IsTrue(sink.Diagnostics.Any(static diagnostic => diagnostic.Code.Value == "PS2508"));
    }

    [TestMethod]
    public void TheExtension_WritesWebP()
    {
        string path = SystemPath.Combine(SystemPath.GetTempPath(), "powersharp-" + Guid.NewGuid().ToString("N") + ".webp");
        try
        {
            using RenderedImage image = Render(new RasterOptions { JpegQuality = 80, PixelFormat = RasterPixelFormat.Rgb24 });
            image.Save(path);
            Assert.AreEqual("VP8 ", Chunk(File.ReadAllBytes(path)));
        }
        finally
        {
            File.Delete(path);
        }
    }

    private static RenderedImage Render(RasterOptions options, IDiagnosticsSink? sink = null)
    {
        (RectangleF, ColorF)[] boxes =
        [
            (new RectangleF(3f, 2f, 9.5f, 5f), new ColorF(0.8f, 0.1f, 0f, 1f)),
            (new RectangleF(9.3f, 4.2f, 20f, 13f), new ColorF(0.1f, 0.3f, 0.9f, 0.5f)),
            (new RectangleF(1f, 14.7f, 33f, 3.1f), new ColorF(0f, 0.6f, 0.2f, 0.8f)),
        ];
        return new ManagedRasterBackend(new RasterBackendOptions { Diagnostics = sink }).Render(OutputPages.Page(40f, 20f, new ColorF(1f, 1f, 1f, 1f), boxes), options);
    }

    // The kind of the first chunk of a RIFF file.
    private static string Chunk(ReadOnlySpan<byte> file)
    {
        Assert.IsTrue(file[..4].SequenceEqual("RIFF"u8) && file[8..12].SequenceEqual("WEBP"u8));
        return System.Text.Encoding.ASCII.GetString(file[12..16]);
    }

    // The pixels as RGBA without premultiplication, whatever the codec keeps. Invisible pixels have no color.
    private static byte[] Straight(ReadOnlySpan<byte> file)
    {
        using var image = RasterImage.Decode(file);
        int size = image.PixelFormat switch { PixelFormat.Rgb24 => 3, PixelFormat.Gray8 => 1, _ => 4 };
        var bytes = new System.Collections.Generic.List<byte>();
        for (int y = 0; y < image.Height; y++)
        {
            ReadOnlySpan<byte> row = image.GetRowSpan(y);
            for (int x = 0; x < image.Width; x++)
            {
                ReadOnlySpan<byte> pixel = row.Slice(x * size, size);
                byte alpha = size == 4 ? pixel[3] : (byte)255;
                for (int channel = 0; channel < 3; channel++)
                {
                    bytes.Add(alpha == 0 ? (byte)0 : pixel[size == 1 ? 0 : channel]);
                }

                bytes.Add(alpha);
            }
        }

        return [.. bytes];
    }
}
