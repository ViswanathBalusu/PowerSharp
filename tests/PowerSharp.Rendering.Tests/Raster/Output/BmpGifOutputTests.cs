// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Text;
using PowerSharp.Imaging;
using PowerSharp.Imaging.Processing;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Raster;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Raster.Output;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-RAS-003")]
[Requirement("SR-RAS-004")]
public sealed class BmpGifOutputTests
{
    // 32 x 16 pixels: the left half red, the right half white or transparent.
    private static byte[] Encode(RasterFormat format, RasterPixelFormat pixels, bool transparent = false, RasterFormat? rendered = null)
    {
        ColorF? background = transparent ? null : new ColorF(1f, 1f, 1f, 1f);
        var options = new RasterOptions { Format = rendered ?? format, PixelFormat = pixels, Background = transparent ? RasterBackground.Transparent : RasterBackground.Page };
        using RenderedImage image = new ManagedRasterBackend().Render(
            OutputPages.Page(24f, 12f, background, (new RectangleF(0f, 0f, 12f, 12f), new ColorF(1f, 0f, 0f, 1f))),
            options);
        return image.Encode(format).ToArray();
    }

    private static (string Left, string Right) Corners(byte[] file)
    {
        using var decoded = RasterImage.Decode(file);
        Assert.AreEqual((32, 16), (decoded.Width, decoded.Height));
        using RasterImage rgba = PixelConverter.Convert(decoded, PixelFormat.Rgba32, default);
        ReadOnlySpan<byte> row = rgba.GetRowSpan(15);
        return (Convert.ToHexString(row[..4]), Convert.ToHexString(row[^4..]));
    }

    // The labels of the extensions of a GIF file.
    private static List<byte> Extensions(byte[] gif)
    {
        var labels = new List<byte>();
        int at = 13 + ((gif[10] & 0x80) != 0 ? 3 << ((gif[10] & 7) + 1) : 0);
        while (gif[at] == 0x21)
        {
            labels.Add(gif[at + 1]);
            at += 2;
            while (gif[at] != 0)
            {
                at += gif[at] + 1;
            }

            at++;
        }

        Assert.AreEqual(0x2C, gif[at], "The picture follows.");
        Assert.AreEqual(0, gif[at + 9] & 0x80, "It has no palette of its own.");
        return labels;
    }

    [TestMethod]
    [DataRow(RasterPixelFormat.Rgba32, 124, 32)]
    [DataRow(RasterPixelFormat.Rgb24, 40, 24)]
    [DataRow(RasterPixelFormat.Gray8, 40, 8)]
    [DataRow(RasterPixelFormat.Indexed8, 40, 8)]
    [DataRow(RasterPixelFormat.Indexed4, 40, 4)]
    [DataRow(RasterPixelFormat.Indexed1, 40, 1)]
    public void Bmp_HeaderAndBits(RasterPixelFormat pixels, int headerSize, int bits)
    {
        byte[] file = Encode(RasterFormat.Bmp, pixels);
        Assert.AreEqual((headerSize, bits), (BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(14)), BinaryPrimitives.ReadUInt16LittleEndian(file.AsSpan(28))));

        // 96 / 0.0254 = 3779.5.
        Assert.AreEqual((3780, 3780), (BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(38)), BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(42))));
        if (headerSize == 124)
        {
            Assert.AreEqual((0xFF000000u, 0x73524742u), (BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(14 + 52)), BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(14 + 56))));
        }

        // Red has the grey 77, which is black at the threshold.
        string left = pixels switch { RasterPixelFormat.Gray8 => "4D4D4DFF", RasterPixelFormat.Indexed1 => "000000FF", _ => "FF0000FF" };
        Assert.AreEqual((left, "FFFFFFFF"), Corners(file));
    }

    [TestMethod]
    public void Bmp_KeepsAlphaIn32BitsOnly()
    {
        Assert.AreEqual(("FF0000FF", "00000000"), Corners(Encode(RasterFormat.Bmp, RasterPixelFormat.Rgba32, transparent: true)));
        Assert.AreEqual(("FF0000FF", "FFFFFFFF"), Corners(Encode(RasterFormat.Bmp, RasterPixelFormat.Indexed8, transparent: true)));
        Assert.AreEqual(("FF0000FF", "FFFFFFFF"), Corners(Encode(RasterFormat.Bmp, RasterPixelFormat.Indexed8, transparent: true, rendered: RasterFormat.Png)));
    }

    [TestMethod]
    [DataRow(RasterPixelFormat.Rgba32)]
    [DataRow(RasterPixelFormat.Gray8)]
    [DataRow(RasterPixelFormat.Indexed4)]
    [DataRow(RasterPixelFormat.Indexed1)]
    public void Gif_OfAnOpaquePage_HasNoExtension(RasterPixelFormat pixels)
    {
        byte[] file = Encode(RasterFormat.Gif, pixels);
        Assert.AreEqual("GIF89a", Encoding.ASCII.GetString(file, 0, 6));
        Assert.AreNotEqual(0, file[10] & 0x80, "The palette is global.");
        Assert.AreEqual("", string.Join(' ', Extensions(file)));
        Assert.AreEqual("FFFFFFFF", Corners(file).Right);
    }

    [TestMethod]
    [DataRow(RasterFormat.Gif)]
    [DataRow(RasterFormat.Png)]
    public void Gif_OfATransparentPage_HasTheGraphicControlExtension(RasterFormat rendered)
    {
        byte[] file = Encode(RasterFormat.Gif, RasterPixelFormat.Rgba32, transparent: true, rendered);
        Assert.AreEqual("249", string.Join(' ', Extensions(file)));
        (string left, string right) = Corners(file);
        Assert.AreEqual(("FF0000FF", "00"), (left, right[6..]));
    }
}
