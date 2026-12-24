// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Testing;

namespace PowerSharp.Imaging.Tests.Codecs.Png;

/// <summary>Tests of <see cref="ApngWriter"/> (T14.22.04, FR-IMG-234): files that the APNG reader of the decoder reads back.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-234")]
public sealed class ApngWriterTests
{
    [TestMethod]
    public void ThreeFrames_AreReadBackIdentically()
    {
        using RasterImage first = Noise(300, 200, 1);
        using RasterImage second = Noise(40, 30, 2);
        using RasterImage third = Noise(300, 200, 3);
        using var output = new MemoryStream();
        using (var writer = new ApngWriter(output, new PixelSize(300, 200), 3, new PngEncoderOptions(), loopCount: 4))
        {
            writer.AddFrame(first, TimeSpan.FromMilliseconds(125));
            writer.AddFrame(second, TimeSpan.FromSeconds(100), ApngDispose.Previous, ApngBlend.Source, new PixelPoint(7, 9));
            writer.AddFrame(third, TimeSpan.Zero, ApngDispose.Background);
            writer.Complete();
        }

        byte[] file = output.ToArray();
        for (int i = 0; i < 3; i++)
        {
            using var decoded = RasterImage.Decode(file, new DecodeOptions { FrameIndex = i, PreferredFormat = PixelFormat.Rgba32 });
            Assert.IsTrue(ImageSniffer.TryIdentify(file, out ImageInfo? info));
            Assert.AreEqual(3, info!.FrameCount);
            Assert.AreEqual(4, decoded.Metadata.LoopCount);
            CollectionAssert.AreEqual(
                new[] { TimeSpan.FromMilliseconds(125), TimeSpan.FromSeconds(100), TimeSpan.Zero },
                decoded.Metadata.FrameDelays.ToArray());
            for (int y = 0; y < 200; y++)
            {
                byte[] expected = (i == 2 ? third : first).GetRowSpan(y)[..1200].ToArray();
                if (i == 1 && y is >= 9 and < 39)
                {
                    second.GetRowSpan(y - 9)[..160].CopyTo(expected.AsSpan(28));
                }

                CollectionAssert.AreEqual(expected, decoded.GetRowSpan(y)[..1200].ToArray(), "Frame " + i + ", row " + y);
            }
        }
    }

    [TestMethod]
    public void Chunks_HaveSequenceNumbersWithoutGaps()
    {
        // Noise of this size needs several chunks of 256 KiB for each frame.
        using RasterImage frame = Noise(400, 400, 4);
        using var output = new MemoryStream();
        using (var writer = new ApngWriter(output, new PixelSize(400, 400), 2, new PngEncoderOptions(PngColorMode.Rgba)))
        {
            writer.AddFrame(frame, TimeSpan.FromMilliseconds(20));
            writer.AddFrame(frame, TimeSpan.FromMilliseconds(20), blend: ApngBlend.Over);
            writer.Complete();
        }

        byte[] file = output.ToArray();
        var names = new List<string>();
        uint sequence = 0;
        for (int at = 8; at < file.Length;)
        {
            int length = BinaryPrimitives.ReadInt32BigEndian(file.AsSpan(at));
            string name = System.Text.Encoding.ASCII.GetString(file, at + 4, 4);
            names.Add(name);
            Assert.IsLessThanOrEqualTo(256 * 1024, length);
            if (name is "fcTL" or "fdAT")
            {
                Assert.AreEqual(sequence++, BinaryPrimitives.ReadUInt32BigEndian(file.AsSpan(at + 8)));
            }

            at += length + 12;
        }

        Assert.AreEqual("IHDR sRGB acTL fcTL IDAT IDAT IDAT fcTL fdAT fdAT fdAT IEND", string.Join(' ', names));
    }

    [TestMethod]
    [DataRow(PngColorMode.Gray, 16, PixelFormat.Gray16)]
    [DataRow(PngColorMode.Rgb, 8, PixelFormat.Rgb24)]
    public void ColorModes_AreShared(PngColorMode mode, int depth, PixelFormat format)
    {
        using RasterImage frame = Noise(5, 4, 5);
        using var output = new MemoryStream();
        using (var writer = new ApngWriter(output, new PixelSize(5, 4), 2, new PngEncoderOptions(mode, depth)))
        {
            writer.AddFrame(frame, TimeSpan.Zero);
            writer.AddFrame(frame, TimeSpan.Zero);
            writer.Complete();
        }

        using var decoded = RasterImage.Decode(output.ToArray(), new DecodeOptions { PreferredFormat = format });
        Assert.HasCount(2, decoded.Metadata.FrameDelays);
    }

    [TestMethod]
    public void WrongUse_IsRefused()
    {
        using RasterImage frame = Noise(4, 4, 6);
        using RasterImage small = Noise(2, 2, 6);
        using var output = new MemoryStream();
        Assert.ThrowsExactly<ArgumentException>(() => new ApngWriter(output, new PixelSize(4, 4), 1, new PngEncoderOptions(PngColorMode.Palette)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new ApngWriter(output, new PixelSize(4, 4), 0, new PngEncoderOptions()));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new ApngWriter(output, new PixelSize(0, 4), 1, new PngEncoderOptions()));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new ApngWriter(output, new PixelSize(4, 4), 1, new PngEncoderOptions(), -1));

        using var writer = new ApngWriter(output, new PixelSize(4, 4), 2, new PngEncoderOptions());
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => writer.AddFrame(small, TimeSpan.Zero));
        writer.AddFrame(frame, TimeSpan.Zero);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => writer.AddFrame(small, TimeSpan.Zero, offset: new PixelPoint(3, 0)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => writer.AddFrame(small, TimeSpan.FromSeconds(-1)));
        Assert.ThrowsExactly<InvalidOperationException>(writer.Complete);
        writer.AddFrame(small, TimeSpan.Zero);
        Assert.ThrowsExactly<InvalidOperationException>(() => writer.AddFrame(small, TimeSpan.Zero));
        writer.Complete();
        Assert.ThrowsExactly<InvalidOperationException>(writer.Complete);
    }

    private static RasterImage Noise(int width, int height, int seed)
    {
        var image = RasterImage.Create(width, height, PixelFormat.Rgba32);
        var random = new Random(seed);
        for (int y = 0; y < height; y++)
        {
            random.NextBytes(image.GetRowSpan(y));
        }

        return image;
    }
}
