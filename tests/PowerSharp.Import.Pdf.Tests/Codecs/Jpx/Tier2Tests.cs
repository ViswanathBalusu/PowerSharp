// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Import.Pdf.Codecs.Jpx;
using PowerSharp.Import.Pdf.Tests.Filters;
using PowerSharp.Import.Pdf.Tests.Fixtures;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Codecs.Jpx;

/// <summary>
/// Tests of the packets of JPEG 2000 (T31.10.03). The tag tree of figure B.12, the packet headers of table B.5 and the lengths of section B.10.7.2 of
/// ITU-T T.800 are data of the standard. The progression orders are checked with <see cref="JpxEncoder"/>, which goes through them point by point.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-068")]
public sealed class Tier2Tests
{
    // A codestream with one component of 8 bits, the 5-3 transformation, no decomposition and one tile-part.
    private static byte[] Codestream(byte width, byte height, byte blockBits, byte layers, byte style, byte[] data)
    {
        return
        [
            0xFF, 0x4F, .. JpxEncoder.Segment(0xFF51, [0, 0, 0, 0, 0, width, 0, 0, 0, height, .. new byte[8], 0, 0, 0, width, 0, 0, 0, height, .. new byte[8], 0, 1, 7, 1, 1]),
            .. JpxEncoder.Segment(0xFF52, [0, 0, 0, layers, 0, 0, (byte)(blockBits - 2), (byte)(blockBits - 2), style, 1]),
            .. JpxEncoder.Segment(0xFF5C, [0x40, 0x40]),
            .. JpxEncoder.Segment(0xFF90, [0, 0, 0, 0, 0, 0, 0, 1]), 0xFF, 0x93, .. data, 0xFF, 0xD9,
        ];
    }

    private static JpxCodeBlock[] Blocks(byte[] codestream, bool complete = true)
    {
        JpxWork work = JpxHeaderTests.Work();
        var header = CodestreamHeader.Read(codestream, work);
        Assert.IsNotNull(header);
        JpxTile tile = header.Tiles.Single();
        var layout = TileLayout.Create(header, tile, work);
        Assert.IsNotNull(layout);
        Assert.AreEqual(complete, Tier2Decoder.Read(layout, tile, Progression.VolumesOf(header, tile), 0, work));
        return layout.Components[0].Resolutions[0].Bands[0].Precincts.Single().Blocks;
    }

    [TestMethod]
    public void TagTree_ExampleOfTheStandard()
    {
        var reader = new PacketBitReader(FilterTestContext.Bits("01111 001 101"));
        var tree = new TagTree(6, 3);

        Assert.AreEqual(1, tree.Decode(reader, 0, 0, 100));
        Assert.AreEqual(3, tree.Decode(reader, 1, 0, 100));
        Assert.AreEqual(2, tree.Decode(reader, 2, 0, 100));
        Assert.IsFalse(reader.HasFailed);
    }

    [TestMethod]
    public void PacketHeaders_ExampleOfTheStandard()
    {
        byte[] data =
        [
            .. FilterTestContext.Bits("1 111 000111 1100 0 0100 1 01 10 10 00100 0 0 0"), 1, 2, 3, 4, 11, 12, 13, 14,
            .. FilterTestContext.Bits("1 1 1100 0 1010 0 10 0 1 1 0 0 001 1 00011 0 0 010"), 21, 22, 23, 24, 25, 26, 27, 28, 29, 30, 31, 41, 42,
        ];
        JpxCodeBlock[] blocks = Blocks(Codestream(12, 8, 2, 2, 0, data));

        Assert.AreSequenceEqual(
            ["3:6 0102030415161718191A1B1C1D1E", "4:2 0B0C0D0E", "-", "-", "3:1 1F", "6:1 292A"],
            blocks.Select(static block => block.IsIncluded
                ? $"{block.ZeroPlanes}:{block.Passes} " + string.Concat(block.Segments.Single().Chunks.Select(static chunk => Convert.ToHexString(chunk.Span)))
                : "-").ToArray());
    }

    [TestMethod]
    public void PacketHeaders_LengthsOfSeveralSegments_ExampleOfTheStandard()
    {
        // The passes 9 to 13 with selective arithmetic coding bypass, after a packet with the passes 0 to 8 in one byte.
        byte[] data =
        [
            .. FilterTestContext.Bits("1 1 1 1111 00011 0 000001"), 99,
            .. FilterTestContext.Bits("1 1 1110 111110 00000110 001001011 10000110 11000000"), .. new byte[6 + 75 + 134 + 192],
        ];
        JpxCodeBlock block = Blocks(Codestream(4, 4, 2, 2, JpxEncoder.Bypass, data)).Single();

        Assert.AreSequenceEqual([(10, 7), (2, 75), (1, 134), (1, 192)], block.Segments.Select(static s => (s.Passes, s.Chunks.Sum(static chunk => chunk.Length))).ToArray());
        Assert.AreEqual(8, block.LengthBits);
    }

    [TestMethod]
    public void PacketHeaders_StuffedBits()
    {
        // The bit after eight ones is no data, and a header that ends with 0xFF is followed by a stuffed byte.
        var reader = new PacketBitReader(new byte[] { 0xFF, 0x7F, 0xFF, 0x00, 0x55 });
        Assert.AreEqual(0x7FFF, reader.Bits(15));
        Assert.AreEqual(0xFF, reader.Bits(8));
        reader.Align();
        Assert.AreEqual(4, reader.Position);
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    [DataRow(4)]
    public void Progression_EachOrder(int order)
    {
        foreach (int packed in (int[])[0, 1, 2])
        {
            var encoder = new JpxEncoder
            {
                Right = 61,
                Bottom = 47,
                Left = 6,
                Top = 5,
                TileWidth = 33,
                TileHeight = 27,
                TileLeft = 1,
                TileTop = 4,
                Order = order,
                Layers = 3,
                Precincts = [0x21, 0x32, 0x43],
                Levels = 3,
                BlockWidthBits = 3,
                BlockHeightBits = 2,
                Components = [new(8), new(8, false, 2, 1) { Levels = 2 }, new(6, true, 3, 2)],
                Markers = packed != 1,
                PackedHeaders = packed,
                TileParts = packed + 1,
            };
            JpxDecodeTests.AssertExact(encoder);
        }
    }

    [TestMethod]
    public void Progression_Changes_DoNotRepeatPackets()
    {
        foreach (bool inTile in (bool[])[false, true])
        {
            JpxDecodeTests.AssertExact(new JpxEncoder
            {
                Right = 40,
                Bottom = 32,
                Layers = 4,
                Levels = 3,
                Precincts = [0x33, 0x44],
                Components = [new(8), new(8)],
                VolumesInTile = inTile,
                Volumes = [new(0, 0, 2, 2, 2, 0), new(0, 1, 3, 4, 2, 2), new(0, 0, 4, 4, 2, 4)],
            });
        }
    }

    [TestMethod]
    public void Needed_LeavesOutTheHighResolutionLevelsAtTheEnd()
    {
        byte[] data = new JpxEncoder { Right = 32, Bottom = 32, Levels = 3, Order = 1 }.Encode(static (_, x, y) => (x * y) & 0xFF);
        CodestreamHeader header = CodestreamHeader.Read(data, JpxHeaderTests.Work())!;
        JpxTile tile = header.Tiles.Single();
        TileLayout layout = TileLayout.Create(header, tile, JpxHeaderTests.Work())!;

        Assert.AreEqual(3, Progression.Needed(layout, Progression.VolumesOf(header, tile), 1).Single().ResolutionEnd);
        Assert.IsTrue(Tier2Decoder.Read(layout, tile, Progression.VolumesOf(header, tile), 1, JpxHeaderTests.Work()));
        Assert.IsEmpty(layout.Components[0].Resolutions[3].Bands[0].Precincts);
        Assert.IsNotEmpty(layout.Components[0].Resolutions[2].Bands[0].Precincts);
    }

    [TestMethod]
    public void Packets_DataThatEndsEarly_IsReported()
    {
        // The header promises four bytes and there are two.
        JpxCodeBlock block = Blocks(Codestream(4, 4, 2, 1, 0, [.. FilterTestContext.Bits("1 1 1 0 0 100"), 1, 2]), complete: false).Single();
        Assert.IsTrue(block.Segments.Single().IsTruncated);

        // Packets that are missing at the end are allowed.
        _ = Blocks(Codestream(4, 4, 2, 3, 0, [.. FilterTestContext.Bits("1 1 1 0 0 010"), 1, 2]));
    }

    [TestMethod]
    public void Packets_WorkIsLimited()
    {
        // 65535 layers for 2^20 samples in precincts of one sample.
        var encoder = new JpxEncoder { Right = 8, Bottom = 8, Levels = 0, Precincts = [0x00] };
        byte[] data = encoder.Encode(static (_, _, _) => 0);
        const int Width = 8;
        const int TileWidth = 24;
        foreach (int index in (int[])[Width, Width + 4, TileWidth, TileWidth + 4])
        {
            data.AsSpan(index, 4).Clear();
            data[index + 2] = 4;
        }

        int layers = data.AsSpan().IndexOf((ReadOnlySpan<byte>)[0xFF, 0x52]) + 6;
        data.AsSpan(layers, 2).Fill(0xFF);
        byte[] header = data[..(data.AsSpan().IndexOf((ReadOnlySpan<byte>)[0xFF, 0x90]) + 6)];
        JpxWork work = JpxHeaderTests.Work();
        var read = CodestreamHeader.Read((byte[])[.. header, 0, 0, 0, 0, 0, 1, 0xFF, 0x93, .. new byte[40_000_000]], work);
        Assert.IsNotNull(read);
        _ = JpxDecoder.Decode(read, [0], work, out bool damaged);
        Assert.IsTrue(damaged);
        Assert.IsTrue(work.IsExceeded);
    }
}
