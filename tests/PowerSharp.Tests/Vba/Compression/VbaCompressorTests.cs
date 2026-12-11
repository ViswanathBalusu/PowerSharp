// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Vba.Compression;
using static PowerSharp.Tests.Vba.Compression.VbaChunkBuilder;

namespace PowerSharp.Tests.Vba.Compression;

/// <summary>Tests of <see cref="VbaCompressor"/> (T33.03.02, FR-VBA-013, FR-VBA-014, TR-VBA-001).</summary>
[TestClass]
public sealed class VbaCompressorTests
{
    // The decompressed and compressed forms of the examples of [MS-OVBA] section 3.2.
    private const string NoCompressionCompressed =
        "01 19 B0 00 61 62 63 64 65 66 67 68 00 69 6A 6B 6C 6D 6E 6F 70 00 71 72 73 74 75 76 2E";

    private const string NormalCompressed =
        "01 2F B0 00 23 61 61 61 62 63 64 65 82 66 00 70 61 67 68 69 6A 01 38 08 61 6B 6C 00 20 6D 6E 6F "
        + "70 06 71 02 70 04 00 72 73 74 75 76 10 77 78 79 7A 00 2C";

    private const string NormalDecompressed =
        "23 61 61 61 62 63 64 65 66 61 61 61 61 67 68 69 6A 61 61 61 61 61 6B 6C 61 61 61 6D 6E 6F 70 71 "
        + "61 61 61 61 61 61 61 61 61 61 61 61 72 73 74 75 76 77 78 79 7A 61 61 61";

    private const string MaximumCompressed = "01 03 B0 02 61 45 00";

    private static byte[] Compress(byte[] input)
    {
        return VbaCompressor.Compress(input);
    }

    private static byte[] Decompress(byte[] container)
    {
        using VbaDecompressedBuffer result = VbaDecompressor.Decompress(container);
        return result.Span.ToArray();
    }

    private static void AssertRoundTrip(byte[] input)
    {
        byte[] container = Compress(input);

        CollectionAssert.AreEqual(input, Decompress(container));
        Assert.IsLessThanOrEqualTo(VbaCompressor.GetMaxCompressedLength(input.Length), container.Length);
    }

    /// <summary>The (compressed flag, data length) of every chunk of a container.</summary>
    private static List<(bool Compressed, int DataLength)> ReadChunks(byte[] container)
    {
        var chunks = new List<(bool, int)>();
        int position = 1;
        while (position < container.Length)
        {
            int header = container[position] | (container[position + 1] << 8);
            Assert.AreEqual(0b011, (header >> 12) & 0b111);
            int dataLength = (header & 0x0FFF) + 1;
            chunks.Add(((header & 0x8000) != 0, dataLength));
            position += 2 + dataLength;
        }

        Assert.AreEqual(container.Length, position);
        return chunks;
    }

    private static byte[] RandomBytes(int seed, int length, int alphabet)
    {
        var random = new Random(seed);
        byte[] bytes = new byte[length];
        for (int i = 0; i < bytes.Length; i++)
        {
            bytes[i] = (byte)random.Next(alphabet);
        }

        return bytes;
    }

    // A straightforward transcription of the pseudocode of [MS-OVBA] 2.4.1.3.7 to 2.4.1.3.9 and 2.4.1.3.19.3 to
    // 2.4.1.3.19.4: scan every earlier byte of the chunk, nearest first, keep the strictly longer match.
    private static byte[] ReferenceCompress(byte[] input)
    {
        var output = new List<byte> { 0x01 };
        for (int start = 0; start < input.Length; start += 4096)
        {
            int end = Math.Min(start + 4096, input.Length);
            var data = new List<byte>();
            int current = start;
            bool fits = true;
            while (current < end && fits)
            {
                int flagIndex = data.Count;
                data.Add(0);
                int flags = 0;
                for (int index = 0; index < 8 && current < end; index++)
                {
                    int bestLength = 0;
                    int bestCandidate = 0;
                    for (int candidate = current - 1; candidate >= start; candidate--)
                    {
                        int c = candidate;
                        int d = current;
                        int length = 0;
                        while (d < end && input[d] == input[c])
                        {
                            length++;
                            c++;
                            d++;
                        }

                        if (length > bestLength)
                        {
                            bestLength = length;
                            bestCandidate = candidate;
                        }
                    }

                    if (bestLength >= 3)
                    {
                        int bitCount = 4;
                        while ((1 << bitCount) < current - start)
                        {
                            bitCount++;
                        }

                        int length = Math.Min(bestLength, (0xFFFF >> bitCount) + 3);
                        int token = ((current - bestCandidate - 1) << (16 - bitCount)) | (length - 3);
                        data.Add((byte)token);
                        data.Add((byte)(token >> 8));
                        flags |= 1 << index;
                        current += length;
                    }
                    else
                    {
                        data.Add(input[current++]);
                    }
                }

                data[flagIndex] = (byte)flags;
                if (data.Count > 4096)
                {
                    fits = false;
                }
            }

            if (fits)
            {
                int header = (data.Count - 1) | 0xB000;
                output.Add((byte)header);
                output.Add((byte)(header >> 8));
                output.AddRange(data);
            }
            else
            {
                int header = (end - start - 1) | 0x3000;
                output.Add((byte)header);
                output.Add((byte)(header >> 8));
                output.AddRange(input.AsSpan(start, end - start).ToArray());
            }
        }

        return output.ToArray();
    }

    // ---- The specification's examples (3.2.1 to 3.2.3), FR-VBA-013 ----

    [TestMethod]
    public void Compress_NoCompressionExample_MatchesPublishedBytes()
    {
        byte[] result = Compress(Encoding.ASCII.GetBytes("abcdefghijklmnopqrstuv."));

        CollectionAssert.AreEqual(Hex(NoCompressionCompressed), result);
    }

    [TestMethod]
    public void Compress_NormalCompressionExample_MatchesPublishedBytes()
    {
        byte[] result = Compress(Hex(NormalDecompressed));

        CollectionAssert.AreEqual(Hex(NormalCompressed), result);
    }

    [TestMethod]
    public void Compress_MaximumCompressionExample_MatchesPublishedBytes()
    {
        byte[] result = Compress(Enumerable.Repeat((byte)'a', 73).ToArray());

        CollectionAssert.AreEqual(Hex(MaximumCompressed), result);
    }

    // ---- Sizes around the chunk size ----

    [TestMethod]
    public void Compress_EmptyInput_IsTheSignatureByteAlone()
    {
        byte[] result = Compress([]);

        CollectionAssert.AreEqual(new byte[] { 0x01 }, result);
        Assert.AreEqual(0, Decompress(result).Length);
    }

    [TestMethod]
    public void Compress_SingleByte_RoundTripsAsOneLiteral()
    {
        byte[] result = Compress([0x42]);

        CollectionAssert.AreEqual(Hex("01 01 B0 00 42"), result);
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    [DataRow(4)]
    [DataRow(4095)]
    [DataRow(4096)]
    [DataRow(4097)]
    [DataRow(8191)]
    [DataRow(8192)]
    [DataRow(8193)]
    public void Compress_SizesAroundChunkBoundaries_RoundTrip(int length)
    {
        AssertRoundTrip(RandomBytes(length, length, 4));
        AssertRoundTrip(RandomBytes(length, length, 256));
        AssertRoundTrip(Enumerable.Repeat((byte)7, length).ToArray());
    }

    [TestMethod]
    public void Compress_4096RepeatedBytes_IsOneCompressedChunk()
    {
        byte[] input = Enumerable.Repeat((byte)'a', 4096).ToArray();

        byte[] result = Compress(input);

        Assert.AreEqual((true, 4), ReadChunks(result).Single());
        CollectionAssert.AreEqual(input, Decompress(result));
    }

    [TestMethod]
    public void Compress_4097RepeatedBytes_HasASecondChunkOfOneByte()
    {
        byte[] input = Enumerable.Repeat((byte)'a', 4097).ToArray();

        byte[] result = Compress(input);

        List<(bool Compressed, int DataLength)> chunks = ReadChunks(result);
        Assert.HasCount(2, chunks);
        Assert.AreEqual((true, 1 + 1 + 2), chunks[0]);
        Assert.AreEqual((true, 2), chunks[1]);
        CollectionAssert.AreEqual(input, Decompress(result));
    }

    [TestMethod]
    public void Compress_AllSameBytes_UsesOneLiteralAndMaximumCopies()
    {
        byte[] input = Enumerable.Repeat((byte)0, 100_000).ToArray();

        byte[] result = Compress(input);

        Assert.IsLessThan(2 * (100_000 / 4096 + 1) * 10, result.Length);
        CollectionAssert.AreEqual(input, Decompress(result));
    }

    // ---- Stored chunks (worst cases), FR-VBA-011 and FR-VBA-013 ----

    [TestMethod]
    public void Compress_IncompressibleFullChunk_IsStored()
    {
        // Random bytes have almost no repeats, so the tokens need about 4096 + 512 bytes and the chunk is stored.
        byte[] input = new byte[4096];
        new Random(4096).NextBytes(input);

        byte[] result = Compress(input);

        Assert.AreEqual(1 + 2 + 4096, result.Length);
        Assert.AreEqual(0xFF, result[1]);
        Assert.AreEqual(0x3F, result[2]);
        CollectionAssert.AreEqual(input, result[3..]);
        CollectionAssert.AreEqual(input, Decompress(result));
    }

    [TestMethod]
    public void Compress_IncompressibleMultiChunkInput_StoresEveryChunk()
    {
        byte[] input = new byte[4096 * 3];
        new Random(1234).NextBytes(input);

        byte[] result = Compress(input);

        Assert.IsTrue(ReadChunks(result).All(c => !c.Compressed && c.DataLength == 4096));
        Assert.AreEqual(1 + (3 * 4098), result.Length);
        Assert.AreEqual(VbaCompressor.GetMaxCompressedLength(input.Length), result.Length);
        CollectionAssert.AreEqual(input, Decompress(result));
    }

    [TestMethod]
    public void Compress_IncompressibleShortLastChunk_IsStoredAtItsTrueLengthWhenTokensDoNotFit()
    {
        byte[] input = new byte[4096 + 4000];
        new Random(77).NextBytes(input);

        byte[] result = Compress(input);

        List<(bool Compressed, int DataLength)> chunks = ReadChunks(result);
        Assert.AreEqual((false, 4096), chunks[0]);
        Assert.AreEqual((false, 4000), chunks[1]);
        CollectionAssert.AreEqual(input, Decompress(result));
    }

    [TestMethod]
    public void Compress_IncompressibleShortInput_StaysCompressedWhenTokensFit()
    {
        byte[] input = new byte[1000];
        new Random(5).NextBytes(input);

        byte[] result = Compress(input);

        Assert.AreEqual((true, 1000 + 125), ReadChunks(result).Single());
        CollectionAssert.AreEqual(input, Decompress(result));
    }

    [TestMethod]
    public void Compress_ChunkNearTheLimitOfWhatTokensCanHold_SwitchesToStoredLikeTheReference()
    {
        // Random bytes have almost no repeats, so n literals need about n + n / 8 bytes: the switch is near n = 3641.
        byte[] source = new byte[4096];
        new Random(9).NextBytes(source);

        Assert.IsTrue(ReadChunks(Compress(source[..3500])).Single().Compressed);
        Assert.IsFalse(ReadChunks(Compress(source[..3700])).Single().Compressed);
        for (int length = 3630; length <= 3650; length++)
        {
            byte[] input = source[..length];
            byte[] result = Compress(input);

            CollectionAssert.AreEqual(ReferenceCompress(input), result, $"length {length}");
            CollectionAssert.AreEqual(input, Decompress(result), $"length {length}");
        }
    }

    // ---- Agreement with the pseudocode ----

    [TestMethod]
    [DataRow(1, 600, 2)]
    [DataRow(2, 3000, 2)]
    [DataRow(3, 5000, 3)]
    [DataRow(4, 9000, 4)]
    [DataRow(5, 9000, 8)]
    [DataRow(6, 12000, 16)]
    [DataRow(7, 9000, 40)]
    [DataRow(8, 20000, 3)]
    public void Compress_RandomLowEntropyInput_EqualsThePseudocodeReference(int seed, int length, int alphabet)
    {
        byte[] input = RandomBytes(seed, length, alphabet);

        byte[] result = Compress(input);

        CollectionAssert.AreEqual(ReferenceCompress(input), result);
        CollectionAssert.AreEqual(input, Decompress(result));
    }

    [TestMethod]
    public void Compress_RunsAndRepeatedPhrases_EqualsThePseudocodeReference()
    {
        var random = new Random(2024);
        var bytes = new List<byte>();
        string[] phrases = ["Attribute VB_Name = ", "Option Explicit\r\n", "Sub Test()\r\n", "    Dim i As Long\r\n", "End Sub\r\n"];
        while (bytes.Count < 30_000)
        {
            switch (random.Next(3))
            {
                case 0:
                    bytes.AddRange(Encoding.ASCII.GetBytes(phrases[random.Next(phrases.Length)]));
                    break;
                case 1:
                    bytes.AddRange(Enumerable.Repeat((byte)random.Next(256), random.Next(1, 300)));
                    break;
                default:
                    for (int i = random.Next(1, 30); i > 0; i--)
                    {
                        bytes.Add((byte)random.Next(256));
                    }

                    break;
            }
        }

        byte[] input = bytes.ToArray();
        byte[] result = Compress(input);

        CollectionAssert.AreEqual(ReferenceCompress(input), result);
        CollectionAssert.AreEqual(input, Decompress(result));
        Assert.IsLessThan(input.Length, result.Length);
    }

    [TestMethod]
    public void Compress_NearestMatchWinsATie()
    {
        // The final "abc" matches the earlier ones at offsets 4 and 8; the nearer one wins (token 0x3000, not 0x7000).
        byte[] input = Encoding.ASCII.GetBytes("abcXabcYabc");

        byte[] result = Compress(input);

        CollectionAssert.AreEqual(Hex("01 09 B0 50 61 62 63 58 00 30 59 00 30"), result);
        CollectionAssert.AreEqual(ReferenceCompress(input), result);
    }

    // ---- Repeats across chunk boundaries ----

    [TestMethod]
    public void Compress_RepeatSpanningChunks_StartsEveryChunkWithLiterals()
    {
        // 6000 bytes of a 100-byte pattern: chunk 2 may not copy from chunk 1, so it restarts with literals.
        byte[] pattern = RandomBytes(11, 100, 256);
        byte[] input = Enumerable.Range(0, 6000).Select(i => pattern[i % 100]).ToArray();

        byte[] result = Compress(input);

        List<(bool Compressed, int DataLength)> chunks = ReadChunks(result);
        Assert.HasCount(2, chunks);
        int secondChunk = 1 + 2 + chunks[0].DataLength;
        Assert.AreEqual(0x00, result[secondChunk + 2], "the first token sequence of a chunk starts with literals");
        CollectionAssert.AreEqual(input, Decompress(result));
        CollectionAssert.AreEqual(ReferenceCompress(input), result);
    }

    [TestMethod]
    public void Compress_ChunksCompressIndependently()
    {
        byte[] first = RandomBytes(21, 4096, 5);
        byte[] second = RandomBytes(22, 3000, 5);
        byte[] together = [.. first, .. second];

        byte[] result = Compress(together);

        byte[] firstAlone = Compress(first);
        byte[] secondAlone = Compress(second);
        CollectionAssert.AreEqual(firstAlone, result[..firstAlone.Length]);
        CollectionAssert.AreEqual(secondAlone[1..], result[firstAlone.Length..]);
    }

    [TestMethod]
    public void Compress_LongRunAcrossAllCopyBitSplits_RoundTrips()
    {
        // Copies at positions 16, 17, 32, 33, 4095 use different bit counts; the runs force a copy at each.
        foreach (int prefix in new[] { 1, 15, 16, 17, 31, 32, 33, 255, 256, 257, 1023, 1024, 1025, 2047, 2048, 2049, 4000 })
        {
            byte[] noise = RandomBytes(prefix, prefix, 256);
            byte[] input = [.. noise, .. Enumerable.Repeat((byte)0xEE, 90), .. noise.Take(Math.Min(prefix, 50))];
            AssertRoundTrip(input);
            CollectionAssert.AreEqual(ReferenceCompress(input), Compress(input));
        }
    }

    [TestMethod]
    public void Compress_CopyLengthIsCappedByTheBitSplit()
    {
        // At position 2048 the offset field has 11 bits, leaving 5 for the length: at most 31 + 3 = 34 bytes per copy.
        byte[] noise = RandomBytes(31, 2048, 256);
        byte[] input = [.. noise, .. noise.Take(100)];

        byte[] result = Compress(input);

        CollectionAssert.AreEqual(input, Decompress(result));
        CollectionAssert.AreEqual(ReferenceCompress(input), result);
    }

    // ---- Random round trips ----

    [TestMethod]
    public void Compress_ManySeededRandomInputs_RoundTripAndAgreeWithTheReference()
    {
        var random = new Random(33_001);
        for (int round = 0; round < 60; round++)
        {
            int length = random.Next(0, 10_000);
            int alphabet = new[] { 1, 2, 3, 5, 16, 256 }[random.Next(6)];
            byte[] input = RandomBytes(random.Next(), length, alphabet);

            byte[] result = Compress(input);

            CollectionAssert.AreEqual(input, Decompress(result), $"round {round}");
            CollectionAssert.AreEqual(ReferenceCompress(input), result, $"round {round}");
        }
    }

    [TestMethod]
    public void Compress_LargeMixedInput_RoundTrips()
    {
        byte[] input = new byte[1 << 20];
        var random = new Random(404);
        for (int i = 0; i < input.Length; i += 1000)
        {
            int run = random.Next(1, 1000);
            int value = random.Next(256);
            for (int j = i; j < Math.Min(i + run, input.Length); j++)
            {
                input[j] = (byte)value;
            }

            for (int j = i + run; j < Math.Min(i + 1000, input.Length); j++)
            {
                input[j] = (byte)random.Next(8);
            }
        }

        AssertRoundTrip(input);
    }

    // ---- Determinism and buffers, FR-VBA-013 and FR-VBA-014 ----

    [TestMethod]
    public void Compress_SameInputTwice_GivesIdenticalBytes()
    {
        byte[] input = RandomBytes(99, 20_000, 6);

        byte[] first = Compress(input);
        Compress(RandomBytes(100, 7000, 256));
        byte[] second = Compress(input);

        CollectionAssert.AreEqual(first, second);
    }

    [TestMethod]
    public void Compress_IntoDirtyDestination_GivesTheSameBytesAsTheArrayOverload()
    {
        byte[] input = RandomBytes(55, 9000, 7);
        byte[] expected = Compress(input);
        byte[] destination = new byte[VbaCompressor.GetMaxCompressedLength(input.Length) + 10];
        Array.Fill(destination, (byte)0xAA);

        int written = VbaCompressor.Compress(input, destination);

        Assert.AreEqual(expected.Length, written);
        CollectionAssert.AreEqual(expected, destination[..written]);
        Assert.IsTrue(destination[written..].All(b => b == 0xAA));
    }

    [TestMethod]
    public void Compress_ConcurrentCalls_AllGiveTheSameBytes()
    {
        byte[] input = RandomBytes(66, 30_000, 5);
        byte[] expected = Compress(input);

        Parallel.For(0, 16, _ => CollectionAssert.AreEqual(expected, Compress(input)));
    }

    [TestMethod]
    public void Compress_DestinationTooSmall_Throws()
    {
        byte[] input = new byte[100];

        Assert.ThrowsExactly<ArgumentException>(() => VbaCompressor.Compress(input, new byte[1 + 4097]));
    }

    [TestMethod]
    public void GetMaxCompressedLength_CountsAHeaderAndFullChunkPerChunk()
    {
        Assert.AreEqual(1, VbaCompressor.GetMaxCompressedLength(0));
        Assert.AreEqual(1 + 4098, VbaCompressor.GetMaxCompressedLength(1));
        Assert.AreEqual(1 + 4098, VbaCompressor.GetMaxCompressedLength(4096));
        Assert.AreEqual(1 + (2 * 4098), VbaCompressor.GetMaxCompressedLength(4097));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => VbaCompressor.GetMaxCompressedLength(-1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => VbaCompressor.GetMaxCompressedLength(int.MaxValue));
    }
}
