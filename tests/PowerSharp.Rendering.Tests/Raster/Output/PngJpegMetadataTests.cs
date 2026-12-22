// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using PowerSharp.Imaging;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Raster;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Raster.Output;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-RAS-001")]
[Requirement("SR-RAS-002")]
[Requirement("FR-RAS-284")]
public sealed class PngJpegMetadataTests
{
    private static byte[] Encode(RasterOptions options, bool transparent = false)
    {
        ColorF? background = transparent ? null : new ColorF(1f, 1f, 1f, 1f);
        using RenderedImage image = new ManagedRasterBackend().Render(
            OutputPages.Page(24f, 12f, background, (new RectangleF(0f, 0f, 10f, 10f), new ColorF(1f, 0f, 0f, 1f))),
            transparent ? options with { Background = RasterBackground.Transparent } : options);
        return image.Encode().ToArray();
    }

    private static List<(string Type, byte[] Data)> Chunks(byte[] png)
    {
        var chunks = new List<(string, byte[])>();
        for (int at = 8; at < png.Length;)
        {
            int length = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(at));
            chunks.Add((Encoding.ASCII.GetString(png, at + 4, 4), png[(at + 8)..(at + 8 + length)]));
            at += length + 12;
        }

        return chunks;
    }

    // The marker segments of a JPEG file before its scan.
    private static List<(byte Marker, byte[] Data)> Segments(byte[] jpeg)
    {
        var segments = new List<(byte, byte[])>();
        for (int at = 2; jpeg[at + 1] != 0xDA;)
        {
            int length = BinaryPrimitives.ReadUInt16BigEndian(jpeg.AsSpan(at + 2));
            segments.Add((jpeg[at + 1], jpeg[(at + 4)..(at + 2 + length)]));
            at += length + 2;
        }

        return segments;
    }

    [TestMethod]
    [DataRow(RasterPixelFormat.Rgba32, false, "IHDR sRGB pHYs IDAT IEND")]
    [DataRow(RasterPixelFormat.Rgb24, false, "IHDR sRGB pHYs IDAT IEND")]
    [DataRow(RasterPixelFormat.Gray8, false, "IHDR sRGB pHYs IDAT IEND")]
    [DataRow(RasterPixelFormat.Indexed8, false, "IHDR sRGB pHYs PLTE IDAT IEND")]
    [DataRow(RasterPixelFormat.Indexed1, false, "IHDR sRGB pHYs PLTE IDAT IEND")]
    [DataRow(RasterPixelFormat.Indexed8, true, "IHDR sRGB pHYs PLTE tRNS IDAT IEND")]
    public void Png_HasOnlyTheChunksOfTheSpec(RasterPixelFormat pixels, bool transparent, string expected)
    {
        List<(string Type, byte[] Data)> chunks = Chunks(Encode(new RasterOptions { PixelFormat = pixels }, transparent));

        CollectionAssert.AreEquivalent(expected.Split(' '), chunks.Select(static chunk => chunk.Type).Distinct().ToArray());
        CollectionAssert.AreEqual(new byte[] { 0 }, chunks.Single(static chunk => chunk.Type == "sRGB").Data);

        // 96 / 0.0254 = 3779.5 pixels per metre, which is 0x0EC4.
        CollectionAssert.AreEqual(new byte[] { 0, 0, 0x0E, 0xC4, 0, 0, 0x0E, 0xC4, 1 }, chunks.Single(static chunk => chunk.Type == "pHYs").Data);
    }

    [TestMethod]
    [DataRow(96f, 96)]
    [DataRow(150f, 150)]
    public void Jpeg_HasTheDensity_AndNoExifOrComment(float dpi, int density)
    {
        List<(byte Marker, byte[] Data)> segments = Segments(Encode(new RasterOptions { Format = RasterFormat.Jpeg, PixelFormat = RasterPixelFormat.Rgb24, Dpi = dpi }));
        (byte marker, byte[] jfif) = segments[0];
        Assert.AreEqual((0xE0, "JFIF\0", 1), (marker, Encoding.ASCII.GetString(jfif, 0, 5), jfif[7]));
        Assert.AreEqual((density, density), (BinaryPrimitives.ReadUInt16BigEndian(jfif.AsSpan(8)), BinaryPrimitives.ReadUInt16BigEndian(jfif.AsSpan(10))));
        Assert.IsFalse(segments.Any(static segment => segment.Marker is 0xE1 or 0xFE));
    }

    [TestMethod]
    [DataRow(89, 0x22)]
    [DataRow(90, 0x11)]
    public void Jpeg_KeepsTheChromaFromQuality90(int quality, int lumaSampling)
    {
        byte[] file = Encode(new RasterOptions { Format = RasterFormat.Jpeg, PixelFormat = RasterPixelFormat.Rgb24, JpegQuality = quality });
        byte[] frame = Segments(file).Single(static segment => segment.Marker is >= 0xC0 and <= 0xC2).Data;
        Assert.AreEqual((lumaSampling, 0x11, 0x11), (frame[7], frame[10], frame[13]));
        using var decoded = RasterImage.Decode(file);
        Assert.AreEqual((32, 16), (decoded.Width, decoded.Height));
    }
}
