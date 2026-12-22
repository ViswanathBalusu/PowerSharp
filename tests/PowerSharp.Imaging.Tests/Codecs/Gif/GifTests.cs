// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Imaging.Processing;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Testing;

namespace PowerSharp.Imaging.Tests.Codecs.Gif;

/// <summary>
/// Tests of the GIF codec (T14.04.01, T14.04.02, FR-IMG-290..301) on files built here byte by byte, with the image data written as
/// clear code, one code per pixel and end code, and on round trips of the encoder and the writer.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-290")]
[Requirement("FR-IMG-293")]
[Requirement("FR-IMG-300")]
[Requirement("FR-IMG-301")]
public sealed class GifTests
{
    // Black, red, green, blue.
    private static readonly byte[] s_palette = [0, 0, 0, 255, 0, 0, 0, 255, 0, 0, 0, 255];

    [TestMethod]
    public void StillImage_WithTransparentIndex_Decodes()
    {
        byte[] data = File(2, 2, Control(0, 0, 0), Image(0, 0, 2, 2, [1, 2, 3, 0]));
        using var image = RasterImage.Decode(data);

        Assert.AreEqual("#FF0000 #00FF00 / #0000FF -", Text(image));
        Assert.AreEqual(1, image.Metadata.FrameDelays.Count);
        Assert.AreEqual(TimeSpan.FromMilliseconds(100), image.Metadata.FrameDelays[0]);
    }

    [TestMethod]
    [Requirement("FR-IMG-292")]
    public void Interlace_PlacesTheFourPasses()
    {
        // Ten rows arrive in the order 0, 8, 4, 2, 6, 1, 3, 5, 7, 9; each pixel is its row number modulo 4.
        int[] order = [0, 8, 4, 2, 6, 1, 3, 5, 7, 9];
        byte[] data = File(1, 10, Image(0, 0, 1, 10, [.. order.Select(row => (byte)(row % 4))], interlaced: true));
        using var image = RasterImage.Decode(data);

        Assert.AreEqual("#000000 / #FF0000 / #00FF00 / #0000FF / #000000 / #FF0000 / #00FF00 / #0000FF / #000000 / #FF0000", Text(image));
    }

    [TestMethod]
    [Requirement("FR-IMG-294")]
    [DataRow(1, "#00FF00 #FF0000 #0000FF")]
    [DataRow(2, "- - #0000FF")]
    [DataRow(3, "#FF0000 #FF0000 #0000FF")]
    [DataRow(5, "#00FF00 #FF0000 #0000FF")]
    public void Disposal_DecidesWhatTheNextFrameIsDrawnOn(int disposal, string expected)
    {
        // Red everywhere; then green over the left pixel with the disposal under test, or over two pixels for disposal 2;
        // then blue at the right.
        byte[] second = disposal == 2 ? Image(0, 0, 2, 1, [2, 1]) : Image(0, 0, 1, 1, [2]);
        byte[] data = File(3, 1, Control(1, 0, -1), Image(0, 0, 3, 1, [1, 1, 1]), Control(disposal, 5, -1), second, Image(2, 0, 1, 1, [3]));
        using var image = RasterImage.Decode(data, new DecodeOptions { FrameIndex = 2 });

        Assert.AreEqual(expected, Text(image));
    }

    [TestMethod]
    [Requirement("FR-IMG-295")]
    [Requirement("FR-IMG-296")]
    public void FrameZero_ReportsDelaysAndLoopCountOfAllFrames()
    {
        byte[] loop = [0x21, 0xFF, 11, .. Encoding.ASCII.GetBytes("ANIMEXTS1.0"), 3, 1, 4, 1, 0];
        byte[] data = File(1, 1, loop, Control(0, 1, -1), Image(0, 0, 1, 1, [1]), Control(0, 7, -1), Image(0, 0, 1, 1, [2]));
        using var image = RasterImage.Decode(data);

        Assert.AreEqual("#FF0000", Text(image));
        Assert.AreEqual(261, image.Metadata.LoopCount);
        CollectionAssert.AreEqual(new[] { TimeSpan.FromMilliseconds(100), TimeSpan.FromMilliseconds(70) }, image.Metadata.FrameDelays.ToArray());
    }

    [TestMethod]
    [Requirement("FR-IMG-297")]
    public void ZeroScreen_TakesTheFirstFrameAndLaterFramesAreClipped()
    {
        byte[] data = File(0, 0, Image(0, 0, 2, 1, [1, 2]), Image(1, 0, 3, 2, [3, 3, 3, 3, 3, 3]));
        using var image = RasterImage.Decode(data, new DecodeOptions { FrameIndex = 1 });

        Assert.AreEqual("#FF0000 #0000FF", Text(image));
    }

    [TestMethod]
    public void EveryTruncation_FailsOrGivesAPartialImage()
    {
        byte[] data = File(5, 9, Control(2, 3, 0), Image(0, 0, 5, 9, [.. Enumerable.Range(0, 45).Select(i => (byte)(i % 4))], interlaced: true), Image(1, 1, 2, 2, [1, 1, 1, 1]));
        for (int length = 0; length < data.Length; length++)
        {
            try
            {
                using var image = RasterImage.Decode(data.AsSpan(0, length), new DecodeOptions { FrameIndex = 1 });
                Assert.AreEqual(9, image.Height);
            }
            catch (ImageDecodeException)
            {
            }
        }
    }

    [TestMethod]
    [DataRow(2)]
    [DataRow(17)]
    [DataRow(256)]
    public void Encoder_ImageWithFewColours_RoundTripsExactly(int colours)
    {
        // Large and noisy enough that the code table fills and is cleared.
        using var source = RasterImage.Create(311, 97, PixelFormat.Rgb24);
        var random = new Random(3);
        for (int y = 0; y < source.Height; y++)
        {
            Span<byte> row = source.GetRowSpan(y);
            for (int x = 0; x < source.Width; x++)
            {
                int c = random.Next(colours);
                row[x * 3] = (byte)c;
                row[(x * 3) + 1] = (byte)(255 - c);
                row[(x * 3) + 2] = (byte)(c * 3);
            }
        }

        byte[] data = Encode(source);
        CollectionAssert.AreEqual(data, Encode(source));
        using var decoded = RasterImage.Decode(data);
        for (int y = 0; y < source.Height; y++)
        {
            Span<byte> row = decoded.GetRowSpan(y);
            for (int x = 0; x < source.Width; x++)
            {
                CollectionAssert.AreEqual(source.GetRowSpan(y).Slice(x * 3, 3).ToArray(), row.Slice(x * 4, 3).ToArray(), $"{x},{y}");
                Assert.AreEqual(255, row[(x * 4) + 3]);
            }
        }
    }

    [TestMethod]
    public void Encoder_TransparentPixels_StayTransparent()
    {
        using var source = RasterImage.Create(2, 1, PixelFormat.Rgba32);
        new byte[] { 10, 20, 30, 127, 10, 20, 30, 128 }.CopyTo(source.GetRowSpan(0));
        using var decoded = RasterImage.Decode(Encode(source));

        Assert.AreEqual("- #0A141E", Text(decoded));
    }

    [TestMethod]
    public void Writer_WritesLoopDelaysAndFrames()
    {
        using RasterImage red = Solid(4, 4, 255, 0, 0);
        using RasterImage blue = Solid(2, 2, 0, 0, 255);
        using var output = new MemoryStream();
        using (var writer = new GifWriter(output, new PixelSize(4, 4), new GifEncoderOptions(LoopCount: 3)))
        {
            writer.AddFrame(red, TimeSpan.FromMilliseconds(204));
            writer.AddFrame(blue, TimeSpan.FromMilliseconds(30), GifDisposal.RestoreBackground, new PixelPoint(2, 2));
            writer.Complete();
            Assert.ThrowsExactly<InvalidOperationException>(writer.Complete);
        }

        byte[] data = output.ToArray();
        Assert.IsTrue(data.AsSpan().IndexOf("NETSCAPE2.0"u8) > 0);
        using var second = RasterImage.Decode(data, new DecodeOptions { FrameIndex = 1 });
        Assert.AreEqual(3, second.Metadata.LoopCount);
        CollectionAssert.AreEqual(new[] { TimeSpan.FromMilliseconds(200), TimeSpan.FromMilliseconds(30) }, second.Metadata.FrameDelays.ToArray());
        Assert.AreEqual((byte)255, second.GetRowSpan(0)[0]);
        Assert.AreEqual((byte)255, second.GetRowSpan(3)[14]);
    }

    [TestMethod]
    [Requirement("FR-IMG-295")]
    [Requirement("FR-IMG-301")]
    [DataRow(0, 0)]
    [DataRow(1, -1)]
    [DataRow(2, 1)]
    [DataRow(5, 4)]
    [DataRow(65536, 65535)]
    public void Writer_LoopCountIsThePlaysAndTheFieldTheRepeats(int plays, int field)
    {
        using RasterImage frame = Solid(2, 2, 1, 2, 3);
        using var output = new MemoryStream();
        using (var writer = new GifWriter(output, new PixelSize(2, 2), new GifEncoderOptions(LoopCount: plays)))
        {
            writer.AddFrame(frame, TimeSpan.FromMilliseconds(100));
            writer.Complete();
        }

        byte[] data = output.ToArray();
        int at = data.AsSpan().IndexOf("NETSCAPE2.0"u8);
        if (field < 0)
        {
            Assert.IsTrue(at < 0);
        }
        else
        {
            CollectionAssert.AreEqual(new byte[] { 3, 1, (byte)field, (byte)(field >> 8), 0 }, data.AsSpan(at + 11, 5).ToArray());
        }

        using var decoded = RasterImage.Decode(data);
        Assert.AreEqual(plays, decoded.Metadata.LoopCount);
    }

    [TestMethod]
    public void Writer_FrameOutsideTheCanvas_IsRefused()
    {
        using RasterImage frame = Solid(4, 4, 1, 2, 3);
        using var output = new MemoryStream();
        using var writer = new GifWriter(output, new PixelSize(4, 4), new GifEncoderOptions());

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => writer.AddFrame(frame, TimeSpan.Zero, GifDisposal.None, new PixelPoint(1, 0)));
        Assert.ThrowsExactly<InvalidOperationException>(writer.Complete);
        Assert.AreEqual(0, output.Length);
    }

    private static RasterImage Solid(int width, int height, byte r, byte g, byte b)
    {
        var image = RasterImage.Create(width, height, PixelFormat.Rgb24);
        for (int y = 0; y < height; y++)
        {
            Span<byte> row = image.GetRowSpan(y);
            for (int x = 0; x < width; x++)
            {
                row[x * 3] = r;
                row[(x * 3) + 1] = g;
                row[(x * 3) + 2] = b;
            }
        }

        return image;
    }

    private static byte[] Encode(RasterImage image)
    {
        using var output = new MemoryStream();
        image.Encode(output, new GifEncoderOptions());
        return output.ToArray();
    }

    // Rows separated by " / ", pixels as #RRGGBB or - for transparent.
    private static string Text(RasterImage image)
    {
        var rows = new List<string>();
        for (int y = 0; y < image.Height; y++)
        {
            Span<byte> row = image.GetRowSpan(y);
            var pixels = new List<string>();
            for (int x = 0; x < image.Width; x++)
            {
                pixels.Add(row[(x * 4) + 3] == 0 ? "-" : $"#{row[x * 4]:X2}{row[(x * 4) + 1]:X2}{row[(x * 4) + 2]:X2}");
            }

            rows.Add(string.Join(' ', pixels));
        }

        return string.Join(" / ", rows);
    }

    private static byte[] File(int width, int height, params byte[][] blocks)
    {
        return [.. "GIF89a"u8, (byte)width, 0, (byte)height, 0, 0x81, 0, 0, .. s_palette, .. blocks.SelectMany(block => block), 0x3B];
    }

    private static byte[] Control(int disposal, int delay, int transparent)
    {
        return [0x21, 0xF9, 4, (byte)((disposal << 2) | (transparent >= 0 ? 1 : 0)), (byte)delay, 0, (byte)Math.Max(transparent, 0), 0];
    }

    // Minimum code size 2: codes are three bits wide while a clear code precedes every second pixel.
    private static byte[] Image(int left, int top, int width, int height, byte[] pixels, bool interlaced = false)
    {
        var codes = new List<int>();
        for (int i = 0; i < pixels.Length; i++)
        {
            if (i % 2 == 0)
            {
                codes.Add(4);
            }

            codes.Add(pixels[i]);
        }

        codes.Add(5);
        var bytes = new List<byte>();
        int bits = 0;
        int count = 0;
        foreach (int code in codes)
        {
            bits |= code << count;
            count += 3;
            while (count >= 8)
            {
                bytes.Add((byte)bits);
                bits >>= 8;
                count -= 8;
            }
        }

        if (count > 0)
        {
            bytes.Add((byte)bits);
        }

        return [0x2C, (byte)left, 0, (byte)top, 0, (byte)width, 0, (byte)height, 0, interlaced ? (byte)0x40 : (byte)0, 2, (byte)bytes.Count, .. bytes, 0];
    }
}
