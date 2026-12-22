// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Imaging.Tests.Codecs.Bmp;

/// <summary>
/// Tests of the BMP decoder (T14.04.03, FR-IMG-310..318) on files and bare DIBs built here byte by byte: header versions, bit counts,
/// bit fields, top-down rows, run-length encoding, profiles and truncation.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-310")]
[Requirement("FR-IMG-314")]
[Requirement("FR-IMG-315")]
public sealed class BmpDecoderTests
{
    private static readonly byte[] s_blackWhiteRed = [0, 0, 0, 0, 255, 255, 255, 0, 0, 0, 255, 0];

    [TestMethod]
    public void CoreHeader_WithTripleColours_Decodes()
    {
        // 3 x 2, 4 bits; a core header has 16 palette entries of three bytes each: black, white, red and then black.
        byte[] data =
        [
            0x42, 0x4D, 0, 0, 0, 0, 0, 0, 0, 0, 74, 0, 0, 0,
            12, 0, 0, 0, 3, 0, 2, 0, 1, 0, 4, 0,
            0, 0, 0, 255, 255, 255, 0, 0, 255, .. new byte[39],
            0x21, 0x00, 0, 0,
            0x01, 0x20, 0, 0,
        ];
        using var image = RasterImage.Decode(data);

        Assert.AreEqual(PixelFormat.Rgb24, image.PixelFormat);
        AssertPixels(image, [[0, 0, 0, 255, 255, 255, 255, 0, 0], [255, 0, 0, 255, 255, 255, 0, 0, 0]]);
    }

    [TestMethod]
    [DataRow(40)]
    [DataRow(52)]
    [DataRow(56)]
    [DataRow(108)]
    [DataRow(124)]
    public void EveryHeaderVersion_Decodes(int headerSize)
    {
        byte[] dib = Dib(2, 2, 24, 0, headerSize, [], [0, 0, 255, 0, 255, 0, 0, 0, 255, 0, 0, 255, 255, 255, 0, 0]);
        foreach (byte[] data in new[] { dib, File(dib, headerSize) })
        {
            using RasterImage image = DecodeDib(data);
            AssertPixels(image, [[0, 0, 255, 255, 255, 255], [255, 0, 0, 0, 255, 0]]);
        }
    }

    [TestMethod]
    [Requirement("FR-IMG-312")]
    public void CompressionSix_IsNotSupported()
    {
        var sink = new List<Diagnostic>();
        byte[] dib = Dib(1, 1, 32, 6, 40, new byte[16], [1, 2, 3, 4]);

        Assert.ThrowsExactly<ImageDecodeException>(() => DecodeDib(dib, sink));
        Assert.AreEqual("PS1404", sink.Single().Code.ToString());
    }

    [TestMethod]
    public void TopDown_KeepsTheRowOrder()
    {
        byte[] dib = Dib(1, -2, 32, 0, 40, [], [1, 2, 3, 9, 4, 5, 6, 9]);
        using RasterImage image = DecodeDib(dib);

        Assert.AreEqual(PixelFormat.Rgb24, image.PixelFormat);
        AssertPixels(image, [[3, 2, 1], [6, 5, 4]]);
    }

    [TestMethod]
    public void SixteenBits_DefaultIsFiveFiveFive()
    {
        byte[] dib = Dib(2, 1, 16, 0, 40, [], [0x00, 0x7C, 0x10, 0x42]);
        using RasterImage image = DecodeDib(dib);

        AssertPixels(image, [[255, 0, 0, 132, 132, 132]]);
    }

    [TestMethod]
    [DataRow(3, 40)]
    [DataRow(3, 124)]
    public void BitFields_ScaleEachField(int compression, int headerSize)
    {
        // 5-6-5 with no alpha.
        byte[] masks = [0x00, 0xF8, 0, 0, 0xE0, 0x07, 0, 0, 0x1F, 0, 0, 0];

        byte[] dib = Dib(2, 1, 16, compression, headerSize, masks, [0x00, 0xF8, 0x10, 0x84]);
        using RasterImage image = DecodeDib(dib);

        AssertPixels(image, [[255, 0, 0, 132, 130, 132]]);
    }

    [TestMethod]
    public void AlphaMask_GivesRgba()
    {
        byte[] masks = [0, 0, 255, 0, 0, 255, 0, 0, 255, 0, 0, 0, 0, 0, 0, 255];
        byte[] dib = Dib(1, 1, 32, 3, 124, masks, [1, 2, 3, 4]);
        using RasterImage image = DecodeDib(dib);

        Assert.AreEqual(PixelFormat.Rgba32, image.PixelFormat);
        AssertPixels(image, [[3, 2, 1, 4]]);
    }

    [TestMethod]
    public void GrayPalette_GivesGray8()
    {
        byte[] dib = Dib(3, 1, 8, 0, 40, [], [1, 0, 7, 0], [10, 10, 10, 0, 200, 200, 200, 0]);
        using RasterImage image = DecodeDib(dib);

        Assert.AreEqual(PixelFormat.Gray8, image.PixelFormat);
        AssertPixels(image, [[200, 10, 0]]);
    }

    [TestMethod]
    public void Rle8_ExampleOfTheDocumentation_Decodes()
    {
        // The example of "Bitmap Compression": runs, an absolute run with padding, a delta, ends of line and of bitmap.
        byte[] runs =
        [
            0x03, 0x04, 0x05, 0x06, 0x00, 0x03, 0x45, 0x56, 0x67, 0x00, 0x02, 0x78, 0x00, 0x02, 0x05, 0x01,
            0x02, 0x78, 0x00, 0x00, 0x09, 0x1E, 0x00, 0x01,
        ];
        byte[] palette = new byte[256 * 4];
        for (int i = 0; i < 256; i++)
        {
            palette[i * 4] = palette[(i * 4) + 1] = palette[(i * 4) + 2] = (byte)i;
        }

        using RasterImage image = DecodeDib(Dib(20, 3, 8, 1, 40, [], runs, palette));

        Assert.AreEqual(PixelFormat.Rgba32, image.PixelFormat);
        CollectionAssert.AreEqual(
            new[] { 4, 4, 4, 6, 6, 6, 6, 6, 0x45, 0x56, 0x67, 0x78, 0x78, -1, -1, -1, -1, -1, -1, -1 },
            Indices(image, 2));
        CollectionAssert.AreEqual(
            new[] { -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, 0x78, 0x78 },
            Indices(image, 1));
        CollectionAssert.AreEqual(
            new[] { 30, 30, 30, 30, 30, 30, 30, 30, 30, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1 },
            Indices(image, 0));
    }

    [TestMethod]
    public void Rle4_AlternatesNibbles()
    {
        byte[] runs = [0x05, 0x12, 0x00, 0x03, 0x21, 0x20, 0x00, 0x01];
        byte[] dib = Dib(9, 1, 4, 2, 40, [], runs, s_blackWhiteRed, colours: 3);
        using RasterImage image = DecodeDib(dib);

        CollectionAssert.AreEqual(new byte[] { 255, 255, 255, 255, 255, 0, 0, 255 }, image.GetRowSpan(0)[..8].ToArray());
        CollectionAssert.AreEqual(new byte[] { 0, 0, 0, 0 }, image.GetRowSpan(0)[^4..].ToArray());
    }

    [TestMethod]
    public void TopDownRle_IsRefused()
    {
        var sink = new List<Diagnostic>();
        byte[] dib = Dib(2, -1, 8, 1, 40, [], [0, 1], s_blackWhiteRed, colours: 3);

        Assert.ThrowsExactly<ImageDecodeException>(() => DecodeDib(dib, sink));
        Assert.AreEqual("PS1404", sink.Single().Code.ToString());
    }

    [TestMethod]
    public void LinkedProfile_IsIgnoredWithAReport()
    {
        byte[] dib = Dib(1, 1, 24, 0, 124, [], [1, 2, 3, 0]);
        BinaryPrimitives.WriteUInt32LittleEndian(dib.AsSpan(56), 0x4C494E4B);
        var sink = new List<Diagnostic>();
        using RasterImage image = DecodeDib(dib, sink);

        Assert.AreEqual("PS1412", sink.Single().Code.ToString());
    }

    [TestMethod]
    public void EveryTruncation_FailsOrGivesAPartialImage()
    {
        foreach (byte[] data in new[]
        {
            File(Dib(9, 9, 24, 0, 40, [], new byte[28 * 9]), 40),
            File(Dib(9, 9, 8, 1, 40, [], [9, 1, 0, 0, 0, 4, 1, 2, 3, 4, 0, 1], s_blackWhiteRed, colours: 3), 40),
        })
        {
            for (int length = 0; length < data.Length; length++)
            {
                try
                {
                    using var image = RasterImage.Decode(data.AsSpan(0, length));
                    Assert.AreEqual(9, image.Height);
                }
                catch (ImageDecodeException)
                {
                }
            }
        }
    }

    [TestMethod]
    public void TruncatedRows_AreTheTopOnesOfABottomUpFile()
    {
        byte[] dib = Dib(1, 3, 24, 0, 40, [], [1, 1, 1, 0, 2, 2, 2, 0]);
        var sink = new List<Diagnostic>();
        using RasterImage image = DecodeDib(dib, sink);

        AssertPixels(image, [[0, 0, 0], [2, 2, 2], [1, 1, 1]]);
        Assert.AreEqual("PS1402", sink.Single().Code.ToString());
    }

    [TestMethod]
    public void HugeSize_IsRefusedBeforeAllocation()
    {
        byte[] dib = Dib(1_000_000, 1_000_000, 8, 1, 40, [], [0, 1], s_blackWhiteRed, colours: 3);

        Assert.ThrowsExactly<ResourceLimitExceededException>(
            () => DecodeDib(dib, null, new ImageLimits { Action = Primitives.Limits.LimitAction.Fail }));
    }

    private static int[] Indices(RasterImage image, int y)
    {
        ReadOnlySpan<byte> row = image.GetRowSpan(y);
        int[] result = new int[image.Width];
        for (int x = 0; x < image.Width; x++)
        {
            result[x] = row[(x * 4) + 3] == 0 ? -1 : row[x * 4];
        }

        return result;
    }

    private static void AssertPixels(RasterImage image, int[][] rows)
    {
        Assert.AreEqual(rows.Length, image.Height);
        for (int y = 0; y < rows.Length; y++)
        {
            CollectionAssert.AreEqual(rows[y], image.GetRowSpan(y).ToArray().Select(value => (int)value).ToArray(), $"row {y}");
        }
    }

    // Builds a DIB: header of the given size, masks (inside the header when it is long enough), colour table and pixels.
    private static byte[] Dib(int width, int height, int bits, int compression, int headerSize, byte[] masks, byte[] pixels, byte[]? palette = null, int colours = 0)
    {
        byte[] header = new byte[headerSize];
        BinaryPrimitives.WriteInt32LittleEndian(header, headerSize);
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(4), width);
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(8), height);
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(12), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(14), (ushort)bits);
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(16), compression);
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(32), colours != 0 ? colours : (palette?.Length ?? 0) / 4);
        byte[] after = [];
        if (headerSize == 40)
        {
            after = masks;
        }
        else
        {
            masks.CopyTo(header, 40);
        }

        return [.. header, .. after, .. palette ?? [], .. pixels];
    }

    private static byte[] File(byte[] dib, int headerSize)
    {
        byte[] header = new byte[14];
        header[0] = (byte)'B';
        header[1] = (byte)'M';
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(2), (uint)(14 + dib.Length));
        int colours = BinaryPrimitives.ReadInt32LittleEndian(dib.AsSpan(32));
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(10), (uint)(14 + headerSize + (colours * 4)));
        return [.. header, .. dib];
    }

    // A bare DIB has no signature that the sniffer knows, so it goes to the decoder directly; a file goes through RasterImage.
    private static RasterImage DecodeDib(byte[] data, List<Diagnostic>? sink = null, ImageLimits? limits = null)
    {
        var options = new DecodeOptions
        {
            Limits = limits ?? ImageLimits.Default,
            Diagnostics = sink is null ? null : DiagnosticsSinks.Callback(diagnostic =>
            {
                sink.Add(diagnostic);
                return DiagnosticAction.Continue;
            }),
        };
        if (data[0] == (byte)'B')
        {
            return RasterImage.Decode(data, options);
        }

        using var request = Imaging.Codecs.DecodeRequest.Create(options, CancellationToken.None);
        return new Imaging.Codecs.Bmp.BmpDecoder().Decode(data, request);
    }
}
