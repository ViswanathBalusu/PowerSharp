// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Imaging.Tests.Codecs.Tiff;

/// <summary>
/// Tests of the TIFF decoder (T14.04.05, T14.04.06, FR-IMG-330..339) on files built here entry by entry from TIFF 6.0 and the BigTIFF
/// design: byte orders, offsets of 8 bytes, tiles, planes, palette, CMYK, YCbCr, alpha, fill order and damaged files.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-330")]
[Requirement("FR-IMG-332")]
[Requirement("FR-IMG-336")]
public sealed class TiffDecoderTests
{
    [TestMethod]
    [DataRow(false, false)]
    [DataRow(true, false)]
    [DataRow(false, true)]
    [DataRow(true, true)]
    public void GrayStrips_InEveryContainer_Decode(bool bigEndian, bool big)
    {
        // Two rows a strip; the last strip has one row.
        byte[] data = File(bigEndian, big, [[1, 2, 3, 4, 5, 6], [7, 8, 9]], [(256, [3]), (257, [3]), (258, [8]), (262, [1]), (278, [2])]);
        using var image = RasterImage.Decode(data);

        Assert.AreEqual(PixelFormat.Gray8, image.PixelFormat);
        AssertRows(image, [1, 2, 3], [4, 5, 6], [7, 8, 9]);
    }

    [TestMethod]
    public void Tiles_AreCroppedAtTheEdges()
    {
        byte[][] tiles = [[1, 2, 3, 4], [5, 0, 6, 0], [7, 8, 0, 0], [9, 0, 0, 0]];
        byte[] data = File(false, false, tiles, [(256, [3]), (257, [3]), (258, [8]), (262, [1]), (322, [2]), (323, [2])], offsetTag: 324, countTag: 325);
        using var image = RasterImage.Decode(data);

        AssertRows(image, [1, 2, 5], [3, 4, 6], [7, 8, 9]);
    }

    [TestMethod]
    public void SeparatePlanes_AreInterleaved()
    {
        byte[] data = File(false, false, [[1, 2], [3, 4], [5, 6]], [(256, [2]), (257, [1]), (258, [8, 8, 8]), (262, [2]), (277, [3]), (284, [2])]);
        using var image = RasterImage.Decode(data);

        AssertRows(image, [1, 3, 5, 2, 4, 6]);
    }

    [TestMethod]
    public void WhiteIsZero_FourBits_AndFillOrderTwo()
    {
        byte[] gray = File(false, false, [[0x0F, 0x50]], [(256, [3]), (257, [1]), (258, [4]), (262, [0])]);
        using var image = RasterImage.Decode(gray);
        AssertRows(image, [255, 0, 170]);

        // With fill order 2 the first pixel is the lowest bit.
        byte[] bits = File(false, false, [[0x05]], [(256, [3]), (257, [1]), (258, [1]), (262, [1]), (266, [2])]);
        using var mono = RasterImage.Decode(bits);
        AssertRows(mono, [255, 0, 255]);
    }

    [TestMethod]
    public void Palette_ScalesTheColourMap()
    {
        // Two bits: four reds, four greens, four blues.
        int[] map = [0, 65535, 0, 0, 0, 0, 32896, 0, 0, 0, 0, 257];
        byte[] data = File(false, false, [[0b0110_1100]], [(256, [3]), (257, [1]), (258, [2]), (262, [3]), (320, map)]);
        using var image = RasterImage.Decode(data);

        AssertRows(image, [255, 0, 0, 0, 128, 0, 0, 0, 1]);
    }

    [TestMethod]
    [Requirement("FR-IMG-337")]
    public void AssociatedAlpha_IsUndone()
    {
        byte[] data = File(false, false, [[64, 32, 0, 128]], [(256, [1]), (257, [1]), (258, [8, 8, 8, 8]), (262, [2]), (277, [4]), (338, [1])]);
        using var image = RasterImage.Decode(data);

        Assert.AreEqual(PixelFormat.Rgba32, image.PixelFormat);
        AssertRows(image, [128, 64, 0, 128]);
    }

    [TestMethod]
    public void YCbCr_SubsampledUnits_Convert()
    {
        // One unit of 2 x 2: four Y, then Cb and Cr. Cr 255 raises red by 127 x 1.402 and lowers green by 127 x 1.402 x 0.299 / 0.587.
        byte[] data = File(false, false, [[0, 100, 200, 255, 128, 255]], [(256, [2]), (257, [2]), (258, [8, 8, 8]), (262, [6]), (277, [3])]);
        using var image = RasterImage.Decode(data);

        AssertRows(image, [178, 0, 0, 255, 9, 100], [255, 109, 200, 255, 164, 255]);
    }

    [TestMethod]
    [Requirement("FR-IMG-335")]
    public void JpegStrips_WithSharedTables_Decode()
    {
        using RasterImage source = TiffWriterTests.Picture(PixelFormat.Rgb24, 16, 16);
        using var encoded = new MemoryStream();
        source.Encode(encoded, new JpegEncoderOptions(Quality: 95, Subsampling: ChromaSubsampling.Yuv444));
        byte[] jpeg = encoded.ToArray();
        using var expected = RasterImage.Decode(jpeg);
        byte[] data = File(false, false, [jpeg], [(256, [16]), (257, [16]), (258, [8, 8, 8]), (259, [7]), (262, [6]), (277, [3])]);
        using var image = RasterImage.Decode(data);

        for (int y = 0; y < 16; y++)
        {
            CollectionAssert.AreEqual(expected.GetRowSpan(y)[..48].ToArray(), image.GetRowSpan(y)[..48].ToArray(), $"row {y}");
        }
    }

    [TestMethod]
    [Requirement("FR-IMG-339")]
    public void ReducedPages_AreNotCounted()
    {
        // The first directory is a thumbnail of the second.
        byte[] data =
        [
            0x49, 0x49, 42, 0, 8, 0, 0, 0,
            4, 0, 254, 0, 4, 0, 1, 0, 0, 0, 1, 0, 0, 0, 0, 1, 3, 0, 1, 0, 0, 0, 1, 0, 0, 0, 1, 1, 3, 0, 1, 0, 0, 0, 1, 0, 0, 0,
            17, 1, 4, 0, 1, 0, 0, 0, 0, 0, 0, 0, 62, 0, 0, 0,
            5, 0, 0, 1, 3, 0, 1, 0, 0, 0, 1, 0, 0, 0, 1, 1, 3, 0, 1, 0, 0, 0, 1, 0, 0, 0, 2, 1, 3, 0, 1, 0, 0, 0, 8, 0, 0, 0,
            6, 1, 3, 0, 1, 0, 0, 0, 1, 0, 0, 0, 17, 1, 4, 0, 1, 0, 0, 0, 128, 0, 0, 0, 0, 0, 0, 0, 77,
        ];
        using var image = RasterImage.Decode(data);

        AssertRows(image, [77]);
    }

    [TestMethod]
    [Requirement("FR-IMG-331")]
    public void LoopingChainAndBadEntry_AreReported()
    {
        var sink = new List<Diagnostic>();
        byte[] data = File(false, false, [[5]], [(256, [1]), (257, [1]), (258, [8]), (262, [1])]);
        int directory = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(4));
        int entries = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(directory));
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(directory + 2 + (12 * entries)), directory);
        using var image = RasterImage.Decode(data, Options(sink));

        AssertRows(image, [5]);
        Assert.AreEqual("PS1402", sink.Single().Code.ToString());
    }

    [TestMethod]
    public void EveryTruncation_FailsOrGivesAPartialImage()
    {
        foreach (TiffCompression compression in new[] { TiffCompression.Lzw, TiffCompression.Deflate, TiffCompression.PackBits })
        {
            using RasterImage source = TiffWriterTests.Picture(PixelFormat.Rgb24, 13, 9);
            using var output = new MemoryStream();
            source.Encode(output, new TiffEncoderOptions(compression, StripTargetBytes: 80));
            byte[] data = output.ToArray();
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
    public void CorruptedBytes_NeverEscapeAsOtherExceptions()
    {
        using RasterImage source = TiffWriterTests.Picture(PixelFormat.Rgb24, 13, 9);
        using var output = new MemoryStream();
        source.Encode(output, new TiffEncoderOptions(StripTargetBytes: 80));
        byte[] data = output.ToArray();
        for (int at = 4; at < data.Length; at++)
        {
            foreach (byte value in new byte[] { 0, 1, 0x7F, 0xFF })
            {
                byte[] changed = [.. data];
                changed[at] = value;
                try
                {
                    using var image = RasterImage.Decode(changed, new DecodeOptions { Limits = new ImageLimits(MaxPixels: 100_000) });
                }
                catch (PowerSharpException)
                {
                }
            }
        }
    }

    private static DecodeOptions Options(List<Diagnostic> sink)
    {
        return new DecodeOptions
        {
            Diagnostics = DiagnosticsSinks.Callback(diagnostic =>
            {
                sink.Add(diagnostic);
                return DiagnosticAction.Continue;
            }),
        };
    }

    internal static void AssertRows(RasterImage image, params int[][] rows)
    {
        Assert.AreEqual(rows.Length, image.Height);
        for (int y = 0; y < rows.Length; y++)
        {
            CollectionAssert.AreEqual(rows[y], image.GetRowSpan(y)[..rows[y].Length].ToArray().Select(value => (int)value).ToArray(), $"row {y}");
        }
    }

    // A file with one directory: the header, the strips or tiles, the values that do not fit, and the directory. Every value is a
    // LONG except the colour map and the bits per sample, which are SHORT.
    internal static byte[] File(
        bool bigEndian,
        bool big,
        byte[][] segments,
        (int Tag, int[] Values)[] entries,
        int offsetTag = 273,
        int countTag = 279)
    {
        List<byte> data = new(big ? [0, 0, 43, 0, 8, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0] : [0, 0, 42, 0, 0, 0, 0, 0]);
        data[0] = data[1] = bigEndian ? (byte)'M' : (byte)'I';
        if (bigEndian)
        {
            data[2] = 0;
            data[3] = big ? (byte)43 : (byte)42;
            if (big)
            {
                data[4] = 0;
                data[5] = 8;
            }
        }

        List<int> offsets = [];
        foreach (byte[] segment in segments)
        {
            offsets.Add(data.Count);
            data.AddRange(segment);
        }

        var all = new List<(int Tag, int[] Values)>(entries) { (offsetTag, [.. offsets]), (countTag, [.. segments.Select(s => s.Length)]) };
        all.Sort((a, b) => a.Tag.CompareTo(b.Tag));
        int word = big ? 8 : 4;
        List<(int Tag, int Type, int Count, byte[] Value)> fields = [];
        foreach ((int tag, int[] values) in all)
        {
            int size = tag is 258 or 320 ? 2 : 4;
            List<byte> bytes = [];
            foreach (int value in values)
            {
                bytes.AddRange(Number(value, size, bigEndian));
            }

            byte[] field;
            if (bytes.Count <= word)
            {
                field = [.. bytes, .. new byte[word - bytes.Count]];
            }
            else
            {
                field = Number(data.Count, word, bigEndian);
                data.AddRange(bytes);
            }

            // The sample range of a floating-point page is given as the bits of FLOAT values.
            fields.Add((tag, tag is 340 or 341 ? 11 : size == 2 ? 3 : 4, values.Length, field));
        }

        int directory = data.Count;
        data.AddRange(Number(fields.Count, big ? 8 : 2, bigEndian));
        foreach ((int tag, int type, int count, byte[] value) in fields)
        {
            data.AddRange(Number(tag, 2, bigEndian));
            data.AddRange(Number(type, 2, bigEndian));
            data.AddRange(Number(count, word, bigEndian));
            data.AddRange(value);
        }

        data.AddRange(new byte[word]);
        byte[] result = [.. data];
        Number(directory, word, bigEndian).CopyTo(result, big ? 8 : 4);
        return result;
    }

    private static byte[] Number(long value, int size, bool bigEndian)
    {
        byte[] bytes = new byte[size];
        for (int i = 0; i < size; i++)
        {
            bytes[bigEndian ? size - 1 - i : i] = (byte)(value >> (8 * i));
        }

        return bytes;
    }
}
