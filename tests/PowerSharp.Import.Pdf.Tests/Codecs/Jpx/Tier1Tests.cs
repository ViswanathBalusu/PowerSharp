// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Import.Pdf.Codecs.Jpx;
using PowerSharp.Import.Pdf.Tests.Fixtures;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Codecs.Jpx;

/// <summary>
/// Tests of the coding passes of JPEG 2000 (T31.10.02). The blocks of ITU-T T.800 section J.10 are data of the standard, and table D.6 says what each pass
/// decodes; the other blocks come from <see cref="Tier1Encoder"/>. <see cref="MqDecoderTests"/> has the test sequence of the arithmetic coder.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-068")]
public sealed class Tier1Tests
{
    private static JpxCodeBlock Block(int width, int height, int zeroPlanes, IEnumerable<(int Passes, byte[] Data)> segments)
    {
        var block = new JpxCodeBlock(new JpxRectangle(0, 0, width, height)) { ZeroPlanes = zeroPlanes };
        foreach ((int passes, byte[] data) in segments)
        {
            // Bytes that come from several packets.
            var segment = new JpxCodewordSegment { Passes = passes };
            segment.Chunks.Add(data.AsMemory(0, data.Length / 3));
            segment.Chunks.Add(data.AsMemory(data.Length / 3));
            block.Segments.Add(segment);
        }

        return block;
    }

    private static long[] Decode(JpxCodeBlock block, JpxBandKind kind, int planes, int style = 0, bool valid = true)
    {
        var decoder = new Tier1Decoder();
        Assert.AreEqual(valid, decoder.Decode(block, kind, planes, (JpxBlockStyle)style));
        long width = block.Area.Width;
        return [.. Enumerable.Range(0, (int)(width * block.Area.Height)).Select(i => decoder.Coefficient((int)(i % width), (int)(i / width), out _))];
    }

    private static long[] Sample(int length, int bits, int seed)
    {
        // Mostly small values and a few large ones, as coefficients are.
        var random = new Random(seed);
        return [.. Enumerable.Range(0, length).Select(_ => (long)(Math.Pow(random.NextDouble(), 6) * ((1L << bits) - 1)) * (random.Next(2) == 0 ? 1 : -1))];
    }

    [TestMethod]
    public void Decode_BlocksOfTheStandard()
    {
        Assert.AreSequenceEqual([-26, -22, -30, -32, -19], Decode(Block(1, 5, 3, [(16, Convert.FromHexString("018F0DC8755D"))]), JpxBandKind.LowLow, 9));
        Assert.AreSequenceEqual([1, 5, 1, 0], Decode(Block(1, 4, 7, [(7, Convert.FromHexString("0FB176"))]), JpxBandKind.LowHigh, 10));
    }

    [TestMethod]
    public void Decode_PassByPass_LikeTableD6()
    {
        // What is known after each pass of the four coefficients 10, 1, 3 and -7.
        long[][] expected =
        [
            [8, 0, 0, 0], [8, 0, 0, 0], [8, 0, 0, 0], [8, 0, 0, -4], [8, 0, 2, -4], [10, 0, 2, -6], [10, 0, 2, -6], [10, 1, 2, -6], [10, 1, 3, -7], [10, 1, 3, -7],
        ];
        List<(int Passes, byte[] Data)> segments = Tier1Encoder.Encode([10, 1, 3, -7], 1, 4, 0, JpxEncoder.TerminateAll, out int planes);
        Assert.HasCount(expected.Length, segments);
        Assert.AreEqual(4, planes);
        for (int count = 1; count <= expected.Length; count++)
        {
            Assert.AreSequenceEqual(expected[count - 1], Decode(Block(1, 4, 0, segments.Take(count)), JpxBandKind.LowLow, 4, JpxEncoder.TerminateAll), $"{count}");
        }
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    public void Decode_EveryStyle(int kind)
    {
        for (int style = 0; style < 64; style++)
        {
            (int width, int height) = (5 + (style % 13), 3 + (style % 11));
            long[] values = Sample(width * height, 3 + (style % 14), style);
            List<(int, byte[])> segments = Tier1Encoder.Encode(values, width, height, kind, style, out int planes);
            Assert.AreSequenceEqual(values, Decode(Block(width, height, 2, segments), (JpxBandKind)kind, planes + 2, style), $"{style}");
        }
    }

    [TestMethod]
    public void Decode_ManyBitPlanes()
    {
        long[] values = [(1L << 40) + 12345, -(1L << 39), 0, 77, -1, 1L << 20];
        List<(int, byte[])> segments = Tier1Encoder.Encode(values, 3, 2, 3, 0, out int planes);
        Assert.AreSequenceEqual(values, Decode(Block(3, 2, 0, segments), JpxBandKind.HighHigh, planes));
    }

    [TestMethod]
    public void Coefficient_TellsTheMissingBits()
    {
        List<(int, byte[])> segments = Tier1Encoder.Encode([10, 1, 3, -7], 1, 4, 0, JpxEncoder.TerminateAll, out _);
        var decoder = new Tier1Decoder();

        // The significance propagation pass of the second lowest plane visits the third coefficient only.
        Assert.IsTrue(decoder.Decode(Block(1, 4, 0, segments.Take(5)), JpxBandKind.LowLow, 4, JpxBlockStyle.TerminateAll));
        _ = decoder.Coefficient(0, 0, out int first);
        _ = decoder.Coefficient(0, 2, out int third);
        Assert.AreEqual((2, 1), (first, third));
    }

    [TestMethod]
    public void Decode_InvalidData_IsReported()
    {
        // More passes than bit-planes, and a wrong segmentation symbol.
        _ = Decode(Block(4, 4, 0, [(60, [1, 2, 3])]), JpxBandKind.LowLow, 3, valid: false);
        _ = Decode(Block(4, 4, 9, [(1, [1, 2, 3])]), JpxBandKind.LowLow, 3, valid: false);
        _ = Decode(Block(4, 4, 0, [(1, [0xFF, 0x7F, 0x12])]), JpxBandKind.LowLow, 3, JpxEncoder.Symbols, valid: false);
    }
}
