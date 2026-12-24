// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Imaging;
using PowerSharp.Testing;

namespace PowerSharp.Export.Web.Tests.Gif;

/// <summary>T30.23.01: the blocks of a GIF file, byte by byte.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-WEB-300")]
[Requirement("SR-WEB-060")]
[Requirement("SR-WEB-061")]
public sealed class GifAnimationWriterTests
{
    private const string Loop = "21FF0B 4E45545343415045322E30 0301";

    private static readonly byte[] s_colors = [255, 0, 0, 255, 0, 0, 255, 255];

    [TestMethod]
    public void WithAGlobalTable_FramesHaveNoTable()
    {
        byte[] table = GifAnimationWriter.CreateTable(s_colors, spare: 1);

        byte[] file = Write(0, table, writer =>
        {
            Add(writer, table, [0, 1], default, -1, GifDisposal.Keep);
            writer.Commit(4, CancellationToken.None);
            Add(writer, table, [1], new PixelPoint(1, 0), 2, GifDisposal.Keep);
            writer.Commit(300, CancellationToken.None);
        });

        // The codes of three bits, the first lowest: clear 4, the indices, end 5.
        AssertBytes(
            "474946383961 0200 0100 F1 00 00 FF0000 0000FF 000000 000000"
            + Loop + "0000 00"
            + "21F904 04 0400 00 00" + "2C 0000 0000 0200 0100 00" + "02 02 440A 00"
            + "21F904 05 2C01 02 00" + "2C 0100 0000 0100 0100 00" + "02 02 4C01 00"
            + "3B",
            file);
    }

    [TestMethod]
    public void WithoutAGlobalTable_EachFrameHasItsOwn()
    {
        byte[] file = Write(3, null, writer =>
        {
            Add(writer, GifAnimationWriter.CreateTable(s_colors, spare: 0), [0, 1], default, -1, GifDisposal.None);
            writer.Commit(2, CancellationToken.None);
        });

        AssertBytes(
            "474946383961 0200 0100 70 00 00" + Loop + "0200 00"
            + "21F904 00 0200 00 00" + "2C 0000 0000 0200 0100 80 FF0000 0000FF" + "02 02 440A 00"
            + "3B",
            file);
    }

    [TestMethod]
    public void ATableOf256Colors_HasEightBits()
    {
        byte[] table = GifAnimationWriter.CreateTable(new byte[255 * 4], spare: 1);

        byte[] file = Write(1, table, writer =>
        {
            Add(writer, table, [0, 255], default, 255, GifDisposal.Keep);
            writer.Commit(2, CancellationToken.None);
        });

        // One play has no loop extension. The codes have nine bits: 256, 0, 255, 257.
        Assert.HasCount(256 * 3, table);
        AssertBytes("474946383961 0200 0100 F7 00 00", file[..13]);
        AssertBytes("21F904 05 0200 FF 00" + "2C 0000 0000 0200 0100 00" + "08 05 0001FC0B08 00" + "3B", file[(13 + 768)..]);
    }

    [TestMethod]
    [DataRow(65_535, 1)]
    [DataRow(65_536, 2)]
    [DataRow(65_537, 2)]
    [DataRow(200_000, 4)]
    public void ALongDelay_IsSplit_AndThePictureStays(int delay, int frames)
    {
        byte[] table = GifAnimationWriter.CreateTable(s_colors, spare: 0);

        byte[] file = Write(0, null, writer =>
        {
            Add(writer, table, [0, 1], default, -1, GifDisposal.None);
            writer.Commit(delay, CancellationToken.None);
            Assert.AreEqual(frames, writer.FrameCount);
        });

        using var image = RasterImage.Decode(file, new DecodeOptions { FrameIndex = frames - 1 });
        Assert.HasCount(frames, image.Metadata.FrameDelays);
        Assert.AreEqual(delay * 10d, image.Metadata.FrameDelays.Sum(static time => time.TotalMilliseconds));
        Assert.IsGreaterThanOrEqualTo(20d, image.Metadata.FrameDelays.Min(static time => time.TotalMilliseconds));
        Assert.AreSequenceEqual(s_colors, image.GetRowSpan(0).ToArray());
        if (frames == 2)
        {
            Assert.EndsWith("2C00000000010001008000000000000002024401003B", Convert.ToHexString(file));
        }
    }

    private static byte[] Write(int loops, byte[]? table, Action<GifAnimationWriter> frames)
    {
        using var output = new MemoryStream();
        using var writer = new GifAnimationWriter(output, new PixelSize(2, 1), loops, table);
        frames(writer);
        writer.Complete();
        Assert.AreEqual(output.Length, writer.Written);
        return output.ToArray();
    }

    private static void Add(GifAnimationWriter writer, byte[] table, byte[] row, PixelPoint offset, int transparent, GifDisposal disposal)
    {
        using var indices = RasterImage.Create(row.Length, 1, PixelFormat.Indexed8);
        row.CopyTo(indices.GetRowSpan(0));
        writer.Add(indices, offset, table, transparent, disposal, CancellationToken.None);
    }

    private static void AssertBytes(string expected, byte[] actual)
    {
        Assert.AreEqual(new StringBuilder(expected).Replace(" ", string.Empty).ToString(), Convert.ToHexString(actual));
    }
}
