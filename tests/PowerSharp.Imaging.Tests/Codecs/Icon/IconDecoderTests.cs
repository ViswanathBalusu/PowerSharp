// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Testing;

namespace PowerSharp.Imaging.Tests.Codecs.Icon;

/// <summary>Tests of the ICO and CUR decoder (T14.04.08, FR-IMG-370..372) on files built here from the ICONDIR structure.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-370")]
[Requirement("FR-IMG-371")]
[Requirement("FR-IMG-372")]
public sealed class IconDecoderTests
{
    [TestMethod]
    [DataRow(1)]
    [DataRow(2)]
    public void AndMask_DefinesTransparency(int type)
    {
        // 2 x 2, 24 bits: the mask hides the top right pixel.
        byte[] data = File((byte)type, Dib(2, 24, [0, 0, 255, 0, 255, 0, 0, 0, 255, 0, 0, 9, 9, 9, 0, 0], [0, 0, 0, 0, 0x40, 0, 0, 0]));
        using var image = RasterImage.Decode(data);

        Assert.AreEqual(PixelFormat.Rgba32, image.PixelFormat);
        AssertRow(image, 0, [0, 0, 255, 255, 9, 9, 9, 0]);
        AssertRow(image, 1, [255, 0, 0, 255, 0, 255, 0, 255]);
    }

    [TestMethod]
    public void ThirtyTwoBits_UsesAlphaUnlessItIsZeroEverywhere()
    {
        byte[] opaqueByMask = File(1, Dib(1, 32, [1, 2, 3, 0], [0, 0, 0, 0]));
        using var masked = RasterImage.Decode(opaqueByMask);
        AssertRow(masked, 0, [3, 2, 1, 255]);

        byte[] withAlpha = File(1, Dib(1, 32, [1, 2, 3, 7], [0x80, 0, 0, 0]));
        using var alpha = RasterImage.Decode(withAlpha);
        AssertRow(alpha, 0, [3, 2, 1, 7]);
    }

    [TestMethod]
    [DataRow(0, null, 4)]
    [DataRow(-1, null, 4)]
    [DataRow(-1, 3, 4)]
    [DataRow(-1, 2, 2)]
    [DataRow(-1, 1, 2)]
    [DataRow(-1, 9, 4)]
    public void Entries_AreChosenByIndexOrTarget(int frame, int? target, int expected)
    {
        byte[] large = Dib(4, 24, new byte[48], new byte[16]);
        byte[] small = Dib(2, 24, new byte[16], new byte[8]);
        byte[] data = File(1, large, small);
        var options = new DecodeOptions { FrameIndex = frame, TargetSize = target is { } side ? new(side, side) : null };
        using var image = RasterImage.Decode(data, options);

        // Frame 0 is the large entry too.
        Assert.AreEqual(expected, image.Width);
    }

    [TestMethod]
    public void PngEntry_Decodes()
    {
        using var source = RasterImage.Create(3, 3, PixelFormat.Rgba32);
        source.GetRowSpan(1)[4] = 200;
        source.GetRowSpan(1)[7] = 100;
        using var png = new MemoryStream();
        source.Encode(png, new PngEncoderOptions());
        using var image = RasterImage.Decode(File(1, png.ToArray()));

        AssertRow(image, 1, [0, 0, 0, 0, 200, 0, 0, 100, 0, 0, 0, 0]);
    }

    [TestMethod]
    public void EveryTruncation_FailsOrGivesAPartialImage()
    {
        byte[] data = File(1, Dib(2, 24, new byte[16], new byte[8]));
        for (int length = 0; length < data.Length; length++)
        {
            try
            {
                using var image = RasterImage.Decode(data.AsSpan(0, length));
                Assert.AreEqual(2, image.Height);
            }
            catch (ImageDecodeException)
            {
            }
        }
    }

    private static void AssertRow(RasterImage image, int y, byte[] expected)
    {
        CollectionAssert.AreEqual(expected, image.GetRowSpan(y)[..expected.Length].ToArray(), $"row {y}");
    }

    // A square icon bitmap: the header with the doubled height, the colour rows bottom-up and the mask rows.
    private static byte[] Dib(int side, int bits, byte[] colour, byte[] mask)
    {
        byte[] header = new byte[40];
        BinaryPrimitives.WriteInt32LittleEndian(header, 40);
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(4), side);
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(8), side * 2);
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(12), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(14), (ushort)bits);
        return [.. header, .. colour, .. mask];
    }

    private static byte[] File(byte type, params byte[][] images)
    {
        List<byte> data = [0, 0, type, 0, (byte)images.Length, 0];
        int offset = 6 + (16 * images.Length);
        foreach (byte[] image in images)
        {
            int side = image[0] == 40 ? image[4] : 3;
            byte[] entry = new byte[16];
            entry[0] = entry[1] = (byte)side;
            BinaryPrimitives.WriteInt32LittleEndian(entry.AsSpan(8), image.Length);
            BinaryPrimitives.WriteInt32LittleEndian(entry.AsSpan(12), offset);
            data.AddRange(entry);
            offset += image.Length;
        }

        foreach (byte[] image in images)
        {
            data.AddRange(image);
        }

        return [.. data];
    }
}
