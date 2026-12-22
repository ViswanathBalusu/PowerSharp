// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.Imaging;
using PowerSharp.Imaging.Processing;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Raster.Output.Encoding;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Raster.Output;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-RAS-320")]
[Requirement("FR-RAS-321")]
public sealed class PixelFormatCompatibilityTests
{
    // In the order of RasterPixelFormat: Rgba32, Rgb24, Gray8, Indexed8, Indexed4, Indexed1.
    [TestMethod]
    [DataRow(RasterFormat.Png, "Rgba32 Rgb24 Gray8 Indexed8 Indexed4 Indexed1")]
    [DataRow(RasterFormat.Tiff, "Rgba32 Rgb24 Gray8 Indexed8 Indexed4 Indexed1")]
    [DataRow(RasterFormat.Jpeg, "Rgb24 Rgb24 Gray8 Rgb24 Rgb24 Gray8")]
    [DataRow(RasterFormat.Bmp, "Rgba32 Rgb24 Indexed8 Indexed8 Indexed4 Indexed1")]
    [DataRow(RasterFormat.Gif, "Indexed8 Indexed8 Indexed8 Indexed8 Indexed4 Indexed1")]
    [DataRow(RasterFormat.WebP, "Rgba32 Rgb24 Rgb24 Rgb24 Rgb24 Rgb24")]
    public void Table(RasterFormat format, string expected)
    {
        RasterPixelFormat[] requested = [RasterPixelFormat.Rgba32, RasterPixelFormat.Rgb24, RasterPixelFormat.Gray8, RasterPixelFormat.Indexed8, RasterPixelFormat.Indexed4, RasterPixelFormat.Indexed1];
        string[] used = expected.Split(' ');
        for (int i = 0; i < 6; i++)
        {
            RasterPixelFormat resolved = PixelFormatCompatibility.Resolve(format, requested[i], transparency: false);
            Assert.AreEqual(used[i], resolved.ToString(), requested[i].ToString());

            var sink = new CollectingDiagnosticsSink();
            PixelFormatCompatibility.Report(new DiagnosticsReporter(sink), format, requested[i], resolved, null);
            string? message = requested[i] == resolved ? null : $"The format {format} does not hold {requested[i]} pixels; {used[i]} was used.";
            Assert.AreEqual(message, sink.Diagnostics.SingleOrDefault()?.Message);
        }
    }

    [TestMethod]
    public void WebP_KeepsTransparency()
    {
        Assert.AreEqual(RasterPixelFormat.Rgba32, PixelFormatCompatibility.Resolve(RasterFormat.WebP, RasterPixelFormat.Indexed8, transparency: true));
    }

    private static (RenderedImage Image, CollectingDiagnosticsSink Sink) Render(RasterOptions options, float alpha)
    {
        var sink = new CollectingDiagnosticsSink();
        var backend = new ManagedRasterBackend(new RasterBackendOptions { Diagnostics = sink });
        return (backend.Render(OutputPages.Page(8f, 8f, null, (new RectangleF(0f, 0f, 8f, 8f), new ColorF(0f, 0f, 0f, alpha))), options), sink);
    }

    private static string Codes(CollectingDiagnosticsSink sink)
    {
        return string.Join(' ', sink.Diagnostics.Select(static d => d.Code.ToString()).Order(StringComparer.Ordinal));
    }

    [TestMethod]
    [DataRow(RasterPixelFormat.Rgba32, 1f, "PS2508")]
    [DataRow(RasterPixelFormat.Rgba32, 0.5f, "PS2505 PS2508")]
    [DataRow(RasterPixelFormat.Rgb24, 0.5f, "")]
    public void AJpegRender_IsConvertedOnce(RasterPixelFormat pixels, float alpha, string codes)
    {
        (RenderedImage image, CollectingDiagnosticsSink sink) = Render(new RasterOptions { Format = RasterFormat.Jpeg, PixelFormat = pixels, Background = RasterBackground.Transparent }, alpha);
        using (image)
        {
            Assert.AreEqual(PixelFormat.Rgb24, image.Pixels.PixelFormat);
            Assert.AreEqual(codes, Codes(sink));
            _ = image.Encode();
            Assert.AreEqual(codes, Codes(sink), "Saving in the format of the render converts nothing.");
        }
    }

    [TestMethod]
    public void SavingAsAnotherFormat_ConvertsTheStoredPixels()
    {
        (RenderedImage image, CollectingDiagnosticsSink sink) = Render(new RasterOptions { Background = RasterBackground.Transparent }, 0.5f);
        using (image)
        {
            Assert.AreEqual("", Codes(sink));
            byte[] file = image.Encode(RasterFormat.Jpeg).ToArray();
            Assert.AreEqual("PS2505 PS2508", Codes(sink));
            Assert.AreEqual(PixelFormat.Rgba32, image.Pixels.PixelFormat, "The image is unchanged.");

            // Half black over the white of the background: 127 or 128, and JPEG keeps a flat colour within 1.
            using var decoded = RasterImage.Decode(file);
            Assert.IsLessThanOrEqualTo(2, Math.Abs(decoded.GetRowSpan(4)[4] - 128));
        }
    }

    [TestMethod]
    [DataRow(RasterPixelFormat.Indexed1)]
    [DataRow(RasterPixelFormat.Indexed4)]
    [DataRow(RasterPixelFormat.Indexed8)]
    [DataRow(RasterPixelFormat.Gray8)]
    public void EveryPixelFormat_SavesAsPngAndJpeg(RasterPixelFormat pixels)
    {
        (RenderedImage image, _) = Render(new RasterOptions { PixelFormat = pixels, Background = RasterBackground.Transparent }, 1f);
        using (image)
        {
            foreach (RasterFormat format in new[] { RasterFormat.Png, RasterFormat.Jpeg })
            {
                using var decoded = RasterImage.Decode(image.Encode(format).ToArray());
                using RasterImage rgba = PixelConverter.Convert(decoded, PixelFormat.Rgba32, default);
                Assert.AreEqual((11, 11, 0, 255), (rgba.Width, rgba.Height, rgba.GetRowSpan(3)[8], rgba.GetRowSpan(3)[11]));
            }
        }
    }
}
