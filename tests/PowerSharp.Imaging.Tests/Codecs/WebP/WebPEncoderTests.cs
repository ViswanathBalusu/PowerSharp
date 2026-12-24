// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Security.Cryptography;
using PowerSharp.Imaging.Codecs.WebP;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Imaging.Tests.Codecs.WebP;

/// <summary>Tests of the WebP encoder (T14.22.03, FR-IMG-381). The files of the golden hashes were also decoded with dwebp of libwebp 1.6.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-381")]
public sealed class WebPEncoderTests
{
    [TestMethod]
    public void Lossy_Quality85_KeepsThePicture()
    {
        using RasterImage source = Picture(200, 120, alpha: false);
        byte[] file = Encode(source, 85);
        using var decoded = RasterImage.Decode(file);

        double psnr = Psnr(source, decoded);

        // The colours of this picture have sharp edges, which 4:2:0 cannot hold: cwebp 1.6 reaches 34.7 dB with quality 85 and 36.6 dB with 100.
        Assert.IsGreaterThanOrEqualTo(35.0, psnr);
        Assert.IsLessThan(200 * 120 * 3 / 5, file.Length);
    }

    [TestMethod]
    public void Lossy_HigherQuality_IsLargerAndCloser()
    {
        using RasterImage source = Picture(160, 96, alpha: false);
        long length = 0;
        double psnr = 0;
        foreach (int quality in new[] { 1, 30, 60, 85, 100 })
        {
            byte[] file = Encode(source, quality);
            using var decoded = RasterImage.Decode(file);
            double reached = Psnr(source, decoded);
            Assert.IsGreaterThan(length, file.Length, "Quality " + quality);
            Assert.IsGreaterThan(psnr, reached, "Quality " + quality);
            length = file.Length;
            psnr = reached;
        }
    }

    [TestMethod]
    [DataRow(1, 1)]
    [DataRow(16, 16)]
    [DataRow(17, 1)]
    [DataRow(3, 33)]
    [DataRow(47, 31)]
    public void Lossy_AnySize_KeepsAlphaExactly(int width, int height)
    {
        using RasterImage source = Picture(width, height, alpha: true);
        using var decoded = RasterImage.Decode(Encode(source, 90));

        Assert.AreEqual(width, decoded.Width);
        Assert.AreEqual(height, decoded.Height);
        Assert.AreEqual(PixelFormat.Rgba32, decoded.PixelFormat);
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                Assert.AreEqual(source.GetRowSpan(y)[(x * 4) + 3], decoded.GetRowSpan(y)[(x * 4) + 3]);
            }
        }
    }

    [TestMethod]
    public void Lossy_NoiseAtTheBestQuality_Decodes()
    {
        // Large coefficients of every category, and every mode.
        using var source = RasterImage.Create(64, 64, PixelFormat.Rgb24);
        var random = new Random(5);
        for (int y = 0; y < 64; y++)
        {
            Span<byte> row = source.GetRowSpan(y);
            random.NextBytes(row);
            for (int x = 0; x < row.Length && y < 32; x++)
            {
                row[x] = row[x] < 128 ? (byte)0 : (byte)255;
            }
        }

        // Gray noise has no chroma to lose, so what is left is the error of the quantizer.
        for (int y = 0; y < 64; y++)
        {
            Span<byte> row = source.GetRowSpan(y);
            for (int x = 0; x < 64; x++)
            {
                row[(x * 3) + 1] = row[(x * 3) + 2] = row[x * 3];
            }
        }

        using var decoded = RasterImage.Decode(Encode(source, 100));
        Assert.IsGreaterThanOrEqualTo(40.0, Psnr(source, decoded));
    }

    [TestMethod]
    [Requirement("NFR-IMG-010")]
    public void GoldenBytes_AreKept()
    {
        using RasterImage opaque = Picture(61, 43, alpha: false);
        using RasterImage translucent = Picture(61, 43, alpha: true);
        using var lossless = new MemoryStream();
        translucent.Encode(lossless, new WebPEncoderOptions());

        Assert.AreEqual("382d448a6746fd76e4f559a81bfa612d69e4b18f4deb63b2fc7bc2cc347e6c72", Hash(Encode(opaque, 85)));
        Assert.AreEqual("b687aaf977f5d638f780ef149545f013669d8e9ee23d1d4fa20360f53b223ccb", Hash(Encode(translucent, 40)));
        Assert.AreEqual("78f3bfa5272fb8d677c666be4b191effe2f85207b5d245c3b34e290939ff6b8c", Hash(lossless.ToArray()));
    }

    [TestMethod]
    public void Lossy_WithProfile_KeepsIt()
    {
        using RasterImage source = Picture(20, 20, alpha: true);
        source.SetProfile(IccProfile.SrgbV2);
        using var output = new MemoryStream();
        source.Encode(output, new WebPEncoderOptions { Lossless = false });
        byte[] file = output.ToArray();
        using var decoded = RasterImage.Decode(file);

        Assert.AreEqual(file.Length, BitConverter.ToInt32(file, 4) + 8);
        Assert.IsTrue(decoded.Metadata.IccProfile.Span.SequenceEqual(IccProfile.SrgbV2.Data.Span));
    }

    [TestMethod]
    [DataRow(0, 127)]
    [DataRow(50, 45)]
    [DataRow(85, 7)]
    [DataRow(100, 0)]
    public void Quality_ChoosesTheQuantizer(int quality, int quantizer)
    {
        Assert.AreEqual(quantizer, Vp8Encoder.QuantizerOf(quality));
    }

    [TestMethod]
    [DataRow(true, 16385)]
    [DataRow(false, 16384)]
    public void TooWide_IsRefused(bool lossless, int width)
    {
        using var source = RasterImage.Create(width, 1, PixelFormat.Gray8);
        using var output = new MemoryStream();

        Assert.ThrowsExactly<UnsupportedFormatException>(() => source.Encode(output, new WebPEncoderOptions { Lossless = lossless }));
        Assert.AreEqual(0, output.Length);
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(101)]
    public void Quality_OutOfRange_IsRefused(int quality)
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new WebPEncoderOptions { Quality = quality });
    }

    internal static RasterImage Picture(int width, int height, bool alpha)
    {
        // Integer waves, an edge, a disc and some texture, so that no floating-point function decides a golden byte.
        var image = RasterImage.Create(width, height, alpha ? PixelFormat.Rgba32 : PixelFormat.Rgb24);
        int bytes = alpha ? 4 : 3;
        for (int y = 0; y < height; y++)
        {
            Span<byte> row = image.GetRowSpan(y);
            for (int x = 0; x < width; x++)
            {
                int wave = Math.Abs(((x + (y * 2)) % 128) - 64) * 3;
                int dx = x - (width / 2);
                int dy = y - (height / 2);
                bool inside = (dx * dx) + (dy * dy) < height * height / 9;
                int texture = ((x * 7) ^ (y * 5)) & 7;
                row[x * bytes] = (byte)(inside ? 200 - (wave / 4) : 30 + wave);
                row[(x * bytes) + 1] = (byte)(inside ? 90 + texture : 60 + (wave / 2) + texture);
                row[(x * bytes) + 2] = (byte)(inside ? 60 : 200 - wave + texture);
                if (alpha)
                {
                    row[(x * 4) + 3] = (byte)(inside ? 255 : (x * 5) + y);
                }
            }
        }

        return image;
    }

    private static byte[] Encode(RasterImage image, int quality)
    {
        using var output = new MemoryStream();
        image.Encode(output, new WebPEncoderOptions { Lossless = false, Quality = quality });
        return output.ToArray();
    }

    private static string Hash(byte[] data)
    {
        return Convert.ToHexStringLower(SHA256.HashData(data));
    }

    private static double Psnr(RasterImage expected, RasterImage actual)
    {
        byte[] a = WebPTestData.Rgba(expected);
        byte[] b = WebPTestData.Rgba(actual);
        double sum = 0;
        for (int i = 0; i < a.Length; i++)
        {
            sum += (a[i] - b[i]) * (a[i] - b[i]);
        }

        // Alpha is equal and does not count.
        return 10 * Math.Log10(255.0 * 255.0 * (a.Length * 3 / 4) / Math.Max(sum, 1));
    }
}
