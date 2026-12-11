// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using PowerSharp.Testing.Builders;

namespace PowerSharp.Testing.Tests.Builders;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TST-322")]
[Requirement("TR-TST-010")]
public sealed class CfbBuilderTests
{
    private const uint EndOfChain = 0xFFFFFFFE;
    private const uint NoStream = 0xFFFFFFFF;

    private static ushort U16(byte[] bytes, long offset)
    {
        return BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan((int)offset));
    }

    private static uint U32(byte[] bytes, long offset)
    {
        return BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan((int)offset));
    }

    private static ulong U64(byte[] bytes, long offset)
    {
        return BinaryPrimitives.ReadUInt64LittleEndian(bytes.AsSpan((int)offset));
    }

    private static string Rep(string hex, int count)
    {
        return string.Concat(Enumerable.Repeat(hex, count));
    }

    private static byte[] Pattern(int length, int seed)
    {
        byte[] data = new byte[length];
        for (int i = 0; i < length; i++)
        {
            data[i] = (byte)((i * 31) + seed);
        }

        return data;
    }

    // ---- Exact bytes ----

    [TestMethod]
    public void Build_EmptyVersion3_WritesExactlyTheBytesOfMsCfb()
    {
        byte[] actual = new CfbBuilder().Build();

        string header =
            "D0CF11E0A1B11AE1" + Rep("00", 16) + "3E00" + "0300" + "FEFF" + "0900" + "0600" + Rep("00", 6) +
            "00000000" + "01000000" + "01000000" + "00000000" + "00100000" + "FEFFFFFF" + "00000000" + "FEFFFFFF" + "00000000" +
            "00000000" + Rep("FFFFFFFF", 108);
        string fat = "FDFFFFFF" + "FEFFFFFF" + Rep("FFFFFFFF", 126);
        string root =
            "52006F006F007400200045006E00740072007900" + Rep("00", 44) +
            "1600" + "05" + "01" + "FFFFFFFF" + "FFFFFFFF" + "FFFFFFFF" + Rep("00", 16) + "00000000" + Rep("00", 16) + "FEFFFFFF" + Rep("00", 8);
        string free = Rep("00", 68) + "FFFFFFFF" + "FFFFFFFF" + "FFFFFFFF" + Rep("00", 48);
        byte[] expected = Convert.FromHexString(header + fat + root + Rep(free, 3));

        Assert.AreEqual(1536, actual.Length);
        CollectionAssert.AreEqual(expected, actual);
    }

    [TestMethod]
    public void Build_EmptyVersion4_UsesA4096ByteHeaderSectorAndSectorShift12()
    {
        byte[] actual = new CfbBuilder(CfbVersion.V4).Build();

        Assert.AreEqual(3 * 4096, actual.Length);
        Assert.AreEqual((ushort)4, U16(actual, 26));
        Assert.AreEqual((ushort)12, U16(actual, 30));
        Assert.AreEqual(1u, U32(actual, 40));
        Assert.AreEqual(1u, U32(actual, 44));
        Assert.AreEqual(1u, U32(actual, 48));
        CollectionAssert.AreEqual(new byte[4096 - 512], actual.AsSpan(512, 4096 - 512).ToArray());
        Assert.AreEqual(0xFFFFFFFDu, U32(actual, 4096));
        Assert.AreEqual(EndOfChain, U32(actual, 4100));
        Assert.AreEqual(0xFFFFFFFFu, U32(actual, 4096 + 4096 - 4));
        Assert.AreEqual((byte)5, actual[8192 + 66]);
        Assert.AreEqual(0x16, actual[8192 + 64]);
    }

    [TestMethod]
    [DataRow(CfbVersion.V3, 512)]
    [DataRow(CfbVersion.V4, 4096)]
    public void BuildLayout_EmptyFile_ReportsSectorSizeAndStructureOffsets(CfbVersion version, int sectorSize)
    {
        CfbBuilder builder = new(version);
        CfbLayout layout = builder.BuildLayout();

        Assert.AreEqual(sectorSize, layout.SectorSize);
        CollectionAssert.AreEqual(new uint[] { 0 }, layout.FatSectors.ToArray());
        CollectionAssert.AreEqual(new uint[] { 1 }, layout.DirectorySectors.ToArray());
        Assert.IsEmpty(layout.DifatSectors);
        Assert.IsEmpty(layout.MiniFatSectors);
        Assert.IsEmpty(layout.MiniStreamSectors);
        Assert.AreEqual(sectorSize, layout.SectorOffset(0));
        Assert.AreEqual(2L * sectorSize, layout.DirectoryEntryOffset(builder.Root));
        Assert.AreEqual(0, layout.GetDirectoryId(builder.Root));
        Assert.AreEqual(0, builder.GetDirectoryId(builder.Root));
    }

    // ---- Valid files read by the independent reader ----

    [TestMethod]
    [DataRow(CfbVersion.V3)]
    [DataRow(CfbVersion.V4)]
    public void Build_StoragesAndStreams_AreReadBackByTheIndependentReader(CfbVersion version)
    {
        Random random = TestRandom.Create();
        CfbBuilder builder = new(version);
        CfbEntrySpec docs = builder.Root.AddStorage("Docs");
        CfbEntrySpec inner = docs.AddStorage("Inner");
        Dictionary<string, byte[]> expected = [];
        int[] sizes = [0, 1, 63, 64, 65, 511, 512, 513, 4095, 4096, 4097, 10000, 20000];
        for (int i = 0; i < sizes.Length; i++)
        {
            byte[] data = new byte[sizes[i]];
            random.NextBytes(data);
            CfbEntrySpec parent = i % 3 == 0 ? builder.Root : i % 3 == 1 ? docs : inner;
            string path = (i % 3 == 0 ? string.Empty : i % 3 == 1 ? "Docs/" : "Docs/Inner/") + "s" + i;
            parent.AddStream("s" + i, data);
            expected[path] = data;
        }

        var reader = MinimalCfbReader.Parse(builder.Build());
        reader.ValidateTrees();

        Assert.AreEqual(version == CfbVersion.V3 ? 3 : 4, reader.MajorVersion);
        foreach (KeyValuePair<string, byte[]> pair in expected)
        {
            CfbDirectoryRecord? entry = reader.Find(pair.Key);
            Assert.IsNotNull(entry, pair.Key);
            Assert.AreEqual((ulong)pair.Value.Length, entry.Size, pair.Key);
            CollectionAssert.AreEqual(pair.Value, reader.ReadStream(entry.Id), pair.Key);
        }

        Assert.AreEqual((byte)1, reader.Find("Docs/Inner")!.ObjectType);
    }

    [TestMethod]
    public void Build_SmallStreams_ShareTheMiniStreamAndMiniFat()
    {
        CfbBuilder builder = new();
        CfbEntrySpec first = builder.Root.AddStream("first", Pattern(100, 1));
        CfbEntrySpec second = builder.Root.AddStream("second", Pattern(64, 2));
        CfbLayout layout = builder.BuildLayout();

        var reader = MinimalCfbReader.Parse(layout.ToArray());

        CollectionAssert.AreEqual(new uint[] { 2 }, layout.MiniFatSectors.ToArray());
        CollectionAssert.AreEqual(new uint[] { 3 }, layout.MiniStreamSectors.ToArray());
        Assert.AreEqual(0u, layout.GetStartSector(first));
        Assert.AreEqual(2u, layout.GetStartSector(second));
        Assert.AreEqual(1u, reader.MiniFat[0]);
        Assert.AreEqual(EndOfChain, reader.MiniFat[1]);
        Assert.AreEqual(EndOfChain, reader.MiniFat[2]);
        Assert.AreEqual(0xFFFFFFFFu, reader.MiniFat[3]);
        Assert.AreEqual(3u, reader.Directory[0].StartSector);
        Assert.AreEqual(3UL * 64, reader.Directory[0].Size);
        Assert.AreEqual(2u, reader.FirstMiniFatSector);
        Assert.AreEqual(1u, reader.MiniFatSectorCount);
        CollectionAssert.AreEqual(Pattern(100, 1), reader.ReadStream(layout.GetDirectoryId(first)));
        CollectionAssert.AreEqual(Pattern(64, 2), reader.ReadStream(layout.GetDirectoryId(second)));
    }

    [TestMethod]
    [DataRow(0, false)]
    [DataRow(1, true)]
    [DataRow(4095, true)]
    [DataRow(4096, false)]
    [DataRow(4097, false)]
    public void Build_StreamSizeAroundTheCutoff_DecidesBetweenMiniStreamAndRegularSectors(int size, bool inMiniStream)
    {
        CfbBuilder builder = new();
        CfbEntrySpec stream = builder.Root.AddStream("s", Pattern(size, 7));
        CfbLayout layout = builder.BuildLayout();

        var reader = MinimalCfbReader.Parse(layout.ToArray());

        Assert.AreEqual(inMiniStream, layout.MiniStreamSectors.Count > 0);
        Assert.AreEqual(inMiniStream ? 0u : (size == 0 ? EndOfChain : 2u), layout.GetStartSector(stream));
        CollectionAssert.AreEqual(Pattern(size, 7), reader.ReadStream(1));
    }

    [TestMethod]
    public void Build_RegularStream_ChainsConsecutiveSectorsInTheFat()
    {
        CfbBuilder builder = new();
        CfbEntrySpec stream = builder.Root.AddStream("big", Pattern(5000, 3));
        CfbLayout layout = builder.BuildLayout();

        var reader = MinimalCfbReader.Parse(layout.ToArray());

        uint start = layout.GetStartSector(stream);
        Assert.AreEqual(2u, start);
        CollectionAssert.AreEqual(new uint[] { 2, 3, 4, 5, 6, 7, 8, 9, 10, 11 }, reader.Chain(start).ToArray());
        Assert.AreEqual(0xFFFFFFFDu, reader.Fat[0]);
        Assert.AreEqual(EndOfChain, reader.Fat[1]);
        Assert.AreEqual(3u, reader.Fat[2]);
        Assert.AreEqual(EndOfChain, reader.Fat[11]);
        Assert.AreEqual(0xFFFFFFFFu, reader.Fat[12]);
        Assert.AreEqual(EndOfChain, reader.Directory[0].StartSector);
    }

    [TestMethod]
    public void Build_ManySmallStreams_NeedSeveralMiniFatSectors()
    {
        CfbBuilder builder = new();
        for (int i = 0; i < 40; i++)
        {
            builder.Root.AddStream("m" + i, Pattern(3000, i));
        }

        CfbLayout layout = builder.BuildLayout();
        var reader = MinimalCfbReader.Parse(layout.ToArray());
        reader.ValidateTrees();

        Assert.IsGreaterThan(1, layout.MiniFatSectors.Count);
        Assert.IsGreaterThan(1, layout.MiniStreamSectors.Count);
        for (int i = 0; i < 40; i++)
        {
            CollectionAssert.AreEqual(Pattern(3000, i), reader.ReadStream(reader.Find("m" + i)!.Id));
        }
    }

    [TestMethod]
    public void Build_FatBeyond109Sectors_UsesDifatSectors()
    {
        CfbBuilder builder = new();
        byte[] data = Pattern(14000 * 512, 5);
        CfbEntrySpec stream = builder.Root.AddStream("huge", data);

        CfbLayout layout = builder.BuildLayout();
        byte[] bytes = layout.ToArray();
        var reader = MinimalCfbReader.Parse(bytes);

        Assert.HasCount(1, layout.DifatSectors);
        Assert.AreEqual((uint)layout.FatSectors.Count, U32(bytes, 44));
        Assert.IsGreaterThan(109, layout.FatSectors.Count);
        Assert.AreEqual(1u, U32(bytes, 72));
        Assert.AreEqual(layout.DifatSectors[0], U32(bytes, 68));
        Assert.AreEqual(layout.FatSectors[108], U32(bytes, 76 + (108 * 4)));
        long difat = layout.SectorOffset(layout.DifatSectors[0]);
        Assert.AreEqual(layout.FatSectors[109], U32(bytes, difat));
        Assert.AreEqual(0xFFFFFFFFu, U32(bytes, difat + ((layout.FatSectors.Count - 109) * 4)));
        Assert.AreEqual(EndOfChain, U32(bytes, difat + 508));
        Assert.AreEqual(0xFFFFFFFCu, reader.Fat[(int)layout.DifatSectors[0]]);
        CollectionAssert.AreEqual(data, reader.ReadStream(layout.GetDirectoryId(stream)));
    }

    [TestMethod]
    public void Build_DifatOverrides_AreWrittenToHeaderAndDifatSectorAndNextPointer()
    {
        CfbBuilder builder = new();
        builder.Root.AddStream("huge", Pattern(14000 * 512, 5));
        builder.DifatOverrides[3] = 0x11111111;
        builder.DifatOverrides[109] = 0x22222222;
        builder.DifatNextOverrides[0] = 0x33333333;

        CfbLayout layout = builder.BuildLayout();
        byte[] bytes = layout.ToArray();
        long difat = layout.SectorOffset(layout.DifatSectors[0]);

        Assert.AreEqual(0x11111111u, U32(bytes, 76 + (3 * 4)));
        Assert.AreEqual(0x22222222u, U32(bytes, difat));
        Assert.AreEqual(0x33333333u, U32(bytes, difat + 508));
    }

    [TestMethod]
    public void Build_DifatOverrideOutsideTheDifat_Throws()
    {
        CfbBuilder builder = new();
        builder.DifatOverrides[109] = 1;

        ArgumentOutOfRangeException error = Assert.Throws<ArgumentOutOfRangeException>(() => builder.Build());

        StringAssert.Contains(error.Message, "DIFAT");
    }

    // ---- Red-black trees ----

    [TestMethod]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    [DataRow(4)]
    [DataRow(5)]
    [DataRow(6)]
    [DataRow(7)]
    [DataRow(8)]
    [DataRow(9)]
    [DataRow(15)]
    [DataRow(16)]
    [DataRow(17)]
    [DataRow(31)]
    [DataRow(32)]
    [DataRow(33)]
    [DataRow(63)]
    [DataRow(64)]
    [DataRow(100)]
    public void Build_SiblingCount_GivesAValidRedBlackTree(int count)
    {
        CfbBuilder builder = new();
        Random random = TestRandom.Create();
        List<string> names = [.. Enumerable.Range(0, count).Select(static i => "n" + i.ToString("D3", System.Globalization.CultureInfo.InvariantCulture))];
        foreach (string name in names.OrderBy(_ => random.Next()))
        {
            builder.Root.AddStream(name, [1]);
        }

        var reader = MinimalCfbReader.Parse(builder.Build());

        reader.ValidateTrees();
        Assert.HasCount(count, reader.Siblings(reader.Directory[0].Child));
    }

    [TestMethod]
    public void Build_Siblings_AreOrderedByLengthThenUppercaseOrdinal()
    {
        CfbBuilder builder = new();
        foreach (string name in new[] { "bb", "a", "Zz", "ab", "c", "longer" })
        {
            builder.Root.AddStream(name, [1]);
        }

        var reader = MinimalCfbReader.Parse(builder.Build());

        string[] ordered = [.. reader.Siblings(reader.Directory[0].Child).Select(static e => e.Name)];
        string[] expected = ["a", "c", "ab", "bb", "Zz", "longer"];

        CollectionAssert.AreEqual(expected, ordered);
    }

    [TestMethod]
    public void Build_TreeOfThreeSiblings_IsAllBlackAndOfTwoIsRedBelowBlack()
    {
        CfbBuilder three = new();
        three.Root.AddStream("a", [1]);
        three.Root.AddStream("b", [1]);
        three.Root.AddStream("c", [1]);
        CfbBuilder two = new();
        two.Root.AddStream("a", [1]);
        two.Root.AddStream("b", [1]);

        var threeReader = MinimalCfbReader.Parse(three.Build());
        var twoReader = MinimalCfbReader.Parse(two.Build());

        CollectionAssert.AreEqual(new byte[] { 1, 1, 1, 1 }, threeReader.Directory.Select(static e => e.Color).ToArray());
        CfbDirectoryRecord twoTop = twoReader.Directory[(int)twoReader.Directory[0].Child];
        Assert.AreEqual((byte)1, twoTop.Color);
        CfbDirectoryRecord twoLeaf = twoReader.Directory[(int)(twoTop.Left != NoStream ? twoTop.Left : twoTop.Right)];
        Assert.AreEqual((byte)0, twoLeaf.Color);
    }

    [TestMethod]
    public void Build_ColorOverride_IsWrittenAndTheReaderRejectsTheBrokenTree()
    {
        CfbBuilder builder = new();
        builder.Root.AddStream("a", [1]);
        CfbEntrySpec middle = builder.Root.AddStream("b", [1]);
        builder.Root.AddStream("c", [1]);
        middle.Color = (byte)CfbColor.Red;

        CfbLayout layout = builder.BuildLayout();
        byte[] bytes = layout.ToArray();

        Assert.AreEqual((byte)0, bytes[layout.DirectoryEntryOffset(middle) + 67]);
        Assert.Throws<InvalidDataException>(() => MinimalCfbReader.Parse(bytes).ValidateTrees());
    }

    [TestMethod]
    public void Build_LeafMadeRed_BreaksTheBlackHeight()
    {
        CfbBuilder builder = new();
        CfbEntrySpec a = builder.Root.AddStream("a", [1]);
        builder.Root.AddStream("b", [1]);
        builder.Root.AddStream("c", [1]);
        a.Color = (byte)CfbColor.Red;

        InvalidDataException error = Assert.Throws<InvalidDataException>(() => MinimalCfbReader.Parse(builder.Build()).ValidateTrees());

        StringAssert.Contains(error.Message, "black");
    }

    [TestMethod]
    public void Build_SiblingLinkToItself_IsWrittenAndTheReaderDetectsTheLoop()
    {
        CfbBuilder builder = new();
        CfbEntrySpec a = builder.Root.AddStream("a", [1]);
        builder.Root.AddStream("b", [1]);
        a.LeftSibling = (uint)builder.GetDirectoryId(a);

        CfbLayout layout = builder.BuildLayout();
        byte[] bytes = layout.ToArray();

        Assert.AreEqual((uint)layout.GetDirectoryId(a), U32(bytes, layout.DirectoryEntryOffset(a) + 68));
        Assert.Throws<InvalidDataException>(() => MinimalCfbReader.Parse(bytes).ValidateTrees());
    }

    [TestMethod]
    public void Build_UnlinkedEntry_IsInTheDirectoryButNotInTheSiblingTree()
    {
        CfbBuilder builder = new();
        builder.Root.AddStream("a", [1]);
        builder.Root.AddStream("orphan", [2]).Unlinked = true;
        builder.Root.AddStream("b", [1]);

        var reader = MinimalCfbReader.Parse(builder.Build());

        Assert.AreEqual("orphan", reader.Directory[2].Name);
        string[] linked = ["a", "b"];
        CollectionAssert.AreEqual(linked, reader.Siblings(reader.Directory[0].Child).Select(static e => e.Name).ToArray());
        Assert.IsNull(reader.Find("orphan"));
    }

    [TestMethod]
    public void GetDirectoryId_NestedEntries_FollowsPreOrderOfInsertion()
    {
        CfbBuilder builder = new();
        CfbEntrySpec a = builder.Root.AddStorage("a");
        CfbEntrySpec a1 = a.AddStream("a1", [1]);
        CfbEntrySpec b = builder.Root.AddStream("b", [1]);
        CfbEntrySpec a2 = a.AddStream("a2", [1]);

        Assert.AreEqual(1, builder.GetDirectoryId(a));
        Assert.AreEqual(2, builder.GetDirectoryId(a1));
        Assert.AreEqual(3, builder.GetDirectoryId(a2));
        Assert.AreEqual(4, builder.GetDirectoryId(b));
    }

    // ---- Overrides of header, FAT and mini FAT ----

    [TestMethod]
    public void Build_HeaderOverrides_AreWrittenAtTheirOffsetsAndNothingElseChanges()
    {
        byte[] baseline = new CfbBuilder().Build();
        CfbBuilder builder = new()
        {
            Signature = [1, 2, 3, 4, 5, 6, 7, 8],
            HeaderClsid = [0xAA, 0xBB, 0xCC, 0xDD, 0xEE, 0xFF, 0x11, 0x22, 0x33, 0x44, 0x55, 0x66, 0x77, 0x88, 0x99, 0x00],
            MinorVersion = 0x1234,
            MajorVersion = 0x0099,
            ByteOrder = 0xFEFF,
            SectorShift = 10,
            MiniSectorShift = 7,
            HeaderReserved = [9, 8, 7, 6, 5, 4],
            DirectorySectorCount = 0x01010101,
            FatSectorCount = 0x02020202,
            FirstDirectorySector = 0x03030303,
            TransactionSignature = 0x04040404,
            MiniStreamCutoff = 0x05050505,
            FirstMiniFatSector = 0x06060606,
            MiniFatSectorCount = 0x07070707,
            FirstDifatSector = 0x08080808,
            DifatSectorCount = 0x09090909,
        };
        builder.DifatOverrides[0] = 0x0A0A0A0A;
        builder.DifatOverrides[108] = 0x0B0B0B0B;

        byte[] actual = builder.Build();

        CollectionAssert.AreEqual(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 }, actual[..8]);
        CollectionAssert.AreEqual(builder.HeaderClsid, actual[8..24]);
        Assert.AreEqual((ushort)0x1234, U16(actual, 24));
        Assert.AreEqual((ushort)0x0099, U16(actual, 26));
        Assert.AreEqual((ushort)0xFEFF, U16(actual, 28));
        Assert.AreEqual((ushort)10, U16(actual, 30));
        Assert.AreEqual((ushort)7, U16(actual, 32));
        CollectionAssert.AreEqual(new byte[] { 9, 8, 7, 6, 5, 4 }, actual[34..40]);
        Assert.AreEqual(0x01010101u, U32(actual, 40));
        Assert.AreEqual(0x02020202u, U32(actual, 44));
        Assert.AreEqual(0x03030303u, U32(actual, 48));
        Assert.AreEqual(0x04040404u, U32(actual, 52));
        Assert.AreEqual(0x05050505u, U32(actual, 56));
        Assert.AreEqual(0x06060606u, U32(actual, 60));
        Assert.AreEqual(0x07070707u, U32(actual, 64));
        Assert.AreEqual(0x08080808u, U32(actual, 68));
        Assert.AreEqual(0x09090909u, U32(actual, 72));
        Assert.AreEqual(0x0A0A0A0Au, U32(actual, 76));
        Assert.AreEqual(0x0B0B0B0Bu, U32(actual, 76 + (108 * 4)));
        CollectionAssert.AreEqual(baseline[512..], actual[512..]);
        Assert.AreEqual(baseline.Length, actual.Length);
    }

    [TestMethod]
    public void Build_Version4_WritesTheDirectorySectorCountAndVersion3Zero()
    {
        CfbBuilder v4 = new(CfbVersion.V4);
        CfbBuilder v3 = new();
        for (int i = 0; i < 40; i++)
        {
            v4.Root.AddStorage("s" + i);
            v3.Root.AddStorage("s" + i);
        }

        byte[] bytes4 = v4.Build();
        byte[] bytes3 = v3.Build();

        Assert.AreEqual(2u, U32(bytes4, 40));
        Assert.AreEqual(0u, U32(bytes3, 40));
    }

    [TestMethod]
    public void Build_FatAndMiniFatOverrides_ReplaceTheirEntries()
    {
        CfbBuilder builder = new();
        builder.Root.AddStream("small", Pattern(100, 1));
        builder.Root.AddStream("big", Pattern(5000, 2));
        builder.FatOverrides[1] = 0x12345678;
        builder.FatOverrides[127] = 0x0F0F0F0F;
        builder.MiniFatOverrides[0] = 0xCAFEBABE;
        builder.MiniFatOverrides[127] = 0x01020304;

        CfbLayout layout = builder.BuildLayout();
        byte[] bytes = layout.ToArray();
        long fat = layout.SectorOffset(layout.FatSectors[0]);
        long miniFat = layout.SectorOffset(layout.MiniFatSectors[0]);

        Assert.AreEqual(0x12345678u, U32(bytes, fat + 4));
        Assert.AreEqual(0x0F0F0F0Fu, U32(bytes, fat + (127 * 4)));
        Assert.AreEqual(0xCAFEBABEu, U32(bytes, miniFat));
        Assert.AreEqual(0x01020304u, U32(bytes, miniFat + (127 * 4)));
        Assert.AreEqual(EndOfChain, U32(bytes, miniFat + 4));
    }

    [TestMethod]
    public void Build_FatOverrideOutsideTheAllocatedFat_Throws()
    {
        CfbBuilder builder = new();
        builder.FatOverrides[128] = 1;

        ArgumentOutOfRangeException error = Assert.Throws<ArgumentOutOfRangeException>(() => builder.Build());

        StringAssert.Contains(error.Message, "FAT");
    }

    [TestMethod]
    public void Build_MiniFatOverrideWithoutMiniFat_Throws()
    {
        CfbBuilder builder = new();
        builder.MiniFatOverrides[0] = 1;

        Assert.Throws<ArgumentOutOfRangeException>(() => builder.Build());
    }

    [TestMethod]
    public void Build_FatChainOverride_ProducesALoopTheReaderRejects()
    {
        CfbBuilder builder = new();
        CfbEntrySpec stream = builder.Root.AddStream("big", Pattern(5000, 2));
        CfbLayout probe = builder.BuildLayout();
        builder.FatOverrides[probe.GetStartSector(stream) + 1] = probe.GetStartSector(stream);

        var reader = MinimalCfbReader.Parse(builder.Build());

        Assert.Throws<InvalidDataException>(() => reader.ReadStream(1));
    }

    // ---- Overrides of directory entries ----

    [TestMethod]
    public void Build_DirectoryEntryOverrides_AreWrittenAtTheirFieldOffsets()
    {
        CfbBuilder builder = new();
        CfbEntrySpec stream = builder.Root.AddStream("s", [1, 2, 3]);
        stream.NameBytes = [0x41, 0x00, 0x00, 0xD8];
        stream.NameLength = 0x0044;
        stream.ObjectType = 9;
        stream.Color = 7;
        stream.LeftSibling = 0x01010101;
        stream.RightSibling = 0x02020202;
        stream.ChildId = 0x03030303;
        stream.Clsid = [1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16];
        stream.StateBits = 0x04040404;
        stream.CreationTime = 0x0505050505050505;
        stream.ModifiedTime = 0x0606060606060606;
        stream.StartSector = 0x07070707;
        stream.Size = 0x0000000100000008;

        CfbLayout layout = builder.BuildLayout();
        byte[] bytes = layout.ToArray();
        long entry = layout.DirectoryEntryOffset(stream);

        CollectionAssert.AreEqual(new byte[] { 0x41, 0x00, 0x00, 0xD8, 0x00, 0x00 }, bytes[(int)entry..((int)entry + 6)]);
        Assert.AreEqual((ushort)0x44, U16(bytes, entry + 64));
        Assert.AreEqual(9, bytes[entry + 66]);
        Assert.AreEqual(7, bytes[entry + 67]);
        Assert.AreEqual(0x01010101u, U32(bytes, entry + 68));
        Assert.AreEqual(0x02020202u, U32(bytes, entry + 72));
        Assert.AreEqual(0x03030303u, U32(bytes, entry + 76));
        CollectionAssert.AreEqual(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16 }, bytes[(int)(entry + 80)..(int)(entry + 96)]);
        Assert.AreEqual(0x04040404u, U32(bytes, entry + 96));
        Assert.AreEqual(0x0505050505050505UL, U64(bytes, entry + 100));
        Assert.AreEqual(0x0606060606060606UL, U64(bytes, entry + 108));
        Assert.AreEqual(0x07070707u, U32(bytes, entry + 116));
        Assert.AreEqual(0x0000000100000008UL, U64(bytes, entry + 120));
    }

    [TestMethod]
    public void Build_DefaultDirectoryEntry_HasNameLengthTypeAndSizeOfTheStream()
    {
        CfbBuilder builder = new();
        CfbEntrySpec storage = builder.Root.AddStorage("Store");
        CfbEntrySpec stream = builder.Root.AddStream("Data", Pattern(5000, 1));
        CfbLayout layout = builder.BuildLayout();
        byte[] bytes = layout.ToArray();

        long storageOffset = layout.DirectoryEntryOffset(storage);
        long streamOffset = layout.DirectoryEntryOffset(stream);

        Assert.AreEqual((ushort)12, U16(bytes, storageOffset + 64));
        Assert.AreEqual(1, bytes[storageOffset + 66]);
        Assert.AreEqual(0UL, U64(bytes, storageOffset + 120));
        Assert.AreEqual((ushort)10, U16(bytes, streamOffset + 64));
        Assert.AreEqual(2, bytes[streamOffset + 66]);
        Assert.AreEqual(5000UL, U64(bytes, streamOffset + 120));
        Assert.AreEqual((byte)'D', bytes[streamOffset]);
        Assert.AreEqual(0, bytes[streamOffset + 1]);
    }

    [TestMethod]
    public void Build_NameOver31CodeUnits_ThrowsUnlessNameBytesAreGiven()
    {
        string longName = new('x', 32);
        CfbBuilder strict = new();
        strict.Root.AddStream(longName, [1]);
        CfbBuilder raw = new();
        raw.Root.AddStream(longName, [1]).NameBytes = new byte[64];

        ArgumentException error = Assert.Throws<ArgumentException>(() => strict.Build());

        StringAssert.Contains(error.Message, "31");
        Assert.IsNotEmpty(raw.Build());
    }

    [TestMethod]
    public void Build_StartSectorAndSizeOverrides_MakeTheReaderFail()
    {
        CfbBuilder builder = new();
        CfbEntrySpec stream = builder.Root.AddStream("big", Pattern(5000, 2));
        stream.Size = 100000;

        var reader = MinimalCfbReader.Parse(builder.Build());

        Assert.Throws<InvalidDataException>(() => reader.ReadStream(1));
        Assert.AreEqual(100000UL, reader.Directory[1].Size);
    }

    [TestMethod]
    public void Build_ForcedPlacement_PutsDataWhereAskedRegardlessOfSize()
    {
        CfbBuilder builder = new();
        CfbEntrySpec smallRegular = builder.Root.AddStream("small", Pattern(100, 1));
        smallRegular.Placement = CfbStreamPlacement.RegularSectors;
        CfbEntrySpec bigMini = builder.Root.AddStream("big", Pattern(5000, 2));
        bigMini.Placement = CfbStreamPlacement.MiniStream;
        CfbLayout layout = builder.BuildLayout();
        byte[] bytes = layout.ToArray();

        Assert.AreEqual(0u, layout.GetStartSector(bigMini));
        Assert.IsGreaterThanOrEqualTo(2u, layout.GetStartSector(smallRegular));
        Assert.HasCount(10, layout.MiniStreamSectors);
        Assert.AreEqual(79UL * 64, U64(bytes, layout.DirectoryEntryOffset(builder.Root) + 120));
    }

    // ---- Whole file ----

    [TestMethod]
    public void Build_Suffix_IsAppendedAfterTheLastSector()
    {
        byte[] plain = new CfbBuilder().Build();
        byte[] withSuffix = new CfbBuilder { Suffix = [1, 2, 3] }.Build();

        Assert.AreEqual(plain.Length + 3, withSuffix.Length);
        CollectionAssert.AreEqual(plain, withSuffix[..plain.Length]);
        CollectionAssert.AreEqual(new byte[] { 1, 2, 3 }, withSuffix[plain.Length..]);
    }

    [TestMethod]
    public void Build_CalledTwice_ProducesIdenticalBytes()
    {
        CfbBuilder builder = new();
        builder.Root.AddStorage("a").AddStream("b", Pattern(100, 1));
        builder.Root.AddStream("c", Pattern(9000, 2));

        CollectionAssert.AreEqual(builder.Build(), builder.Build());
    }

    [TestMethod]
    public void AddStream_ToAStream_Throws()
    {
        CfbBuilder builder = new();
        CfbEntrySpec stream = builder.Root.AddStream("s", [1]);

        Assert.Throws<InvalidOperationException>(() => stream.AddStream("t", [1]));
    }
}
