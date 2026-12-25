// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.IO.Compression;
using PowerSharp.Packaging.Zip;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;

namespace PowerSharp.Packaging.Tests.Zip;

/// <summary>
/// Tests of <see cref="ZipEndRecords"/> and <see cref="ZipSignatures"/> (T06.01.01, FR-PKG-001, FR-PKG-002, FR-PKG-008, FR-PKG-030,
/// FR-PKG-039): the backward search for the end record, the Zip64 locator and record, split archives and the checks of the directory
/// offset, size and entry count against the source. Archives are built byte by byte with <see cref="ZipBuilder"/>.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PKG-001")]
public sealed class ZipEndRecordTests
{
    private static readonly byte[] s_payload = [1, 2, 3, 4, 5, 6, 7, 8];

    private static ZipBuilder SmallArchive(int entries = 3)
    {
        var builder = new ZipBuilder();
        for (int i = 0; i < entries; i++)
        {
            builder.Add("part" + i + ".xml", s_payload);
        }

        return builder;
    }

    private static ZipBuilder ManyEntries(int count)
    {
        var builder = new ZipBuilder();
        for (int i = 0; i < count; i++)
        {
            builder.Add("p/" + i + ".xml", []);
        }

        return builder;
    }

    private static ZipEndRecords Read(byte[] archive, CollectingDiagnosticsSink? sink = null, ResourceLimits? limits = null)
    {
        using var stream = new MemoryStream(archive, writable: false);
        return Read(stream, sink, limits);
    }

    private static ZipEndRecords Read(Stream stream, CollectingDiagnosticsSink? sink = null, ResourceLimits? limits = null)
    {
        using var scope = new OperationScope(limits ?? ResourceLimits.Server, new DiagnosticsReporter(sink ?? new CollectingDiagnosticsSink()));
        return ZipEndRecords.Read(stream, scope);
    }

    private static void AssertCorrupt(byte[] archive, string messagePart)
    {
        var sink = new CollectingDiagnosticsSink();
        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(() => Read(archive, sink));
        Assert.AreEqual("PS0610", exception.Code.Value);
        StringAssert.Contains(exception.Reason, messagePart);
        Assert.AreEqual("PS0610", sink.Diagnostics.Single().Code.Value, "The failure is reported before it is thrown (FR-DIA-112).");
    }

    private static void AssertSplit(byte[] archive)
    {
        var sink = new CollectingDiagnosticsSink();
        UnsupportedFormatException exception = Assert.ThrowsExactly<UnsupportedFormatException>(() => Read(archive, sink));
        Assert.AreEqual("PS0605", exception.Code.Value);
        Assert.AreEqual("PS0605", sink.Diagnostics.Single().Code.Value);
    }

    // ---- Signatures ----

    [TestMethod]
    public void Signatures_LittleEndianValues_ShowThePkBytesOnDisk()
    {
        uint[] values =
        [
            ZipSignatures.LocalFileHeader,
            ZipSignatures.CentralDirectoryHeader,
            ZipSignatures.EndOfCentralDirectory,
            ZipSignatures.Zip64EndOfCentralDirectory,
            ZipSignatures.Zip64EndOfCentralDirectoryLocator,
            ZipSignatures.DataDescriptor,
        ];
        uint[] expected = [0x04034B50, 0x02014B50, 0x06054B50, 0x06064B50, 0x07064B50, 0x08074B50];
        CollectionAssert.AreEqual(expected, values);
        byte[] bytes = new byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, ZipSignatures.EndOfCentralDirectory);
        CollectionAssert.AreEqual(new byte[] { 0x50, 0x4B, 0x05, 0x06 }, bytes);
        Assert.AreEqual(65_557, ZipSignatures.EndRecordSearchLength);
    }

    // ---- FR-PKG-001: the backward scan ----

    [TestMethod]
    public void Read_PlainArchive_ReturnsTheDirectoryOfTheEndRecord()
    {
        ZipLayout layout = SmallArchive().BuildLayout();

        ZipEndRecords records = Read(layout.ToArray());

        Assert.AreEqual(layout.EndOfCentralDirectoryOffset, records.EndRecordOffset);
        Assert.AreEqual(layout.CentralDirectoryOffset, records.CentralDirectoryOffset);
        Assert.AreEqual(layout.CentralDirectoryLength, records.CentralDirectorySize);
        Assert.AreEqual(3, records.EntryCount);
        Assert.AreEqual(0, records.CommentLength);
        Assert.IsFalse(records.UsesZip64);
        Assert.IsNull(records.Zip64EndRecordOffset);
        Assert.AreEqual(records.EndRecordOffset, records.CentralDirectoryLimit);
    }

    [TestMethod]
    public void Read_ArchiveWrittenByZipArchive_AgreesWithTheRuntime()
    {
        using var output = new MemoryStream();
        using (var zip = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            zip.Comment = "written by ZipArchive";
            foreach (string name in new[] { "[Content_Types].xml", "_rels/.rels", "ppt/presentation.xml" })
            {
                using Stream entry = zip.CreateEntry(name).Open();
                entry.Write(s_payload);
            }
        }

        ZipEndRecords records = Read(output.ToArray());

        Assert.AreEqual(3, records.EntryCount);
        Assert.AreEqual("written by ZipArchive".Length, records.CommentLength);
        Assert.AreEqual(records.CentralDirectoryOffset + records.CentralDirectorySize, records.EndRecordOffset);
    }

    [TestMethod]
    public void Read_EmptyArchive_HasNoEntries()
    {
        ZipEndRecords records = Read(new ZipBuilder().Build());

        Assert.AreEqual(0, records.EntryCount);
        Assert.AreEqual(0, records.CentralDirectorySize);
        Assert.AreEqual(0, records.CentralDirectoryOffset);
        Assert.AreEqual(0, records.EndRecordOffset);
    }

    [TestMethod]
    public void Read_ArchiveWithPrefixAndAbsoluteOffsets_IsAccepted()
    {
        ZipBuilder builder = SmallArchive();
        builder.Prefix = [.. Enumerable.Repeat((byte)0x4D, 100)];
        ZipLayout layout = builder.BuildLayout();

        ZipEndRecords records = Read(layout.ToArray());

        Assert.AreEqual(layout.CentralDirectoryOffset, records.CentralDirectoryOffset);
        Assert.AreEqual(3, records.EntryCount);
    }

    [TestMethod]
    public void Read_CommentWithFakeSignatureThatDoesNotMatchItsTail_FindsTheRealRecord()
    {
        // A fake end record in the comment whose comment length (7) does not match the 3 bytes that follow it is skipped.
        byte[] fake = new byte[ZipSignatures.EndOfCentralDirectoryLength];
        BinaryPrimitives.WriteUInt32LittleEndian(fake, ZipSignatures.EndOfCentralDirectory);
        BinaryPrimitives.WriteUInt16LittleEndian(fake.AsSpan(20), 7);
        ZipBuilder builder = SmallArchive();
        builder.Comment = [.. "note: "u8, .. fake, 0x41, 0x42, 0x43];
        ZipLayout layout = builder.BuildLayout();

        ZipEndRecords records = Read(layout.ToArray());

        Assert.AreEqual(layout.EndOfCentralDirectoryOffset, records.EndRecordOffset);
        Assert.AreEqual(3, records.EntryCount);
        Assert.AreEqual(builder.Comment.Length, records.CommentLength);
    }

    [TestMethod]
    public void Read_CommentThatEndsInAMatchingFakeRecord_TakesTheLastSignature()
    {
        // FR-PKG-001 chooses the last signature whose comment length matches. A fake record that is exactly the last 22 bytes matches,
        // so it wins; its fields are empty, which is consistent. The scan is deterministic, which is what the rule is for.
        byte[] fake = new byte[ZipSignatures.EndOfCentralDirectoryLength];
        BinaryPrimitives.WriteUInt32LittleEndian(fake, ZipSignatures.EndOfCentralDirectory);
        ZipBuilder builder = SmallArchive();
        builder.Comment = [.. "xx"u8, .. fake];
        ZipLayout layout = builder.BuildLayout();

        ZipEndRecords records = Read(layout.ToArray());

        Assert.AreEqual(layout.ToArray().Length - ZipSignatures.EndOfCentralDirectoryLength, records.EndRecordOffset);
        Assert.AreEqual(0, records.EntryCount);
    }

    [TestMethod]
    public void Read_LongestComment_IsFoundAtTheEdgeOfTheSearchWindow()
    {
        ZipBuilder builder = SmallArchive();
        builder.Comment = new byte[ZipSignatures.MaxCommentLength];
        ZipLayout layout = builder.BuildLayout();
        byte[] archive = layout.ToArray();
        Assert.IsGreaterThan(ZipSignatures.EndRecordSearchLength, archive.Length, "The archive is longer than the search window.");

        ZipEndRecords records = Read(archive);

        Assert.AreEqual(layout.EndOfCentralDirectoryOffset, records.EndRecordOffset);
        Assert.AreEqual(ZipSignatures.MaxCommentLength, records.CommentLength);
    }

    [TestMethod]
    public void Read_EndRecordFartherFromTheEndThanTheWindow_IsNotFound()
    {
        // The comment length of the end record is 16 bits, so a record that lies further from the end can only be followed by other
        // bytes; the comment length no longer matches them (bytes after the comment are not accepted).
        ZipBuilder builder = SmallArchive();
        builder.Suffix = new byte[ZipSignatures.EndRecordSearchLength];

        AssertCorrupt(builder.Build(), "No end of central directory record");
    }

    [TestMethod]
    public void Read_BytesAfterTheComment_AreNotAccepted()
    {
        ZipBuilder builder = SmallArchive();
        builder.Suffix = [0];

        AssertCorrupt(builder.Build(), "No end of central directory record");
    }

    [TestMethod]
    public void Read_CommentLengthLongerThanTheTail_IsNotAnEndRecord()
    {
        ZipBuilder builder = SmallArchive();
        builder.Comment = [1, 2, 3];
        builder.EndCommentLength = 4;

        AssertCorrupt(builder.Build(), "No end of central directory record");
    }

    [TestMethod]
    public void Read_NoEndRecord_IsCorrupt()
    {
        ZipBuilder builder = SmallArchive();
        builder.OmitEndOfCentralDirectory = true;

        AssertCorrupt(builder.Build(), "No end of central directory record");
    }

    [TestMethod]
    public void Read_SourceShorterThanAnEndRecord_IsCorrupt()
    {
        AssertCorrupt([], "too short");
        AssertCorrupt(new byte[ZipSignatures.EndOfCentralDirectoryLength - 1], "too short");
    }

    [TestMethod]
    public void Read_NonSeekableSource_IsAnArgumentError()
    {
        using Stream stream = TestStreams.NonSeekable(new MemoryStream(SmallArchive().Build()));

        Assert.ThrowsExactly<ArgumentException>(() => Read(stream));
    }

    [TestMethod]
    public void Read_NullArguments_AreRejected()
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()));
        using var stream = new MemoryStream(SmallArchive().Build());

        Assert.ThrowsExactly<ArgumentNullException>(() => ZipEndRecords.Read(null!, scope));
        Assert.ThrowsExactly<ArgumentNullException>(() => ZipEndRecords.Read(stream, null!));
    }

    [TestMethod]
    [Requirement("FR-PKG-031")]
    public void Read_SourceLargerThanMaxInputBytes_FailsWithTheLimit()
    {
        byte[] archive = SmallArchive().Build();
        ResourceLimits limits = ResourceLimits.Server with { MaxInputBytes = archive.Length - 1 };
        var sink = new CollectingDiagnosticsSink();

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => Read(archive, sink, limits));

        Assert.AreEqual("PS0511", exception.Code.Value);
        Assert.AreEqual(LimitIds.MaxInputBytes, exception.LimitId);
        Assert.IsNotEmpty(sink.Diagnostics);
    }

    [TestMethod]
    public void Read_SourceAtMaxInputBytes_IsAccepted()
    {
        byte[] archive = SmallArchive().Build();
        ResourceLimits limits = ResourceLimits.Server with { MaxInputBytes = archive.Length };

        Assert.AreEqual(3, Read(archive, limits: limits).EntryCount);
    }

    // ---- FR-PKG-002: Zip64 ----

    [TestMethod]
    public void Read_Zip64WithMoreThan65535Entries_UsesTheZip64Values()
    {
        ZipBuilder builder = ManyEntries(70_000);
        builder.Zip64EndOfCentralDirectory = true;
        ZipLayout layout = builder.BuildLayout();

        ZipEndRecords records = Read(layout.ToArray());

        Assert.AreEqual(70_000, records.EntryCount);
        Assert.IsTrue(records.UsesZip64);
        Assert.AreEqual(layout.Zip64EndOfCentralDirectoryOffset, records.Zip64EndRecordOffset);
        Assert.AreEqual(layout.EndOfCentralDirectoryOffset, records.EndRecordOffset);
        Assert.AreEqual(layout.CentralDirectoryOffset, records.CentralDirectoryOffset);
        Assert.AreEqual(layout.CentralDirectoryLength, records.CentralDirectorySize);
        Assert.AreEqual(records.Zip64EndRecordOffset, records.CentralDirectoryLimit);
    }

    [TestMethod]
    public void Read_ExactlyOneMarkerValueOfEntriesWithoutALocator_IsTheGenuineCount()
    {
        // 65,535 entries fit the 16-bit field, so 0xFFFF is a count here and not a marker.
        ZipBuilder builder = ManyEntries(ushort.MaxValue);

        ZipEndRecords records = Read(builder.Build());

        Assert.AreEqual(ushort.MaxValue, records.EntryCount);
        Assert.IsFalse(records.UsesZip64);
    }

    [TestMethod]
    public void Read_LocatorWithoutMarkers_StillUsesTheZip64Record()
    {
        ZipBuilder builder = SmallArchive();
        builder.Zip64EndOfCentralDirectory = true;
        builder.Zip64Markers = false;
        ZipLayout layout = builder.BuildLayout();

        ZipEndRecords records = Read(layout.ToArray());

        Assert.IsTrue(records.UsesZip64);
        Assert.AreEqual(3, records.EntryCount);
        Assert.AreEqual(layout.CentralDirectoryOffset, records.CentralDirectoryOffset);
    }

    // Found by the zip-differential fuzz target: such a file is one archive for this reader and another one for a program that looks at the end record only.
    [TestMethod]
    [DataRow(8, 2, DisplayName = "the entries on the disk")]
    [DataRow(10, 2, DisplayName = "the entries")]
    [DataRow(12, 4, DisplayName = "the size of the directory")]
    [DataRow(16, 4, DisplayName = "the offset of the directory")]
    public void Read_EndRecordWithAnotherValueThanTheZip64Record_IsCorrupt(int field, int length)
    {
        ZipBuilder builder = SmallArchive();
        builder.Zip64EndOfCentralDirectory = true;
        builder.Zip64Markers = false;
        byte[] archive = builder.Build();
        Span<byte> end = archive.AsSpan(archive.Length - ZipSignatures.EndOfCentralDirectoryLength);
        end[field]++;
        AssertCorrupt(archive, "hold different values");

        // A marker in the same field sends the reader to the Zip64 record.
        end.Slice(field, length).Fill(0xFF);
        Assert.IsTrue(Read(archive).UsesZip64);
    }

    [TestMethod]
    public void Read_Zip64RecordValuesWinOverTheEndRecord()
    {
        // The end record holds only markers, so the values can only come from the Zip64 record.
        ZipBuilder builder = SmallArchive();
        builder.Zip64EndOfCentralDirectory = true;
        ZipLayout layout = builder.BuildLayout();
        byte[] archive = layout.ToArray();
        Assert.AreEqual(ushort.MaxValue, BinaryPrimitives.ReadUInt16LittleEndian(archive.AsSpan((int)layout.EndOfCentralDirectoryOffset + 10)));

        ZipEndRecords records = Read(archive);

        Assert.AreEqual(3, records.EntryCount);
        Assert.AreEqual(layout.CentralDirectoryLength, records.CentralDirectorySize);
    }

    [TestMethod]
    public void Read_Zip64RecordWithExtensibleData_SkipsTheExtensibleSector()
    {
        ZipBuilder builder = SmallArchive();
        builder.Zip64EndOfCentralDirectory = true;
        builder.Zip64ExtensibleData = [.. Enumerable.Range(0, 24).Select(static i => (byte)i)];
        ZipLayout layout = builder.BuildLayout();

        ZipEndRecords records = Read(layout.ToArray());

        Assert.AreEqual(3, records.EntryCount);
        Assert.AreEqual(layout.Zip64EndOfCentralDirectoryOffset, records.Zip64EndRecordOffset);
    }

    [TestMethod]
    public void Read_LocatorPointingAtTheWrongOffset_IsCorrupt()
    {
        ZipBuilder builder = SmallArchive();
        builder.Zip64EndOfCentralDirectory = true;
        builder.Zip64LocatorRecordOffset = 3;

        AssertCorrupt(builder.Build(), "does not point to a Zip64 end record");
    }

    [TestMethod]
    public void Read_LocatorPointingBeyondTheLocator_IsCorrupt()
    {
        ZipBuilder builder = SmallArchive();
        builder.Zip64EndOfCentralDirectory = true;
        builder.Zip64LocatorRecordOffset = ulong.MaxValue;

        AssertCorrupt(builder.Build(), "does not fit before it");
    }

    [TestMethod]
    public void Read_LocatorInATinySource_IsCorrupt()
    {
        // A locator and an end record but no room for a Zip64 record before them.
        byte[] archive = new byte[ZipSignatures.Zip64LocatorLength + ZipSignatures.EndOfCentralDirectoryLength];
        BinaryPrimitives.WriteUInt32LittleEndian(archive, ZipSignatures.Zip64EndOfCentralDirectoryLocator);
        BinaryPrimitives.WriteUInt32LittleEndian(archive.AsSpan(ZipSignatures.Zip64LocatorLength), ZipSignatures.EndOfCentralDirectory);

        AssertCorrupt(archive, "does not fit before it");
    }

    [TestMethod]
    public void Read_Zip64RecordSizeSmallerThanTheFixedPart_IsCorrupt()
    {
        ZipBuilder builder = SmallArchive();
        builder.Zip64EndOfCentralDirectory = true;
        builder.Zip64RecordSize = 10;

        AssertCorrupt(builder.Build(), "size of the Zip64 end record");
    }

    [TestMethod]
    public void Read_Zip64RecordSizeBeyondTheLocator_IsCorrupt()
    {
        ZipBuilder builder = SmallArchive();
        builder.Zip64EndOfCentralDirectory = true;
        builder.Zip64RecordSize = 1_000_000;

        AssertCorrupt(builder.Build(), "size of the Zip64 end record");
    }

    [TestMethod]
    public void Read_Zip64ValuesAbove63Bits_AreCorrupt()
    {
        ZipBuilder builder = SmallArchive();
        builder.Zip64EndOfCentralDirectory = true;
        builder.Zip64EntriesOnDisk = ulong.MaxValue;
        builder.Zip64TotalEntries = ulong.MaxValue;

        AssertCorrupt(builder.Build(), "no source can contain");
    }

    // ---- FR-PKG-008: split archives ----

    [TestMethod]
    public void Read_EndRecordOnAnotherDisk_IsRejectedAsMultiDisk()
    {
        ZipBuilder builder = SmallArchive();
        builder.EndDiskNumber = 1;

        AssertSplit(builder.Build());
    }

    [TestMethod]
    public void Read_DirectoryOnAnotherDisk_IsRejectedAsMultiDisk()
    {
        ZipBuilder builder = SmallArchive();
        builder.EndCentralDirectoryDisk = 1;

        AssertSplit(builder.Build());
    }

    [TestMethod]
    public void Read_FewerEntriesOnThisDiskThanInTotal_IsRejectedAsMultiDisk()
    {
        ZipBuilder builder = SmallArchive();
        builder.EndEntriesOnDisk = 1;

        AssertSplit(builder.Build());
    }

    [TestMethod]
    public void Read_LastPieceOfASplitArchive_IsRejectedBeforeTheOffsetsAreChecked()
    {
        // The last piece of a split archive has the directory on an earlier disk, so its offset is meaningless here; the split is reported.
        ZipBuilder builder = SmallArchive();
        builder.EndDiskNumber = 2;
        builder.EndCentralDirectoryDisk = 1;
        builder.EndCentralDirectoryOffset = 1_000_000;

        AssertSplit(builder.Build());
    }

    [TestMethod]
    public void Read_Zip64LocatorWithTwoDisks_IsRejectedAsMultiDisk()
    {
        ZipBuilder builder = SmallArchive();
        builder.Zip64EndOfCentralDirectory = true;
        builder.Zip64LocatorTotalDisks = 2;

        AssertSplit(builder.Build());
    }

    [TestMethod]
    public void Read_Zip64LocatorWithZeroDisks_IsAcceptedAsASingleDisk()
    {
        ZipBuilder builder = SmallArchive();
        builder.Zip64EndOfCentralDirectory = true;
        builder.Zip64LocatorTotalDisks = 0;

        Assert.AreEqual(3, Read(builder.Build()).EntryCount);
    }

    [TestMethod]
    public void Read_Zip64LocatorOnAnotherDisk_IsRejectedAsMultiDisk()
    {
        ZipBuilder builder = SmallArchive();
        builder.Zip64EndOfCentralDirectory = true;
        builder.Zip64LocatorDisk = 1;

        AssertSplit(builder.Build());
    }

    [TestMethod]
    public void Read_Zip64RecordOnAnotherDisk_IsRejectedAsMultiDisk()
    {
        ZipBuilder builder = SmallArchive();
        builder.Zip64EndOfCentralDirectory = true;
        builder.Zip64DiskNumber = 1;

        AssertSplit(builder.Build());
    }

    [TestMethod]
    public void Read_Zip64RecordWithDirectoryOnAnotherDisk_IsRejectedAsMultiDisk()
    {
        ZipBuilder builder = SmallArchive();
        builder.Zip64EndOfCentralDirectory = true;
        builder.Zip64CentralDirectoryDisk = 1;

        AssertSplit(builder.Build());
    }

    [TestMethod]
    public void Read_Zip64RecordWithFewerEntriesOnThisDisk_IsRejectedAsMultiDisk()
    {
        ZipBuilder builder = SmallArchive();
        builder.Zip64EndOfCentralDirectory = true;
        builder.Zip64EntriesOnDisk = 1;

        AssertSplit(builder.Build());
    }

    [TestMethod]
    public void Read_Zip64WithANonMarkerDiskNumberInTheEndRecord_IsRejectedAsMultiDisk()
    {
        ZipBuilder builder = SmallArchive();
        builder.Zip64EndOfCentralDirectory = true;
        builder.EndDiskNumber = 2;

        AssertSplit(builder.Build());
    }

    // ---- FR-PKG-030 and FR-PKG-039: values against the source ----

    [TestMethod]
    [Requirement("FR-PKG-030")]
    public void Read_DirectoryOffsetPastTheEnd_IsCorrupt()
    {
        ZipBuilder builder = SmallArchive();
        ZipLayout layout = builder.BuildLayout();
        builder.EndCentralDirectoryOffset = (uint)layout.ToArray().Length + 100;

        AssertCorrupt(builder.Build(), "does not lie inside the source");
    }

    [TestMethod]
    [Requirement("FR-PKG-030")]
    public void Read_DirectoryStartingAtTheEndRecord_IsCorrupt()
    {
        // The directory starts where the end record starts, so its bytes would be the end record.
        ZipBuilder builder = SmallArchive();
        ZipLayout layout = builder.BuildLayout();
        builder.EndCentralDirectoryOffset = (uint)layout.EndOfCentralDirectoryOffset;

        AssertCorrupt(builder.Build(), "does not lie inside the source");
    }

    [TestMethod]
    [Requirement("FR-PKG-030")]
    public void Read_DirectorySizeThatReachesIntoTheEndRecord_IsCorrupt()
    {
        ZipBuilder builder = SmallArchive();
        ZipLayout layout = builder.BuildLayout();
        builder.EndCentralDirectorySize = (uint)layout.CentralDirectoryLength + 1;

        AssertCorrupt(builder.Build(), "does not lie inside the source");
    }

    [TestMethod]
    [Requirement("FR-PKG-039")]
    public void Read_DirectoryLargerThanTheSource_IsCorrupt()
    {
        ZipBuilder builder = SmallArchive();
        builder.EndCentralDirectorySize = 0x7FFFFFFF;

        AssertCorrupt(builder.Build(), "does not lie inside the source");
    }

    [TestMethod]
    [Requirement("FR-PKG-039")]
    public void Read_EntryCountThatCannotFitTheDirectory_IsCorrupt()
    {
        ZipBuilder builder = SmallArchive(1);
        builder.EndEntriesOnDisk = 1000;
        builder.EndTotalEntries = 1000;

        AssertCorrupt(builder.Build(), "entry count");
    }

    [TestMethod]
    [Requirement("FR-PKG-039")]
    public void Read_EntryCountOfOneMoreThanTheDirectoryHolds_IsCorrupt()
    {
        ZipBuilder builder = SmallArchive(2);
        builder.EndEntriesOnDisk = 3;
        builder.EndTotalEntries = 3;

        AssertCorrupt(builder.Build(), "entry count");
    }

    [TestMethod]
    [Requirement("FR-PKG-039")]
    public void Read_EntriesClaimedWithAnEmptyDirectory_IsCorrupt()
    {
        ZipBuilder builder = new();
        builder.EndEntriesOnDisk = 5;
        builder.EndTotalEntries = 5;

        AssertCorrupt(builder.Build(), "entry count");
    }

    [TestMethod]
    [Requirement("FR-PKG-039")]
    public void Read_Zip64EntryCountThatCannotFitTheDirectory_IsCorrupt()
    {
        ZipBuilder builder = SmallArchive();
        builder.Zip64EndOfCentralDirectory = true;
        builder.Zip64EntriesOnDisk = 1_000_000_000;
        builder.Zip64TotalEntries = 1_000_000_000;

        AssertCorrupt(builder.Build(), "entry count");
    }

    [TestMethod]
    [Requirement("FR-PKG-030")]
    public void Read_Zip64DirectoryOffsetPastTheEnd_IsCorrupt()
    {
        ZipBuilder builder = SmallArchive();
        builder.Zip64EndOfCentralDirectory = true;
        builder.Zip64CentralDirectoryOffset = 1UL << 40;

        AssertCorrupt(builder.Build(), "does not lie inside the source");
    }

    [TestMethod]
    [Requirement("FR-PKG-030")]
    public void Read_Zip64DirectorySizeThatReachesIntoTheZip64Record_IsCorrupt()
    {
        ZipBuilder builder = SmallArchive();
        builder.Zip64EndOfCentralDirectory = true;
        ZipLayout layout = builder.BuildLayout();
        builder.Zip64CentralDirectorySize = (ulong)layout.CentralDirectoryLength + 1;

        AssertCorrupt(builder.Build(), "does not lie inside the source");
    }

    [TestMethod]
    [Requirement("FR-PKG-030")]
    public void Read_Zip64DirectorySizeOfUlongMax_DoesNotOverflow()
    {
        ZipBuilder builder = SmallArchive();
        builder.Zip64EndOfCentralDirectory = true;
        builder.Zip64CentralDirectorySize = ulong.MaxValue;

        AssertCorrupt(builder.Build(), "no source can contain");
    }
}
