// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using PowerSharp.Testing;
using PowerSharp.Text.Embedding;
using PowerSharp.Text.Fonts.OpenType;

namespace PowerSharp.Text.Tests.Embedding;

/// <summary>
/// The coordinate triplets of WOFF 2.0 and MicroType Express (T12.24.06), against a reader and a writer that take them case by case as the table of the specifications has them.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-LYT-352")]
[Requirement("FR-LYT-355")]
public sealed class TripletPointsTests
{
    [TestMethod]
    public void EveryEncoding_HasTheDeltasOfTheTable()
    {
        byte[][] samples = [[0, 0, 0, 0], [255, 255, 255, 255], [0x12, 0x34, 0x56, 0x78], [0x80, 0x01, 0x7F, 0xFE]];
        for (int code = 0; code < 128; code++)
        {
            foreach (byte[] sample in samples)
            {
                byte[] data = sample[..ByteCount(code)];
                (int dx, int dy) = Decode(code, data);
                var points = new TripletPoints();
                var reader = new FontDataReader(data);

                TripletFault fault = points.Read([(byte)code], ref reader);

                bool fits = dx is >= short.MinValue and <= short.MaxValue && dy is >= short.MinValue and <= short.MaxValue;
                Assert.AreEqual(fits ? TripletFault.None : TripletFault.OutOfRange, fault, $"code {code}");
                if (fits)
                {
                    Assert.AreEqual((dx, dy, dx, dy), (points.XMin, points.YMin, points.XMax, points.YMax), $"code {code}");
                    Assert.IsTrue(reader.IsAtEnd, $"code {code}");
                }
            }
        }
    }

    [TestMethod]
    public void RandomGlyphs_AreWrittenAsPointByPoint()
    {
        var random = new Random(11);
        var points = new TripletPoints();
        for (int round = 0; round < 2000; round++)
        {
            // Few different encodings in a glyph give repeated flags; every tenth glyph is one long run.
            int count = round % 10 == 0 ? random.Next(200, 900) : random.Next(40);
            int first = random.Next(120);
            byte[] flags = new byte[count];
            var data = new List<byte>();
            for (int i = 0; i < count; i++)
            {
                int code = round % 10 == 0 ? 20 : Math.Min(127, first + random.Next(round % 3 == 0 ? 128 : 3));
                flags[i] = (byte)(code | (round % 2 == 0 && random.Next(4) == 0 ? 0x80 : 0));
                for (int b = ByteCount(code); b > 0; b--)
                {
                    data.Add((byte)(round % 10 == 0 ? 0 : random.Next(256)));
                }
            }

            bool overlaps = round % 5 == 0;
            byte[]? expected = Write(flags, [.. data], overlaps);
            var reader = new FontDataReader([.. data, 1, 2, 3]);

            TripletFault fault = points.Read(flags, ref reader, overlaps);

            Assert.AreEqual(expected is null ? TripletFault.OutOfRange : TripletFault.None, fault, $"round {round}");
            if (expected is not null)
            {
                Assert.AreEqual(data.Count, reader.Position);
                byte[] glyph = new byte[4 + (5 * count)];
                int end = points.Write(glyph, 4);
                CollectionAssert.AreEqual(expected, glyph[4..end], $"round {round}");
            }
        }
    }

    [TestMethod]
    [DataRow(0, 0)]
    [DataRow(90, 1)]
    [DataRow(121, 2)]
    [DataRow(127, 3)]
    public void DataThatEndsInsideATriplet_IsAFault(int code, int bytes)
    {
        var reader = new FontDataReader(new byte[5 + bytes]);

        Assert.AreEqual(TripletFault.Truncated, new TripletPoints().Read([0, 0, 0, 0, 0, (byte)code], ref reader));
    }

    [TestMethod]
    public void NoPoints_WriteNothing()
    {
        var points = new TripletPoints();
        var reader = new FontDataReader([1, 2]);

        Assert.AreEqual(TripletFault.None, points.Read([], ref reader, overlaps: true));
        Assert.AreEqual(0, reader.Position);
        Assert.AreEqual(7, points.Write(new byte[7], 7));
    }

    private static int ByteCount(int code)
    {
        return code < 84 ? 1 : code < 120 ? 2 : code < 124 ? 3 : 4;
    }

    private static (int X, int Y) Decode(int code, ReadOnlySpan<byte> data)
    {
        int xSign = (code & 1) != 0 ? 1 : -1;
        int ySign = (code & 2) != 0 ? 1 : -1;
        switch (code)
        {
            case < 10:
                return (0, xSign * (((code & 14) << 7) + data[0]));
            case < 20:
                return (xSign * ((((code - 10) & 14) << 7) + data[0]), 0);
            case < 84:
                return (xSign * (1 + ((code - 20) & 0x30) + (data[0] >> 4)), ySign * (1 + (((code - 20) & 0x0C) << 2) + (data[0] & 0x0F)));
            case < 120:
                return (xSign * (1 + (((code - 84) / 12) << 8) + data[0]), ySign * (1 + ((((code - 84) % 12) >> 2) << 8) + data[1]));
            case < 124:
                return (xSign * ((data[0] << 4) + (data[1] >> 4)), ySign * (((data[1] & 0x0F) << 8) + data[2]));
            default:
                return (xSign * ((data[0] << 8) + data[1]), ySign * ((data[2] << 8) + data[3]));
        }
    }

    // The flags with the repetitions and then the coordinates; null when a coordinate leaves the 16-bit range.
    private static byte[]? Write(byte[] flags, ReadOnlySpan<byte> data, bool overlaps)
    {
        var output = new List<byte>();
        var xs = new List<byte>();
        var ys = new List<byte>();
        int x = 0;
        int y = 0;
        int last = -1;
        int repeat = 0;
        for (int i = 0; i < flags.Length; i++)
        {
            int code = flags[i] & 0x7F;
            (int dx, int dy) = Decode(code, data);
            data = data[ByteCount(code)..];
            x += dx;
            y += dy;
            if (x is < short.MinValue or > short.MaxValue || y is < short.MinValue or > short.MaxValue)
            {
                return null;
            }

            int flag = (flags[i] < 0x80 ? 0x01 : 0) | (i == 0 && overlaps ? 0x40 : 0) | Add(xs, dx, 0x02, 0x10) | Add(ys, dy, 0x04, 0x20);
            if (flag == last && repeat < 255)
            {
                if (repeat++ == 0)
                {
                    output[^1] |= 0x08;
                    output.Add(0);
                }

                output[^1] = (byte)repeat;
                continue;
            }

            output.Add((byte)flag);
            last = flag;
            repeat = 0;
        }

        return [.. output, .. xs, .. ys];

        static int Add(List<byte> bytes, int delta, int isShort, int isSameOrPositive)
        {
            if (delta == 0)
            {
                return isSameOrPositive;
            }

            if (Math.Abs(delta) <= 255)
            {
                bytes.Add((byte)Math.Abs(delta));
                return isShort | (delta > 0 ? isSameOrPositive : 0);
            }

            byte[] value = new byte[2];
            BinaryPrimitives.WriteInt16BigEndian(value, unchecked((short)delta));
            bytes.AddRange(value);
            return 0;
        }
    }
}
