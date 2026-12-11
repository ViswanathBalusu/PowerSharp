// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;
using CfbBuilder = PowerSharp.Testing.Builders.CfbBuilder;
using CfbEntrySpec = PowerSharp.Testing.Builders.CfbEntrySpec;

namespace PowerSharp.Packaging.Tests.Cfb;

/// <summary>
/// The compound file writer (T06.04.06): the layout of FR-PKG-361, the header and directory entries of SR-PKG-014 and SR-PKG-015,
/// the metadata of FR-PKG-363, version 3 and 4 and the automatic switch of FR-PKG-360 (PS0676), the range lock sector, the limits,
/// streaming from blobs (FR-PKG-366) and byte-identical output (FR-PKG-365, golden SHA-256). Every file is read back with the
/// PowerSharp reader and with <see cref="RawCfb"/>, a minimal reader in this file written from [MS-CFB] that shares no code with the
/// library and checks the strict layout on the way.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PKG-360")]
[Requirement("FR-PKG-361")]
[Requirement("FR-PKG-363")]
[Requirement("FR-PKG-365")]
[Requirement("FR-PKG-366")]
[Requirement("SR-PKG-014")]
[Requirement("SR-PKG-015")]
public sealed class CfbWriterTests
{
    private const uint FreeSect = 0xFFFFFFFF;
    private const uint EndOfChain = 0xFFFFFFFE;
    private const uint FatSect = 0xFFFFFFFD;
    private const uint DifSect = 0xFFFFFFFC;
    private const uint NoStream = 0xFFFFFFFF;

    // The SHA-256 of the files of BuildSample, version 3 and version 4. A change of these values is a change of the format's bytes
    // and must be deliberate (FR-PKG-365).
    private const string GoldenV3 = "49982F74CA3E6923810578B1FD84F57E54F2B020807353FA8359A17985C997CC";
    private const string GoldenV4 = "26E9EFE5A94E9F7F55FC1DF3BDF32872F625928D14B2CD462A89143822A36C9F";

    private static byte[] Pattern(int length, int seed = 1)
    {
        byte[] bytes = new byte[length];
        for (int i = 0; i < bytes.Length; i++)
        {
            bytes[i] = (byte)(((i * 7) + (i / 251) + seed) % 251);
        }

        return bytes;
    }

    private static OperationScope NewScope(RecordingDiagnosticsSink sink, ResourceLimits? limits = null, CancellationToken cancellation = default)
    {
        return new OperationScope(limits ?? ResourceLimits.Server, new DiagnosticsReporter(sink), cancellation: cancellation);
    }

    private static byte[] Save(CompoundFile file, CfbWriteOptions? options = null, RecordingDiagnosticsSink? sink = null, ResourceLimits? limits = null)
    {
        sink ??= new RecordingDiagnosticsSink();
        using OperationScope scope = NewScope(sink, limits);
        using var output = new MemoryStream();
        file.Save(output, options ?? new CfbWriteOptions(), scope);
        return output.ToArray();
    }

    private static (CompoundFile File, RecordingDiagnosticsSink Sink, OperationScope Scope) Reopen(byte[] bytes)
    {
        var sink = new RecordingDiagnosticsSink();
        OperationScope scope = NewScope(sink);
        return (CompoundFile.Open(new MemoryStream(bytes), scope), sink, scope);
    }

    private static byte[] ReadAll(CfbStreamEntry stream)
    {
        using Stream content = stream.OpenRead();
        using var buffer = new MemoryStream();
        content.CopyTo(buffer);
        return buffer.ToArray();
    }

    private static string Sha256(byte[] bytes)
    {
        return Convert.ToHexString(SHA256.HashData(bytes));
    }

    // A tree with every kind of entry: property-set names with control characters, mini and regular streams on both sides of the
    // cutoff, an empty stream, nested storages and metadata on several entries.
    private static CompoundFile BuildSample(CfbVersion version, bool reverse = false)
    {
        var file = CompoundFile.Create(version);
        var actions = new List<Action>
        {
            () => file.Root.AddStream("\u0005SummaryInformation").SetContent(Pattern(200, 2)),
            () => file.Root.AddStream("PowerPoint Document").SetContent(Pattern(6000, 3)),
            () => file.Root.AddStream("Current User").SetContent(Pattern(50, 4)),
            () => file.Root.AddStream("Pictures").SetContent(Pattern(4096, 5)),
            () => file.Root.AddStream("Tail").SetContent(Pattern(4095, 6)),
            () => file.Root.AddStream("Empty"),
            () =>
            {
                CfbStorage pool = file.Root.AddStorage("ObjectPool");
                pool.ModifiedTimeUtc = new DateTime(2024, 5, 6, 7, 8, 9, DateTimeKind.Utc);
                CfbStorage ole = pool.AddStorage("_1234567890");
                ole.ClassId = new Guid("00020820-0000-0000-c000-000000000046");
                ole.StateBits = 0x10;
                ole.CreationTimeUtc = new DateTime(2023, 1, 2, 3, 4, 5, DateTimeKind.Utc);
                ole.AddStream("\u0001Ole").SetContent(Pattern(20, 7));
                ole.AddStream("\u0001CompObj").SetContent(Pattern(100, 8));
                ole.AddStream("Package").SetContent(Pattern(10_000, 9));
            },
        };

        if (reverse)
        {
            actions.Reverse();
        }

        foreach (Action action in actions)
        {
            action();
        }

        file.Root.ClassId = new Guid("64818d10-4f9b-11cf-86ea-00aa00b929e8");
        return file;
    }

    private static void AssertSameTree(CfbStorage expected, CfbStorage actual)
    {
        Assert.AreEqual(expected.Name, actual.Name);
        Assert.AreEqual(expected.ClassId, actual.ClassId);
        Assert.AreEqual(expected.StateBits, actual.StateBits);
        Assert.AreEqual(expected.CreationTimeUtc, actual.CreationTimeUtc);
        Assert.AreEqual(expected.ModifiedTimeUtc, actual.ModifiedTimeUtc);
        CollectionAssert.AreEqual(expected.Entries.Select(e => e.Name).ToArray(), actual.Entries.Select(e => e.Name).ToArray());
        for (int i = 0; i < expected.Entries.Count; i++)
        {
            CfbEntry left = expected.Entries[i];
            CfbEntry right = actual.Entries[i];
            if (left is CfbStorage storage)
            {
                AssertSameTree(storage, (CfbStorage)right);
            }
            else
            {
                Assert.IsInstanceOfType<CfbStreamEntry>(right);
                Assert.AreEqual(left.ClassId, right.ClassId);
                Assert.AreEqual(left.StateBits, right.StateBits);
                CollectionAssert.AreEqual(ReadAll((CfbStreamEntry)left), ReadAll((CfbStreamEntry)right), left.Name);
            }
        }
    }

    // The same tree read independently: every stream by path.
    private static void AssertRawMatches(CfbStorage expected, RawCfb raw, int storageId)
    {
        List<RawCfb.Entry> children = raw.Children(storageId);
        CollectionAssert.AreEqual(expected.Entries.Select(e => e.Name).ToArray(), children.Select(e => e.Name).ToArray());
        for (int i = 0; i < children.Count; i++)
        {
            CfbEntry entry = expected.Entries[i];
            RawCfb.Entry rawEntry = children[i];
            Assert.AreEqual(entry.ClassId, rawEntry.Clsid);
            Assert.AreEqual(entry.StateBits, rawEntry.StateBits);
            if (entry is CfbStorage storage)
            {
                Assert.AreEqual(1, rawEntry.Type);
                Assert.AreEqual(0u, rawEntry.Start);
                Assert.AreEqual(0ul, rawEntry.Size);
                AssertRawMatches(storage, raw, rawEntry.Id);
            }
            else
            {
                Assert.AreEqual(2, rawEntry.Type);
                CollectionAssert.AreEqual(ReadAll((CfbStreamEntry)entry), raw.ReadStream(rawEntry), entry.Name);
            }
        }
    }

    // ------------------------------------------------------------------ header and directory entries

    [TestMethod]
    public void Save_EmptyFile_IsHeaderFatAndDirectorySectorWithStandardFields()
    {
        using var file = CompoundFile.Create();

        byte[] bytes = Save(file);

        Assert.HasCount(3 * 512, bytes);
        var raw = new RawCfb(bytes);
        CollectionAssert.AreEqual(new byte[] { 0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1 }, bytes[..8]);
        Assert.IsTrue(bytes.AsSpan(8, 16).IndexOfAnyExcept((byte)0) < 0, "The header CLSID is zero.");
        Assert.AreEqual(0x003E, raw.U16(24));
        Assert.AreEqual(3, raw.U16(26));
        Assert.AreEqual(0xFFFE, raw.U16(28));
        Assert.AreEqual(9, raw.U16(30));
        Assert.AreEqual(6, raw.U16(32));
        Assert.IsTrue(bytes.AsSpan(34, 6).IndexOfAnyExcept((byte)0) < 0, "The reserved field is zero.");
        Assert.AreEqual(0u, raw.U32(40), "Version 3 stores no directory sector count.");
        Assert.AreEqual(1u, raw.U32(44));
        Assert.AreEqual(1u, raw.U32(48));
        Assert.AreEqual(0u, raw.U32(52));
        Assert.AreEqual(4096u, raw.U32(56));
        Assert.AreEqual(EndOfChain, raw.U32(60));
        Assert.AreEqual(0u, raw.U32(64));
        Assert.AreEqual(EndOfChain, raw.U32(68));
        Assert.AreEqual(0u, raw.U32(72));
        Assert.AreEqual(0u, raw.U32(76));
        for (int i = 1; i < 109; i++)
        {
            Assert.AreEqual(FreeSect, raw.U32(76 + (i * 4)));
        }

        Assert.AreEqual(FatSect, raw.Fat[0]);
        Assert.AreEqual(EndOfChain, raw.Fat[1]);
        Assert.IsTrue(raw.Fat.Skip(2).All(value => value == FreeSect));

        RawCfb.Entry root = raw.Entries[0];
        Assert.AreEqual("Root Entry", root.Name);
        Assert.AreEqual(22, root.NameLength);
        Assert.AreEqual(5, root.Type);
        Assert.AreEqual(1, root.Color);
        Assert.AreEqual(NoStream, root.Left);
        Assert.AreEqual(NoStream, root.Right);
        Assert.AreEqual(NoStream, root.Child);
        Assert.AreEqual(EndOfChain, root.Start);
        Assert.AreEqual(0ul, root.Size);
        Assert.AreEqual(Guid.Empty, root.Clsid);
        Assert.AreEqual(0ul, root.Created);
        Assert.AreEqual(0ul, root.Modified);
    }

    [TestMethod]
    public void Save_UnusedDirectorySlots_AreEmptyEntriesWithNoStreamLinks()
    {
        using var file = CompoundFile.Create();
        file.Root.AddStream("A").SetContent(Pattern(10));

        byte[] bytes = Save(file);

        int directory = 512 * 2;
        for (int slot = 2; slot < 4; slot++)
        {
            ReadOnlySpan<byte> entry = bytes.AsSpan(directory + (slot * 128), 128);
            Assert.AreEqual(NoStream, BinaryPrimitives.ReadUInt32LittleEndian(entry[68..]));
            Assert.AreEqual(NoStream, BinaryPrimitives.ReadUInt32LittleEndian(entry[72..]));
            Assert.AreEqual(NoStream, BinaryPrimitives.ReadUInt32LittleEndian(entry[76..]));
            Assert.IsTrue(entry[..68].IndexOfAnyExcept((byte)0) < 0 && entry[80..].IndexOfAnyExcept((byte)0) < 0, "An empty entry is zero apart from its links.");
        }
    }

    [TestMethod]
    public void Save_EntryNames_AreUtf16WithLengthIncludingNulAndZeroPadding()
    {
        using var file = CompoundFile.Create();
        string longest = new('x', 31);
        file.Root.AddStream("\u0005SummaryInformation").SetContent(Pattern(3));
        file.Root.AddStorage(longest);

        var raw = new RawCfb(Save(file));

        RawCfb.Entry summary = raw.Entries.Single(e => e.Name == "\u0005SummaryInformation");
        Assert.AreEqual((19 + 1) * 2, summary.NameLength);
        Assert.IsTrue(summary.RawName.AsSpan(38).IndexOfAnyExcept((byte)0) < 0, "The name field is zero after the name.");
        RawCfb.Entry storage = raw.Entries.Single(e => e.Name == longest);
        Assert.AreEqual(64, storage.NameLength);
        Assert.AreEqual(0, BinaryPrimitives.ReadUInt16LittleEndian(storage.RawName.AsSpan(62)));
    }

    [TestMethod]
    [Requirement("FR-PKG-363")]
    public void Save_Metadata_IsWrittenAsSetAndZeroOtherwise()
    {
        using var file = CompoundFile.Create();
        var classId = Guid.NewGuid();
        var created = new DateTime(2020, 2, 3, 4, 5, 6, DateTimeKind.Utc);
        var modified = new DateTime(2021, 3, 4, 5, 6, 7, DateTimeKind.Utc);
        file.Root.ClassId = classId;
        CfbStorage set = file.Root.AddStorage("Set");
        set.ClassId = classId;
        set.StateBits = 0xA5A5A5A5;
        set.CreationTimeUtc = created;
        set.ModifiedTimeUtc = modified;
        file.Root.AddStorage("Plain");
        file.Root.AddStream("Stream").SetContent(Pattern(5));

        var raw = new RawCfb(Save(file));

        Assert.AreEqual(classId, raw.Entries[0].Clsid);
        RawCfb.Entry entry = raw.Entries.Single(e => e.Name == "Set");
        Assert.AreEqual(classId, entry.Clsid);
        Assert.AreEqual(0xA5A5A5A5u, entry.StateBits);
        Assert.AreEqual((ulong)created.ToFileTimeUtc(), entry.Created);
        Assert.AreEqual((ulong)modified.ToFileTimeUtc(), entry.Modified);
        foreach (RawCfb.Entry other in raw.Entries.Where(e => e.Name is "Plain" or "Stream"))
        {
            Assert.AreEqual(Guid.Empty, other.Clsid);
            Assert.AreEqual(0u, other.StateBits);
            Assert.AreEqual(0ul, other.Created);
            Assert.AreEqual(0ul, other.Modified);
        }
    }

    // ------------------------------------------------------------------ round trip

    [TestMethod]
    [DataRow(CfbVersion.V3)]
    [DataRow(CfbVersion.V4)]
    public void Save_Sample_ReadsBackWithBothReaders(CfbVersion version)
    {
        using CompoundFile file = BuildSample(version);

        var sink = new RecordingDiagnosticsSink();
        byte[] bytes = Save(file, sink: sink);

        sink.AssertNone();
        (CompoundFile reopened, RecordingDiagnosticsSink readSink, OperationScope scope) = Reopen(bytes);
        using (scope)
        using (reopened)
        {
            Assert.AreEqual(version, reopened.Version);
            AssertSameTree(file.Root, reopened.Root);
            readSink.AssertNone();
        }

        var raw = new RawCfb(bytes);
        Assert.AreEqual(version == CfbVersion.V4 ? 4096 : 512, raw.SectorSize);
        AssertRawMatches(file.Root, raw, 0);
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(63)]
    [DataRow(64)]
    [DataRow(65)]
    [DataRow(4095)]
    [DataRow(4096)]
    [DataRow(4097)]
    [DataRow(512 * 9)]
    public void Save_StreamOfLength_RoundTrips(int length)
    {
        using var file = CompoundFile.Create();
        file.Root.AddStream("S").SetContent(Pattern(length));
        file.Root.AddStream("T").SetContent(Pattern(70, 9));

        byte[] bytes = Save(file);

        var raw = new RawCfb(bytes);
        RawCfb.Entry entry = raw.Entries.Single(e => e.Name == "S");
        Assert.AreEqual((ulong)length, entry.Size);
        if (length == 0)
        {
            Assert.AreEqual(EndOfChain, entry.Start);
        }

        CollectionAssert.AreEqual(Pattern(length), raw.ReadStream(entry));
        (CompoundFile reopened, _, OperationScope scope) = Reopen(bytes);
        using (scope)
        using (reopened)
        {
            CollectionAssert.AreEqual(Pattern(length), ReadAll(reopened.Root.GetStream("S")!));
        }
    }

    [TestMethod]
    [Requirement("FR-PKG-367")]
    public void Save_OpenedFile_KeepsTreeContentAndMetadata()
    {
        var builder = new CfbBuilder();
        builder.Root.Clsid = new Guid("64818d10-4f9b-11cf-86ea-00aa00b929e8").ToByteArray();
        builder.Root.AddStream("PowerPoint Document", Pattern(7000, 2));
        builder.Root.AddStream("Current User", Pattern(40, 3));
        CfbEntrySpec storage = builder.Root.AddStorage("ObjectPool");
        storage.Clsid = Guid.NewGuid().ToByteArray();
        storage.StateBits = 7;
        storage.CreationTime = 0x01D9_0000_1234_5678;
        storage.ModifiedTime = 0x01DA_0000_8765_4321;
        storage.AddStorage("_1").AddStream("\u0001Ole", Pattern(20, 4));
        (CompoundFile opened, _, OperationScope scope) = Reopen(builder.Build());
        using (scope)
        using (opened)
        {
            byte[] bytes = Save(opened);

            (CompoundFile again, RecordingDiagnosticsSink sink, OperationScope againScope) = Reopen(bytes);
            using (againScope)
            using (again)
            {
                AssertSameTree(opened.Root, again.Root);
                CfbStorage pool = again.Root.GetStorage("ObjectPool")!;
                RawCfb.Entry raw = new RawCfb(bytes).Entries.Single(e => e.Name == "ObjectPool");
                Assert.AreEqual(0x01D9_0000_1234_5678ul, raw.Created);
                Assert.AreEqual(0x01DA_0000_8765_4321ul, raw.Modified);
                Assert.AreEqual(7u, pool.StateBits);
                sink.AssertNone();
            }

            CollectionAssert.AreEqual(bytes, Save(opened), "Saving twice gives the same bytes.");
        }
    }

    [TestMethod]
    public void Save_OpenedVersion4File_KeepsVersion4UnlessOptionsSayOtherwise()
    {
        var builder = new CfbBuilder(PowerSharp.Testing.Builders.CfbVersion.V4);
        builder.Root.AddStream("A", Pattern(5000));
        (CompoundFile opened, _, OperationScope scope) = Reopen(builder.Build());
        using (scope)
        using (opened)
        {
            Assert.AreEqual(4096, new RawCfb(Save(opened)).SectorSize);
            Assert.AreEqual(512, new RawCfb(Save(opened, new CfbWriteOptions(CfbVersion.V3))).SectorSize);
        }

        using var created = CompoundFile.Create(CfbVersion.V4);
        Assert.AreEqual(4096, new RawCfb(Save(created)).SectorSize);
        Assert.AreEqual(512, new RawCfb(Save(CompoundFile.Create())).SectorSize);
        Assert.AreEqual(4096, new RawCfb(Save(CompoundFile.Create(), new CfbWriteOptions(CfbVersion.V4))).SectorSize);
    }

    [TestMethod]
    public void Save_Version4_HeaderIsPaddedAndCountsDirectorySectors()
    {
        using var file = CompoundFile.Create(CfbVersion.V4);
        for (int i = 0; i < 40; i++)
        {
            file.Root.AddStream("S" + i.ToString(System.Globalization.CultureInfo.InvariantCulture)).SetContent(Pattern(10, i));
        }

        byte[] bytes = Save(file);

        var raw = new RawCfb(bytes);
        Assert.AreEqual(4, raw.U16(26));
        Assert.AreEqual(12, raw.U16(30));
        Assert.AreEqual(2u, raw.U32(40), "41 entries fill two directory sectors of 32 entries.");
        Assert.IsTrue(bytes.AsSpan(512, 4096 - 512).IndexOfAnyExcept((byte)0) < 0, "The rest of the header sector is zero.");
        Assert.AreEqual(0L, bytes.Length % 4096);
    }

    // ------------------------------------------------------------------ layout

    [TestMethod]
    [DataRow(CfbVersion.V3)]
    [DataRow(CfbVersion.V4)]
    public void Save_Layout_IsFatDirectoryMiniFatMiniStreamThenStreamsInDirectoryOrder(CfbVersion version)
    {
        using CompoundFile file = BuildSample(version);

        var raw = new RawCfb(Save(file));

        // RawCfb checked that every chain is a run of consecutive sectors and that no sector inside the file is free.
        uint fatCount = raw.U32(44);
        uint directory = raw.U32(48);
        uint miniFat = raw.U32(60);
        uint miniFatCount = raw.U32(64);
        Assert.AreEqual(EndOfChain, raw.U32(68));
        for (uint i = 0; i < fatCount; i++)
        {
            Assert.AreEqual(i, raw.U32(76 + (int)(i * 4)), "The FAT sectors come first.");
            Assert.AreEqual(FatSect, raw.Fat[(int)i]);
        }

        Assert.AreEqual(fatCount, directory);
        int directorySectors = raw.ChainOf(directory).Count;
        Assert.AreEqual(directory + (uint)directorySectors, miniFat);
        RawCfb.Entry root = raw.Entries[0];
        Assert.AreEqual(miniFat + miniFatCount, root.Start, "The mini stream follows the mini FAT.");
        uint next = root.Start + (uint)raw.ChainOf(root.Start).Count;
        foreach (RawCfb.Entry stream in raw.Entries.Where(e => e.Type == 2 && e.Size >= 4096))
        {
            Assert.AreEqual(next, stream.Start, stream.Name);
            next += (uint)raw.ChainOf(stream.Start).Count;
        }

        Assert.AreEqual((long)(next + 1) * raw.SectorSize, raw.Length, "Nothing follows the last stream.");

        // The mini streams follow each other in directory order, from mini sector 0.
        uint mini = 0;
        foreach (RawCfb.Entry stream in raw.Entries.Where(e => e.Type == 2 && e.Size is > 0 and < 4096))
        {
            Assert.AreEqual(mini, stream.Start, stream.Name);
            mini += (uint)((stream.Size + 63) / 64);
        }

        Assert.AreEqual(mini * 64ul, root.Size);
    }

    [TestMethod]
    public void Save_DirectoryOrder_IsBreadthFirstInNameOrderWithRedBlackSiblingTrees()
    {
        using var file = CompoundFile.Create();
        string[] names = ["delta", "A", "bb", "Charlie", "e", "ff", "G", "hhhh", "ii"];
        foreach (string name in names)
        {
            file.Root.AddStorage(name).AddStream("x").SetContent(Pattern(3));
        }

        var raw = new RawCfb(Save(file));

        string[] expected = [.. names.Order(Comparer<string>.Create(static (a, b) => CfbNameComparer.CompareNames(a, b)))];
        CollectionAssert.AreEqual(expected, raw.Entries.Skip(1).Take(names.Length).Select(e => e.Name).ToArray());
        CollectionAssert.AreEqual(expected, raw.Children(0).Select(e => e.Name).ToArray(), "An in-order walk of the sibling tree gives the name order.");
        CfbSiblingTree tree = CfbTreeBuilder.Build(names.Length);
        Assert.AreEqual((uint)(1 + tree.Root), raw.Entries[0].Child);
        for (int position = 0; position < names.Length; position++)
        {
            RawCfb.Entry entry = raw.Entries[1 + position];
            Assert.AreEqual((byte)tree.GetColor(position), entry.Color);
            Assert.AreEqual(tree.GetLeft(position) < 0 ? NoStream : (uint)(1 + tree.GetLeft(position)), entry.Left);
            Assert.AreEqual(tree.GetRight(position) < 0 ? NoStream : (uint)(1 + tree.GetRight(position)), entry.Right);
            Assert.AreEqual((uint)(1 + names.Length + position), entry.Child, "The children of the storages follow in the same order.");
        }
    }

    [TestMethod]
    public void Save_MoreThan109FatSectors_WritesDifatSectors()
    {
        // 8 MiB in 512-byte sectors needs more than 109 FAT sectors of 128 entries.
        using var file = CompoundFile.Create();
        file.Root.AddStream("Big").SetContent(new PatternSource(8L << 20, 3));
        file.Root.AddStream("Small").SetContent(Pattern(100));

        byte[] bytes = Save(file);

        var raw = new RawCfb(bytes);
        uint fatCount = raw.U32(44);
        Assert.IsGreaterThan(109u, fatCount);
        Assert.AreEqual(1u, raw.U32(72));
        Assert.AreEqual(fatCount, raw.U32(68), "The DIFAT sector follows the FAT.");
        Assert.AreEqual(DifSect, raw.Fat[(int)fatCount]);
        Assert.AreEqual(fatCount + 1, raw.U32(48));
        byte[] expected = PatternSource.Expected(8L << 20, 3);
        CollectionAssert.AreEqual(expected, raw.ReadStream(raw.Entries.Single(e => e.Name == "Big")));
        (CompoundFile reopened, RecordingDiagnosticsSink sink, OperationScope scope) = Reopen(bytes);
        using (scope)
        using (reopened)
        {
            CollectionAssert.AreEqual(expected, ReadAll(reopened.Root.GetStream("Big")!));
            sink.AssertNone();
        }
    }

    [TestMethod]
    public void Save_ManyEntriesAndMiniStreams_SpanSeveralDirectoryAndMiniFatSectors()
    {
        using var file = CompoundFile.Create();
        for (int i = 0; i < 300; i++)
        {
            file.Root.AddStream("Stream" + i.ToString("D3", System.Globalization.CultureInfo.InvariantCulture)).SetContent(Pattern(i * 13 % 4000, i));
        }

        byte[] bytes = Save(file);

        var raw = new RawCfb(bytes);
        Assert.IsGreaterThan(1u, raw.U32(64), "More than one mini FAT sector.");
        Assert.AreEqual(76, raw.ChainOf(raw.U32(48)).Count, "301 entries fill 76 directory sectors.");
        AssertRawMatches(file.Root, raw, 0);
        (CompoundFile reopened, RecordingDiagnosticsSink sink, OperationScope scope) = Reopen(bytes);
        using (scope)
        using (reopened)
        {
            AssertSameTree(file.Root, reopened.Root);
            sink.AssertNone();
        }
    }

    // ------------------------------------------------------------------ determinism

    [TestMethod]
    public void Save_SameTree_GivesIdenticalBytesWhateverTheOrderOfConstruction()
    {
        using CompoundFile first = BuildSample(CfbVersion.V3);
        using CompoundFile second = BuildSample(CfbVersion.V3, reverse: true);

        byte[] a = Save(first);
        byte[] b = Save(second);

        CollectionAssert.AreEqual(a, b);
        CollectionAssert.AreEqual(a, Save(first));
    }

    [TestMethod]
    public void Save_Sample_MatchesGoldenSha256()
    {
        using CompoundFile v3 = BuildSample(CfbVersion.V3);
        using CompoundFile v4 = BuildSample(CfbVersion.V4);

        Assert.AreEqual(GoldenV3, Sha256(Save(v3)));
        Assert.AreEqual(GoldenV4, Sha256(Save(v4)));
    }

    // ------------------------------------------------------------------ version switch and range lock

    [TestMethod]
    public void Write_Version3TooLarge_SwitchesToVersion4WithPS0676()
    {
        using var file = CompoundFile.Create();
        file.Root.AddStream("A").SetContent(Pattern(4096));
        var sink = new RecordingDiagnosticsSink();
        using OperationScope scope = NewScope(sink);
        using var output = new MemoryStream();

        CfbWriter.Write(file, output, new CfbWriteOptions(), scope, version3SectorLimit: 4);

        sink.AssertCodes("PS0676");
        var raw = new RawCfb(output.ToArray());
        Assert.AreEqual(4096, raw.SectorSize);
        CollectionAssert.AreEqual(Pattern(4096), raw.ReadStream(raw.Entries[1]));
    }

    [TestMethod]
    public void Write_Version3ThatFits_ReportsNothing()
    {
        using var file = CompoundFile.Create();
        file.Root.AddStream("A").SetContent(Pattern(4096));
        var sink = new RecordingDiagnosticsSink();
        using OperationScope scope = NewScope(sink);
        using var output = new MemoryStream();

        CfbWriter.Write(file, output, new CfbWriteOptions(), scope, version3SectorLimit: 10);

        sink.AssertNone();
        Assert.AreEqual(512, new RawCfb(output.ToArray()).SectorSize);
    }

    [TestMethod]
    public void Write_FileThatReachesTheRangeLockSector_SkipsItAndMarksItEndOfChain()
    {
        using var file = CompoundFile.Create(CfbVersion.V4);
        file.Root.AddStream("A").SetContent(Pattern(4096 * 5, 2));
        file.Root.AddStream("B").SetContent(Pattern(4096 * 2, 3));
        var sink = new RecordingDiagnosticsSink();
        using OperationScope scope = NewScope(sink);
        using var output = new MemoryStream();

        // Sectors: FAT 0, directory 1, A 2..6 with the range lock sector at 3, so A takes 2 and 4..7, then B 8 and 9.
        CfbWriter.Write(file, output, new CfbWriteOptions(), scope, version4RangeLockSector: 3);

        byte[] bytes = output.ToArray();
        var raw = new RawCfb(bytes, rangeLockSector: 3);
        Assert.AreEqual(11L * 4096, bytes.Length);
        Assert.AreEqual(EndOfChain, raw.Fat[3]);
        Assert.IsTrue(bytes.AsSpan(4 * 4096, 4096).IndexOfAnyExcept((byte)0) < 0, "The range lock sector is zero.");
        RawCfb.Entry a = raw.Entries.Single(e => e.Name == "A");
        CollectionAssert.AreEqual(new uint[] { 2, 4, 5, 6, 7 }, raw.ChainOf(a.Start).ToArray());
        CollectionAssert.AreEqual(Pattern(4096 * 5, 2), raw.ReadStream(a));
        CollectionAssert.AreEqual(Pattern(4096 * 2, 3), raw.ReadStream(raw.Entries.Single(e => e.Name == "B")));
        (CompoundFile reopened, RecordingDiagnosticsSink readSink, OperationScope readScope) = Reopen(bytes);
        using (readScope)
        using (reopened)
        {
            AssertSameTree(file.Root, reopened.Root);
            readSink.AssertNone();
        }
    }

    [TestMethod]
    public void Layout_ThreeGigabytes_DoesNotFitVersion3AndHasTheRangeLockSectorInVersion4()
    {
        long[] lengths = [3L << 30, 100];

        var v3 = CfbSectorLayout.Compute(CfbVersion.V3, 3, lengths);
        var v4 = CfbSectorLayout.Compute(CfbVersion.V4, 3, lengths);

        Assert.IsGreaterThan(CfbSectorLayout.Version3SectorLimit, v3.PhysicalSectorCount);
        Assert.AreEqual(0x7FFFEL, v4.RangeLockSector);
        Assert.AreEqual(v4.LogicalSectorCount + 1, v4.PhysicalSectorCount);
        Assert.AreEqual(0x7FFFDL, v4.ToPhysical(0x7FFFD));
        Assert.AreEqual(0x7FFFFL, v4.ToPhysical(0x7FFFE));
        Assert.AreEqual(0x7FFFFF00L / 4096, v4.RangeLockSector + 1, "The range lock sector covers file offset 0x7FFFFF00.");
        Assert.AreEqual(-1L, CfbSectorLayout.Compute(CfbVersion.V4, 3, [1L << 30]).RangeLockSector);
    }

    [TestMethod]
    [DataRow(CfbVersion.V3, 0L)]
    [DataRow(CfbVersion.V3, 4096L)]
    [DataRow(CfbVersion.V3, 7_000_000L)]
    [DataRow(CfbVersion.V3, 2_000_000_000L)]
    [DataRow(CfbVersion.V4, 100_000_000L)]
    [DataRow(CfbVersion.V4, 600_000_000_000L)]
    public void Layout_FatAndDifat_AreTheSmallestThatDescribeEverySector(CfbVersion version, long length)
    {
        var layout = CfbSectorLayout.Compute(version, 5, [length, 10, 4000]);

        long perSector = layout.EntriesPerSector;
        Assert.IsGreaterThanOrEqualTo(layout.PhysicalSectorCount, layout.FatSectorCount * perSector);
        Assert.IsLessThan(layout.PhysicalSectorCount, (layout.FatSectorCount - 1) * perSector);
        long beyondHeader = Math.Max(0, layout.FatSectorCount - 109);
        Assert.AreEqual((beyondHeader + perSector - 2) / (perSector - 1), layout.DifatSectorCount);
        Assert.AreEqual(
            layout.LogicalSectorCount,
            layout.StreamsStart + CfbSectorLayout.Units(length >= 4096 ? length : 0, layout.SectorSize));
    }

    // ------------------------------------------------------------------ streaming and content

    [TestMethod]
    public void Save_BlobContent_IsCopiedInBoundedReads()
    {
        using var file = CompoundFile.Create();
        var source = new PatternSource(3L << 20, 5);
        file.Root.AddStream("Large").SetContent(source);
        using var store = new BlobStore();
        BlobId id = store.Add(Pattern(9000, 6));
        file.Root.AddStream("Stored").SetContent(id, store);

        var raw = new RawCfb(Save(file));

        Assert.IsLessThanOrEqualTo(64 * 1024, source.LargestRead);
        Assert.AreEqual(1, source.Opened);
        CollectionAssert.AreEqual(PatternSource.Expected(3L << 20, 5), raw.ReadStream(raw.Entries.Single(e => e.Name == "Large")));
        CollectionAssert.AreEqual(Pattern(9000, 6), raw.ReadStream(raw.Entries.Single(e => e.Name == "Stored")));
    }

    [TestMethod]
    public void Save_NonSeekableOutput_IsWrittenInOnePass()
    {
        using CompoundFile file = BuildSample(CfbVersion.V3);
        using var inner = new MemoryStream();
        using var output = new WriteOnlyStream(inner);
        using OperationScope scope = NewScope(new RecordingDiagnosticsSink());

        file.Save(output, new CfbWriteOptions(), scope);

        CollectionAssert.AreEqual(Save(file), inner.ToArray());
    }

    [TestMethod]
    [DataRow(100L, 50L)]
    [DataRow(5000L, 4000L)]
    [DataRow(100L, 150L)]
    [DataRow(5000L, 6000L)]
    public void Save_SourceWhoseLengthChanged_FailsWithPS0553(long declared, long actual)
    {
        using var file = CompoundFile.Create();
        file.Root.AddStream("S").SetContent(new PatternSource(declared, 1, actual));
        var sink = new RecordingDiagnosticsSink();
        using OperationScope scope = NewScope(sink);

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(() => file.Save(new MemoryStream(), new CfbWriteOptions(), scope));

        Assert.AreEqual("PS0553", exception.Code.Value);
        Assert.IsNotEmpty(sink.With("PS0553"));
    }

    // ------------------------------------------------------------------ limits and validation

    [TestMethod]
    [Requirement("FR-PKG-521")]
    public void Save_MoreEntriesThanTheLimit_FailsBeforeWriting()
    {
        using var file = CompoundFile.Create();
        file.Root.AddStream("A");
        file.Root.AddStorage("B").AddStream("C");
        var sink = new RecordingDiagnosticsSink();
        using var output = new MemoryStream();
        using OperationScope scope = NewScope(sink, ResourceLimits.Server with { MaxCfbDirectoryEntries = 3 });

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => file.Save(output, new CfbWriteOptions(), scope));

        Assert.AreEqual("PS0511", exception.Code.Value);
        Assert.AreEqual(0L, output.Length);
        sink.AssertCodes("PS0511");
        Assert.HasCount(3 * 512, Save(file, limits: ResourceLimits.Server with { MaxCfbDirectoryEntries = 4 }));
    }

    [TestMethod]
    [Requirement("FR-PKG-525")]
    public void Save_StreamOverTheLimit_FailsBeforeWriting()
    {
        using var file = CompoundFile.Create();
        file.Root.AddStream("A").SetContent(new PatternSource(5001, 1));
        using var output = new MemoryStream();
        using OperationScope scope = NewScope(new RecordingDiagnosticsSink(), ResourceLimits.Server with { MaxCfbStreamBytes = 5000 });

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => file.Save(output, new CfbWriteOptions(), scope));

        Assert.AreEqual("PS0511", exception.Code.Value);
        Assert.AreEqual(0L, output.Length);
    }

    [TestMethod]
    [Requirement("FR-PKG-525")]
    public void Save_MiniStreamOverTheLimit_FailsBeforeWriting()
    {
        // Each stream is within the limit, but the mini stream that holds them (the root's stream) is not, and could not be read.
        using var file = CompoundFile.Create();
        file.Root.AddStream("A").SetContent(Pattern(3000));
        file.Root.AddStream("B").SetContent(Pattern(3000));
        using var output = new MemoryStream();
        using OperationScope scope = NewScope(new RecordingDiagnosticsSink(), ResourceLimits.Server with { MaxCfbStreamBytes = 4000 });

        _ = Assert.ThrowsExactly<ResourceLimitExceededException>(() => file.Save(output, new CfbWriteOptions(), scope));

        Assert.AreEqual(0L, output.Length);
    }

    [TestMethod]
    [Requirement("FR-PKG-364")]
    [DataRow("a:b")]
    [DataRow("a/b")]
    [DataRow("a!b")]
    [DataRow("a\\b")]
    public void Save_OpenedEntryWithNameTheFormatForbids_Throws(string name)
    {
        var builder = new CfbBuilder();
        builder.Root.AddStream(name, Pattern(4));
        (CompoundFile opened, _, OperationScope scope) = Reopen(builder.Build());
        using (scope)
        using (opened)
        using (var output = new MemoryStream())
        {
            _ = Assert.ThrowsExactly<InvalidOperationException>(() => opened.Save(output, new CfbWriteOptions(), scope));
            Assert.AreEqual(0L, output.Length);
        }
    }

    [TestMethod]
    public void Save_Arguments_AreChecked()
    {
        var builder = new CfbBuilder();
        builder.Root.AddStream("S", Pattern(3));
        var source = new MemoryStream(builder.Build());
        using OperationScope scope = NewScope(new RecordingDiagnosticsSink());
        using var opened = CompoundFile.Open(source, scope);
        using var output = new MemoryStream();
        using var readOnly = new MemoryStream(new byte[10], writable: false);

        _ = Assert.ThrowsExactly<ArgumentNullException>(() => opened.Save(null!, new CfbWriteOptions(), scope));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => opened.Save(output, null!, scope));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => opened.Save(output, new CfbWriteOptions(), null!));
        _ = Assert.ThrowsExactly<ArgumentException>(() => opened.Save(readOnly, new CfbWriteOptions(), scope));
        _ = Assert.ThrowsExactly<ArgumentException>(() => opened.Save(source, new CfbWriteOptions(), scope));
        _ = Assert.ThrowsExactly<ArgumentException>(() => opened.Save(output, new CfbWriteOptions((CfbVersion)5), scope));
        Assert.AreEqual(0L, output.Length);
        opened.Dispose();
        _ = Assert.ThrowsExactly<ObjectDisposedException>(() => opened.Save(output, new CfbWriteOptions(), scope));
    }

    [TestMethod]
    public void Save_Cancelled_Throws()
    {
        using CompoundFile file = BuildSample(CfbVersion.V3);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        using OperationScope scope = NewScope(new RecordingDiagnosticsSink(), cancellation: cancellation.Token);

        _ = Assert.Throws<OperationCanceledException>(() => file.Save(new MemoryStream(), new CfbWriteOptions(), scope));
    }

    [TestMethod]
    public void Options_AreAValueRecord()
    {
        Assert.IsNull(new CfbWriteOptions().Version);
        Assert.AreEqual(new CfbWriteOptions(CfbVersion.V4), new CfbWriteOptions() with { Version = CfbVersion.V4 });
    }

    // ------------------------------------------------------------------ helpers

    /// <summary>A blob source of a pattern produced on the fly; it can lie about its length and records its reads.</summary>
    private sealed class PatternSource : IBlobSource
    {
        private readonly int _seed;
        private readonly long _actual;

        public PatternSource(long length, int seed, long? actual = null)
        {
            Length = length;
            _seed = seed;
            _actual = actual ?? length;
        }

        public long Length { get; }

        public int LargestRead { get; private set; }

        public int Opened { get; private set; }

        public static byte Value(long position, int seed)
        {
            return (byte)(((position * 31) + (position >> 9) + seed) % 253);
        }

        public static byte[] Expected(long length, int seed)
        {
            byte[] bytes = new byte[length];
            for (long i = 0; i < length; i++)
            {
                bytes[i] = Value(i, seed);
            }

            return bytes;
        }

        public Stream OpenRead()
        {
            Opened++;
            return new Reader(this);
        }

        public bool TryGetMemory(out ReadOnlyMemory<byte> memory)
        {
            memory = default;
            return false;
        }

        private sealed class Reader(PatternSource owner) : Stream
        {
            private long _position;

            public override bool CanRead => true;

            public override bool CanSeek => false;

            public override bool CanWrite => false;

            public override long Length => throw new NotSupportedException();

            public override long Position
            {
                get => _position;
                set => throw new NotSupportedException();
            }

            public override int Read(byte[] buffer, int offset, int count)
            {
                owner.LargestRead = Math.Max(owner.LargestRead, count);
                int n = (int)Math.Min(count, owner._actual - _position);
                for (int i = 0; i < n; i++)
                {
                    buffer[offset + i] = Value(_position + i, owner._seed);
                }

                _position += n;
                return n;
            }

            public override void Flush()
            {
            }

            public override long Seek(long offset, SeekOrigin origin)
            {
                throw new NotSupportedException();
            }

            public override void SetLength(long value)
            {
                throw new NotSupportedException();
            }

            public override void Write(byte[] buffer, int offset, int count)
            {
                throw new NotSupportedException();
            }
        }
    }

    /// <summary>A stream that can only be written, forward.</summary>
    private sealed class WriteOnlyStream(Stream inner) : Stream
    {
        public override bool CanRead => false;

        public override bool CanSeek => false;

        public override bool CanWrite => true;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
            inner.Write(buffer, offset, count);
        }

        public override void Write(ReadOnlySpan<byte> buffer)
        {
            inner.Write(buffer);
        }

        public override void Flush()
        {
            inner.Flush();
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            throw new NotSupportedException();
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            throw new NotSupportedException();
        }

        public override void SetLength(long value)
        {
            throw new NotSupportedException();
        }
    }

    /// <summary>
    /// A minimal compound file reader written from [MS-CFB] for these tests; it shares no code with the library. It also checks the
    /// strict layout of the writer: every chain is a run of consecutive sectors (apart from a range lock sector), and no sector inside
    /// the file is free.
    /// </summary>
    private sealed class RawCfb
    {
        private readonly byte[] _bytes;
        private readonly byte[] _miniStream;

        public RawCfb(byte[] bytes, long rangeLockSector = -1)
        {
            _bytes = bytes;
            SectorSize = 1 << U16(30);
            Assert.AreEqual(0, bytes.Length % SectorSize, "The file is whole sectors.");
            int perSector = SectorSize / 4;
            uint fatCount = U32(44);
            var fatSectors = new List<uint>();
            for (int i = 0; i < Math.Min(109, fatCount); i++)
            {
                fatSectors.Add(U32(76 + (i * 4)));
            }

            uint difat = U32(68);
            for (uint d = 0; d < U32(72); d++)
            {
                for (int i = 0; i < perSector - 1 && fatSectors.Count < fatCount; i++)
                {
                    fatSectors.Add(SectorU32(difat, i));
                }

                difat = SectorU32(difat, perSector - 1);
            }

            Assert.AreEqual(EndOfChain, difat);
            var fat = new List<uint>();
            foreach (uint sector in fatSectors)
            {
                for (int i = 0; i < perSector; i++)
                {
                    fat.Add(SectorU32(sector, i));
                }
            }

            Fat = fat;
            long sectors = (bytes.Length / SectorSize) - 1;
            for (int s = 0; s < sectors; s++)
            {
                Assert.AreNotEqual(FreeSect, fat[s], "Sector " + s + " inside the file is free.");
                if (fat[s] < 0xFFFFFFFA && fat[s] != s + 1)
                {
                    Assert.AreEqual(rangeLockSector, s + 1L, "Chains run through consecutive sectors.");
                    Assert.AreEqual((uint)(s + 2), fat[s]);
                }
            }

            for (long s = sectors; s < fat.Count; s++)
            {
                Assert.AreEqual(FreeSect, fat[(int)s], "FAT entries past the end of the file are free.");
            }

            byte[] directory = ReadChain(U32(48), long.MaxValue);
            for (int offset = 0; offset < directory.Length; offset += 128)
            {
                Entries.Add(new Entry(Entries.Count, directory.AsSpan(offset, 128)));
            }

            Entries.RemoveAll(e => e.Type == 0);
            Entry root = Entries[0];
            _miniStream = root.Size == 0 ? [] : ReadChain(root.Start, (long)root.Size);
            uint miniFat = U32(60);
            byte[] miniFatBytes = miniFat == EndOfChain ? [] : ReadChain(miniFat, long.MaxValue);
            Assert.AreEqual((long)U32(64) * SectorSize, miniFatBytes.Length);
            for (int i = 0; i < miniFatBytes.Length; i += 4)
            {
                MiniFat.Add(BinaryPrimitives.ReadUInt32LittleEndian(miniFatBytes.AsSpan(i)));
            }
        }

        public int SectorSize { get; }

        public long Length => _bytes.Length;

        public List<uint> Fat { get; }

        public List<uint> MiniFat { get; } = [];

        public List<Entry> Entries { get; } = [];

        public ushort U16(int offset)
        {
            return BinaryPrimitives.ReadUInt16LittleEndian(_bytes.AsSpan(offset));
        }

        public uint U32(int offset)
        {
            return BinaryPrimitives.ReadUInt32LittleEndian(_bytes.AsSpan(offset));
        }

        public List<uint> ChainOf(uint start)
        {
            var chain = new List<uint>();
            for (uint sector = start; sector != EndOfChain; sector = Fat[(int)sector])
            {
                Assert.IsLessThan((long)Fat.Count, (long)sector);
                chain.Add(sector);
                Assert.IsLessThan(Fat.Count + 1, chain.Count, "The chain loops.");
            }

            return chain;
        }

        public byte[] ReadStream(Entry entry)
        {
            if (entry.Size == 0)
            {
                return [];
            }

            if (entry.Size >= 4096)
            {
                return ReadChain(entry.Start, (long)entry.Size);
            }

            using var result = new MemoryStream();
            uint mini = entry.Start;
            uint previous = mini;
            while (result.Length < (long)entry.Size)
            {
                Assert.AreNotEqual(EndOfChain, mini, "The mini chain is too short.");
                Assert.IsTrue(mini == previous || mini == previous + 1, "Mini chains are consecutive.");
                int take = (int)Math.Min(64, (long)entry.Size - result.Length);
                result.Write(_miniStream, (int)(mini * 64), take);
                previous = mini;
                mini = MiniFat[(int)mini];
            }

            Assert.AreEqual(EndOfChain, mini, "The mini chain ends with the stream.");
            return result.ToArray();
        }

        // The entries below a storage, by an in-order walk of its sibling tree, which must give strictly ascending names.
        public List<Entry> Children(int storageId)
        {
            var result = new List<Entry>();
            Walk(Entries[storageId].Child, result);
            for (int i = 1; i < result.Count; i++)
            {
                Assert.IsLessThan(0, CompareNames(result[i - 1].Name, result[i].Name), "Siblings are in CFB name order.");
            }

            return result;
        }

        // [MS-CFB] section 2.6.4: shorter names first, then by code unit after uppercasing. The test names are ASCII apart from
        // control characters, so invariant uppercasing of ASCII letters is enough here.
        private static int CompareNames(string a, string b)
        {
            if (a.Length != b.Length)
            {
                return a.Length.CompareTo(b.Length);
            }

            for (int i = 0; i < a.Length; i++)
            {
                int x = a[i] is >= 'a' and <= 'z' ? a[i] - 32 : a[i];
                int y = b[i] is >= 'a' and <= 'z' ? b[i] - 32 : b[i];
                if (x != y)
                {
                    return x.CompareTo(y);
                }
            }

            return 0;
        }

        private void Walk(uint id, List<Entry> result)
        {
            if (id == NoStream)
            {
                return;
            }

            Entry entry = Entries[(int)id];
            Walk(entry.Left, result);
            result.Add(entry);
            Walk(entry.Right, result);
        }

        private uint SectorU32(uint sector, int index)
        {
            return U32((int)((sector + 1L) * SectorSize) + (index * 4));
        }

        private byte[] ReadChain(uint start, long size)
        {
            using var result = new MemoryStream();
            foreach (uint sector in ChainOf(start))
            {
                result.Write(_bytes, (int)((sector + 1L) * SectorSize), SectorSize);
            }

            if (size != long.MaxValue)
            {
                Assert.AreEqual((size + SectorSize - 1) / SectorSize * SectorSize, result.Length, "The chain has as many sectors as the size needs.");
                result.SetLength(size);
            }

            return result.ToArray();
        }

        public sealed class Entry
        {
            public Entry(int id, ReadOnlySpan<byte> bytes)
            {
                Id = id;
                RawName = bytes[..64].ToArray();
                NameLength = BinaryPrimitives.ReadUInt16LittleEndian(bytes[64..]);
                Name = NameLength == 0 ? string.Empty : Encoding.Unicode.GetString(bytes[..(NameLength - 2)]);
                Type = bytes[66];
                Color = bytes[67];
                Left = BinaryPrimitives.ReadUInt32LittleEndian(bytes[68..]);
                Right = BinaryPrimitives.ReadUInt32LittleEndian(bytes[72..]);
                Child = BinaryPrimitives.ReadUInt32LittleEndian(bytes[76..]);
                Clsid = new Guid(bytes.Slice(80, 16));
                StateBits = BinaryPrimitives.ReadUInt32LittleEndian(bytes[96..]);
                Created = BinaryPrimitives.ReadUInt64LittleEndian(bytes[100..]);
                Modified = BinaryPrimitives.ReadUInt64LittleEndian(bytes[108..]);
                Start = BinaryPrimitives.ReadUInt32LittleEndian(bytes[116..]);
                Size = BinaryPrimitives.ReadUInt64LittleEndian(bytes[120..]);
            }

            public int Id { get; }

            public byte[] RawName { get; }

            public ushort NameLength { get; }

            public string Name { get; }

            public byte Type { get; }

            public byte Color { get; }

            public uint Left { get; }

            public uint Right { get; }

            public uint Child { get; }

            public Guid Clsid { get; }

            public uint StateBits { get; }

            public ulong Created { get; }

            public ulong Modified { get; }

            public uint Start { get; }

            public ulong Size { get; }
        }
    }
}
