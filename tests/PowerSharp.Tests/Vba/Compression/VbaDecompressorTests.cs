// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Vba;
using PowerSharp.Vba.Compression;
using static PowerSharp.Tests.Vba.Compression.VbaChunkBuilder;

namespace PowerSharp.Tests.Vba.Compression;

/// <summary>Tests of <see cref="VbaDecompressor"/> (T33.03.01, FR-VBA-010 to FR-VBA-012, FR-VBA-014).</summary>
[TestClass]
public sealed class VbaDecompressorTests
{
    // The three examples of [MS-OVBA] section 3.2, copied byte for byte from the published specification.
    private const string NoCompressionCompressed =
        "01 19 B0 00 61 62 63 64 65 66 67 68 00 69 6A 6B 6C 6D 6E 6F 70 00 71 72 73 74 75 76 2E";

    private const string NormalCompressed =
        "01 2F B0 00 23 61 61 61 62 63 64 65 82 66 00 70 61 67 68 69 6A 01 38 08 61 6B 6C 00 20 6D 6E 6F "
        + "70 06 71 02 70 04 00 72 73 74 75 76 10 77 78 79 7A 00 2C";

    private const string NormalDecompressed =
        "23 61 61 61 62 63 64 65 66 61 61 61 61 67 68 69 6A 61 61 61 61 61 6B 6C 61 61 61 6D 6E 6F 70 71 "
        + "61 61 61 61 61 61 61 61 61 61 61 61 72 73 74 75 76 77 78 79 7A 61 61 61";

    private const string MaximumCompressed = "01 03 B0 02 61 45 00";

    private static byte[] Decompress(byte[] container)
    {
        using VbaDecompressedBuffer result = VbaDecompressor.Decompress(container);
        return result.Span.ToArray();
    }

    private static void AssertCorrupt(byte[] container, string expectedFragment)
    {
        InvalidDataException exception = Assert.ThrowsExactly<InvalidDataException>(() => Decompress(container));
        Assert.StartsWith("PS3301", exception.Message, StringComparison.Ordinal);
        Assert.Contains(expectedFragment, exception.Message, StringComparison.Ordinal);
    }

    // ---- The specification's examples (3.2.1 to 3.2.3) ----

    [TestMethod]
    public void Decompress_NoCompressionExample_RestoresText()
    {
        byte[] result = Decompress(Hex(NoCompressionCompressed));

        Assert.AreEqual("abcdefghijklmnopqrstuv.", Encoding.ASCII.GetString(result));
    }

    [TestMethod]
    public void Decompress_NormalCompressionExample_RestoresText()
    {
        byte[] result = Decompress(Hex(NormalCompressed));

        CollectionAssert.AreEqual(Hex(NormalDecompressed), result);
        Assert.AreEqual("#aaabcdefaaaaghijaaaaaklaaamnopqaaaaaaaaaaaarstuvwxyzaaa", Encoding.ASCII.GetString(result));
    }

    [TestMethod]
    public void Decompress_MaximumCompressionExample_ExpandsOverlappingCopy()
    {
        byte[] result = Decompress(Hex(MaximumCompressed));

        Assert.AreEqual(73, result.Length);
        Assert.IsTrue(result.All(b => b == 0x61));
    }

    // ---- Stored (uncompressed) chunks, FR-VBA-011 ----

    [TestMethod]
    public void Decompress_StoredChunk_CopiesExactly4096Bytes()
    {
        byte[] payload = Enumerable.Range(0, 4096).Select(i => (byte)(i * 7)).ToArray();
        byte[] container = Container(StoredChunk(payload));

        Assert.AreEqual(0xFF, container[1]);
        Assert.AreEqual(0x3F, container[2]);
        CollectionAssert.AreEqual(payload, Decompress(container));
    }

    [TestMethod]
    public void Decompress_ShorterLastStoredChunk_IsAccepted()
    {
        byte[] first = Enumerable.Range(0, 4096).Select(i => (byte)i).ToArray();
        byte[] last = [1, 2, 3, 4, 5, 6, 7, 8, 9, 10];

        byte[] result = Decompress(Container(StoredChunk(first), StoredChunk(last)));

        Assert.AreEqual(4106, result.Length);
        CollectionAssert.AreEqual(last, result[4096..]);
    }

    [TestMethod]
    public void Decompress_StoredThenCompressedChunk_ConcatenatesChunks()
    {
        byte[] stored = Enumerable.Range(0, 4096).Select(i => (byte)(i + 1)).ToArray();
        byte[] compressedChunk = Hex(NormalCompressed)[1..];

        byte[] result = Decompress(Container(StoredChunk(stored), compressedChunk));

        CollectionAssert.AreEqual(stored, result[..4096]);
        CollectionAssert.AreEqual(Hex(NormalDecompressed), result[4096..]);
    }

    // ---- Maximum-size chunks ----

    [TestMethod]
    public void Decompress_ChunkOfExactly4096Bytes_IsAccepted()
    {
        // 'a' then one copy of 4095 bytes from offset 1.
        byte[] chunk = CompressedChunk(ChunkData([Lit((byte)'a'), Copy(1, 4095)]));

        byte[] result = Decompress(Container(chunk));

        Assert.AreEqual(4096, result.Length);
        Assert.IsTrue(result.All(b => b == (byte)'a'));
    }

    [TestMethod]
    public void Decompress_TwoMaximumChunks_RestartOffsetsInEachChunk()
    {
        byte[] chunk = CompressedChunk(ChunkData([Lit((byte)'a'), Copy(1, 4095)]));
        byte[] other = CompressedChunk(ChunkData([Lit((byte)'b'), Copy(1, 4095)]));

        byte[] result = Decompress(Container(chunk, other));

        Assert.AreEqual(8192, result.Length);
        Assert.IsTrue(result[..4096].All(b => b == (byte)'a'));
        Assert.IsTrue(result[4096..].All(b => b == (byte)'b'));
    }

    [TestMethod]
    public void Decompress_MaximumCopyLengthAtPositionOne_Is4098BytesWhenItFits()
    {
        // The largest length field (12 bits) copies 4098 bytes, which does not fit after one literal.
        byte[] chunk = CompressedChunk(ChunkData([Lit((byte)'a'), Copy(1, 4098)]));

        AssertCorrupt(Container(chunk), "more than 4096");
    }

    [TestMethod]
    public void Decompress_EmptyContainer_YieldsNoBytes()
    {
        Assert.AreEqual(0, Decompress([0x01]).Length);
    }

    // ---- The position-dependent bit split ----

    [TestMethod]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(15)]
    [DataRow(16)]
    [DataRow(17)]
    [DataRow(32)]
    [DataRow(33)]
    [DataRow(64)]
    [DataRow(65)]
    [DataRow(128)]
    [DataRow(129)]
    [DataRow(256)]
    [DataRow(257)]
    [DataRow(512)]
    [DataRow(513)]
    [DataRow(1024)]
    [DataRow(1025)]
    [DataRow(2048)]
    [DataRow(2049)]
    [DataRow(3000)]
    public void Decompress_CopyAtEachBitSplit_ReadsOffsetAndLengthCorrectly(int position)
    {
        // `position` distinct-ish literals, then a copy of 3 bytes starting at the very first byte.
        byte[] prefix = Enumerable.Range(0, position).Select(i => (byte)(i % 251 + 1)).ToArray();
        IEnumerable<Token> tokens = prefix.Select(Lit).Append(Copy(position, 3));
        byte[] container = Container(CompressedChunk(ChunkData(tokens)));

        byte[] result = Decompress(container);

        Assert.AreEqual(position + 3, result.Length);
        CollectionAssert.AreEqual(prefix, result[..position]);

        // The copy starts at the first byte of the chunk and, for positions 1 and 2, repeats the run.
        byte[] expectedCopy = Enumerable.Range(0, 3).Select(i => prefix[i % position]).ToArray();
        CollectionAssert.AreEqual(expectedCopy, result[position..]);
    }

    [TestMethod]
    public void Decompress_CopyAtPosition4093_UsesTwelveBitOffsets()
    {
        // "xyz" repeated to 4093 bytes through an overlapping copy, then a copy back to the chunk start.
        IEnumerable<Token> tokens = [Lit((byte)'x'), Lit((byte)'y'), Lit((byte)'z'), Copy(3, 4090), Copy(4093, 3)];

        byte[] result = Decompress(Container(CompressedChunk(ChunkData(tokens))));

        Assert.AreEqual(4096, result.Length);
        Assert.AreEqual("xyz", Encoding.ASCII.GetString(result, 4093, 3));
        Assert.AreEqual("xyzxyz", Encoding.ASCII.GetString(result, 0, 6));
    }

    [TestMethod]
    public void Decompress_CopyWithShortOffsetAndLongLength_RepeatsTheRun()
    {
        // "ab" then 10 bytes from offset 2: "abababababab".
        byte[] container = Container(CompressedChunk(ChunkData([Lit((byte)'a'), Lit((byte)'b'), Copy(2, 10)])));

        Assert.AreEqual("abababababab", Encoding.ASCII.GetString(Decompress(container)));
    }

    // ---- Corrupt input, FR-VBA-012 ----

    [TestMethod]
    public void Decompress_EmptyInput_FailsWithPS3301()
    {
        AssertCorrupt([], "signature byte");
    }

    [TestMethod]
    public void Decompress_WrongSignatureByte_FailsWithPS3301()
    {
        AssertCorrupt([0x02, 0x03, 0xB0, 0x02, 0x61, 0x45, 0x00], "signature byte");
    }

    [TestMethod]
    public void Decompress_TruncatedChunkHeader_FailsWithPS3301()
    {
        AssertCorrupt([0x01, 0x03], "header is truncated");
    }

    [TestMethod]
    public void Decompress_BadChunkHeaderSignature_FailsWithPS3301()
    {
        // 0xA003: flag set, but the signature bits are 0b010.
        AssertCorrupt([0x01, 0x03, 0xA0, 0x02, 0x61, 0x45, 0x00], "signature");
    }

    [TestMethod]
    public void Decompress_ChunkSizeOverrunsInput_FailsWithPS3301()
    {
        // Header 0xB063: 100 bytes of data announced, 4 present.
        AssertCorrupt([0x01, 0x63, 0xB0, 0x02, 0x61, 0x45, 0x00], "overruns the input");
    }

    [TestMethod]
    public void Decompress_StoredChunkOverrunsInput_FailsWithPS3301()
    {
        byte[] container = Container(StoredChunk(new byte[4096]))[..100];

        AssertCorrupt(container, "overruns the input");
    }

    [TestMethod]
    public void Decompress_ShortStoredChunkBeforeAnotherChunk_FailsWithPS3301()
    {
        byte[] container = Container(StoredChunk(new byte[10]), StoredChunk(new byte[4096]));

        AssertCorrupt(container, "not the last one");
    }

    [TestMethod]
    public void Decompress_CopyOffsetBeforeChunkStart_FailsWithPS3301()
    {
        // One literal, then a copy whose offset is 2: only one byte of the chunk exists.
        byte[] container = [0x01, 0x03, 0xB0, 0x02, 0x61, 0x00, 0x10];

        AssertCorrupt(container, "before the start");
    }

    [TestMethod]
    public void Decompress_CopyTokenAtChunkStart_FailsWithPS3301()
    {
        byte[] container = [0x01, 0x02, 0xB0, 0x01, 0x00, 0x00];

        AssertCorrupt(container, "before any byte");
    }

    [TestMethod]
    public void Decompress_TruncatedCopyToken_FailsWithPS3301()
    {
        byte[] container = [0x01, 0x02, 0xB0, 0x02, 0x61, 0x00];

        AssertCorrupt(container, "copy token is truncated");
    }

    [TestMethod]
    public void Decompress_CopyBeyond4096Bytes_FailsWithPS3301()
    {
        // 'a' then a copy of 4096 bytes: 4097 bytes in one chunk.
        byte[] chunk = CompressedChunk(ChunkData([Lit((byte)'a'), Copy(1, 4096)]));

        AssertCorrupt(Container(chunk), "more than 4096");
    }

    [TestMethod]
    public void Decompress_LiteralBeyond4096Bytes_FailsWithPS3301()
    {
        byte[] chunk = CompressedChunk(ChunkData([Lit((byte)'a'), Copy(1, 4095), Lit((byte)'b')]));

        AssertCorrupt(Container(chunk), "more than 4096");
    }

    [TestMethod]
    public void Decompress_OutputBeyondTheLimit_FailsWithPS3301()
    {
        byte[] container = Hex(NormalCompressed);

        InvalidDataException exception = Assert.ThrowsExactly<InvalidDataException>(() =>
        {
            using VbaDecompressedBuffer result = VbaDecompressor.Decompress(container, maxOutputBytes: 55);
        });

        Assert.StartsWith("PS3301", exception.Message, StringComparison.Ordinal);
        Assert.Contains("limit", exception.Message, StringComparison.Ordinal);
    }

    [TestMethod]
    public void Decompress_OutputAtTheLimit_Succeeds()
    {
        using VbaDecompressedBuffer result = VbaDecompressor.Decompress(Hex(NormalCompressed), maxOutputBytes: 56);

        Assert.AreEqual(56, result.Length);
    }

    [TestMethod]
    public void Decompress_ExpansionBeyondTheRatio_FailsWithPS3301()
    {
        // 73 bytes from 7 input bytes: a ratio above 10:1.
        InvalidDataException exception = Assert.ThrowsExactly<InvalidDataException>(() =>
        {
            using VbaDecompressedBuffer result = VbaDecompressor.Decompress(Hex(MaximumCompressed), maxExpansionRatio: 10);
        });

        Assert.StartsWith("PS3301", exception.Message, StringComparison.Ordinal);
        Assert.Contains("ratio", exception.Message, StringComparison.Ordinal);
    }

    [TestMethod]
    public void Decompress_LargeInputThatGrowsTheBuffer_Succeeds()
    {
        // 300 chunks of 4096 bytes need several buffer growths and keep the data in order.
        byte[][] chunks = Enumerable.Range(0, 300)
            .Select(i => CompressedChunk(ChunkData([Lit((byte)i), Copy(1, 4095)])))
            .ToArray();

        byte[] result = Decompress(Container(chunks));

        Assert.AreEqual(300 * 4096, result.Length);
        for (int i = 0; i < 300; i++)
        {
            Assert.AreEqual((byte)i, result[i * 4096]);
            Assert.AreEqual((byte)i, result[(i * 4096) + 4095]);
        }
    }

    [TestMethod]
    public void Decompress_EveryTruncationOfAValidContainer_SucceedsOrFailsWithPS3301()
    {
        byte[] valid = Hex(NormalCompressed);

        for (int length = 0; length < valid.Length; length++)
        {
            AssertSucceedsOrCorrupt(valid[..length]);
        }
    }

    [TestMethod]
    public void Decompress_EverySingleByteChange_SucceedsOrFailsWithPS3301()
    {
        byte[] valid = Hex(NormalCompressed);

        for (int index = 0; index < valid.Length; index++)
        {
            for (int bit = 0; bit < 8; bit++)
            {
                byte[] changed = (byte[])valid.Clone();
                changed[index] ^= (byte)(1 << bit);
                AssertSucceedsOrCorrupt(changed);
            }
        }
    }

    [TestMethod]
    public void Decompress_PseudoRandomInput_SucceedsOrFailsWithPS3301()
    {
        var random = new Random(33);
        for (int round = 0; round < 2000; round++)
        {
            byte[] input = new byte[random.Next(1, 300)];
            random.NextBytes(input);
            input[0] = 0x01;
            if (input.Length > 2 && random.Next(2) == 0)
            {
                // Plausible chunk header: signature 0b011, flag set.
                input[2] = (byte)((input[2] & 0x0F) | 0xB0);
            }

            AssertSucceedsOrCorrupt(input);
        }
    }

    // ---- Pooled buffer ----

    [TestMethod]
    public void Dispose_CalledTwice_IsHarmlessAndFurtherReadsThrow()
    {
        VbaDecompressedBuffer result = VbaDecompressor.Decompress(Hex(MaximumCompressed));
        Assert.AreEqual(73, result.Memory.Length);

        result.Dispose();
        result.Dispose();

        Assert.ThrowsExactly<ObjectDisposedException>(() => _ = result.Span.Length);
    }

    [TestMethod]
    public void Decompress_NegativeLimit_Throws()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => VbaDecompressor.Decompress(Hex(MaximumCompressed), maxOutputBytes: -1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => VbaDecompressor.Decompress(Hex(MaximumCompressed), maxExpansionRatio: 0));
    }

    private static void AssertSucceedsOrCorrupt(byte[] container)
    {
        try
        {
            using VbaDecompressedBuffer result = VbaDecompressor.Decompress(container);
            Assert.IsLessThanOrEqualTo(container.Length * VbaLimits.MaxExpansionRatio, result.Length);
        }
        catch (InvalidDataException exception)
        {
            Assert.StartsWith("PS3301", exception.Message, StringComparison.Ordinal);
        }
    }
}
