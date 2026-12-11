// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;
using PowerSharp.Testing.Diagnostics;
using BuilderVersion = PowerSharp.Testing.Builders.CfbVersion;

namespace PowerSharp.Packaging.Tests.Cfb;

/// <summary>
/// The directory of a compound file: entry fields, the tree traversal, cycles, unreachable entries, duplicate names, the entry limit
/// and the name order (T06.04.03, FR-PKG-333 to FR-PKG-336, FR-PKG-341, FR-PKG-521).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PKG-333")]
[Requirement("FR-PKG-334")]
[Requirement("FR-PKG-335")]
[Requirement("FR-PKG-336")]
[Requirement("FR-PKG-341")]
public sealed class CfbDirectoryTests
{
    private const uint NoStream = CfbBuilder.NoStream;

    private static CfbDirectoryEntry Read(CfbBuilder builder, RecordingDiagnosticsSink? sink = null, ResourceLimits? limits = null)
    {
        return Read(builder.Build(), sink ?? new RecordingDiagnosticsSink(), limits);
    }

    private static CfbDirectoryEntry Read(byte[] bytes, RecordingDiagnosticsSink sink, ResourceLimits? limits = null)
    {
        var diagnostics = new DiagnosticsReporter(sink);
        using var scope = new OperationScope(limits ?? ResourceLimits.Server, diagnostics);
        var reader = CfbSectorReader.Open(new MemoryStream(bytes), diagnostics);
        var fat = CfbFat.Read(reader, diagnostics);
        return CfbDirectoryReader.Read(reader, fat, scope);
    }

    private static (T Exception, RecordingDiagnosticsSink Sink) ReadFailure<T>(CfbBuilder builder, ResourceLimits? limits = null)
        where T : Exception
    {
        var sink = new RecordingDiagnosticsSink();
        T exception = Assert.ThrowsExactly<T>(() => Read(builder, sink, limits));
        return (exception, sink);
    }

    private static void AssertCorrupt(CfbBuilder builder, string recordPath)
    {
        (CorruptDocumentException exception, RecordingDiagnosticsSink sink) = ReadFailure<CorruptDocumentException>(builder);
        Assert.AreEqual("PS0671", exception.Code.Value);
        sink.AssertCodes("PS0671");
        Assert.AreEqual(recordPath, sink.Only("PS0671").Location?.RecordPath);
    }

    private static string[] Names(CfbDirectoryEntry storage)
    {
        return [.. storage.Children.Select(static c => c.Name)];
    }

    private static CfbBuilder BuilderWith(BuilderVersion version, params string[] streams)
    {
        var builder = new CfbBuilder(version);
        foreach (string name in streams)
        {
            builder.Root.AddStream(name, new byte[10]);
        }

        return builder;
    }

    // ------------------------------------------------------------------ the fields of an entry

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Read_StorageAndStream_ParsesEveryField(bool version4)
    {
        var builder = new CfbBuilder(version4 ? BuilderVersion.V4 : BuilderVersion.V3);
        CfbEntrySpec storage = builder.Root.AddStorage("Storage");
        storage.Clsid = Guid.Parse("00020906-0000-0000-C000-000000000046").ToByteArray();
        storage.StateBits = 0x01020304;
        storage.CreationTime = 133_000_000_000_000_000UL;
        storage.ModifiedTime = 133_000_000_100_000_000UL;
        CfbEntrySpec stream = storage.AddStream("Stream", [1, 2, 3, 4, 5]);
        stream.Color = (byte)CfbColor.Red;

        var sink = new RecordingDiagnosticsSink();
        CfbDirectoryEntry root = Read(builder, sink);

        Assert.AreEqual(0, root.Id);
        Assert.AreEqual("Root Entry", root.Name);
        Assert.IsTrue(root.IsRoot);
        Assert.IsTrue(root.IsStorage);
        CfbDirectoryEntry readStorage = root.Children.Single();
        Assert.AreEqual("Storage", readStorage.Name);
        Assert.AreEqual((ushort)((7 + 1) * 2), readStorage.NameLength);
        Assert.AreEqual(CfbObjectType.Storage, readStorage.ObjectType);
        Assert.IsFalse(readStorage.IsStream);
        Assert.AreEqual(CfbNodeColor.Black, readStorage.Color);
        Assert.AreEqual(NoStream, readStorage.LeftSiblingId);
        Assert.AreEqual(NoStream, readStorage.RightSiblingId);
        Assert.AreEqual((uint)builder.GetDirectoryId(stream), readStorage.ChildId);
        Assert.AreEqual(Guid.Parse("00020906-0000-0000-C000-000000000046"), readStorage.Clsid);
        Assert.AreEqual(0x01020304u, readStorage.StateBits);
        Assert.AreEqual(133_000_000_000_000_000UL, readStorage.CreationFileTime);
        Assert.AreEqual(133_000_000_100_000_000UL, readStorage.ModifiedFileTime);

        CfbDirectoryEntry readStream = readStorage.Children.Single();
        Assert.AreEqual("Stream", readStream.Name);
        Assert.AreEqual(builder.GetDirectoryId(stream), readStream.Id);
        Assert.IsTrue(readStream.IsStream);
        Assert.AreEqual(CfbNodeColor.Red, readStream.Color);
        Assert.AreEqual(5UL, readStream.StreamSize);
        Assert.AreEqual(0u, readStream.StartSector);
        Assert.IsEmpty(readStream.Children);
        sink.AssertNone();
    }

    [TestMethod]
    public void Read_RootEntry_HasTheMiniStreamStartAndSize()
    {
        var builder = new CfbBuilder();
        builder.Root.AddStream("Small", new byte[100]);
        CfbLayout layout = builder.BuildLayout();

        CfbDirectoryEntry root = Read(layout.ToArray(), new RecordingDiagnosticsSink());

        Assert.AreEqual(layout.MiniStreamSectors[0], root.StartSector);
        Assert.AreEqual(128UL, root.StreamSize);
    }

    [TestMethod]
    public void Read_Version3WithUpperSizeBits_IgnoresThem()
    {
        var builder = new CfbBuilder(BuilderVersion.V3);
        builder.Root.AddStream("Data", new byte[10]).Size = 0xDEADBEEF_00000010UL;

        CfbDirectoryEntry root = Read(builder);

        Assert.AreEqual(0x10UL, root.Children.Single().StreamSize);
    }

    [TestMethod]
    public void Read_Version4WithUpperSizeBits_KeepsThem()
    {
        var builder = new CfbBuilder(BuilderVersion.V4);
        builder.Root.AddStream("Data", new byte[10]).Size = 0x0000_0001_0000_0010UL;

        CfbDirectoryEntry root = Read(builder);

        Assert.AreEqual(0x1_0000_0010UL, root.Children.Single().StreamSize);
    }

    // ------------------------------------------------------------------ names

    [TestMethod]
    public void Read_PropertySetName_KeepsTheLeadingControlCharacter()
    {
        var builder = new CfbBuilder();
        builder.Root.AddStream("\u0005SummaryInformation", new byte[10]);
        builder.Root.AddStream("\u0005DocumentSummaryInformation", new byte[10]);
        builder.Root.AddStream("\u0001CompObj", new byte[10]);
        builder.Root.AddStream("Tab\tName\n", new byte[10]);

        var sink = new RecordingDiagnosticsSink();
        CfbDirectoryEntry root = Read(builder, sink);

        string[] expected = ["\u0005SummaryInformation", "\u0005DocumentSummaryInformation", "\u0001CompObj", "Tab\tName\n"];

        CollectionAssert.AreEquivalent(expected, Names(root));
        Assert.AreEqual(19, root.Children.First(static c => c.Name.StartsWith('\u0005')).Name.Length);
        sink.AssertNone();
    }

    [TestMethod]
    public void Read_NameWithLoneSurrogate_ExposesTheUnitsAsStored()
    {
        var builder = new CfbBuilder();
        byte[] name = new byte[64];
        Encoding.Unicode.GetBytes("a").CopyTo(name, 0);
        name[2] = 0x00;
        name[3] = 0xD8;
        name[4] = 0x00;
        name[5] = 0x00;
        CfbEntrySpec stream = builder.Root.AddStream("placeholder", new byte[10]);
        stream.NameBytes = name;
        stream.NameLength = 6;

        var sink = new RecordingDiagnosticsSink();
        CfbDirectoryEntry root = Read(builder, sink);

        Assert.AreEqual("a\uD800", root.Children.Single().Name);
        sink.AssertNone();
    }

    [TestMethod]
    [DataRow(66, "Directory[1].NameLength", DisplayName = "longer than the field")]
    [DataRow(9, "Directory[1].NameLength", DisplayName = "odd")]
    [DataRow(8, "Directory[1].NameLength", DisplayName = "no terminator")]
    public void Read_NameLengthThatDeviates_IsReadAndReportedWithPs0670(int nameLength, string path)
    {
        var builder = new CfbBuilder();
        CfbEntrySpec stream = builder.Root.AddStream("Data", new byte[10]);
        stream.NameBytes = Encoding.Unicode.GetBytes("Data");
        stream.NameLength = (ushort)nameLength;

        var sink = new RecordingDiagnosticsSink();
        CfbDirectoryEntry root = Read(builder, sink);

        Assert.AreEqual("Data", root.Children.Single().Name);
        sink.AssertCodes("PS0670");
        sink.AssertSeverity("PS0670", DiagnosticSeverity.Info);
        Assert.AreEqual(path, sink.Only("PS0670").Location?.RecordPath);
    }

    [TestMethod]
    public void Read_NameWithEmbeddedNul_EndsAtTheNul()
    {
        var builder = new CfbBuilder();
        byte[] name = Encoding.Unicode.GetBytes("ab\0cd");
        CfbEntrySpec stream = builder.Root.AddStream("placeholder", new byte[10]);
        stream.NameBytes = name;
        stream.NameLength = (ushort)(name.Length + 2);

        CfbDirectoryEntry root = Read(builder);

        Assert.AreEqual("ab", root.Children.Single().Name);
    }

    // ------------------------------------------------------------------ the tree

    [TestMethod]
    public void Read_ManyEntriesAcrossSectors_ListsEveryStorageInNameOrder()
    {
        foreach (BuilderVersion version in new[] { BuilderVersion.V3, BuilderVersion.V4 })
        {
            var builder = new CfbBuilder(version);
            CfbEntrySpec nested = builder.Root.AddStorage("Nested");
            for (int i = 39; i >= 0; i--)
            {
                builder.Root.AddStream("s" + i.ToString("D3", CultureInfo.InvariantCulture), new byte[10]);
                nested.AddStream("n" + i.ToString("D2", CultureInfo.InvariantCulture), new byte[10]);
            }

            var sink = new RecordingDiagnosticsSink();
            CfbDirectoryEntry root = Read(builder, sink);

            Assert.HasCount(41, root.Children);
            Assert.AreEqual("Nested", root.Children[^1].Name);
            string[] expectedStreams = [.. Enumerable.Range(0, 40).Select(static i => "s" + i.ToString("D3", CultureInfo.InvariantCulture))];
            CollectionAssert.AreEqual(expectedStreams, Names(root).Take(40).ToArray());
            CollectionAssert.AreEqual(
                Enumerable.Range(0, 40).Select(static i => "n" + i.ToString("D2", CultureInfo.InvariantCulture)).ToArray(),
                Names(root.Children[^1]));
            sink.AssertNone();
        }
    }

    [TestMethod]
    public void Read_RedBlackViolationsAndWrongOrder_AreAccepted()
    {
        var builder = new CfbBuilder();
        CfbEntrySpec a = builder.Root.AddStream("A", new byte[10]);
        CfbEntrySpec bb = builder.Root.AddStream("BB", new byte[10]);
        CfbEntrySpec ccc = builder.Root.AddStream("CCC", new byte[10]);

        // A tree against the order (CCC at the top, the smaller names to its right) with every entry red, including the root.
        builder.Root.ChildId = (uint)builder.GetDirectoryId(ccc);
        ccc.RightSibling = (uint)builder.GetDirectoryId(a);
        ccc.LeftSibling = NoStream;
        a.LeftSibling = (uint)builder.GetDirectoryId(bb);
        a.RightSibling = NoStream;
        bb.LeftSibling = NoStream;
        bb.RightSibling = NoStream;
        foreach (CfbEntrySpec red in new[] { a, bb, ccc, builder.Root })
        {
            red.Color = (byte)CfbColor.Red;
        }

        var sink = new RecordingDiagnosticsSink();
        CfbDirectoryEntry root = Read(builder, sink);

        string[] expected = ["A", "BB", "CCC"];

        CollectionAssert.AreEqual(expected, Names(root));
        Assert.AreEqual(CfbNodeColor.Red, root.Color);
        sink.AssertNone();
    }

    [TestMethod]
    public void Read_EntriesOfTheSameStorage_AreOrderedByLengthThenByUppercaseUnits()
    {
        CfbBuilder builder = BuilderWith(BuilderVersion.V3, "zz", "b", "A", "ab", "AB2", "c", "Aa");
        // "b" and "c" are one unit, "A" too; duplicates must not occur, so every name here differs after the mapping.

        CfbDirectoryEntry root = Read(builder);

        string[] expected = ["A", "b", "c", "Aa", "ab", "zz", "AB2"];

        CollectionAssert.AreEqual(expected, Names(root));
    }

    [TestMethod]
    public void Read_TreeAsLongChain_DoesNotNeedStackDepth()
    {
        const int Count = 30_000;
        var builder = new CfbBuilder();
        var specs = new CfbEntrySpec[Count];
        for (int i = 0; i < Count; i++)
        {
            specs[i] = builder.Root.AddStream("S" + i.ToString("D5", CultureInfo.InvariantCulture), []);
        }

        // Every entry the right sibling of the previous one: a tree as deep as it has entries.
        builder.Root.ChildId = (uint)1;
        for (int i = 0; i < Count; i++)
        {
            specs[i].LeftSibling = NoStream;
            specs[i].RightSibling = i + 1 < Count ? (uint)(i + 2) : NoStream;
        }

        var sink = new RecordingDiagnosticsSink();
        CfbDirectoryEntry root = Read(builder, sink);

        Assert.HasCount(Count, root.Children);
        Assert.AreEqual("S00000", root.Children[0].Name);
        Assert.AreEqual("S29999", root.Children[^1].Name);
        sink.AssertNone();
    }

    [TestMethod]
    public void Read_TreeAsLongLeftChain_DoesNotNeedStackDepth()
    {
        const int Count = 30_000;
        var builder = new CfbBuilder();
        var specs = new CfbEntrySpec[Count];
        for (int i = 0; i < Count; i++)
        {
            specs[i] = builder.Root.AddStream("S" + i.ToString("D5", CultureInfo.InvariantCulture), []);
        }

        builder.Root.ChildId = (uint)Count;
        for (int i = 0; i < Count; i++)
        {
            specs[i].RightSibling = NoStream;
            specs[i].LeftSibling = i > 0 ? (uint)i : NoStream;
        }

        CfbDirectoryEntry root = Read(builder);

        Assert.HasCount(Count, root.Children);
        Assert.AreEqual("S00000", root.Children[0].Name);
    }

    // ------------------------------------------------------------------ cycles and bad links

    [TestMethod]
    public void Read_SiblingCycle_FailsWithPs0671()
    {
        CfbBuilder builder = BuilderWith(BuilderVersion.V3, "A", "BB", "CCC");
        CfbEntrySpec a = builder.Root.Children[0];
        CfbEntrySpec bb = builder.Root.Children[1];
        CfbEntrySpec ccc = builder.Root.Children[2];
        builder.Root.ChildId = (uint)builder.GetDirectoryId(a);
        a.LeftSibling = NoStream;
        a.RightSibling = (uint)builder.GetDirectoryId(bb);
        bb.LeftSibling = NoStream;
        bb.RightSibling = (uint)builder.GetDirectoryId(ccc);
        ccc.LeftSibling = NoStream;
        ccc.RightSibling = (uint)builder.GetDirectoryId(a);

        AssertCorrupt(builder, "Directory[3].Right");
    }

    [TestMethod]
    public void Read_EntryThatLinksToItself_FailsWithPs0671()
    {
        CfbBuilder builder = BuilderWith(BuilderVersion.V3, "A");
        CfbEntrySpec a = builder.Root.Children[0];
        a.LeftSibling = (uint)builder.GetDirectoryId(a);

        AssertCorrupt(builder, "Directory[1].Left");
    }

    [TestMethod]
    public void Read_LinkToTheRoot_FailsWithPs0671()
    {
        CfbBuilder builder = BuilderWith(BuilderVersion.V3, "A");
        builder.Root.Children[0].RightSibling = 0;

        AssertCorrupt(builder, "Directory[1].Right");
    }

    [TestMethod]
    public void Read_ChildSharedByTwoStorages_FailsWithPs0671()
    {
        var builder = new CfbBuilder();
        CfbEntrySpec first = builder.Root.AddStorage("First");
        CfbEntrySpec second = builder.Root.AddStorage("Second");
        CfbEntrySpec shared = first.AddStream("Shared", new byte[10]);
        second.ChildId = (uint)builder.GetDirectoryId(shared);

        AssertCorrupt(builder, "Directory[3].Child");
    }

    [TestMethod]
    public void Read_LinkOutsideTheDirectory_FailsWithPs0671()
    {
        CfbBuilder builder = BuilderWith(BuilderVersion.V3, "A");
        builder.Root.Children[0].RightSibling = 0x7FFFFFFF;

        AssertCorrupt(builder, "Directory[1].Right");
    }

    [TestMethod]
    public void Read_LinkToTheLastPossibleEntryNumber_FailsWithPs0671()
    {
        CfbBuilder builder = BuilderWith(BuilderVersion.V3, "A");
        builder.Root.Children[0].LeftSibling = 0xFFFFFFFA;

        AssertCorrupt(builder, "Directory[1].Left");
    }

    [TestMethod]
    public void Read_LinkToAnUnallocatedEntry_FailsWithPs0671()
    {
        CfbBuilder builder = BuilderWith(BuilderVersion.V3, "A", "BB");
        builder.Root.Children[1].ObjectType = (byte)CfbEntryKind.Unallocated;

        (CorruptDocumentException exception, RecordingDiagnosticsSink sink) = ReadFailure<CorruptDocumentException>(builder);
        Assert.AreEqual("PS0671", exception.Code.Value);
        sink.AssertCodes("PS0671");
    }

    [TestMethod]
    public void Read_LinkToASecondRootEntry_FailsWithPs0671()
    {
        CfbBuilder builder = BuilderWith(BuilderVersion.V3, "A", "BB");
        builder.Root.Children[1].ObjectType = (byte)CfbEntryKind.Root;

        (CorruptDocumentException _, RecordingDiagnosticsSink sink) = ReadFailure<CorruptDocumentException>(builder);
        sink.AssertCodes("PS0671");
    }

    [TestMethod]
    public void Read_LinkToAnEntryOfAnUnknownType_FailsWithPs0671()
    {
        CfbBuilder builder = BuilderWith(BuilderVersion.V3, "A", "BB");
        builder.Root.Children[1].ObjectType = 9;

        (CorruptDocumentException _, RecordingDiagnosticsSink sink) = ReadFailure<CorruptDocumentException>(builder);
        sink.AssertCodes("PS0671");
    }

    [TestMethod]
    public void Read_FirstEntryIsNotTheRoot_FailsWithPs0671()
    {
        CfbBuilder builder = BuilderWith(BuilderVersion.V3, "A");
        builder.Root.ObjectType = (byte)CfbEntryKind.Storage;

        AssertCorrupt(builder, "Directory[0]");
    }

    [TestMethod]
    public void Read_NoDirectoryChain_FailsWithPs0671()
    {
        var builder = new CfbBuilder
        {
            FirstDirectorySector = CfbBuilder.EndOfChain,
        };
        builder.Root.AddStream("A", new byte[10]);

        AssertCorrupt(builder, "Header.FirstDirectorySector");
    }

    [TestMethod]
    public void Read_DirectoryChainThatLoops_FailsWithPs0671()
    {
        var builder = new CfbBuilder();
        for (int i = 0; i < 12; i++)
        {
            builder.Root.AddStream("S" + i.ToString("D2", CultureInfo.InvariantCulture), new byte[10]);
        }

        CfbLayout layout = builder.BuildLayout();
        Assert.IsGreaterThan(1, layout.DirectorySectors.Count);
        builder.FatOverrides[layout.DirectorySectors[^1]] = layout.DirectorySectors[0];

        AssertCorrupt(builder, "FATChain");
    }

    // ------------------------------------------------------------------ unreachable entries and duplicates

    [TestMethod]
    public void Read_EntryNoStorageLinksTo_IsReportedWithPs0672AndLeftOut()
    {
        CfbBuilder builder = BuilderWith(BuilderVersion.V3, "A", "Orphan", "BB");
        builder.Root.Children[1].Unlinked = true;

        var sink = new RecordingDiagnosticsSink();
        CfbDirectoryEntry root = Read(builder, sink);

        string[] expected = ["A", "BB"];

        CollectionAssert.AreEqual(expected, Names(root));
        sink.AssertCodes("PS0672");
        sink.AssertSeverity("PS0672", DiagnosticSeverity.Info);
        DiagnosticLocation location = sink.Only("PS0672").Location!;
        Assert.AreEqual("Directory[2]", location.RecordPath);
        CfbLayout layout = builder.BuildLayout();
        Assert.AreEqual(layout.DirectoryEntryOffset(builder.Root.Children[1]), location.ByteOffset);
    }

    [TestMethod]
    public void Read_SeveralUnreachableEntries_AreEachReported()
    {
        CfbBuilder builder = BuilderWith(BuilderVersion.V3, "A", "B1", "B2", "B3");
        builder.Root.Children[1].Unlinked = true;
        builder.Root.Children[3].Unlinked = true;

        var sink = new RecordingDiagnosticsSink();
        CfbDirectoryEntry root = Read(builder, sink);

        Assert.HasCount(2, root.Children);
        sink.AssertCount("PS0672", 2);
        sink.AssertLocations(
            "PS0672",
            new DiagnosticLocation(ByteOffset: builder.BuildLayout().DirectoryEntryOffset(builder.Root.Children[1]), RecordPath: "Directory[2]"),
            new DiagnosticLocation(ByteOffset: builder.BuildLayout().DirectoryEntryOffset(builder.Root.Children[3]), RecordPath: "Directory[4]"));
    }

    [TestMethod]
    public void Read_ChildrenOfAnUnreachableStorage_AreReportedToo()
    {
        var builder = new CfbBuilder();
        builder.Root.AddStream("A", new byte[10]);
        CfbEntrySpec lost = builder.Root.AddStorage("Lost");
        lost.AddStream("Inside", new byte[10]);
        lost.Unlinked = true;

        var sink = new RecordingDiagnosticsSink();
        CfbDirectoryEntry root = Read(builder, sink);

        string[] expected = ["A"];

        CollectionAssert.AreEqual(expected, Names(root));
        sink.AssertCount("PS0672", 2);
    }

    [TestMethod]
    public void Read_StreamWithAChildLink_LeavesTheEntriesBelowItUnreachable()
    {
        var builder = new CfbBuilder();
        CfbEntrySpec stream = builder.Root.AddStream("Data", new byte[10]);
        CfbEntrySpec other = builder.Root.AddStream("Other", new byte[10]);
        other.Unlinked = true;
        stream.ChildId = (uint)builder.GetDirectoryId(other);

        var sink = new RecordingDiagnosticsSink();
        CfbDirectoryEntry root = Read(builder, sink);

        Assert.AreEqual("Data", root.Children.Single().Name);
        Assert.IsEmpty(root.Children.Single().Children);
        sink.AssertCodes("PS0672");
    }

    [TestMethod]
    public void Read_DuplicateNameInOneStorage_KeepsTheFirstWithPs0673()
    {
        var builder = new CfbBuilder();
        CfbEntrySpec first = builder.Root.AddStream("Data", new byte[10]);
        CfbEntrySpec second = builder.Root.AddStream("DATA", new byte[20]);
        builder.Root.ChildId = (uint)builder.GetDirectoryId(second);
        second.LeftSibling = (uint)builder.GetDirectoryId(first);
        second.RightSibling = NoStream;
        first.LeftSibling = NoStream;
        first.RightSibling = NoStream;

        var sink = new RecordingDiagnosticsSink();
        CfbDirectoryEntry root = Read(builder, sink);

        CfbDirectoryEntry kept = root.Children.Single();
        Assert.AreEqual("Data", kept.Name);
        Assert.AreEqual(10UL, kept.StreamSize);
        sink.AssertCodes("PS0673");
        sink.AssertSeverity("PS0673", DiagnosticSeverity.Warning);
        Assert.AreEqual("Directory[2]", sink.Only("PS0673").Location?.RecordPath);
    }

    [TestMethod]
    public void Read_DuplicateNameWithTheOtherTreeOrder_KeepsTheEntryTheTraversalMetFirst()
    {
        var builder = new CfbBuilder();
        CfbEntrySpec first = builder.Root.AddStream("Data", new byte[10]);
        CfbEntrySpec second = builder.Root.AddStream("DATA", new byte[20]);
        builder.Root.ChildId = (uint)builder.GetDirectoryId(second);
        second.RightSibling = (uint)builder.GetDirectoryId(first);
        second.LeftSibling = NoStream;
        first.LeftSibling = NoStream;
        first.RightSibling = NoStream;

        var sink = new RecordingDiagnosticsSink();
        CfbDirectoryEntry root = Read(builder, sink);

        Assert.AreEqual("DATA", root.Children.Single().Name);
        Assert.AreEqual(20UL, root.Children.Single().StreamSize);
        sink.AssertCodes("PS0673");
        Assert.AreEqual("Directory[1]", sink.Only("PS0673").Location?.RecordPath);
    }

    [TestMethod]
    public void Read_DroppedDuplicateStorage_LeavesItsChildrenUnreachable()
    {
        var builder = new CfbBuilder();
        CfbEntrySpec first = builder.Root.AddStorage("Box");
        first.AddStream("One", new byte[10]);
        CfbEntrySpec second = builder.Root.AddStorage("BOX");
        second.AddStream("Two", new byte[10]);
        builder.Root.ChildId = (uint)builder.GetDirectoryId(second);
        second.LeftSibling = (uint)builder.GetDirectoryId(first);
        second.RightSibling = NoStream;
        first.LeftSibling = NoStream;
        first.RightSibling = NoStream;

        var sink = new RecordingDiagnosticsSink();
        CfbDirectoryEntry root = Read(builder, sink);

        CfbDirectoryEntry box = root.Children.Single();
        Assert.AreEqual("Box", box.Name);
        string[] expected = ["One"];
        CollectionAssert.AreEqual(expected, Names(box));
        sink.AssertCodesInAnyOrder("PS0673", "PS0672");
    }

    [TestMethod]
    public void Read_SameNameInDifferentStorages_IsNotADuplicate()
    {
        var builder = new CfbBuilder();
        builder.Root.AddStorage("One").AddStream("Data", new byte[10]);
        builder.Root.AddStorage("Two").AddStream("Data", new byte[10]);

        var sink = new RecordingDiagnosticsSink();
        CfbDirectoryEntry root = Read(builder, sink);

        Assert.AreEqual("Data", root.Children[0].Children.Single().Name);
        Assert.AreEqual("Data", root.Children[1].Children.Single().Name);
        sink.AssertNone();
    }

    // ------------------------------------------------------------------ limits

    [TestMethod]
    public void Read_MoreEntriesThanTheLimit_FailsBeforeReadingThem()
    {
        CfbBuilder builder = BuilderWith(BuilderVersion.V3, "A", "B", "C");
        ResourceLimits limits = ResourceLimits.Server with { MaxCfbDirectoryEntries = 3 };

        (ResourceLimitExceededException exception, RecordingDiagnosticsSink sink) = ReadFailure<ResourceLimitExceededException>(builder, limits);

        Assert.AreEqual("PS0511", exception.Code.Value);
        sink.AssertCodes("PS0511");
    }

    [TestMethod]
    public void Read_EntriesAtTheLimit_AreRead()
    {
        CfbBuilder builder = BuilderWith(BuilderVersion.V3, "A", "B", "C");
        ResourceLimits limits = ResourceLimits.Server with { MaxCfbDirectoryEntries = 4 };

        CfbDirectoryEntry root = Read(builder, limits: limits);

        Assert.HasCount(3, root.Children);
    }

    [TestMethod]
    public void Read_DirectoryPaddedWithFreeEntries_IsNotCountedAgainstTheLimit()
    {
        // Seven entries fill two directory sectors of four entries each; the free entry of the last sector is not counted.
        var builder = new CfbBuilder();
        for (int i = 0; i < 6; i++)
        {
            builder.Root.AddStream("S" + i.ToString(CultureInfo.InvariantCulture), new byte[10]);
        }

        ResourceLimits limits = ResourceLimits.Server with { MaxCfbDirectoryEntries = 7 };

        CfbDirectoryEntry root = Read(builder, limits: limits);

        Assert.HasCount(6, root.Children);
    }

    [TestMethod]
    public void Read_UnreachableEntries_AreNotCountedAgainstTheLimit()
    {
        CfbBuilder builder = BuilderWith(BuilderVersion.V3, "A", "B", "C", "D", "E");
        foreach (CfbEntrySpec spec in builder.Root.Children.Skip(2))
        {
            spec.Unlinked = true;
        }

        ResourceLimits limits = ResourceLimits.Server with { MaxCfbDirectoryEntries = 3 };

        var sink = new RecordingDiagnosticsSink();
        CfbDirectoryEntry root = Read(builder, sink, limits);

        Assert.HasCount(2, root.Children);
        sink.AssertCount("PS0672", 3);
    }

    [TestMethod]
    public void Read_NullArguments_Throw()
    {
        var sink = new RecordingDiagnosticsSink();
        var diagnostics = new DiagnosticsReporter(sink);
        using var scope = new OperationScope(ResourceLimits.Server, diagnostics);
        byte[] bytes = BuilderWith(BuilderVersion.V3, "A").Build();
        var reader = CfbSectorReader.Open(new MemoryStream(bytes), diagnostics);
        var fat = CfbFat.Read(reader, diagnostics);

        Assert.ThrowsExactly<ArgumentNullException>(() => CfbDirectoryReader.Read(null!, fat, scope));
        Assert.ThrowsExactly<ArgumentNullException>(() => CfbDirectoryReader.Read(reader, null!, scope));
        Assert.ThrowsExactly<ArgumentNullException>(() => CfbDirectoryReader.Read(reader, fat, null!));
    }
}
