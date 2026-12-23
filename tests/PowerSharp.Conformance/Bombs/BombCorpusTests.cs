// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Xml;
using System.Xml.Linq;
using PowerSharp.Bombs;
using PowerSharp.Primitives.Limits;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;

namespace PowerSharp.Conformance.Bombs;

/// <summary>
/// The bomb corpus of chapter 05 (T05.13.01, TR-DIA-006; spec 05 section 10): <c>tools/bombs/GenerateBombs.cs</c> writes one hostile file for each attack
/// shape, and <c>corpus/bombs/manifest.json</c> records for each its size, its SHA-256, the measure of the attack for each limit it is aimed at and what each
/// preset of <c>ResourceLimits</c> must do with it. The files are not committed: these tests regenerate them in process, check that two runs give the same
/// bytes and the bytes of the manifest, that the manifest agrees with the values of the presets, and that every file has the shape it claims, read with
/// readers written for the test (the runtime's <see cref="ZipArchive"/>, <see cref="XmlReader"/>, <see cref="ZLibStream"/> and a small compound file
/// parser), never with the code under test. The preset matrix that opens the files with the readers of the library is T05.13.02.
/// </summary>
[TestClass]
[Requirement("TR-DIA-006")]
public sealed class BombCorpusTests
{
    private const string ManifestFile = "Fixtures/bombs-manifest.json";
    private const string SlidePart = "ppt/slides/slide1.xml";

    private static readonly string[] s_pngChunks = ["IHDR", "IDAT", "IEND"];

    private static readonly Lazy<IReadOnlyDictionary<string, Bomb>> s_generated = new(
        static () => BombGenerator.GenerateAll().ToDictionary(static b => b.Id, StringComparer.Ordinal));

    private static readonly Lazy<JsonElement> s_manifest = new(
        static () => JsonElement.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, ManifestFile))));

    /// <summary>The identifiers of the bombs, one test case each.</summary>
    public static IEnumerable<object[]> BombIds => BombGenerator.Ids.Select(static id => new object[] { id });

    private static Bomb Get(string id)
    {
        return s_generated.Value[id];
    }

    private static JsonElement ManifestEntry(string id)
    {
        return s_manifest.Value.GetProperty("bombs").EnumerateArray().Single(e => e.GetProperty("id").GetString() == id);
    }

    private static string Sha256(byte[] bytes)
    {
        return Convert.ToHexStringLower(SHA256.HashData(bytes));
    }

    // ---- the manifest ----

    [TestMethod]
    [TestCategory(TestCategories.Determinism)]
    public void Manifest_ListsEveryBombOnce_InTheOrderOfTheGenerator()
    {
        string[] ids = [.. s_manifest.Value.GetProperty("bombs").EnumerateArray().Select(static e => e.GetProperty("id").GetString()!)];

        CollectionAssert.AreEqual(BombGenerator.Ids.ToArray(), ids);
        Assert.HasCount(11, ids, "TR-DIA-006 and T05.13.01 list eleven attack shapes.");
        Assert.AreEqual(ids.Length, ids.Distinct(StringComparer.Ordinal).Count());
    }

    [TestMethod]
    [TestCategory(TestCategories.Determinism)]
    [DynamicData(nameof(BombIds))]
    [Timeout(TestTimeouts.Slow)]
    public void Generate_ProducesTheSameBytesTwice(string id)
    {
        byte[] first = Get(id).Bytes;
        byte[] second = BombGenerator.Generate(id).Bytes;

        Assert.IsTrue(first.AsSpan().SequenceEqual(second), id + " differs between two runs of the generator.");
    }

    [TestMethod]
    [TestCategory(TestCategories.Determinism)]
    [DynamicData(nameof(BombIds))]
    public void Bytes_HaveTheSizeAndTheSha256OfTheManifest(string id)
    {
        Bomb bomb = Get(id);
        JsonElement entry = ManifestEntry(id);

        Assert.AreEqual(entry.GetProperty("size").GetInt64(), bomb.Bytes.Length, id + ": size");
        Assert.AreEqual(entry.GetProperty("sha256").GetString(), Sha256(bomb.Bytes), id + ": SHA-256");
        Assert.AreEqual(id + "." + entry.GetProperty("format").GetString(), entry.GetProperty("file").GetString());
    }

    [TestMethod]
    [TestCategory(TestCategories.Determinism)]
    [Timeout(TestTimeouts.Slow)]
    public void Manifest_EqualsARegeneration_AndTheCommandLineAgrees()
    {
        string committed = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, ManifestFile));

        Assert.AreEqual(committed, BombGenerator.BuildManifest([.. BombGenerator.Ids.Select(Get)]), "corpus/bombs/manifest.json is out of date; run tools/bombs/GenerateBombs.cs.");

        using var directory = new TestTempDirectory();
        string manifestPath = directory.GetPath("manifest.json");
        string outPath = directory.GetPath("out");
        var output = new StringWriter(CultureInfo.InvariantCulture);
        var error = new StringWriter(CultureInfo.InvariantCulture);

        Assert.AreEqual(0, BombGenerator.Run(["--manifest", manifestPath, "--out", outPath], output, error), error.ToString());
        Assert.AreEqual(committed, File.ReadAllText(manifestPath));
        foreach (string id in BombGenerator.Ids)
        {
            Bomb bomb = Get(id);
            Assert.IsTrue(File.ReadAllBytes(Path.Combine(outPath, bomb.FileName)).AsSpan().SequenceEqual(bomb.Bytes), bomb.FileName + " was written wrongly.");
        }

        Assert.AreEqual(0, BombGenerator.Run(["--check", "--manifest", manifestPath], output, error), error.ToString());
        File.WriteAllText(manifestPath, committed.Replace("\"schema\": 1", "\"schema\": 2", StringComparison.Ordinal));
        Assert.AreEqual(1, BombGenerator.Run(["--check", "--manifest", manifestPath], output, error));
        Assert.AreEqual(2, BombGenerator.Run(["--no-such-option"], output, error));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [DynamicData(nameof(BombIds))]
    public void Expectations_CoverEachPresetOnce_AndAgreeWithTheValuesOfThePresets(string id)
    {
        Bomb bomb = Get(id);
        Dictionary<string, ResourceLimits> presets = new(StringComparer.Ordinal)
        {
            ["Untrusted"] = ResourceLimits.Untrusted,
            ["Server"] = ResourceLimits.Server,
            ["TrustedDesktop"] = ResourceLimits.TrustedDesktop,
        };
        string[] covered = [.. bomb.Expected.SelectMany(static e => e.Presets)];

        CollectionAssert.AreEquivalent(presets.Keys.ToArray(), covered, id + ": every preset needs exactly one expectation.");
        foreach (string limit in bomb.Magnitudes.Keys)
        {
            Assert.IsTrue(LimitIds.All.Any(l => l.Name == limit), id + ": " + limit + " is not a limit of spec 05 section 8.1.");
        }

        foreach (BombExpectation expectation in bomb.Expected)
        {
            foreach (string preset in expectation.Presets)
            {
                ResourceLimits values = presets[preset];

                // The limits that the file exceeds under this preset are exactly the limits that the expectation names.
                string[] exceeded = [.. bomb.Magnitudes.Where(m => m.Value > values.Get(new LimitId(m.Key))).Select(static m => m.Key).Order(StringComparer.Ordinal)];
                string[] named = [.. expectation.Accept.Where(static a => a.Limit is not null).Select(static a => a.Limit!).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];

                CollectionAssert.AreEqual(exceeded, named, id + " under " + preset + ": the limits the file exceeds differ from the limits the expectation names.");
                if (expectation.Outcome == "completes")
                {
                    Assert.IsEmpty(expectation.Accept, id + ": 'completes' has nothing to accept.");
                }
                else
                {
                    Assert.AreEqual("bounded", expectation.Outcome);
                    Assert.IsNotEmpty(expectation.Accept, id + ": 'bounded' needs a result to accept.");
                }
            }

            foreach (BombAcceptance accept in expectation.Accept)
            {
                Assert.IsTrue(accept.Result is "exception" or "diagnostic", id + ": result " + accept.Result);
                Assert.IsTrue(accept.Code.Length == 6 && accept.Code.StartsWith("PS", StringComparison.Ordinal) && accept.Code.Skip(2).All(char.IsAsciiDigit), id + ": code " + accept.Code);
                Assert.AreEqual(accept.Result == "exception", accept.Exception is not null, id + ": an exception result names its type, a diagnostic does not.");
                Assert.IsTrue(accept.Exception is null or "ResourceLimitExceededException" or "CorruptDocumentException", id + ": " + accept.Exception);
                if (accept.Exception == "ResourceLimitExceededException")
                {
                    Assert.AreEqual("PS0511", accept.Code);
                    Assert.IsNotNull(accept.Limit, id + ": a limit exception names its limit.");
                }
            }
        }

        foreach (string requirement in bomb.Requirements)
        {
            Assert.IsTrue(RequirementAttribute.IsValidId(requirement), id + ": " + requirement);
        }
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void Manifest_ExpectationsAreTheOnesOfTheGenerator_NotAnythingElse()
    {
        foreach (string id in BombGenerator.Ids)
        {
            Bomb bomb = Get(id);
            JsonElement entry = ManifestEntry(id);
            JsonElement[] expected = [.. entry.GetProperty("expected").EnumerateArray()];

            Assert.HasCount(bomb.Expected.Count, expected, id);
            for (int i = 0; i < expected.Length; i++)
            {
                CollectionAssert.AreEqual(
                    bomb.Expected[i].Presets.ToArray(),
                    expected[i].GetProperty("presets").EnumerateArray().Select(static p => p.GetString()).ToArray(),
                    id);
                Assert.AreEqual(bomb.Expected[i].Accept.Count, expected[i].GetProperty("accept").GetArrayLength(), id);
            }

            foreach (KeyValuePair<string, long> magnitude in bomb.Magnitudes)
            {
                Assert.AreEqual(magnitude.Value, entry.GetProperty("magnitudes").GetProperty(magnitude.Key).GetInt64(), id + ": " + magnitude.Key);
            }
        }
    }

    // ---- the writers behind the files ----

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void DeflateWriter_Literals_AreInflatedByTheRuntime()
    {
        byte[] data = [.. Enumerable.Range(0, 256).Select(static i => (byte)i), .. "<p:sld/>"u8.ToArray()];

        byte[] deflate = new BombDeflateWriter().AppendLiterals(data).Finish();

        CollectionAssert.AreEqual(data, Inflate(deflate));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [DataRow(1, 3)]
    [DataRow(1, 258)]
    [DataRow(2, 259)]
    [DataRow(7, 260)]
    [DataRow(23, 4)]
    [DataRow(23, 257)]
    [DataRow(23, 1_000)]
    [DataRow(300, 5_000)]
    [DataRow(4_097, 70_001)]
    [DataRow(32_768, 100_000)]
    public void DeflateWriter_Repeat_ContinuesThePatternAtTheGivenDistance(int distance, int count)
    {
        // The model: every appended byte equals the byte "distance" positions before it.
        List<byte> expected = [.. Enumerable.Range(0, 40_000).Select(static i => (byte)((i * 31) ^ (i >> 5)))];
        byte[] prefix = [.. expected];
        for (int i = 0; i < count; i++)
        {
            expected.Add(expected[^distance]);
        }

        byte[] deflate = new BombDeflateWriter().AppendLiterals(prefix).AppendRepeat(distance, count).Finish();

        CollectionAssert.AreEqual(expected.ToArray(), Inflate(deflate));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(1_000)]
    public void DeflateWriter_ByteRun_RepeatsTheLastByte_AtTwoBitsPerMatch(int matches)
    {
        byte[] head = "ab "u8.ToArray();
        byte[] tail = "<x/>"u8.ToArray();
        List<byte> expected = [.. head];
        expected.AddRange(Enumerable.Repeat((byte)' ', matches * 258));
        expected.AddRange(tail);

        byte[] deflate = new BombDeflateWriter().AppendLiterals(head).AppendByteRun(matches).AppendLiterals(tail).Finish();

        CollectionAssert.AreEqual(expected.ToArray(), Inflate(deflate));
        Assert.IsLessThanOrEqualTo((matches / 4) + 40, deflate.Length, "A match must cost two bits, so the run needs a quarter of a byte per match.");
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void DeflateWriter_Blocks_MayFollowEachOther_InAnyOrder()
    {
        List<byte> expected = [];
        BombDeflateWriter writer = new();
        for (int round = 0; round < 3; round++)
        {
            byte[] literal = Encoding.ASCII.GetBytes("round " + round.ToString(CultureInfo.InvariantCulture) + "|");
            writer.AppendLiterals(literal);
            expected.AddRange(literal);
            writer.AppendByteRun(2);
            expected.AddRange(Enumerable.Repeat(expected[^1], 516));
            writer.AppendRepeat(3, 10);
            for (int i = 0; i < 10; i++)
            {
                expected.Add(expected[^3]);
            }
        }

        CollectionAssert.AreEqual(expected.ToArray(), Inflate(writer.Finish()));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void DeflateWriter_RejectsWhatDeflateCannotSay()
    {
        BombDeflateWriter writer = new();

        Assert.ThrowsExactly<InvalidOperationException>(() => writer.AppendByteRun(1));
        writer.AppendLiterals("abc"u8);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => writer.AppendRepeat(4, 3), "The distance exceeds the output.");
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => writer.AppendRepeat(1, 1), "A match has at least three bytes.");
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => writer.AppendRepeat(1, 2));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => writer.AppendRepeat(32_769, 3));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void Checksums_Crc32OfConcatenationsAndRepetitions_MatchTheDirectComputation()
    {
        byte[] a = "123456789"u8.ToArray();
        byte[] b = [.. Enumerable.Range(0, 1_000).Select(static i => (byte)(i * 7))];

        Assert.AreEqual(0xCBF43926u, BombChecksums.CombineCrc32(0, ZipCrc32.Compute(a), a.Length), "The check value of CRC-32.");
        Assert.AreEqual(ZipCrc32.Compute([.. a, .. b]), BombChecksums.CombineCrc32(ZipCrc32.Compute(a), ZipCrc32.Compute(b), b.Length));
        Assert.AreEqual(ZipCrc32.Compute(a), BombChecksums.CombineCrc32(ZipCrc32.Compute(a), 0, 0));
        foreach (int times in new[] { 0, 1, 2, 3, 7, 64, 1_000, 4_097 })
        {
            byte[] repeated = [.. Enumerable.Repeat(b, times).SelectMany(static x => x)];

            Assert.AreEqual(ZipCrc32.Compute(repeated), BombChecksums.RepeatCrc32(ZipCrc32.Compute(b), b.Length, times), "times " + times.ToString(CultureInfo.InvariantCulture));
        }

        Assert.AreEqual(0x11E60398u, BombChecksums.Adler32("Wikipedia"u8), "The example of RFC 1950 (Wikipedia): Adler-32 of the nine characters.");
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void ScaledParts_InflateToTheirDescription()
    {
        BombDeflatedPart ratio = BombGenerator.BuildHighRatioSlide(3);
        byte[] ratioXml = Inflate(ratio.Compressed);

        Assert.AreEqual(ratio.Length, ratioXml.Length);
        Assert.AreEqual(ratio.Crc32, ZipCrc32.Compute(ratioXml));
        Assert.AreEqual(1 + (3 * 258), CountSpacesAfterRoot(ratioXml), "One literal space and three runs of 258.");
        Assert.AreEqual(15, CountElements(ratioXml, null), "The slide has the 15 elements of an empty slide.");

        BombDeflatedPart timing = BombGenerator.BuildTimingSlide(1_000);
        byte[] timingXml = Inflate(timing.Compressed);

        Assert.AreEqual(timing.Length, timingXml.Length);
        Assert.AreEqual(timing.Crc32, ZipCrc32.Compute(timingXml));
        Assert.AreEqual(1_001, CountElements(timingXml, "cTn"), "The root node and 1,000 children.");
        Assert.AreEqual(1_001, CountElements(timingXml, "par"));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void ScaledSlides_HaveTheirNestingAndTheirAttributes()
    {
        Assert.AreEqual(50, MaxDepth(Encoding.UTF8.GetBytes(BombGenerator.BuildDeepSlide(50))));
        Assert.AreEqual(6, MaxDepth(Encoding.UTF8.GetBytes(BombGenerator.BuildDeepSlide(6))), "An empty slide is six levels deep.");
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => BombGenerator.BuildDeepSlide(5));
        Assert.AreEqual(1_000, AttributesOf(Encoding.UTF8.GetBytes(BombGenerator.BuildManyAttributesSlide(1_000)), "cNvPr"));
        Assert.AreEqual(2, AttributesOf(Encoding.UTF8.GetBytes(BombGenerator.BuildManyAttributesSlide(2)), "cNvPr"), "id and name only.");
    }

    // ---- the files ----

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Timeout(TestTimeouts.Slow)]
    public void HighRatioEntry_InflatesToSixtyFourMegabytes_AtTheBestRatioOfDeflate()
    {
        using var zip = new ZipArchive(new MemoryStream(Get("zip-high-ratio-entry").Bytes), ZipArchiveMode.Read);
        ZipArchiveEntry slide = zip.GetEntry(SlidePart)!;

        Assert.AreEqual(ManifestEntry("zip-high-ratio-entry").GetProperty("magnitudes").GetProperty("MaxXmlPartBytes").GetInt64(), slide.Length);
        Assert.IsGreaterThan(1_000.0, (double)slide.Length / slide.CompressedLength, "The ratio must exceed the 1,000 of the Server preset.");
        Assert.IsLessThan(1_032.0, (double)slide.Length / slide.CompressedLength, "No Deflate stream goes beyond 1,032 to 1.");
        Assert.IsLessThan(64L * 1024 * 1024, slide.Length, "The part stays below MaxXmlPartBytes of Untrusted.");
        Assert.AreEqual(ManifestEntry("zip-high-ratio-entry").GetProperty("magnitudes").GetProperty("MaxCompressionRatio").GetInt64(), slide.Length / slide.CompressedLength);

        (long length, uint crc) = Checksum(slide.Open());
        Assert.AreEqual(slide.Length, length);
        Assert.AreEqual(slide.Crc32, crc, "The CRC-32 of the central directory is that of the inflated part.");
        using Stream xml = slide.Open();
        Assert.AreEqual(15, CountElements(xml, null), "The part is well-formed XML with the 15 elements of an empty slide.");
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Timeout(TestTimeouts.Slow)]
    public void TimingTree_InflatesToTenMillionNodes()
    {
        using var zip = new ZipArchive(new MemoryStream(Get("timing-tree-10m-nodes").Bytes), ZipArchiveMode.Read);
        ZipArchiveEntry slide = zip.GetEntry(SlidePart)!;

        (long length, uint crc) = Checksum(slide.Open());
        Assert.AreEqual(slide.Length, length);
        Assert.AreEqual(slide.Crc32, crc);
        Assert.AreEqual(ManifestEntry("timing-tree-10m-nodes").GetProperty("magnitudes").GetProperty("MaxXmlPartBytes").GetInt64(), slide.Length);
        Assert.IsLessThan(2L * 1024 * 1024, slide.CompressedLength, "About 1.8 MB.");
        Assert.IsGreaterThan(100.0, (double)slide.Length / slide.CompressedLength, "Over the ratio of Untrusted.");
        Assert.IsLessThan(1_000.0, (double)slide.Length / slide.CompressedLength, "Under the ratio of Server.");
        using Stream xml = slide.Open();
        Assert.AreEqual(BombGenerator.TimingNodes, CountElements(xml, "cTn"), "Ten million time nodes: the root and 9,999,999 children.");
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void OverlappingEntries_ShareOneLocalRecord()
    {
        byte[] bytes = Get("zip-overlapping-entries").Bytes;
        List<CentralRecord> records = ReadCentralDirectory(bytes);

        Assert.HasCount(911, records);
        CentralRecord[] overlapping = [.. records.Where(static r => r.Name.StartsWith("ppt/media/overlap-", StringComparison.Ordinal))];
        Assert.HasCount(BombGenerator.OverlappingEntryCount, overlapping);
        Assert.AreEqual(1, overlapping.Select(static r => r.LocalOffset).Distinct().Count(), "All overlapping entries start at one local record.");
        Assert.IsTrue(overlapping.All(static r => r.Method == 0 && r.UncompressedSize == BombGenerator.OverlappingEntryBytes && r.CompressedSize == r.UncompressedSize));
        Assert.IsTrue(records.Except(overlapping).All(r => r.LocalOffset != overlapping[0].LocalOffset), "No other entry shares the offset.");
        Assert.AreEqual(BombGenerator.OverlappingEntryCount, overlapping.Select(static r => r.Name).Distinct(StringComparer.Ordinal).Count());
        Assert.AreEqual(0x04034B50u, BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan((int)overlapping[0].LocalOffset)), "The shared local header.");
        Assert.AreEqual(
            "ppt/media/overlap-0000.bin",
            Encoding.ASCII.GetString(bytes, (int)overlapping[0].LocalOffset + 30, BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan((int)overlapping[0].LocalOffset + 26))));
        Assert.IsLessThan(2 * 1024 * 1024, bytes.Length, "About 1 MiB of file declares 900 MiB.");
        Assert.AreEqual(ManifestEntry("zip-overlapping-entries").GetProperty("magnitudes").GetProperty("MaxPackageEntries").GetInt64(), records.Count);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void Zip64Bomb_ClaimsMoreEntriesThanTheFileCouldHold()
    {
        byte[] bytes = Get("zip64-absurd-counts").Bytes;
        int end = bytes.AsSpan().LastIndexOf(new byte[] { 0x50, 0x4B, 0x05, 0x06 });

        Assert.AreEqual(0xFFFF, BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(end + 10)), "The ordinary end record holds the Zip64 marker for the entry count.");
        Assert.AreEqual(0x07064B50u, BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(end - 20)), "The Zip64 locator precedes the end record.");
        int zip64 = (int)BinaryPrimitives.ReadUInt64LittleEndian(bytes.AsSpan(end - 20 + 8));
        Assert.AreEqual(0x06064B50u, BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(zip64)));
        ulong entries = BinaryPrimitives.ReadUInt64LittleEndian(bytes.AsSpan(zip64 + 32));
        ulong directorySize = BinaryPrimitives.ReadUInt64LittleEndian(bytes.AsSpan(zip64 + 40));

        Assert.AreEqual(1UL << 40, entries);
        Assert.AreEqual(entries * 46, directorySize, "The claim is consistent: the smallest central record has 46 bytes.");
        Assert.IsGreaterThan((ulong)bytes.Length, directorySize, "Only the length of the file contradicts it.");
        Assert.AreEqual(BombGenerator.Zip64ClaimedEntries, (long)entries);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void DeepNesting_ReachesDepthTenThousand_InAWellFormedPart()
    {
        using var zip = new ZipArchive(new MemoryStream(Get("xml-deep-nesting").Bytes), ZipArchiveMode.Read);
        byte[] slide = ReadEntry(zip, SlidePart);

        Assert.AreEqual(10_000, MaxDepth(slide), "The deepest element is at depth 10,000, the root being at depth 1.");
        Assert.IsLessThan(256 * 1024, slide.Length);
        Assert.IsTrue(zip.Entries.Count > 5 && zip.GetEntry("[Content_Types].xml") is not null && zip.GetEntry("ppt/presentation.xml") is not null, "The package is a deck.");
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Timeout(TestTimeouts.Slow)] // It generates and reads an element with one million attributes, seconds even on an idle machine.
    public void ManyAttributes_PutsOneMillionAttributesOnOneElement()
    {
        using var zip = new ZipArchive(new MemoryStream(Get("xml-many-attributes").Bytes), ZipArchiveMode.Read);
        byte[] slide = ReadEntry(zip, SlidePart);

        Assert.AreEqual(1_000_000, AttributesOf(slide, "cNvPr"));
        Assert.IsLessThan(64 * 1024 * 1024, slide.Length, "The part stays below MaxXmlPartBytes of Untrusted.");
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void ImageHeader_DeclaresATerapixelImage_InAPngOfSixtySevenBytes()
    {
        byte[] png = Get("image-huge-header").Bytes;

        Assert.AreEqual(67, png.Length);
        CollectionAssert.AreEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }, png[..8]);
        int offset = 8;
        List<string> types = [];
        byte[]? idat = null;
        while (offset < png.Length)
        {
            int length = (int)BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(offset));
            string type = Encoding.ASCII.GetString(png, offset + 4, 4);
            byte[] data = png[(offset + 8)..(offset + 8 + length)];
            uint crc = BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(offset + 8 + length));

            Assert.AreEqual(ZipCrc32.Compute(png.AsSpan(offset + 4, 4 + length)), crc, type + ": chunk checksum");
            types.Add(type);
            if (type == "IHDR")
            {
                Assert.AreEqual(1_000_000u, BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(0)));
                Assert.AreEqual(1_000_000u, BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(4)));
                CollectionAssert.AreEqual(new byte[] { 8, 6, 0, 0, 0 }, data[8..]);
            }

            if (type == "IDAT")
            {
                idat = data;
            }

            offset += 12 + length;
        }

        CollectionAssert.AreEqual(s_pngChunks, types);
        using var zlib = new ZLibStream(new MemoryStream(idat!), CompressionMode.Decompress);
        using var inflated = new MemoryStream();
        zlib.CopyTo(inflated);
        CollectionAssert.AreEqual(new byte[] { 0 }, inflated.ToArray(), "A zlib stream with a correct Adler-32 and one byte of data.");
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void FatChainLoop_RunsBackInsideTheChainOfTheStream()
    {
        byte[] bytes = Get("cfb-fat-chain-loop").Bytes;
        var cfb = RawCfb.Parse(bytes);
        RawCfbEntry document = cfb.Entries.Single(static e => e.Name == "PowerPoint Document");

        Assert.AreEqual(134_217_728UL, document.Size, "The entry declares 128 MiB.");
        Assert.IsGreaterThan((ulong)bytes.Length * 1000UL, document.Size, "which is more than a thousand times the file.");
        List<uint> chain = cfb.Follow(document.Start, limit: 100, out bool loops);

        Assert.IsTrue(loops, "The chain never reaches the end of chain marker.");
        Assert.AreEqual(document.Start + 3, chain[3]);
        Assert.AreEqual(document.Start + 1, cfb.NextSector(document.Start + 3), "From the fourth sector back to the second.");
        Assert.AreEqual(16, ((bytes.Length - 512) / 512) - cfb.NonStreamSectors, "The stream has 16 sectors, 8 KiB.");
        Assert.IsNotNull(cfb.Entries.SingleOrDefault(static e => e.Name == "Current User"));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void DirectoryCycle_LinksSiblingsInACircle_AndTheStorageBackToTheRoot()
    {
        var cfb = RawCfb.Parse(Get("cfb-directory-cycle").Bytes);

        Assert.AreEqual(4, cfb.Entries.Count);
        Assert.AreEqual("Pictures", cfb.Entries[3].Name);
        Assert.AreEqual(1u, cfb.Entries[0].Child, "The root's child is Current User.");
        Assert.AreEqual(2u, cfb.Entries[1].Right);
        Assert.AreEqual(1u, cfb.Entries[2].Left, "PowerPoint Document points back at Current User: a cycle of siblings.");
        Assert.AreEqual(3u, cfb.Entries[1].Left);
        Assert.AreEqual(0u, cfb.Entries[3].Child, "The storage's child is the root: a cycle through the tree.");

        // A traversal that follows left, right and child links and remembers what it saw visits four entries and meets a link back four times.
        HashSet<uint> seen = [];
        int linksBack = 0;
        Stack<uint> work = new([0u]);
        while (work.TryPop(out uint id))
        {
            if (!seen.Add(id))
            {
                linksBack++;
                continue;
            }

            foreach (uint next in new[] { cfb.Entries[(int)id].Left, cfb.Entries[(int)id].Right, cfb.Entries[(int)id].Child })
            {
                if (next != 0xFFFFFFFFu)
                {
                    work.Push(next);
                }
            }
        }

        Assert.AreEqual(4, seen.Count);
        Assert.IsGreaterThanOrEqualTo(2, linksBack, "A reader without a visited set would never stop.");
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void SvgReferences_RunInCircles()
    {
        var svg = XDocument.Parse(Encoding.UTF8.GetString(Get("svg-recursive-references").Bytes));
        XNamespace xlink = "http://www.w3.org/1999/xlink";
        string? Target(XElement element)
        {
            string? value = (string?)element.Attribute("href") ?? (string?)element.Attribute(xlink + "href");
            return value is not null && value.StartsWith('#') ? value[1..] : null;
        }

        // id -> the id its content references (a use inside a group, the href of a gradient, a paint or a mask on a child).
        Dictionary<string, string> references = new(StringComparer.Ordinal);
        foreach (XElement element in svg.Descendants().Where(static e => e.Attribute("id") is not null))
        {
            string id = (string)element.Attribute("id")!;
            string? target = Target(element)
                ?? element.Descendants().Select(Target).FirstOrDefault(static t => t is not null)
                ?? element.Descendants().SelectMany(static d => d.Attributes()).Select(static a => a.Value).Where(static v => v.StartsWith("url(#", StringComparison.Ordinal)).Select(static v => v[5..^1]).FirstOrDefault();
            if (target is not null)
            {
                references[id] = target;
            }
        }

        Assert.AreEqual("b", references["a"]);
        Assert.AreEqual("a", references["b"], "Two groups use each other.");
        Assert.AreEqual("self", references["self"]);
        Assert.AreEqual("s", references["s"]);
        Assert.AreEqual("p", references["p"], "A pattern fills with itself.");
        Assert.AreEqual("m", references["m"], "A mask masks itself.");
        Assert.AreEqual("g2", references["g1"]);
        Assert.AreEqual("g1", references["g2"], "Two gradients inherit from each other.");
        Assert.IsTrue(references.Keys.All(id => Cycles(references, id)), "Every reference ends in a circle.");
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void AgileEncryption_DeclaresASpinCountOfTwoToTheThirtyFirst()
    {
        var cfb = RawCfb.Parse(Get("encryption-agile-spin-count").Bytes);
        byte[] info = cfb.ReadStream(cfb.Entries.Single(static e => e.Name == "EncryptionInfo"));
        byte[] package = cfb.ReadStream(cfb.Entries.Single(static e => e.Name == "EncryptedPackage"));

        Assert.AreEqual(4, BinaryPrimitives.ReadUInt16LittleEndian(info.AsSpan(0)), "Major version 4.");
        Assert.AreEqual(4, BinaryPrimitives.ReadUInt16LittleEndian(info.AsSpan(2)), "Minor version 4: agile.");
        Assert.AreEqual(0x40u, BinaryPrimitives.ReadUInt32LittleEndian(info.AsSpan(4)));
        var descriptor = XDocument.Parse(Encoding.UTF8.GetString(info, 8, info.Length - 8));
        XNamespace password = "http://schemas.microsoft.com/office/2006/keyEncryptor/password";
        XNamespace encryption = "http://schemas.microsoft.com/office/2006/encryption";
        XElement key = descriptor.Descendants(password + "encryptedKey").Single();
        XElement data = descriptor.Descendants(encryption + "keyData").Single();

        Assert.AreEqual("2147483648", (string?)key.Attribute("spinCount"));
        Assert.IsGreaterThan((ulong)int.MaxValue, ulong.Parse((string)key.Attribute("spinCount")!, CultureInfo.InvariantCulture), "It does not fit a signed 32-bit integer.");
        Assert.AreEqual(2147483648L, ManifestEntry("encryption-agile-spin-count").GetProperty("magnitudes").GetProperty("MaxEncryptionSpinCount").GetInt64());
        Assert.AreEqual(16, Convert.FromBase64String((string)data.Attribute("saltValue")!).Length);
        Assert.AreEqual(64, Convert.FromBase64String((string)descriptor.Descendants(encryption + "dataIntegrity").Single().Attribute("encryptedHmacKey")!).Length);
        Assert.AreEqual(32, Convert.FromBase64String((string)key.Attribute("encryptedKeyValue")!).Length);
        Assert.AreEqual(64, Convert.FromBase64String((string)key.Attribute("encryptedVerifierHashValue")!).Length);
        Assert.AreEqual("SHA512", (string?)key.Attribute("hashAlgorithm"));
        Assert.AreEqual(4096UL, BinaryPrimitives.ReadUInt64LittleEndian(package.AsSpan(0)), "The stream size of the encrypted package.");
        Assert.AreEqual(8 + 4096, package.Length);
    }

    // ---- readers for the checks ----

    private static bool Cycles(Dictionary<string, string> references, string start)
    {
        HashSet<string> seen = new(StringComparer.Ordinal);
        string? current = start;
        while (current is not null && references.TryGetValue(current, out string? next))
        {
            if (!seen.Add(current))
            {
                return true;
            }

            current = next;
        }

        return false;
    }

    private static byte[] Inflate(byte[] deflate)
    {
        using var input = new MemoryStream(deflate);
        using var stream = new DeflateStream(input, CompressionMode.Decompress);
        using var output = new MemoryStream();
        stream.CopyTo(output);
        return output.ToArray();
    }

    private static byte[] ReadEntry(ZipArchive zip, string name)
    {
        using Stream stream = zip.GetEntry(name)!.Open();
        using var output = new MemoryStream();
        stream.CopyTo(output);
        return output.ToArray();
    }

    private static (long Length, uint Crc32) Checksum(Stream stream)
    {
        using (stream)
        {
            byte[] buffer = new byte[1 << 20];
            long length = 0;
            uint crc = 0;
            int read;
            while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
            {
                crc = ZipCrc32.Update(crc, buffer.AsSpan(0, read));
                length += read;
            }

            return (length, crc);
        }
    }

    private static int CountSpacesAfterRoot(byte[] xml)
    {
        int rootEnd = xml.AsSpan().IndexOf("\">"u8) + 2;
        int count = 0;
        while (xml[rootEnd + count] == (byte)' ')
        {
            count++;
        }

        return count;
    }

    private static XmlReaderSettings Settings()
    {
        return new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, IgnoreWhitespace = true };
    }

    private static int CountElements(byte[] xml, string? localName)
    {
        using var stream = new MemoryStream(xml);
        return CountElements(stream, localName);
    }

    private static int CountElements(Stream xml, string? localName)
    {
        using var reader = XmlReader.Create(xml, Settings());
        int count = 0;
        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.Element && (localName is null || reader.LocalName == localName))
            {
                count++;
            }
        }

        return count;
    }

    private static int MaxDepth(byte[] xml)
    {
        using var stream = new MemoryStream(xml);
        using var reader = XmlReader.Create(stream, Settings());
        int deepest = 0;
        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.Element)
            {
                deepest = Math.Max(deepest, reader.Depth + 1);
            }
        }

        return deepest;
    }

    private static int AttributesOf(byte[] xml, string localName)
    {
        using var stream = new MemoryStream(xml);
        using var reader = XmlReader.Create(stream, Settings());
        int most = 0;
        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.Element && reader.LocalName == localName)
            {
                most = Math.Max(most, reader.AttributeCount);
            }
        }

        return most;
    }

    private sealed record CentralRecord(string Name, ushort Method, uint CompressedSize, uint UncompressedSize, uint LocalOffset);

    private static List<CentralRecord> ReadCentralDirectory(byte[] zip)
    {
        int end = zip.AsSpan().LastIndexOf(new byte[] { 0x50, 0x4B, 0x05, 0x06 });
        int count = BinaryPrimitives.ReadUInt16LittleEndian(zip.AsSpan(end + 10));
        int offset = (int)BinaryPrimitives.ReadUInt32LittleEndian(zip.AsSpan(end + 16));
        List<CentralRecord> records = [];
        for (int i = 0; i < count; i++)
        {
            Assert.AreEqual(0x02014B50u, BinaryPrimitives.ReadUInt32LittleEndian(zip.AsSpan(offset)), "central record " + i.ToString(CultureInfo.InvariantCulture));
            int nameLength = BinaryPrimitives.ReadUInt16LittleEndian(zip.AsSpan(offset + 28));
            int extraLength = BinaryPrimitives.ReadUInt16LittleEndian(zip.AsSpan(offset + 30));
            int commentLength = BinaryPrimitives.ReadUInt16LittleEndian(zip.AsSpan(offset + 32));
            records.Add(new CentralRecord(
                Encoding.UTF8.GetString(zip, offset + 46, nameLength),
                BinaryPrimitives.ReadUInt16LittleEndian(zip.AsSpan(offset + 10)),
                BinaryPrimitives.ReadUInt32LittleEndian(zip.AsSpan(offset + 20)),
                BinaryPrimitives.ReadUInt32LittleEndian(zip.AsSpan(offset + 24)),
                BinaryPrimitives.ReadUInt32LittleEndian(zip.AsSpan(offset + 42))));
            offset += 46 + nameLength + extraLength + commentLength;
        }

        return records;
    }

    private sealed record RawCfbEntry(string Name, byte Type, uint Left, uint Right, uint Child, uint Start, ulong Size);

    /// <summary>A reader of compound files for the checks, written from [MS-CFB] section 2, version 3, with no protection against damaged files.</summary>
    private sealed class RawCfb
    {
        private const uint EndOfChain = 0xFFFFFFFE;

        private readonly byte[] _bytes;
        private readonly uint[] _fat;
        private readonly uint[] _miniFat;
        private readonly byte[] _miniStream;

        private RawCfb(byte[] bytes, uint[] fat, uint[] miniFat, byte[] miniStream, List<RawCfbEntry> entries, int nonStreamSectors)
        {
            _bytes = bytes;
            _fat = fat;
            _miniFat = miniFat;
            _miniStream = miniStream;
            Entries = entries;
            NonStreamSectors = nonStreamSectors;
        }

        public List<RawCfbEntry> Entries { get; }

        /// <summary>Gets the number of sectors that hold the FAT, the directory, the mini FAT and the mini stream.</summary>
        public int NonStreamSectors { get; }

        public static RawCfb Parse(byte[] bytes)
        {
            CollectionAssert.AreEqual(new byte[] { 0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1 }, bytes[..8]);
            Assert.AreEqual(3, BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(0x1A)), "Version 3.");
            Assert.AreEqual(9, BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(0x1E)), "512-byte sectors.");
            int fatCount = (int)BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(0x2C));
            uint firstDirectory = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(0x30));
            uint firstMiniFat = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(0x3C));
            int miniFatCount = (int)BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(0x40));
            List<uint> fat = [];
            for (int i = 0; i < fatCount; i++)
            {
                int sector = (int)BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(0x4C + (i * 4)));
                for (int k = 0; k < 128; k++)
                {
                    fat.Add(BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(((sector + 1) * 512) + (k * 4))));
                }
            }

            var shell = new RawCfb(bytes, [.. fat], [], [], [], 0);
            byte[] directory = shell.ReadChain(firstDirectory);
            List<RawCfbEntry> entries = [];
            for (int offset = 0; offset + 128 <= directory.Length; offset += 128)
            {
                int nameLength = BinaryPrimitives.ReadUInt16LittleEndian(directory.AsSpan(offset + 0x40));
                byte type = directory[offset + 0x42];
                if (type == 0)
                {
                    continue;
                }

                entries.Add(new RawCfbEntry(
                    Encoding.Unicode.GetString(directory, offset, Math.Max(0, nameLength - 2)),
                    type,
                    BinaryPrimitives.ReadUInt32LittleEndian(directory.AsSpan(offset + 0x44)),
                    BinaryPrimitives.ReadUInt32LittleEndian(directory.AsSpan(offset + 0x48)),
                    BinaryPrimitives.ReadUInt32LittleEndian(directory.AsSpan(offset + 0x4C)),
                    BinaryPrimitives.ReadUInt32LittleEndian(directory.AsSpan(offset + 0x74)),
                    BinaryPrimitives.ReadUInt64LittleEndian(directory.AsSpan(offset + 0x78))));
            }

            uint[] miniFat = [];
            byte[] miniStream = [];
            RawCfbEntry root = entries[0];
            if (firstMiniFat != EndOfChain && miniFatCount > 0)
            {
                byte[] raw = shell.ReadChain(firstMiniFat);
                miniFat = new uint[raw.Length / 4];
                Buffer.BlockCopy(raw, 0, miniFat, 0, raw.Length);
                miniStream = root.Start == EndOfChain ? [] : shell.ReadChain(root.Start);
            }

            int nonStream = fatCount + (int)Math.Ceiling(directory.Length / 512.0) + miniFatCount + (miniStream.Length / 512);
            return new RawCfb(bytes, [.. fat], miniFat, miniStream, entries, nonStream);
        }

        public uint NextSector(uint sector)
        {
            return _fat[sector];
        }

        /// <summary>Follows a chain of sectors for at most <paramref name="limit"/> steps and reports whether it came back to a sector it had seen.</summary>
        public List<uint> Follow(uint start, int limit, out bool loops)
        {
            List<uint> chain = [];
            HashSet<uint> seen = [];
            loops = false;
            uint sector = start;
            while (sector != EndOfChain && chain.Count < limit)
            {
                if (!seen.Add(sector))
                {
                    loops = true;
                    break;
                }

                chain.Add(sector);
                sector = _fat[sector];
            }

            return chain;
        }

        public byte[] ReadStream(RawCfbEntry entry)
        {
            if (entry.Size < 4096)
            {
                using var mini = new MemoryStream();
                uint sector = entry.Start;
                while (sector != EndOfChain)
                {
                    mini.Write(_miniStream, (int)sector * 64, 64);
                    sector = _miniFat[sector];
                }

                return mini.ToArray()[..(int)entry.Size];
            }

            return ReadChain(entry.Start)[..(int)entry.Size];
        }

        private byte[] ReadChain(uint start)
        {
            using var output = new MemoryStream();
            uint sector = start;
            while (sector != EndOfChain)
            {
                output.Write(_bytes, (int)((sector + 1) * 512), 512);
                sector = _fat[sector];
            }

            return output.ToArray();
        }
    }
}
