// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Imaging.Codecs;
using PowerSharp.Imaging.Codecs.Jpeg;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Testing;

namespace PowerSharp.Imaging.Tests.Codecs.Jpeg;

/// <summary>Tests of cropping in the DCT domain (FR-IMG-138) and of the progressive encoder (FR-IMG-275), T14.29.04.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class LosslessCropTests
{
    private static RasterImage Picture(int width, int height, PixelFormat format = PixelFormat.Rgb24)
    {
        var image = RasterImage.Create(width, height, format);
        int step = format.GetBytesPerPixel();
        for (int y = 0; y < height; y++)
        {
            Span<byte> row = image.GetRowSpan(y);
            for (int x = 0; x < width; x++)
            {
                int noise = (int)(((uint)x * 73856093u) ^ ((uint)y * 19349663u)) & 31;
                for (int c = 0; c < step; c++)
                {
                    int value = ((x * (c + 2)) + (y * (4 - c)) + ((((x / 13) + (y / 11) + c) % 3) * 40) + noise) % 256;
                    row[(x * step) + c] = (byte)value;
                }
            }
        }

        return image;
    }

    private static byte[] Encode(RasterImage image, JpegEncoderOptions options)
    {
        using var output = new MemoryStream();
        image.Encode(output, options);
        return output.ToArray();
    }

    private static byte[]? Crop(byte[] file, PixelRect region, out PixelRect kept)
    {
        using var request = DecodeRequest.Create(new DecodeOptions(), CancellationToken.None);
        return JpegLosslessCrop.TryCrop(file, region, request, out kept);
    }

    private static void AssertSamePixels(RasterImage whole, RasterImage part, PixelRect region, PixelRect kept)
    {
        int step = whole.PixelFormat.GetBytesPerPixel();
        Assert.AreEqual(whole.PixelFormat, part.PixelFormat);
        Assert.AreEqual((kept.Width, kept.Height), (part.Width, part.Height));
        for (int y = 0; y < region.Height; y++)
        {
            ReadOnlySpan<byte> expected = whole.GetRowSpan(region.Y + y).Slice(region.X * step, region.Width * step);
            ReadOnlySpan<byte> actual = part.GetRowSpan(region.Y - kept.Y + y).Slice((region.X - kept.X) * step, region.Width * step);
            Assert.IsTrue(expected.SequenceEqual(actual), $"{region} from {kept}, row {y}");
        }
    }

    [TestMethod]
    [Requirement("FR-IMG-138")]
    [DataRow(ChromaSubsampling.Yuv444, false)]
    [DataRow(ChromaSubsampling.Yuv422, false)]
    [DataRow(ChromaSubsampling.Yuv420, false)]
    [DataRow(ChromaSubsampling.Yuv420, true)]
    public void TryCrop_AnyRegion_KeepsItsPixels(ChromaSubsampling subsampling, bool progressive)
    {
        using RasterImage picture = Picture(139, 101);
        byte[] file = Encode(picture, new JpegEncoderOptions(Quality: 80, Subsampling: subsampling) { Progressive = progressive });
        using var whole = RasterImage.Decode(file);
        int mcuWidth = subsampling == ChromaSubsampling.Yuv444 ? 8 : 16;
        int mcuHeight = subsampling == ChromaSubsampling.Yuv420 ? 16 : 8;
        var random = new Random(29);
        PixelRect[] regions =
        [
            new(16, 16, 32, 32), new(32, 0, 107, 101), new(0, 48, 139, 16), new(138, 100, 1, 1), new(0, 0, 1, 1), new(15, 15, 2, 2),
            .. Enumerable.Range(0, 40).Select(_ =>
            {
                int x = random.Next(139);
                int y = random.Next(101);
                return new PixelRect(x, y, 1 + random.Next(Math.Min(70, 139 - x)), 1 + random.Next(Math.Min(60, 101 - y)));
            }),
        ];
        foreach (PixelRect region in regions)
        {
            byte[]? cropped = Crop(file, region, out PixelRect kept);

            Assert.IsNotNull(cropped, region.ToString());
            Assert.AreEqual(0, kept.X % mcuWidth);
            Assert.AreEqual(0, kept.Y % mcuHeight);
            Assert.IsTrue(kept.X <= region.X && kept.Y <= region.Y && kept.X + kept.Width >= region.X + region.Width && kept.Y + kept.Height >= region.Y + region.Height, $"{kept}");
            Assert.IsLessThan(region.Width + (4 * mcuWidth), kept.Width);
            var sink = new CollectingDiagnosticsSink();
            using var part = RasterImage.Decode(cropped, new DecodeOptions { Diagnostics = sink });
            Assert.IsEmpty(sink.Diagnostics);
            AssertSamePixels(whole, part, region, kept);
            Assert.IsTrue(ImageSniffer.TryIdentify(cropped, out ImageInfo? info));
            Assert.AreEqual(progressive, info!.IsInterlacedOrProgressive);
        }
    }

    [TestMethod]
    [Requirement("FR-IMG-138")]
    public void TryCrop_ArithmeticProgressiveFile_IsCropped()
    {
        byte[] file = Convert.FromBase64String(JpegArithmeticFixtures.ArithmeticProgressive);
        var region = new PixelRect(18, 2, 10, 9);
        using var whole = RasterImage.Decode(file);

        byte[]? cropped = Crop(file, region, out PixelRect kept);

        Assert.IsNotNull(cropped);
        Assert.AreEqual(new PixelRect(16, 0, 16, 16), kept);
        using var part = RasterImage.Decode(cropped);
        AssertSamePixels(whole, part, region, kept);
    }

    [TestMethod]
    [Requirement("FR-IMG-138")]
    public void TryCrop_KeepsTheResolutionAndLeavesOutTheRest()
    {
        using RasterImage picture = Picture(64, 64, PixelFormat.Gray8);
        byte[] plain = Encode(picture, new JpegEncoderOptions(Dpi: 150));
        byte[] file = [.. plain[..20], .. JpegBytes.Com("a comment about the whole picture"), .. plain[20..]];

        byte[]? cropped = Crop(file, new PixelRect(8, 8, 8, 8), out PixelRect kept);

        Assert.IsNotNull(cropped);
        Assert.AreEqual(new PixelRect(8, 8, 8, 8), kept);
        using var part = RasterImage.Decode(cropped);
        Assert.AreEqual(150.0, part.DpiX);
        Assert.AreEqual(-1, cropped.AsSpan().IndexOf("comment"u8));
    }

    [TestMethod]
    [Requirement("FR-IMG-138")]
    public void TryCrop_WhatCannotBeCut_GivesNull()
    {
        using RasterImage picture = Picture(64, 48);
        byte[] file = Encode(picture, new JpegEncoderOptions());

        Assert.IsNull(Crop(file, new PixelRect(1, 1, 62, 46), out _), "the kept region is the whole image");
        Assert.IsNull(Crop(file[..(file.Length * 2 / 3)], new PixelRect(0, 0, 8, 8), out _), "damaged");
        Assert.IsNull(Crop(Convert.FromBase64String(JpegArithmeticFixtures.Lossless), new PixelRect(0, 0, 8, 8), out _), "lossless");
        Assert.IsNull(Crop(Convert.FromBase64String(JpegArithmeticFixtures.Gray12), new PixelRect(0, 0, 8, 8), out _), "12 bits");
        Assert.ThrowsExactly<ArgumentException>(() => Crop(file, new PixelRect(60, 0, 8, 8), out _));
    }

    [TestMethod]
    [Requirement("FR-IMG-275")]
    [DataRow(ChromaSubsampling.Yuv444, 0)]
    [DataRow(ChromaSubsampling.Yuv422, 5)]
    [DataRow(ChromaSubsampling.Yuv420, 0)]
    [DataRow(ChromaSubsampling.Yuv420, 3)]
    public void Encode_Progressive_HasThePixelsOfTheBaselineFile(ChromaSubsampling subsampling, int restartInterval)
    {
        foreach (int quality in new[] { 15, 75, 98, 100 })
        {
            using RasterImage picture = Picture(139, 101);
            var options = new JpegEncoderOptions(quality, subsampling, RestartInterval: restartInterval);

            byte[] file = Encode(picture, options with { Progressive = true });

            AssertDecodesLike(Encode(picture, options), file);
            Assert.AreEqual("0-0:0/1 1-5:0/2 1-63:0/1 1-63:0/1 6-63:0/2 1-63:2/1 0-0:1/0 1-63:1/0 1-63:1/0 1-63:1/0", Scans(file));
        }
    }

    [TestMethod]
    [Requirement("FR-IMG-275")]
    public void Encode_ProgressiveGray_HasTheScansOfTheLuma()
    {
        using RasterImage picture = Picture(139, 101, PixelFormat.Gray8);
        var options = new JpegEncoderOptions(75);

        byte[] file = Encode(picture, options with { Progressive = true });

        AssertDecodesLike(Encode(picture, options), file);
        Assert.AreEqual("0-0:0/1 1-5:0/2 6-63:0/2 1-63:2/1 0-0:1/0 1-63:1/0", Scans(file));
    }

    [TestMethod]
    [Requirement("FR-IMG-275")]
    public void Encode_ProgressiveFlatImage_CodesRunsOfEmptyBlocks()
    {
        // 263,169 blocks without AC values: longer than the longest run of 32,767 blocks.
        using var image = RasterImage.Create(4104, 4104, PixelFormat.Gray8);

        byte[] file = Encode(image, new JpegEncoderOptions { Progressive = true });

        // Of every block there are only the first bit of the DC value and the two that refine it, a scan each of 1 bits with stuffed zeros at the worst.
        Assert.IsLessThan((513 * 513 / 8 * 3) + 1_000, file.Length);
        AssertDecodesLike(Encode(image, new JpegEncoderOptions()), file);
    }

    private static void AssertDecodesLike(byte[] baseline, byte[] progressive)
    {
        var sink = new CollectingDiagnosticsSink();
        using var expected = RasterImage.Decode(baseline);
        using var actual = RasterImage.Decode(progressive, new DecodeOptions { Diagnostics = sink });
        Assert.IsEmpty(sink.Diagnostics);
        var all = new PixelRect(0, 0, expected.Width, expected.Height);
        AssertSamePixels(expected, actual, all, all);
    }

    private static string Scans(byte[] file)
    {
        using var request = DecodeRequest.Create(new DecodeOptions(), CancellationToken.None);
        var reader = new JpegMarkerReader(file, request);
        var scans = new List<string>();
        while (reader.TryReadScan(out JpegScan? scan))
        {
            scans.Add($"{scan!.SpectralStart}-{scan.SpectralEnd}:{scan.ApproximationHigh}/{scan.ApproximationLow}");
        }

        return string.Join(' ', scans);
    }
}
