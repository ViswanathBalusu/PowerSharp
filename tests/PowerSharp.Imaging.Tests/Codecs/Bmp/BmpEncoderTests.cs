// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using PowerSharp.Imaging.Processing;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Testing;

namespace PowerSharp.Imaging.Tests.Codecs.Bmp;

/// <summary>Tests of the BMP encoder (T14.04.04, FR-IMG-320): every bit depth round-trips, and the header fields and bytes are as the format says.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-320")]
public sealed class BmpEncoderTests
{
    [TestMethod]
    public void TwentyFourBits_TinyImage_HasExactBytes()
    {
        using var image = RasterImage.Create(1, 2, PixelFormat.Rgb24);
        new byte[] { 1, 2, 3 }.CopyTo(image.GetRowSpan(0));
        new byte[] { 4, 5, 6 }.CopyTo(image.GetRowSpan(1));

        byte[] expected =
        [
            0x42, 0x4D, 62, 0, 0, 0, 0, 0, 0, 0, 54, 0, 0, 0,
            40, 0, 0, 0, 1, 0, 0, 0, 2, 0, 0, 0, 1, 0, 24, 0, 0, 0, 0, 0, 8, 0, 0, 0,
            0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
            6, 5, 4, 0,
            3, 2, 1, 0,
        ];
        CollectionAssert.AreEqual(expected, Encode(image, new BmpEncoderOptions()));
    }

    [TestMethod]
    [DataRow(BmpBitsPerPixel.Bpp1, 2)]
    [DataRow(BmpBitsPerPixel.Bpp4, 16)]
    [DataRow(BmpBitsPerPixel.Bpp8, 200)]
    [DataRow(BmpBitsPerPixel.Bpp24, 1000)]
    [DataRow(BmpBitsPerPixel.Bpp32, 1000)]
    public void EveryDepth_RoundTripsLosslessly(BmpBitsPerPixel bits, int colours)
    {
        PixelFormat format = bits == BmpBitsPerPixel.Bpp32 ? PixelFormat.Rgba32 : PixelFormat.Rgb24;
        using var image = RasterImage.Create(37, 29, format);
        int channels = format == PixelFormat.Rgba32 ? 4 : 3;
        for (int y = 0; y < image.Height; y++)
        {
            Span<byte> row = image.GetRowSpan(y);
            for (int x = 0; x < image.Width; x++)
            {
                int c = ((y * image.Width) + x) % colours;
                row[x * channels] = (byte)c;
                row[(x * channels) + 1] = (byte)(c * 7);
                row[(x * channels) + 2] = (byte)(c >> 2);
                if (channels == 4)
                {
                    row[(x * channels) + 3] = (byte)(x * 8);
                }
            }
        }

        byte[] data = Encode(image, new BmpEncoderOptions(bits));
        Assert.AreEqual((ushort)bits, BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(28)));
        Assert.AreEqual(bits == BmpBitsPerPixel.Bpp32 ? 124 : 40, BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(14)));
        Assert.AreEqual((uint)data.Length, BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(2)));
        CollectionAssert.AreEqual(data, Encode(image, new BmpEncoderOptions(bits)));

        using var decoded = RasterImage.Decode(data);
        for (int y = 0; y < image.Height; y++)
        {
            byte[] actual = new byte[image.Width * 4];
            PixelConverter.ConvertRow(decoded.GetRowSpan(y), decoded.PixelFormat, actual, PixelFormat.Rgba32, image.Width);
            byte[] wanted = new byte[image.Width * 4];
            PixelConverter.ConvertRow(image.GetRowSpan(y), format, wanted, PixelFormat.Rgba32, image.Width);
            CollectionAssert.AreEqual(wanted, actual, $"row {y}");
        }
    }

    [TestMethod]
    public void Resolution_IsWrittenInPixelsPerMetre()
    {
        using var image = RasterImage.Create(2, 2, PixelFormat.Gray8);
        byte[] data = Encode(image, new BmpEncoderOptions(Dpi: 254));
        Assert.AreEqual(10_000, BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(38)));
        using var decoded = RasterImage.Decode(data);
        Assert.AreEqual(254.0, decoded.DpiX, 1e-9);
    }

    [TestMethod]
    public void IndexedSource_IsRefused()
    {
        using var image = RasterImage.Create(2, 2, PixelFormat.Indexed8);
        using var output = new MemoryStream();
        Assert.ThrowsExactly<UnsupportedFormatException>(() => image.Encode(output, new BmpEncoderOptions()));
    }

    private static byte[] Encode(RasterImage image, BmpEncoderOptions options)
    {
        using var output = new MemoryStream();
        image.Encode(output, options);
        return output.ToArray();
    }
}
