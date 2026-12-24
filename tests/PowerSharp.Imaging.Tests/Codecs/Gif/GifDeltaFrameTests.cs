// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Imaging.Processing;
using PowerSharp.Testing;

namespace PowerSharp.Imaging.Tests.Codecs.Gif;

/// <summary>Tests of the changed rectangles that <see cref="GifWriter"/> writes (T14.22.06, FR-IMG-302).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-302")]
public sealed class GifDeltaFrameTests
{
    [TestMethod]
    public void MovingSquare_WritesSmallFrames_WithTheSamePicture()
    {
        RasterImage[] frames = [.. Enumerable.Range(0, 6).Select(static i => Scene(i * 5))];
        byte[] file = Write(frames, GifDisposal.None);

        List<(int X, int Y, int Width, int Height, bool HasTable)> images = Images(file);
        Assert.HasCount(6, images);
        Assert.AreEqual((0, 0, 64, 48, false), images[0]);
        for (int i = 1; i < 6; i++)
        {
            // The square is 8 pixels wide and moves by 5.
            Assert.AreEqual((((i - 1) * 5) + 3, 20, 13, 8, false), images[i]);
        }

        AssertFrames(file, frames);
    }

    [TestMethod]
    public void EqualFrame_IsOneTransparentPixel()
    {
        RasterImage[] frames = [Scene(0), Scene(0)];
        byte[] file = Write(frames, GifDisposal.Keep);

        Assert.AreEqual((0, 0, 1, 1, false), Images(file)[1]);
        AssertFrames(file, frames);
    }

    [TestMethod]
    [DataRow(GifDisposal.None)]
    [DataRow(GifDisposal.Keep)]
    [DataRow(GifDisposal.RestoreBackground)]
    [DataRow(GifDisposal.RestorePrevious)]
    public void EveryDisposal_ShowsWhatWholeFramesWouldShow(GifDisposal disposal)
    {
        var random = new Random(7);
        var frames = new RasterImage[8];
        var expected = new List<uint[]>();
        uint[] canvas = new uint[20 * 16];
        for (int i = 0; i < frames.Length; i++)
        {
            frames[i] = RasterImage.Create(20, 16, PixelFormat.Rgba32);
            uint[] before = [.. canvas];
            for (int y = 0; y < 16; y++)
            {
                for (int x = 0; x < 20; x++)
                {
                    // Mostly the pixel of the frame before, else one of four colors or a hole.
                    int kind = i == 0 || random.Next(8) == 0 ? random.Next(5) : -1;
                    uint color = kind < 0 ? before[(y * 20) + x] : kind == 4 ? 0 : 0xFF000000 | (uint)(kind * 0x305070);
                    frames[i].GetRowSpan(y)[x * 4] = (byte)(color >> 16);
                    frames[i].GetRowSpan(y)[(x * 4) + 1] = (byte)(color >> 8);
                    frames[i].GetRowSpan(y)[(x * 4) + 2] = (byte)color;
                    frames[i].GetRowSpan(y)[(x * 4) + 3] = (byte)(color >> 24);
                    if (color != 0)
                    {
                        canvas[(y * 20) + x] = color;
                    }
                }
            }

            expected.Add([.. canvas]);
            canvas = disposal switch
            {
                GifDisposal.RestoreBackground => new uint[canvas.Length],
                GifDisposal.RestorePrevious => before,
                _ => canvas,
            };
        }

        byte[] file = Write(frames, disposal);
        for (int i = 0; i < frames.Length; i++)
        {
            using var decoded = RasterImage.Decode(file, new DecodeOptions { FrameIndex = i, PreferredFormat = PixelFormat.Rgba32 });
            for (int y = 0; y < 16; y++)
            {
                for (int x = 0; x < 20; x++)
                {
                    Span<byte> pixel = decoded.GetRowSpan(y).Slice(x * 4, 4);
                    uint color = pixel[3] == 0 ? 0 : ((uint)pixel[3] << 24) | ((uint)pixel[0] << 16) | ((uint)pixel[1] << 8) | pixel[2];
                    Assert.AreEqual(expected[i][(y * 20) + x], color, "Frame " + i + ", " + x + "," + y);
                }
            }
        }
    }

    [TestMethod]
    public void AllColorsOfTheTable_StayExact()
    {
        // 256 colors change and one pixel does not: an index for unchanged pixels would cost a color.
        RasterImage[] frames = [Colors(0), Colors(1)];
        byte[] file = Write(frames, GifDisposal.None);

        AssertFrames(file, frames);
    }

    [TestMethod]
    public void NoisyFrame_KeepsUnchangedPixels()
    {
        // The second frame has too many colors in one corner; the rest of it must not be quantized again.
        using var first = RasterImage.Create(64, 64, PixelFormat.Rgb24);
        using var second = RasterImage.Create(64, 64, PixelFormat.Rgb24);
        var random = new Random(1);
        for (int y = 0; y < 64; y++)
        {
            first.GetRowSpan(y).Fill(100);
            second.GetRowSpan(y).Fill(100);
            if (y < 32)
            {
                random.NextBytes(second.GetRowSpan(y)[..96]);
            }
        }

        byte[] file = Write([first, second], GifDisposal.None);
        (int X, int Y, int Width, int Height, bool HasTable) image = Images(file)[1];
        Assert.AreEqual((0, 0, 32, 32, true), image);
        using var decoded = RasterImage.Decode(file, new DecodeOptions { FrameIndex = 1, PreferredFormat = PixelFormat.Rgb24 });
        Assert.IsTrue(decoded.GetRowSpan(40)[..192].SequenceEqual(second.GetRowSpan(40)[..192]));
    }

    private static RasterImage Colors(int shift)
    {
        var image = RasterImage.Create(257, 1, PixelFormat.Rgb24);
        for (int x = 0; x < 256; x++)
        {
            image.GetRowSpan(0)[x * 3] = (byte)(x + shift);
        }

        return image;
    }

    private static RasterImage Scene(int left)
    {
        var image = RasterImage.Create(64, 48, PixelFormat.Rgb24);
        for (int y = 0; y < 48; y++)
        {
            for (int x = 0; x < 64; x++)
            {
                bool inside = x >= left + 3 && x < left + 11 && y is >= 20 and < 28;
                image.GetRowSpan(y)[x * 3] = inside ? (byte)255 : (byte)(x / 8 * 8);
                image.GetRowSpan(y)[(x * 3) + 1] = inside ? (byte)0 : (byte)(y / 8 * 8);
            }
        }

        return image;
    }

    private static byte[] Write(RasterImage[] frames, GifDisposal disposal)
    {
        using var output = new MemoryStream();
        using var writer = new GifWriter(output, new PixelSize(frames[0].Width, frames[0].Height), new GifEncoderOptions());
        foreach (RasterImage frame in frames)
        {
            writer.AddFrame(frame, TimeSpan.FromMilliseconds(100), disposal);
        }

        writer.Complete();
        return output.ToArray();
    }

    private static void AssertFrames(byte[] file, RasterImage[] frames)
    {
        for (int i = 0; i < frames.Length; i++)
        {
            using var decoded = RasterImage.Decode(file, new DecodeOptions { FrameIndex = i, PreferredFormat = PixelFormat.Rgb24 });
            for (int y = 0; y < decoded.Height; y++)
            {
                int bytes = decoded.Width * 3;
                Assert.IsTrue(frames[i].GetRowSpan(y)[..bytes].SequenceEqual(decoded.GetRowSpan(y)[..bytes]), "Frame " + i + ", row " + y);
            }

            frames[i].Dispose();
        }
    }

    // The image descriptors of a file.
    private static List<(int X, int Y, int Width, int Height, bool HasTable)> Images(byte[] file)
    {
        var images = new List<(int X, int Y, int Width, int Height, bool HasTable)>();
        int at = 13 + (3 * (2 << (file[10] & 7)));
        while (file[at] != 0x3B)
        {
            if (file[at] == 0x21)
            {
                at += 2;
            }
            else
            {
                byte flags = file[at + 9];
                images.Add((Read(at + 1), Read(at + 3), Read(at + 5), Read(at + 7), (flags & 0x80) != 0));
                at += 11 + ((flags & 0x80) != 0 ? 3 * (2 << (flags & 7)) : 0);
            }

            while (file[at] != 0)
            {
                at += file[at] + 1;
            }

            at++;
        }

        return images;

        int Read(int offset)
        {
            return file[offset] | (file[offset + 1] << 8);
        }
    }
}
