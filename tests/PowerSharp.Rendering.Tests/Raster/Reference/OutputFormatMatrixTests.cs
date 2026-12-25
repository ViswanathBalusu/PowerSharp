// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Imaging;
using PowerSharp.Imaging.Processing;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using PowerSharp.Testing.Snapshots;
using PowerSharp.Tests.Diagnostics;

namespace PowerSharp.Rendering.Tests.Raster.Reference;

/// <summary>
/// Every file format with every pixel format, decoded again; the metadata of spec 25 section 5; the dithering and black-and-white modes; and
/// the structure of multi-page TIFF files (T25.14.07, TR-RAS-008, SR-RAS-001 to SR-RAS-007).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-RAS-008")]
public sealed class OutputFormatMatrixTests
{
    private const int Width = 48;
    private const int Height = 32;

    public static IEnumerable<object[]> Matrix =>
        from format in Enum.GetValues<RasterFormat>()
        from pixels in Enum.GetValues<RasterPixelFormat>()
        select new object[] { format, pixels };

    [TestMethod]
    [DynamicData(nameof(Matrix))]
    public void APage_ComesBackFromEveryFormat(RasterFormat format, RasterPixelFormat pixelFormat)
    {
        using RenderedImage image = Render(new RasterOptions { Format = format, PixelFormat = pixelFormat });

        byte[] file = image.Encode().ToArray();
        using var decoded = RasterImage.Decode(file);

        Assert.AreEqual((Width, Height), (decoded.Width, decoded.Height));
        byte[] actual = Rgba(decoded, default);
        byte[] expected = Rgba(image.Pixels, image.Palette.Span);
        if (format == RasterFormat.Jpeg)
        {
            Assert.IsGreaterThanOrEqualTo(40.0, Psnr(expected, actual));
        }
        else
        {
            CollectionAssert.AreEqual(expected, actual);
        }
    }

    [TestMethod]
    [Requirement("FR-RAS-328")]
    [DataRow(RasterPixelFormat.Rgba32)]
    [DataRow(RasterPixelFormat.Rgb24)]
    [DataRow(RasterPixelFormat.Gray8)]
    [DataRow(RasterPixelFormat.Indexed8)]
    [DataRow(RasterPixelFormat.Indexed4)]
    [DataRow(RasterPixelFormat.Indexed1)]
    public void ALossyWebP_StaysClose(RasterPixelFormat pixelFormat)
    {
        // Lossy WebP keeps one color sample for four pixels (RFC 6386), so the page has greys only: the edges between saturated colors of the other page reach 33 dB.
        using RenderedImage image = Render(new RasterOptions { Format = RasterFormat.WebP, PixelFormat = pixelFormat, JpegQuality = 90 }, grey: true);

        byte[] file = image.Encode().ToArray();
        using var decoded = RasterImage.Decode(file);

        Assert.IsGreaterThanOrEqualTo(0, file.AsSpan().IndexOf("VP8 "u8), "The file is not lossy.");
        Assert.IsGreaterThanOrEqualTo(40.0, Psnr(Rgba(image.Pixels, image.Palette.Span), Rgba(decoded, default)));
    }

    [TestMethod]
    [Requirement("FR-RAS-328")]
    public void ALossyWebP_KeepsTheLumaOfColoredEdges()
    {
        using RenderedImage image = Render(new RasterOptions { Format = RasterFormat.WebP, PixelFormat = RasterPixelFormat.Rgb24, JpegQuality = 90 });
        using var decoded = RasterImage.Decode(image.Encode().ToArray());

        Assert.IsGreaterThanOrEqualTo(40.0, Psnr(Luma(Rgba(image.Pixels, image.Palette.Span)), Luma(Rgba(decoded, default))));
    }

    // The luma of BT.601, which VP8 stores for every pixel.
    private static byte[] Luma(byte[] rgba)
    {
        byte[] luma = new byte[rgba.Length / 4];
        for (int i = 0; i < luma.Length; i++)
        {
            luma[i] = (byte)(((299 * rgba[4 * i]) + (587 * rgba[(4 * i) + 1]) + (114 * rgba[(4 * i) + 2]) + 500) / 1000);
        }

        return luma;
    }

    private static double Psnr(byte[] expected, byte[] actual)
    {
        double squared = 0;
        for (int i = 0; i < actual.Length; i++)
        {
            squared += Math.Pow(actual[i] - expected[i], 2);
        }

        return 10 * Math.Log10(255.0 * 255.0 * actual.Length / Math.Max(squared, 1e-9));
    }

    [TestMethod]
    [Requirement("SR-RAS-001")]
    [Requirement("SR-RAS-007")]
    public void Png_HasItsChunksOnly_WithTheResolution()
    {
        using RenderedImage image = Render(new RasterOptions { Format = RasterFormat.Png, Dpi = 144f, Width = Width });
        byte[] file = image.Encode().ToArray();

        var chunks = new List<string>();
        byte[]? physical = null;
        for (int at = 8; at < file.Length;)
        {
            int length = BinaryPrimitives.ReadInt32BigEndian(file.AsSpan(at));
            chunks.Add(Encoding.ASCII.GetString(file, at + 4, 4));
            physical = chunks[^1] == "pHYs" ? file[(at + 8)..(at + 8 + length)] : physical;
            at += length + 12;
        }

        Assert.AreEqual("IHDR sRGB pHYs IDAT IEND", string.Join(' ', chunks.Distinct()));
        Assert.AreEqual((int)Math.Round(image.Dpi / 0.0254), BinaryPrimitives.ReadInt32BigEndian(physical));
    }

    [TestMethod]
    [Requirement("SR-RAS-002")]
    [DataRow(90, 0x11)]
    [DataRow(80, 0x22)]
    public void Jpeg_HasJfifWithTheResolution_AndItsSubsampling(int quality, int sampling)
    {
        using RenderedImage image = Render(new RasterOptions { Format = RasterFormat.Jpeg, PixelFormat = RasterPixelFormat.Rgb24, JpegQuality = quality });
        byte[] file = image.Encode().ToArray();

        Assert.AreEqual("JFIF", Encoding.ASCII.GetString(file, 6, 4));
        Assert.AreEqual((1, (int)Math.Round(image.Dpi)), (file[13], BinaryPrimitives.ReadUInt16BigEndian(file.AsSpan(14))));
        int frame = file.AsSpan().IndexOf([(byte)0xFF, (byte)0xC0]);
        Assert.AreEqual(sampling, file[frame + 11]);
    }

    [TestMethod]
    [Requirement("SR-RAS-003")]
    [DataRow(RasterPixelFormat.Rgb24, 40)]
    [DataRow(RasterPixelFormat.Rgba32, 124)]
    public void Bmp_HasTheHeaderOfItsDepth_WithTheResolution(RasterPixelFormat pixels, int header)
    {
        using RenderedImage image = Render(new RasterOptions { Format = RasterFormat.Bmp, PixelFormat = pixels });
        byte[] file = image.Encode().ToArray();

        Assert.AreEqual(header, BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(14)));
        Assert.AreEqual((int)Math.Round(image.Dpi / 0.0254), BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(38)));
    }

    [TestMethod]
    [Requirement("SR-RAS-004")]
    public void Gif_IsGif89aWithAGlobalPalette_AndNoLoop()
    {
        using RenderedImage image = Render(new RasterOptions { Format = RasterFormat.Gif, PixelFormat = RasterPixelFormat.Indexed8 });
        byte[] file = image.Encode().ToArray();

        Assert.AreEqual("GIF89a", Encoding.ASCII.GetString(file, 0, 6));
        Assert.AreNotEqual(0, file[10] & 0x80);
        Assert.IsFalse(Encoding.ASCII.GetString(file).Contains("NETSCAPE", StringComparison.Ordinal));
    }

    [TestMethod]
    [DataRow(DitherKind.None)]
    [DataRow(DitherKind.FloydSteinberg)]
    [DataRow(DitherKind.Bayer8x8)]
    public void Dithering_GivesItsGolden(DitherKind dither)
    {
        using RenderedImage image = Render(new RasterOptions { Format = RasterFormat.Gif, PixelFormat = RasterPixelFormat.Indexed4, IndexedDither = dither });

        Snapshot.Match(Art(image), "Dither." + dither);
    }

    [TestMethod]
    [DataRow(BlackWhiteConversion.Auto)]
    [DataRow(BlackWhiteConversion.Threshold25)]
    [DataRow(BlackWhiteConversion.Threshold50)]
    [DataRow(BlackWhiteConversion.Threshold75)]
    [DataRow(BlackWhiteConversion.Otsu)]
    [DataRow(BlackWhiteConversion.OrderedDither)]
    [DataRow(BlackWhiteConversion.FloydSteinberg)]
    public void EveryBlackWhiteMode_GivesItsGolden(BlackWhiteConversion mode)
    {
        using RenderedImage image = Render(new RasterOptions { Format = RasterFormat.Png, PixelFormat = RasterPixelFormat.Indexed1, BlackWhite = mode });

        Snapshot.Match(Art(image), "BlackWhite." + mode);
    }

    [TestMethod]
    [Requirement("SR-RAS-005")]
    [Requirement("SR-RAS-006")]
    [Requirement("SR-RAS-007")]
    [DataRow(TiffOutputCompression.Default, RasterPixelFormat.Rgb24, 2)]
    [DataRow(TiffOutputCompression.None, RasterPixelFormat.Rgba32, 2)]
    [DataRow(TiffOutputCompression.PackBits, RasterPixelFormat.Gray8, 2)]
    [DataRow(TiffOutputCompression.Lzw, RasterPixelFormat.Rgb24, 2)]
    [DataRow(TiffOutputCompression.Deflate, RasterPixelFormat.Indexed8, 2)]
    [DataRow(TiffOutputCompression.CcittRle, RasterPixelFormat.Indexed1, 2)]
    [DataRow(TiffOutputCompression.CcittGroup3, RasterPixelFormat.Indexed1, 2)]
    [DataRow(TiffOutputCompression.CcittGroup4, RasterPixelFormat.Indexed1, 2)]
    [DataRow(TiffOutputCompression.Default, RasterPixelFormat.Rgb24, 1)]
    public void Tiff_HasTheTagsOfItsGoldenDump(TiffOutputCompression compression, RasterPixelFormat pixels, int slides)
    {
        using var scene = new TestSceneEnvironment();
        for (int i = 0; i < slides; i++)
        {
            AutoShape title = scene.AddSlide().Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, TestSceneEnvironment.Box(10, 10, 200, 100), "Slide " + (i + 1));
            title.Placeholder = new Placeholder(PlaceholderType.Title);
        }

        using var stream = new MemoryStream();
        scene.Presentation.SaveAsTiff(stream, new TiffOptions { Compression = compression, PixelFormat = pixels, Raster = new RasterOptions { Format = RasterFormat.Tiff, Dpi = 24f } });

        string name = FormattableString.Invariant($"{compression}-{pixels}-{slides}");
        AssertDump(TiffTagDump.Of(stream.ToArray()), RepositoryFiles.Path($"tests/fixtures/raster/tiff/{name}.tagdump.txt"));
    }

    // The dumps live with the other raster fixtures, not beside the test.
    private static void AssertDump(string actual, string path)
    {
        if (SnapshotMode.IsUpdateMode())
        {
            File.WriteAllText(path, actual);
        }

        Assert.AreEqual(Snapshot.Normalize(File.ReadAllText(path)), Snapshot.Normalize(actual), path);
    }

    // A page with a grey ramp, two colors, a translucent bar and a slanted edge, which every conversion treats differently.
    private static RenderedImage Render(RasterOptions options, bool grey = false)
    {
        var builder = new DisplayListBuilder(new SizeF(Width, Height));
        var ramp = GradientStops.Create([new GradientStop(0f, new ColorF(0f, 0f, 0f, 1f)), new GradientStop(1f, new ColorF(1f, 1f, 1f, 1f))]);
        Fill(builder, new LinearGradientPaint(new PointF(0, 0), new PointF(Width, 0), ramp), (0, 0), (Width, 0), (Width, 16), (0, 16));
        Fill(builder, new SolidPaint(grey ? new ColorF(0.3f, 0.3f, 0.3f, 1f) : new ColorF(0.8f, 0.1f, 0.1f, 1f)), (0, 16), (16, 16), (16, Height), (0, Height));
        Fill(builder, new SolidPaint(grey ? new ColorF(0.6f, 0.6f, 0.6f, 1f) : new ColorF(0.1f, 0.6f, 0.2f, 1f)), (16, 16), (40, 16), (28, Height));
        return new ManagedRasterBackend().Render(builder.Build(), options with { Scale = options.Width is null ? 1f : null });
    }

    private static void Fill(DisplayListBuilder builder, Paint paint, params (float X, float Y)[] points)
    {
        PathBuilder path = new PathBuilder().MoveTo(new Vector2(points[0].X, points[0].Y));
        foreach ((float x, float y) in points.Skip(1))
        {
            _ = path.LineTo(new Vector2(x, y));
        }

        builder.FillPath(builder.AddPath(path.Close().ToPath()), builder.AddPaint(paint));
    }

    private static byte[] Rgba(RasterImage image, ReadOnlySpan<byte> palette)
    {
        using RasterImage converted = PixelConverter.Convert(image, PixelFormat.Rgba32, palette);
        byte[] bytes = new byte[converted.Width * converted.Height * 4];
        for (int y = 0; y < converted.Height; y++)
        {
            converted.GetRowSpan(y)[..(converted.Width * 4)].CopyTo(bytes.AsSpan(y * converted.Width * 4));
        }

        return bytes;
    }

    // One character for each pixel: its brightness in sixteen steps, so that a change can be reviewed.
    private static string Art(RenderedImage image)
    {
        byte[] pixels = Rgba(image.Pixels, image.Palette.Span);
        var text = new StringBuilder();
        for (int i = 0; i < pixels.Length; i += 4)
        {
            _ = text.Append("0123456789abcdef"[((pixels[i] * 299) + (pixels[i + 1] * 587) + (pixels[i + 2] * 114)) / 16000]);
            if (((i / 4) + 1) % image.Width == 0)
            {
                _ = text.Append('\n');
            }
        }

        return text.ToString();
    }
}
