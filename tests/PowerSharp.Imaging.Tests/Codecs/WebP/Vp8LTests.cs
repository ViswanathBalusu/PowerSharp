// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Imaging.Codecs;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Testing;

namespace PowerSharp.Imaging.Tests.Codecs.WebP;

/// <summary>Lossless WebP files against the pixels another decoder gives for them, and the encoder (T14.22.01, FR-IMG-380, FR-IMG-381).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-380")]
public sealed class Vp8LTests
{
    [TestMethod]
    [DataRow("lossless", 31, 21, PixelFormat.Rgb24)]
    [DataRow("losslessAlpha", 23, 17, PixelFormat.Rgba32)]
    [DataRow("two", 27, 13, PixelFormat.Rgb24)]
    [DataRow("nine", 27, 13, PixelFormat.Rgb24)]
    [DataRow("sixty", 48, 24, PixelFormat.Rgb24)]
    public void Decode_LosslessFile_GivesTheExactPixels(string name, int width, int height, PixelFormat format)
    {
        (string file, string pixels) = name switch
        {
            "lossless" => (WebPFixtures.LosslessFile, WebPFixtures.LosslessPixels),
            "losslessAlpha" => (WebPFixtures.LosslessAlphaFile, WebPFixtures.LosslessAlphaPixels),
            "two" => (WebPFixtures.TwoFile, WebPFixtures.TwoPixels),
            "nine" => (WebPFixtures.NineFile, WebPFixtures.NinePixels),
            _ => (WebPFixtures.SixtyFile, WebPFixtures.SixtyPixels),
        };

        using var image = RasterImage.Decode(WebPTestData.File(file));

        Assert.AreEqual(width, image.Width);
        Assert.AreEqual(height, image.Height);
        Assert.AreEqual(format, image.PixelFormat);
        WebPTestData.AssertClose(WebPTestData.Inflate(pixels), WebPTestData.Rgba(image), 0);
    }

    [TestMethod]
    public void Decode_Stream_GivesTheSamePixels()
    {
        using var stream = new MemoryStream(WebPTestData.File(WebPFixtures.SixtyFile));

        using var image = RasterImage.Decode(stream);

        WebPTestData.AssertClose(WebPTestData.Inflate(WebPFixtures.SixtyPixels), WebPTestData.Rgba(image), 0);
    }

    [TestMethod]
    [DataRow(1, 1)]
    [DataRow(1, 300)]
    [DataRow(5000, 3)]
    [DataRow(67, 41)]
    [Requirement("FR-IMG-381")]
    public void Encode_ThenDecode_KeepsEveryPixel(int width, int height)
    {
        using var source = RasterImage.Create(width, height, PixelFormat.Rgba32);
        for (int y = 0; y < height; y++)
        {
            Span<byte> row = source.GetRowSpan(y);
            for (int x = 0; x < width; x++)
            {
                // Flat areas, a gradient and noise, with every value of alpha.
                row[x * 4] = (byte)(x < width / 2 ? 7 : x);
                row[(x * 4) + 1] = (byte)(x * y * 31);
                row[(x * 4) + 2] = (byte)y;
                row[(x * 4) + 3] = (byte)(y % 3 == 0 ? 255 : x + y);
            }
        }

        using var output = new MemoryStream();
        source.Encode(output, new WebPEncoderOptions());
        using var decoded = RasterImage.Decode(output.ToArray());

        CollectionAssert.AreEqual(WebPTestData.Rgba(source), WebPTestData.Rgba(decoded));
    }

    [TestMethod]
    [Requirement("FR-IMG-381")]
    public void EncoderOptions_LossyIsRefused()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(static () => new WebPEncoderOptions { Lossless = false });
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(11)]
    [DataRow(30)]
    [DataRow(200)]
    public void Decode_TruncatedFile_Throws(int length)
    {
        byte[] data = WebPTestData.File(WebPFixtures.LosslessFile)[..length];

        Assert.Throws<PowerSharp.Primitives.Diagnostics.PowerSharpException>(() => ImageCodecTable.Default.GetDecoder(ImageFormat.WebP)!.Decode(data, DecodeRequest.Create(null, default)));
    }

    [TestMethod]
    public void Decode_EveryDamagedByte_ThrowsOrGivesAnImage()
    {
        byte[] original = WebPTestData.File(WebPFixtures.NineFile);
        IImageDecoder decoder = ImageCodecTable.Default.GetDecoder(ImageFormat.WebP)!;
        for (int i = 0; i < original.Length; i++)
        {
            byte[] data = [.. original];
            data[i] ^= 0x5A;
            try
            {
                using var request = DecodeRequest.Create(null, default);
                decoder.Decode(data, request).Dispose();
            }
            catch (PowerSharp.Primitives.Diagnostics.PowerSharpException)
            {
                // A refusal is what damaged data may give.
            }
        }
    }

    [TestMethod]
    [Requirement("FR-IMG-193")]
    public void Decode_GifWithNoSizeAnywhere_IsRefused()
    {
        // A logical screen and one image of zero by zero pixels; fuzzing this file format beside WebP found it.
        byte[] data = [.. "GIF89a"u8, 0, 0, 0, 0, 0, 0, 0, 0x2C, 0, 0, 0, 0, 0, 0, 0, 0, 0, 2, 1, 0, 0, 0x3B];

        Assert.Throws<PowerSharp.Primitives.Diagnostics.PowerSharpException>(() => RasterImage.Decode(data));
    }

    [TestMethod]
    [Requirement("FR-IMG-195")]
    public void Decode_HugeImageInFewBytes_IsRefusedByTheMemoryBudgetBeforeItIsAllocated()
    {
        // An animation on a canvas of 16384 by 16384 pixels, which composing keeps three times over.
        byte[] data =
        [
            .. "RIFF"u8, 72, 0, 0, 0, .. "WEBP"u8,
            .. "VP8X"u8, 10, 0, 0, 0, 0x02, 0, 0, 0, 0xFF, 0x3F, 0, 0xFF, 0x3F, 0,
            .. "ANIM"u8, 6, 0, 0, 0, 0, 0, 0, 0, 0, 0,
            .. "ANMF"u8, 30, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 100, 0, 0, 0,
            .. "VP8L"u8, 5, 0, 0, 0, 0x2F, 0, 0, 0, 0, 0,
        ];

        _ = Assert.ThrowsExactly<PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException>(() => RasterImage.Decode(data));
    }
}
