// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Packaging.Cfb;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;
using PowerSharp.Testing.Diagnostics;
using BuilderVersion = PowerSharp.Testing.Builders.CfbVersion;

namespace PowerSharp.Packaging.Tests.Cfb;

/// <summary>The FAT, the DIFAT chain and the walking of sector chains (T06.04.02, FR-PKG-331, FR-PKG-332, FR-PKG-525).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PKG-331")]
[Requirement("FR-PKG-332")]
[Requirement("FR-PKG-525")]
public sealed class CfbChainTests
{
    private const int StreamLength = 2000;
    private const int SectorSize = 512;

    // One FAT sector (0), one directory sector (1) and the four regular sectors of the stream (2 to 5): the table has 128 entries
    // but the file only 6 sectors.
    private const uint StreamStart = 2;
    private const int StreamSectors = 4;
    private const int FileSectors = 6;

    private static CfbBuilder SmallBuilder(BuilderVersion version = BuilderVersion.V3)
    {
        var builder = new CfbBuilder(version);
        CfbEntrySpec stream = builder.Root.AddStream("Data", new byte[StreamLength]);
        stream.Placement = CfbStreamPlacement.RegularSectors;
        return builder;
    }

    private static (CfbSectorReader Reader, RecordingDiagnosticsSink Sink, DiagnosticsReporter Diagnostics) Open(byte[] bytes)
    {
        var sink = new RecordingDiagnosticsSink();
        var diagnostics = new DiagnosticsReporter(sink);
        return (CfbSectorReader.Open(new MemoryStream(bytes), diagnostics), sink, diagnostics);
    }

    private static (CfbFat Fat, RecordingDiagnosticsSink Sink) ReadFat(byte[] bytes)
    {
        (CfbSectorReader reader, RecordingDiagnosticsSink sink, DiagnosticsReporter diagnostics) = Open(bytes);
        return (CfbFat.Read(reader, diagnostics), sink);
    }

    private static (CorruptDocumentException Exception, RecordingDiagnosticsSink Sink) ReadFatFailure(byte[] bytes)
    {
        (CfbSectorReader reader, RecordingDiagnosticsSink sink, DiagnosticsReporter diagnostics) = Open(bytes);
        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(() => CfbFat.Read(reader, diagnostics));
        return (exception, sink);
    }

    private static byte[] Patched(Action<CfbBuilder> configure, BuilderVersion version = BuilderVersion.V3)
    {
        CfbBuilder builder = SmallBuilder(version);
        configure(builder);
        return builder.Build();
    }

    // A file with so many FAT sectors that the header DIFAT is full and DIFAT sectors are needed.
    private static CfbBuilder LargeBuilder(int streamLength)
    {
        var builder = new CfbBuilder(BuilderVersion.V3);
        builder.Root.AddStream("Data", new byte[streamLength]);
        return builder;
    }

    private static void AssertFailure(CorruptDocumentException exception, RecordingDiagnosticsSink sink, string recordPath)
    {
        Assert.AreEqual("PS0671", exception.Code.Value);
        sink.AssertCodes("PS0671");
        sink.AssertSeverity("PS0671", DiagnosticSeverity.Error);
        Assert.AreEqual(recordPath, sink.Only("PS0671").Location?.RecordPath);
    }

    // ------------------------------------------------------------------ the FAT and the DIFAT

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Read_FatInTheHeaderDifat_ReadsTheTable(bool version4)
    {
        CfbBuilder builder = SmallBuilder(version4 ? BuilderVersion.V4 : BuilderVersion.V3);
        CfbLayout layout = builder.BuildLayout();

        (CfbFat fat, RecordingDiagnosticsSink sink) = ReadFat(layout.ToArray());

        int perSector = layout.SectorSize / 4;
        CollectionAssert.AreEqual(layout.FatSectors.ToArray(), fat.FatSectors.ToArray());
        Assert.AreEqual(0, fat.DifatSectors.Length);
        Assert.AreEqual(perSector, fat.EntryCount);
        Assert.AreEqual(CfbConstants.FatSector, fat.GetEntry(layout.FatSectors[0]));
        Assert.AreEqual(CfbConstants.EndOfChain, fat.GetEntry(layout.DirectorySectors[0]));
        Assert.AreEqual(CfbConstants.FreeSector, fat.GetEntry((uint)perSector - 1));
        sink.AssertNone();
    }

    [TestMethod]
    public void Read_DirectoryAndStreamChains_AreWalkedThroughTheFat()
    {
        CfbBuilder builder = SmallBuilder();
        CfbLayout layout = builder.BuildLayout();
        (CfbFat fat, _) = ReadFat(layout.ToArray());

        uint[] stream = fat.Chains.ReadChain(layout.GetStartSector(builder.Root.Children[0]));

        CollectionAssert.AreEqual(new uint[] { 2, 3, 4, 5 }, stream);
        CollectionAssert.AreEqual(layout.DirectorySectors.ToArray(), fat.Chains.ReadChain(layout.DirectorySectors[0]));
    }

    [TestMethod]
    public void Read_MoreThan109FatSectors_FollowsTheDifatChain()
    {
        CfbBuilder builder = LargeBuilder(8_000_000);
        CfbLayout layout = builder.BuildLayout();
        Assert.IsGreaterThan(109, layout.FatSectors.Count, "the fixture needs DIFAT sectors");
        Assert.HasCount(1, layout.DifatSectors);

        (CfbFat fat, RecordingDiagnosticsSink sink) = ReadFat(layout.ToArray());

        CollectionAssert.AreEqual(layout.FatSectors.ToArray(), fat.FatSectors.ToArray());
        CollectionAssert.AreEqual(layout.DifatSectors.ToArray(), fat.DifatSectors.ToArray());
        Assert.AreEqual(layout.FatSectors.Count * 128, fat.EntryCount);
        Assert.AreEqual(CfbConstants.FatSector, fat.GetEntry(layout.FatSectors[^1]), "a FAT sector that only the DIFAT sector lists");
        Assert.AreEqual(CfbConstants.DifatSector, fat.GetEntry(layout.DifatSectors[0]));

        uint start = layout.GetStartSector(builder.Root.Children[0]);
        uint[] chain = fat.Chains.ReadChain(start);
        Assert.HasCount(15_625, chain);
        Assert.AreEqual(start, chain[0]);
        Assert.AreEqual(start + 15_624, chain[^1]);
        sink.AssertNone();
    }

    [TestMethod]
    public void Read_TwoDifatSectors_KeepsTheOrderOfTheFatSectors()
    {
        CfbBuilder builder = LargeBuilder(16_000_000);
        CfbLayout layout = builder.BuildLayout();
        Assert.HasCount(2, layout.DifatSectors);

        (CfbFat fat, RecordingDiagnosticsSink sink) = ReadFat(layout.ToArray());

        CollectionAssert.AreEqual(layout.FatSectors.ToArray(), fat.FatSectors.ToArray());
        CollectionAssert.AreEqual(layout.DifatSectors.ToArray(), fat.DifatSectors.ToArray());
        uint[] chain = fat.Chains.ReadChain(layout.GetStartSector(builder.Root.Children[0]));
        Assert.HasCount(31_250, chain);
        sink.AssertNone();
    }

    [TestMethod]
    public void Read_FreeEntriesBetweenFatSectors_AreSkipped()
    {
        uint[] expected = LargeBuilder(8_000_000).BuildLayout().FatSectors.ToArray();

        // Header entry 5 is free: the later FAT sectors move up by one place and the header count no longer matches.
        CfbBuilder builder = LargeBuilder(8_000_000);
        builder.DifatOverrides[5] = CfbConstants.FreeSector;
        (CfbFat fat, RecordingDiagnosticsSink sink) = ReadFat(builder.Build());

        Assert.AreEqual(expected.Length - 1, fat.FatSectors.Length);
        Assert.AreEqual(expected[4], fat.FatSectors[4]);
        Assert.AreEqual(expected[6], fat.FatSectors[5]);
        Assert.AreEqual(expected[^1], fat.FatSectors[^1]);
        sink.AssertCodes("PS0670");
        Assert.AreEqual("Header.FatSectorCount", sink.Only("PS0670").Location?.RecordPath);
    }

    [TestMethod]
    public void Read_FatSectorsBeyondTheSectorsOfTheFile_AreNotRead()
    {
        // The second header entry names a real sector (the directory) that no FAT needs: the file has 6 sectors, so one FAT sector covers
        // it. The sector is listed and validated but not loaded.
        byte[] bytes = Patched(builder => builder.DifatOverrides[1] = 1);

        (CfbFat fat, RecordingDiagnosticsSink sink) = ReadFat(bytes);

        Assert.AreEqual(2, fat.FatSectors.Length);
        Assert.AreEqual(128, fat.EntryCount);
        sink.AssertCodes("PS0670");
        Assert.AreEqual("Header.FatSectorCount", sink.Only("PS0670").Location?.RecordPath);
    }

    [TestMethod]
    public void Read_DifatLoop_FailsWithPS0671()
    {
        CfbLayout layout = LargeBuilder(16_000_000).BuildLayout();
        CfbBuilder builder = LargeBuilder(16_000_000);
        builder.DifatNextOverrides[1] = layout.DifatSectors[0];

        (CorruptDocumentException exception, RecordingDiagnosticsSink sink) = ReadFatFailure(builder.Build());

        AssertFailure(exception, sink, $"Difat[{layout.DifatSectors[0]}]");
        Assert.Contains("loop", exception.Message);
        Assert.AreEqual(layout.SectorOffset(layout.DifatSectors[0]), sink.Only("PS0671").Location?.ByteOffset);
    }

    [TestMethod]
    public void Read_DifatSectorThatPointsToItself_FailsWithPS0671()
    {
        CfbLayout layout = LargeBuilder(8_000_000).BuildLayout();
        CfbBuilder builder = LargeBuilder(8_000_000);
        builder.DifatNextOverrides[0] = layout.DifatSectors[0];

        (CorruptDocumentException exception, RecordingDiagnosticsSink sink) = ReadFatFailure(builder.Build());

        AssertFailure(exception, sink, $"Difat[{layout.DifatSectors[0]}]");
    }

    [TestMethod]
    public void Read_DifatChainLeadsIntoAFatSector_Fails()
    {
        CfbLayout layout = LargeBuilder(8_000_000).BuildLayout();
        CfbBuilder builder = LargeBuilder(8_000_000);
        builder.DifatNextOverrides[0] = layout.FatSectors[3];

        (CorruptDocumentException exception, RecordingDiagnosticsSink sink) = ReadFatFailure(builder.Build());

        AssertFailure(exception, sink, $"Difat[{layout.FatSectors[3]}]");
    }

    [TestMethod]
    [DataRow(0x00FFFFFFu, "but the file has only")]
    [DataRow(CfbConstants.FatSector, "special sector number")]
    [DataRow(CfbConstants.DifatSector, "special sector number")]
    public void Read_DifatChainLeavesTheFileOrEntersASpecialNumber_Fails(uint next, string text)
    {
        CfbBuilder builder = LargeBuilder(8_000_000);
        builder.DifatNextOverrides[0] = next;

        (CorruptDocumentException exception, RecordingDiagnosticsSink sink) = ReadFatFailure(builder.Build());

        AssertFailure(exception, sink, $"Difat[{next}]");
        Assert.Contains(text, exception.Message);
    }

    [TestMethod]
    public void Read_FirstDifatSectorOutsideTheFile_Fails()
    {
        CfbBuilder builder = LargeBuilder(8_000_000);
        builder.FirstDifatSector = 0x00FFFFFF;

        (CorruptDocumentException exception, RecordingDiagnosticsSink sink) = ReadFatFailure(builder.Build());

        AssertFailure(exception, sink, "Difat[16777215]");
    }

    [TestMethod]
    [DataRow(0x00FFFFFFu)]
    [DataRow(CfbConstants.EndOfChain)]
    [DataRow(CfbConstants.FatSector)]
    [DataRow(CfbConstants.ReservedSector)]
    public void Read_HeaderDifatEntryThatIsNotASectorOfTheFile_Fails(uint entry)
    {
        byte[] bytes = Patched(builder => builder.DifatOverrides[1] = entry);

        (CorruptDocumentException exception, RecordingDiagnosticsSink sink) = ReadFatFailure(bytes);

        AssertFailure(exception, sink, "Header.Difat[1]");
        Assert.AreEqual(CfbConstants.DifatOffset + 4L, sink.Only("PS0671").Location?.ByteOffset);
    }

    [TestMethod]
    public void Read_FatSectorListedTwice_Fails()
    {
        byte[] bytes = Patched(builder => builder.DifatOverrides[1] = 0);

        (CorruptDocumentException exception, RecordingDiagnosticsSink sink) = ReadFatFailure(bytes);

        AssertFailure(exception, sink, "Header.Difat[1]");
    }

    [TestMethod]
    public void Read_DifatSectorListedAsFatSector_Fails()
    {
        CfbLayout layout = LargeBuilder(8_000_000).BuildLayout();
        CfbBuilder builder = LargeBuilder(8_000_000);
        builder.DifatOverrides[0] = layout.DifatSectors[0];

        (CorruptDocumentException exception, RecordingDiagnosticsSink sink) = ReadFatFailure(builder.Build());

        AssertFailure(exception, sink, $"Difat[{layout.DifatSectors[0]}]");
    }

    [TestMethod]
    public void Read_NoFatSector_Fails()
    {
        byte[] bytes = Patched(builder => builder.DifatOverrides[0] = CfbConstants.FreeSector);

        (CorruptDocumentException exception, RecordingDiagnosticsSink sink) = ReadFatFailure(bytes);

        AssertFailure(exception, sink, "Header.Difat");
    }

    [TestMethod]
    public void Read_FatSectorBeyondATruncatedFile_Fails()
    {
        byte[] bytes = SmallBuilder().Build()[..(3 * SectorSize)];
        bytes[CfbConstants.DifatOffset + 4] = 0x09;
        bytes[CfbConstants.DifatOffset + 5] = 0;
        bytes[CfbConstants.DifatOffset + 6] = 0;
        bytes[CfbConstants.DifatOffset + 7] = 0;

        (CorruptDocumentException exception, RecordingDiagnosticsSink sink) = ReadFatFailure(bytes);

        AssertFailure(exception, sink, "Header.Difat[1]");
    }

    [TestMethod]
    public void Read_FirstDifatSectorIsFreeSector_IsTheEndOfTheChainWithPS0670()
    {
        byte[] bytes = Patched(builder => builder.FirstDifatSector = CfbConstants.FreeSector);

        (CfbFat fat, RecordingDiagnosticsSink sink) = ReadFat(bytes);

        Assert.AreEqual(0, fat.DifatSectors.Length);
        sink.AssertCodes("PS0670");
        Assert.AreEqual(
            new DiagnosticLocation(ByteOffset: CfbConstants.FirstDifatSectorOffset, RecordPath: "Header.FirstDifatSector"),
            sink.Only("PS0670").Location);
    }

    [TestMethod]
    public void Read_NextDifatSectorIsFreeSector_IsTheEndOfTheChainWithPS0670()
    {
        CfbLayout layout = LargeBuilder(8_000_000).BuildLayout();
        CfbBuilder builder = LargeBuilder(8_000_000);
        builder.DifatNextOverrides[0] = CfbConstants.FreeSector;

        (CfbFat fat, RecordingDiagnosticsSink sink) = ReadFat(builder.Build());

        CollectionAssert.AreEqual(layout.FatSectors.ToArray(), fat.FatSectors.ToArray());
        sink.AssertCodes("PS0670");
        Assert.AreEqual(
            new DiagnosticLocation(ByteOffset: layout.SectorOffset(layout.DifatSectors[0]) + 508, RecordPath: "Difat.Next"),
            sink.Only("PS0670").Location);
    }

    [TestMethod]
    public void Read_HeaderCountsThatDifferFromTheDifat_ArePS0670AndTheDifatWins()
    {
        byte[] bytes = Patched(builder =>
        {
            builder.FatSectorCount = 7;
            builder.DifatSectorCount = 3;
        });

        (CfbFat fat, RecordingDiagnosticsSink sink) = ReadFat(bytes);

        Assert.AreEqual(1, fat.FatSectors.Length);
        Assert.AreEqual(0, fat.DifatSectors.Length);
        sink.AssertCodes("PS0670", "PS0670");
        Assert.AreEqual("Header.FatSectorCount", sink.With("PS0670")[0].Location?.RecordPath);
        Assert.AreEqual("Header.DifatSectorCount", sink.With("PS0670")[1].Location?.RecordPath);
    }

    [TestMethod]
    public void Read_FileEndingInsideTheFat_ReadsTheMissingEntriesAsZero()
    {
        // Sector 0 is the only FAT sector and the file ends after its first 100 bytes (25 entries).
        byte[] bytes = SmallBuilder().Build()[..(SectorSize + 100)];

        (CfbFat fat, RecordingDiagnosticsSink sink) = ReadFat(bytes);

        sink.AssertCodes("PS0675");
        Assert.AreEqual(128, fat.EntryCount);
        Assert.AreEqual(CfbConstants.FatSector, fat.GetEntry(0));
        Assert.AreEqual(CfbConstants.FreeSector, fat.GetEntry(24), "the last entry that the file holds");
        Assert.AreEqual(0u, fat.GetEntry(25), "bytes past the end of the file read as zero");
        Assert.AreEqual(0u, fat.GetEntry(127));
    }

    [TestMethod]
    public void Read_NullArguments_Throw()
    {
        (CfbSectorReader reader, _, DiagnosticsReporter diagnostics) = Open(SmallBuilder().Build());

        Assert.ThrowsExactly<ArgumentNullException>(() => CfbFat.Read(null!, diagnostics));
        Assert.ThrowsExactly<ArgumentNullException>(() => CfbFat.Read(reader, null!));
    }

    [TestMethod]
    public void GetEntry_SectorBeyondTheTable_Throws()
    {
        (CfbFat fat, _) = ReadFat(SmallBuilder().Build());

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => fat.GetEntry(128));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => fat.GetEntry(CfbConstants.EndOfChain));
    }

    // ------------------------------------------------------------------ chains through the FAT

    [TestMethod]
    public void Walk_ChainOfTheStream_YieldsTheSectorsInOrder()
    {
        (CfbFat fat, _) = ReadFat(SmallBuilder().Build());
        var sectors = new List<uint>();

        foreach (uint sector in fat.Chains.Walk(StreamStart))
        {
            sectors.Add(sector);
        }

        CollectionAssert.AreEqual(new uint[] { 2, 3, 4, 5 }, sectors);
    }

    [TestMethod]
    public void Walk_EmptyChain_YieldsNothing()
    {
        (CfbFat fat, _) = ReadFat(SmallBuilder().Build());

        Assert.IsEmpty(fat.Chains.ReadChain(CfbConstants.EndOfChain));
        foreach (uint sector in fat.Chains.Walk(CfbConstants.EndOfChain))
        {
            Assert.Fail($"The empty chain yielded sector {sector}.");
        }
    }

    [TestMethod]
    public void Walk_Count_CountsTheEnteredSectors()
    {
        (CfbFat fat, _) = ReadFat(SmallBuilder().Build());

        CfbChainWalker.Chain chain = fat.Chains.Walk(StreamStart);
        try
        {
            Assert.IsTrue(chain.MoveNext());
            Assert.IsTrue(chain.MoveNext());
            Assert.AreEqual(2L, chain.Count);
            Assert.AreEqual(3u, chain.Current);
            Assert.IsTrue(chain.MoveNext());
            Assert.IsTrue(chain.MoveNext());
            Assert.IsFalse(chain.MoveNext());
            Assert.IsFalse(chain.MoveNext());
            Assert.AreEqual(4L, chain.Count);
        }
        finally
        {
            chain.Dispose();
            chain.Dispose();
        }
    }

    [TestMethod]
    public void ReadChain_FatChainLoop_FailsWithPS0671()
    {
        byte[] bytes = Patched(builder => builder.FatOverrides[5] = 3);
        (CfbFat fat, RecordingDiagnosticsSink sink) = ReadFat(bytes);

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(() => fat.Chains.ReadChain(StreamStart));

        AssertFailure(exception, sink, "FATChain");
        Assert.Contains("loop", exception.Message);
        Assert.Contains("sector 3", exception.Message);
        Assert.Contains("after 4 sectors", exception.Message);
    }

    [TestMethod]
    public void Walk_FatChainLoop_YieldsTheSectorsBeforeTheLoopThenFails()
    {
        byte[] bytes = Patched(builder => builder.FatOverrides[5] = 3);
        (CfbFat fat, RecordingDiagnosticsSink sink) = ReadFat(bytes);
        var sectors = new List<uint>();

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(() =>
        {
            foreach (uint sector in fat.Chains.Walk(StreamStart))
            {
                sectors.Add(sector);
            }
        });

        CollectionAssert.AreEqual(new uint[] { 2, 3, 4, 5 }, sectors);
        AssertFailure(exception, sink, "FATChain");
    }

    [TestMethod]
    public void ReadChain_SectorThatPointsToItself_Fails()
    {
        byte[] bytes = Patched(builder => builder.FatOverrides[StreamStart] = StreamStart);
        (CfbFat fat, RecordingDiagnosticsSink sink) = ReadFat(bytes);

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(() => fat.Chains.ReadChain(StreamStart));

        AssertFailure(exception, sink, "FATChain");
        Assert.Contains("after 1 sectors", exception.Message);
    }

    [TestMethod]
    public void ReadChain_LoopBackToTheStart_Fails()
    {
        byte[] bytes = Patched(builder => builder.FatOverrides[5] = StreamStart);
        (CfbFat fat, RecordingDiagnosticsSink sink) = ReadFat(bytes);

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(() => fat.Chains.ReadChain(StreamStart));

        AssertFailure(exception, sink, "FATChain");
    }

    [TestMethod]
    [DataRow(CfbConstants.FatSector, "a FAT sector (FATSECT)")]
    [DataRow(CfbConstants.DifatSector, "a DIFAT sector (DIFSECT)")]
    [DataRow(CfbConstants.FreeSector, "free (FREESECT)")]
    [DataRow(CfbConstants.ReservedSector, "reserved")]
    public void ReadChain_SectorWhoseEntryIsASpecialNumber_Fails(uint entry, string meaning)
    {
        byte[] bytes = Patched(builder => builder.FatOverrides[4] = entry);
        (CfbFat fat, RecordingDiagnosticsSink sink) = ReadFat(bytes);
        var sectors = new List<uint>();

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(() =>
        {
            foreach (uint sector in fat.Chains.Walk(StreamStart))
            {
                sectors.Add(sector);
            }
        });

        CollectionAssert.AreEqual(new uint[] { 2, 3 }, sectors, "sector 4 is not yielded: its entry says it is not part of a chain");
        AssertFailure(exception, sink, "FATChain");
        Assert.Contains("enters sector 4", exception.Message);
        Assert.Contains(meaning, exception.Message);
    }

    [TestMethod]
    public void ReadChain_ChainIntoTheFatSector_Fails()
    {
        // The chain names sector 0, which holds the FAT and which the FAT marks FATSECT.
        byte[] bytes = Patched(builder => builder.FatOverrides[4] = 0);
        (CfbFat fat, RecordingDiagnosticsSink sink) = ReadFat(bytes);

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(() => fat.Chains.ReadChain(StreamStart));

        AssertFailure(exception, sink, "FATChain");
        Assert.Contains("enters sector 0", exception.Message);
        Assert.Contains("FATSECT", exception.Message);
    }

    [TestMethod]
    public void ReadChain_ChainIntoTheDifatSector_Fails()
    {
        CfbBuilder builder = LargeBuilder(8_000_000);
        CfbLayout layout = builder.BuildLayout();
        uint start = layout.GetStartSector(builder.Root.Children[0]);
        builder.FatOverrides[start + 1] = layout.DifatSectors[0];
        (CfbFat fat, RecordingDiagnosticsSink sink) = ReadFat(builder.Build());

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(() => fat.Chains.ReadChain(start));

        AssertFailure(exception, sink, "FATChain");
        Assert.Contains("DIFSECT", exception.Message);
    }

    [TestMethod]
    [DataRow(CfbConstants.FatSector)]
    [DataRow(CfbConstants.DifatSector)]
    [DataRow(CfbConstants.FreeSector)]
    [DataRow(CfbConstants.ReservedSector)]
    public void ReadChain_StartThatIsASpecialNumber_Fails(uint start)
    {
        (CfbFat fat, RecordingDiagnosticsSink sink) = ReadFat(SmallBuilder().Build());

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(() => fat.Chains.ReadChain(start));

        AssertFailure(exception, sink, "FATChain");
        Assert.Contains("special sector number", exception.Message);
    }

    [TestMethod]
    [DataRow(6u, "sector 6")]
    [DataRow(100u, "sector 100")]
    [DataRow(0x00FFFFFFu, "sector 16777215")]
    public void ReadChain_SectorThatTheFileDoesNotContain_Fails(uint target, string text)
    {
        // The table holds 128 entries, the file 6 sectors: sectors 6 to 127 have FAT entries but do not exist.
        byte[] bytes = Patched(builder => builder.FatOverrides[4] = target);
        (CfbFat fat, RecordingDiagnosticsSink sink) = ReadFat(bytes);

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(() => fat.Chains.ReadChain(StreamStart));

        AssertFailure(exception, sink, "FATChain");
        Assert.Contains(text, exception.Message);
        Assert.Contains("after 3 sectors", exception.Message);
    }

    [TestMethod]
    public void ReadChain_SectorBeyondTheTable_Fails()
    {
        // A file of 300 sectors whose FAT has one sector (128 entries): sectors 128 and above exist but have no FAT entry.
        uint[] table = new uint[128];
        Array.Fill(table, CfbConstants.FreeSector);
        table[0] = 150;
        var sink = new RecordingDiagnosticsSink();
        var walker = new CfbChainWalker(table, 300, new DiagnosticsReporter(sink), "FAT");

        Assert.AreEqual(128L, walker.Limit);
        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(() => walker.ReadChain(0));
        AssertFailure(exception, sink, "FATChain");
        Assert.Contains("sector 150", exception.Message);
    }

    [TestMethod]
    public void ReadChain_MaxSectors_CutsTheChainAndChecksNothingBeyond()
    {
        byte[] bytes = Patched(builder => builder.FatOverrides[4] = 0x00FFFFFF);
        (CfbFat fat, _) = ReadFat(bytes);

        CollectionAssert.AreEqual(new uint[] { 2, 3 }, fat.Chains.ReadChain(StreamStart, 2));
        CollectionAssert.AreEqual(new uint[] { 2, 3, 4 }, fat.Chains.ReadChain(StreamStart, 3));
        Assert.IsEmpty(fat.Chains.ReadChain(StreamStart, 0));
        Assert.ThrowsExactly<CorruptDocumentException>(() => fat.Chains.ReadChain(StreamStart, 4));
        Assert.ThrowsExactly<CorruptDocumentException>(() => fat.Chains.ReadChain(StreamStart));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => fat.Chains.ReadChain(StreamStart, -1));
    }

    [TestMethod]
    public void ReadChain_ChainThatEndsEarlierThanTheCut_ReturnsWhatThereIs()
    {
        (CfbFat fat, _) = ReadFat(SmallBuilder().Build());

        CollectionAssert.AreEqual(new uint[] { 2, 3, 4, 5 }, fat.Chains.ReadChain(StreamStart, 100));
    }

    [TestMethod]
    public void ReadChain_LongChain_VisitsEachSectorOnceInLinearTime()
    {
        CfbBuilder builder = LargeBuilder(16_000_000);
        CfbLayout layout = builder.BuildLayout();
        (CfbFat fat, _) = ReadFat(layout.ToArray());
        uint first = layout.GetStartSector(builder.Root.Children[0]);

        uint[] chain = fat.Chains.ReadChain(first);

        Assert.AreEqual(31_250, chain.Length);
        Assert.AreEqual(first, chain[0]);
        for (int index = 1; index < chain.Length; index++)
        {
            Assert.AreEqual(chain[index - 1] + 1, chain[index]);
        }
    }

    [TestMethod]
    public void Walk_TwoWalksOfTheSameWalkerAtTheSameTime_AreIndependent()
    {
        (CfbFat fat, _) = ReadFat(SmallBuilder().Build());

        CfbChainWalker.Chain first = fat.Chains.Walk(2);
        CfbChainWalker.Chain second = fat.Chains.Walk(4);
        try
        {
            Assert.IsTrue(first.MoveNext());
            Assert.IsTrue(second.MoveNext());
            Assert.IsTrue(first.MoveNext());
            Assert.IsTrue(second.MoveNext());
            Assert.AreEqual(3u, first.Current);
            Assert.AreEqual(5u, second.Current);
            Assert.IsTrue(first.MoveNext());
            Assert.IsFalse(second.MoveNext());
            Assert.AreEqual(4u, first.Current);
        }
        finally
        {
            first.Dispose();
            second.Dispose();
        }
    }

    [TestMethod]
    public void ReadChain_AfterAFailure_TheWalkerIsStillUsable()
    {
        byte[] bytes = Patched(builder => builder.FatOverrides[5] = 3);
        (CfbFat fat, _) = ReadFat(bytes);

        Assert.ThrowsExactly<CorruptDocumentException>(() => fat.Chains.ReadChain(StreamStart));

        CollectionAssert.AreEqual(new uint[] { 2, 3 }, fat.Chains.ReadChain(StreamStart, 2));
        Assert.Throws<CorruptDocumentException>(() => fat.Chains.ReadChain(StreamStart));
    }

    [TestMethod]
    public void Chains_LimitIsTheSectorCountOfTheFileNotTheTableLength()
    {
        // FR-PKG-525: the number of sectors visited is bounded by the file's sector count, whatever the table holds (128 entries).
        (CfbFat fat, _) = ReadFat(SmallBuilder().Build());

        Assert.AreEqual((long)FileSectors, fat.Chains.Limit);
        Assert.AreEqual("FAT", fat.Chains.TableName);
    }

    // ------------------------------------------------------------------ the walker over other tables (the mini FAT)

    [TestMethod]
    public void Walker_TableAndLimit_TheSmallerOneBoundsTheChains()
    {
        uint[] table = [1, 2, CfbConstants.EndOfChain, 4, CfbConstants.EndOfChain];
        var sink = new RecordingDiagnosticsSink();
        var diagnostics = new DiagnosticsReporter(sink);

        var shortTable = new CfbChainWalker(table, 100, diagnostics, "MiniFAT");
        var shortLimit = new CfbChainWalker(table, 3, diagnostics, "MiniFAT");

        Assert.AreEqual(5L, shortTable.Limit);
        Assert.AreEqual(3L, shortLimit.Limit);
        CollectionAssert.AreEqual(new uint[] { 0, 1, 2 }, shortLimit.ReadChain(0));
        CollectionAssert.AreEqual(new uint[] { 3, 4 }, shortTable.ReadChain(3));
        Assert.ThrowsExactly<CorruptDocumentException>(() => shortLimit.ReadChain(3));
        Assert.AreEqual("MiniFATChain", sink.Only("PS0671").Location?.RecordPath);
    }

    [TestMethod]
    public void Walker_ChainThroughTheLastEntryOfAFullTable_Works()
    {
        uint[] table = new uint[1000];
        for (int index = 0; index < table.Length - 1; index++)
        {
            table[index] = (uint)(index + 1);
        }

        table[^1] = CfbConstants.EndOfChain;
        var walker = new CfbChainWalker(table, table.Length, new DiagnosticsReporter(DiagnosticsSinks.Null), "FAT");

        uint[] chain = walker.ReadChain(0);

        Assert.AreEqual(1000, chain.Length);
        Assert.AreEqual(999u, chain[^1]);
    }

    [TestMethod]
    public void Walker_EmptyTable_FailsEveryNonEmptyChain()
    {
        var walker = new CfbChainWalker(ReadOnlyMemory<uint>.Empty, 0, new DiagnosticsReporter(DiagnosticsSinks.Null), "FAT");

        Assert.IsEmpty(walker.ReadChain(CfbConstants.EndOfChain));
        Assert.ThrowsExactly<CorruptDocumentException>(() => walker.ReadChain(0));
    }

    [TestMethod]
    public void Walker_InvalidArguments_Throw()
    {
        var diagnostics = new DiagnosticsReporter(DiagnosticsSinks.Null);

        Assert.ThrowsExactly<ArgumentNullException>(() => new CfbChainWalker(new uint[1], 1, null!, "FAT"));
        Assert.ThrowsExactly<ArgumentNullException>(() => new CfbChainWalker(new uint[1], 1, diagnostics, null!));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new CfbChainWalker(new uint[1], -1, diagnostics, "FAT"));
    }
}
