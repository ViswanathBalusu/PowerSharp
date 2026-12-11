// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using PowerSharp.Fuzz.Targets;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Text.Embedding;

namespace PowerSharp.Fuzz.Tests;

/// <summary>
/// Tests of the fuzz targets of the font containers (T12.21.04, FR-LYT-435, TR-LYT-002): WOFF, WOFF 2.0, Embedded OpenType and
/// MicroType Express. The seeds are decoded and compared with the seed font that they were made from, the decompression bombs are
/// shown to be rejected within a bounded allocation, and every target is run for a short campaign.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-LYT-435")]
[Requirement("TR-LYT-002")]
public sealed class FontContainerTargetsTests
{
    /// <summary>The names of the targets that this task adds, in the order of the registry.</summary>
    private static readonly string[] s_names = ["eot", "mtx", "mtx-blocks", "woff", "woff2", "woff2-tables"];

    /// <summary>The most a decoder may allocate for one of the bomb seeds; the bombs declare 256 MiB, 16 MiB per block and 8 MiB of Brotli output.</summary>
    private const long BombAllocationLimit = 8L * 1024 * 1024;

    private static IFuzzTarget Target(string name)
    {
        Assert.IsTrue(TargetRegistry.CreateDefault().TryGet(name, out IFuzzTarget? target), $"The target '{name}' is not registered.");
        return target;
    }

    private static List<(string Tag, byte[] Data)> Tables(ReadOnlySpan<byte> sfnt)
    {
        List<(string, byte[])> tables = [];
        int count = BinaryPrimitives.ReadUInt16BigEndian(sfnt[4..]);
        for (int i = 0; i < count; i++)
        {
            ReadOnlySpan<byte> record = sfnt[(12 + (16 * i))..];
            int offset = (int)BinaryPrimitives.ReadUInt32BigEndian(record[8..]);
            int length = (int)BinaryPrimitives.ReadUInt32BigEndian(record[12..]);
            tables.Add((System.Text.Encoding.ASCII.GetString(record[..4]), sfnt.Slice(offset, length).ToArray()));
        }

        return tables;
    }

    // The tables of the seed font that every container carries unchanged: all but the signature (a container may drop it), the glyph
    // tables (rebuilt) and head (whose checkSumAdjustment is recomputed).
    private static void AssertSeedTables(byte[] decoded, string what, bool recomputesMaxp = false)
    {
        List<(string Tag, byte[] Data)> expected = Tables(FontSeedData.Sfnt.Span);
        List<(string Tag, byte[] Data)> actual = Tables(decoded);
        foreach ((string tag, byte[] data) in expected)
        {
            if (tag is "DSIG" or "glyf" or "loca")
            {
                continue;
            }

            (string _, byte[] after) = actual.SingleOrDefault(t => t.Tag == tag);
            Assert.IsNotNull(after, $"{what}: the table '{tag}' is missing.");
            if (tag == "head")
            {
                CollectionAssert.AreEqual(data[..8], after[..8], $"{what}: {tag}");
                CollectionAssert.AreEqual(data[12..], after[12..], $"{what}: {tag}");
            }
            else if (tag == "maxp" && recomputesMaxp)
            {
                // MicroType Express carries no maxSizeOfInstructions: the decoder sets it to the longest glyph program (offset 26).
                CollectionAssert.AreEqual(data[..26], after[..26], $"{what}: {tag}");
                CollectionAssert.AreEqual(data[28..], after[28..], $"{what}: {tag}");
            }
            else
            {
                CollectionAssert.AreEqual(data, after, $"{what}: {tag}");
            }
        }

        Assert.IsTrue(actual.Any(static t => t.Tag == "glyf"), $"{what}: glyf is missing.");
        Assert.IsTrue(actual.Any(static t => t.Tag == "loca"), $"{what}: loca is missing.");
    }

    [TestMethod]
    public void CreateDefault_RegistersTheFontContainerTargets()
    {
        string[] registered = [.. TargetRegistry.CreateDefault().Targets.Select(static t => t.Name).Where(static n => s_names.Contains(n))];

        CollectionAssert.AreEqual(s_names, registered);
        foreach (string name in s_names)
        {
            IFuzzTarget target = Target(name);
            Assert.AreEqual(FuzzInputFormat.Bytes, target.InputFormat, name);
            Assert.IsTrue(target.CheckDeterminism, name);
            Assert.IsNotEmpty(target.Dictionary, name);
        }
    }

    [TestMethod]
    public void Seeds_AreNotEmptyAndShorterThanTheDefaultInputLength()
    {
        foreach (string name in s_names)
        {
            IFuzzTarget target = Target(name);
            Assert.IsGreaterThanOrEqualTo(4, target.Seeds.Count, name);
            for (int i = 0; i < target.Seeds.Count; i++)
            {
                Assert.IsNotEmpty(target.Seeds[i].ToArray(), $"{name} seed {i} is empty.");
                Assert.IsLessThanOrEqualTo(FontContainers.SeedLimit, target.Seeds[i].Length, $"{name} seed {i} would be cut by the engine.");
            }
        }
    }

    [TestMethod]
    public void WoffSeeds_DecodeToTheSeedFont()
    {
        IFuzzTarget target = Target("woff");

        byte[] plain = WoffCodec.Decode(target.Seeds[0].Span);
        byte[] compressible = WoffCodec.Decode(target.Seeds[1].Span);

        AssertSeedTables(plain, "woff plain");
        AssertSeedTables(compressible, "woff compressible");
        Assert.IsTrue(Tables(compressible).Single(static t => t.Tag == "Zapf").Data.All(static b => b == 0), "The table of zeros is not intact.");
        Assert.IsLessThan(compressible.Length, target.Seeds[1].Length, "The compressible seed was not stored deflated.");
    }

    [TestMethod]
    public void Woff2Seeds_DecodeToTheSeedFont()
    {
        IFuzzTarget target = Target("woff2");

        AssertSeedTables(Woff2Codec.Decode(target.Seeds[0].Span), "transformed");
        AssertSeedTables(Woff2Codec.Decode(target.Seeds[1].Span), "explicit boxes");
        AssertSeedTables(Woff2Codec.Decode(target.Seeds[3].Span), "library encoder");
        byte[] collection = Woff2Codec.Decode(target.Seeds[2].Span);
        Assert.AreEqual(0x74746366u, BinaryPrimitives.ReadUInt32BigEndian(collection), "ttcf");
        Assert.AreEqual(2u, BinaryPrimitives.ReadUInt32BigEndian(collection.AsSpan(8)), "faces");
    }

    [TestMethod]
    public void Woff2TablesSeeds_DecodeToTheSameFontAsTheFiles()
    {
        IFuzzTarget target = Target("woff2-tables");
        IFuzzTarget files = Target("woff2");

        CollectionAssert.AreEqual(Woff2Codec.Decode(files.Seeds[0].Span), Woff2Codec.Decode(Woff2TablesLayout.Compress(target.Seeds[0].Span)), "transformed");
        CollectionAssert.AreEqual(Woff2Codec.Decode(files.Seeds[1].Span), Woff2Codec.Decode(Woff2TablesLayout.Compress(target.Seeds[1].Span)), "explicit boxes");
        CollectionAssert.AreEqual(Woff2Codec.Decode(files.Seeds[2].Span), Woff2Codec.Decode(Woff2TablesLayout.Compress(target.Seeds[2].Span)), "collection");
    }

    [TestMethod]
    public void MtxSeeds_DecodeToTheSeedFont()
    {
        IFuzzTarget target = Target("mtx");

        for (int i = 0; i < 4; i++)
        {
            AssertSeedTables(MtxDecoder.Decode(target.Seeds[i].Span), "mtx seed " + i, recomputesMaxp: true);
        }
    }

    [TestMethod]
    public void MtxBlocksSeeds_DecodeToTheSameFontAsTheCompressedFiles()
    {
        // The literals-only LZCOMP writer of the target against the copies-and-literals writer of the test encoder behind the seeds.
        IFuzzTarget target = Target("mtx-blocks");
        IFuzzTarget files = Target("mtx");

        // Blocks 0 to 3 of the target are the default, stored-metrics, version 1 and run-length files, which are files 0, 3, 2 and 1.
        int[] fileOf = [0, 3, 2, 1];
        for (int i = 0; i < fileOf.Length; i++)
        {
            byte[] expected = MtxDecoder.Decode(files.Seeds[fileOf[i]].Span);
            byte[] actual = MtxDecoder.Decode(MtxBlocksLayout.Compress(target.Seeds[i].Span));
            CollectionAssert.AreEqual(expected, actual, "blocks seed " + i);
        }
    }

    [TestMethod]
    public void LzcompLiterals_BlockOfEveryLength_DecodesThroughTheVersion3Header()
    {
        // A block of 5, 70, 600 and 5,000 bytes covers one, two, three and four distance ranges of the symbol tree: the writer gives the
        // flag bit, the 24-bit length and then at least one bit per symbol.
        foreach (int length in new[] { 5, 70, 600, 5000 })
        {
            byte[] block = LzcompLiterals.Encode(new byte[length], hasRunLengthFlag: true, runLength: false);

            Assert.IsGreaterThanOrEqualTo(4 + (length / 8), block.Length, "length " + length);
            Assert.AreEqual(length, (block[0] << 17) | (block[1] << 9) | (block[2] << 1) | (block[3] >> 7), "length " + length);
        }

        Assert.IsEmpty(LzcompLiterals.Encode([], hasRunLengthFlag: true, runLength: false));
    }

    [TestMethod]
    public void EotSeeds_DecodeToTheSeedFont()
    {
        IFuzzTarget target = Target("eot");

        CollectionAssert.AreEqual(FontSeedData.Sfnt.ToArray(), EotCodec.Decode(target.Seeds[0].Span).FontData.ToArray(), "plain");
        Assert.IsTrue(EotCodec.Decode(target.Seeds[1].Span).IsSubset, "subset");
        EotFont obfuscated = EotCodec.Decode(target.Seeds[2].Span);
        Assert.IsTrue(obfuscated.IsObfuscated, "xor");
        CollectionAssert.AreEqual(FontSeedData.Sfnt.ToArray(), obfuscated.FontData.ToArray(), "xor");
        EotFont compressed = EotCodec.Decode(target.Seeds[3].Span);
        Assert.IsTrue(compressed.IsCompressed, "mtx");
        CollectionAssert.AreEqual(MtxDecoder.Decode(FontSeedData.MtxDefault.Span), compressed.FontData.ToArray(), "mtx");
        EotFont both = EotCodec.Decode(target.Seeds[4].Span);
        Assert.IsTrue(both.IsCompressed && both.IsObfuscated, "mtx and xor");
        CollectionAssert.AreEqual(MtxDecoder.Decode(FontSeedData.MtxRunLength.Span), both.FontData.ToArray(), "mtx and xor");
    }

    [TestMethod]
    [DataRow("woff", new[] { 2, 3, 4 })]
    [DataRow("woff2", new[] { 5, 6, 7 })]
    [DataRow("mtx", new[] { 4, 5, 7 })]
    [DataRow("eot", new[] { 6, 7 })]
    public void BombSeeds_AreRejectedWithoutAllocatingTheirDeclaredSize(string name, int[] bombs)
    {
        IFuzzTarget target = Target(name);
        using var scope = new OperationScope(ResourceLimits.Untrusted, new DiagnosticsReporter(DiagnosticsSinks.Null));

        foreach (int index in bombs)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            try
            {
                _ = target.Run(target.Seeds[index].Span, scope);
                Assert.Fail($"{name} seed {index} is a decompression bomb but it was decoded.");
            }
            catch (PowerSharpException)
            {
                // The accepted way to refuse a font (PS1201).
            }

            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.IsLessThan(BombAllocationLimit, allocated, $"{name} seed {index} allocated {allocated} bytes.");
        }
    }

    [TestMethod]
    public void Woff2Bombs_NameTheLimit()
    {
        // Seed 5 declares 268 million bytes: the reason is the limit of Font.MaxDecompressedSize, not a damaged stream.
        IFuzzTarget target = Target("woff2");

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(() => Woff2Codec.Decode(target.Seeds[5].Span));

        StringAssert.Contains(exception.Message, "Font.MaxDecompressedSize");
    }

    [TestMethod]
    public void ManyTablesSeeds_AreValidFonts()
    {
        // 150 empty tables of WOFF and 200 one-byte tables of WOFF 2.0 are fonts with long directories, not bombs.
        Assert.HasCount(150, Tables(WoffCodec.Decode(Target("woff").Seeds[5].Span)));
        Assert.HasCount(200, Tables(Woff2Codec.Decode(Target("woff2").Seeds[8].Span)));
    }

    [TestMethod]
    public void Woff_ZlibStreamThatAsksForADictionary_IsCorrupt()
    {
        // Found by the fuzz target woff: the zlib header 0x78 0xBB has the FDICT bit, so the runtime throws a ZLibException (an
        // IOException) instead of the InvalidDataException of a damaged stream. The decoder must refuse the font as damaged.
        byte[] stream = [0x78, 0xBB, 0, 0, 0, 0, 3, 0, 0, 1];
        byte[] woff = FontContainers.WoffFile(0x00010000, [("name", stream, 100)]);

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(() => WoffCodec.Decode(woff));

        StringAssert.Contains(exception.Message, "'name'");
    }

    [TestMethod]
    public void Mtx_FontBlockWithOnlyASignatureTable_IsCorrupt()
    {
        // Found by the fuzz target mtx-blocks: the decoder drops DSIG, so no table is left, and the font builder threw an
        // ArgumentException. The font block is an offset table, one record for DSIG with length 0, and nothing else.
        byte[] block = new byte[28];
        BinaryPrimitives.WriteUInt32BigEndian(block, 0x00010000);
        BinaryPrimitives.WriteUInt16BigEndian(block.AsSpan(4), 1);
        BinaryPrimitives.WriteUInt32BigEndian(block.AsSpan(12), FontContainers.Tag("DSIG"));
        byte[] input = new byte[5 + block.Length];
        input[0] = 3;
        BinaryPrimitives.WriteUInt16BigEndian(input.AsSpan(1), (ushort)block.Length);
        block.CopyTo(input, 5);

        Assert.ThrowsExactly<CorruptDocumentException>(() => MtxDecoder.Decode(MtxBlocksLayout.Compress(input)));
    }

    [TestMethod]
    [DataRow("woff")]
    [DataRow("woff2")]
    [DataRow("woff2-tables")]
    [DataRow("eot")]
    [DataRow("mtx")]
    [DataRow("mtx-blocks")]
    public void Seeds_AndTinyInputs_PassTheOracle(string name)
    {
        IFuzzTarget target = Target(name);
        List<ReadOnlyMemory<byte>> inputs = [.. target.Seeds, ReadOnlyMemory<byte>.Empty, new byte[1], new byte[2], new byte[5], new byte[48], new byte[4096]];
        foreach (ReadOnlyMemory<byte> input in inputs)
        {
            FuzzExecution execution = Engine.RunInput(target, input.Span);

            Assert.IsNull(execution.Verdict.Primary, $"{name}: {execution.Verdict.Primary?.Kind} {execution.Verdict.Primary?.Message}");
        }
    }

    [TestMethod]
    [TestCategory(TestCategories.Fuzz)]
    [DataRow("woff")]
    [DataRow("woff2")]
    [DataRow("woff2-tables")]
    [DataRow("eot")]
    [DataRow("mtx")]
    [DataRow("mtx-blocks")]
    public void ShortCampaign_FindsNothingAndGrowsTheCorpus(string name)
    {
        IFuzzTarget target = Target(name);

        FuzzCampaignResult result = new Engine().Run(target, new FuzzCampaignOptions { Seed = 20261211, MaxInputs = 1500, MaxDuration = TimeSpan.FromSeconds(90) });

        Assert.IsEmpty(result.Findings.Select(static f => $"{f.Kind} {f.Message}").ToArray());
        Assert.IsGreaterThan(target.Seeds.Count, result.Corpus.Count, $"{name} found no new behaviour in 1,500 inputs.");
    }
}
