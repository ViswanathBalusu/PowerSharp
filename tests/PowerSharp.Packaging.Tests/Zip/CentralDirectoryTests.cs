// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using PowerSharp.Packaging.Zip;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;

namespace PowerSharp.Packaging.Tests.Zip;

/// <summary>
/// Tests of <see cref="ZipDirectory"/>, <see cref="ZipEntryInfo"/> and <see cref="ZipNameDecoder"/> (T06.01.02, FR-PKG-003, FR-PKG-004,
/// FR-PKG-016, FR-PKG-017, FR-PKG-031): the parse of every central directory header, Zip64 extra fields with partial contents, the name
/// rules (UTF-8 flag, Unicode Path field, code page 437 with PS0602), skipped comments and the entry-count limit. Archives are built byte by
/// byte with <see cref="ZipBuilder"/>.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PKG-003")]
[Requirement("FR-PKG-002")]
public sealed class CentralDirectoryTests
{
    private static readonly byte[] s_payload = [1, 2, 3, 4, 5, 6, 7, 8];

    private static ZipBuilder Archive(params string[] names)
    {
        var builder = new ZipBuilder();
        foreach (string name in names)
        {
            builder.Add(name, s_payload);
        }

        return builder;
    }

    private static ZipBuilder Single(ZipEntrySpec entry)
    {
        return new ZipBuilder().Add(entry);
    }

    private static ZipDirectory ReadDirectory(byte[] archive, CollectingDiagnosticsSink? sink = null, ResourceLimits? limits = null)
    {
        using var stream = new MemoryStream(archive, writable: false);
        return ReadDirectory(stream, sink, limits);
    }

    private static ZipDirectory ReadDirectory(Stream stream, CollectingDiagnosticsSink? sink = null, ResourceLimits? limits = null)
    {
        using var scope = new OperationScope(limits ?? ResourceLimits.Server, new DiagnosticsReporter(sink ?? new CollectingDiagnosticsSink()));
        return ZipDirectory.Read(stream, scope);
    }

    private static ZipEntryInfo ReadSingle(ZipBuilder builder, CollectingDiagnosticsSink? sink = null)
    {
        return ReadDirectory(builder.Build(), sink).Entries.Single();
    }

    private static void AssertCorrupt(byte[] archive, string messagePart)
    {
        var sink = new CollectingDiagnosticsSink();
        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(() => ReadDirectory(archive, sink));
        Assert.AreEqual("PS0610", exception.Code.Value);
        StringAssert.Contains(exception.Reason, messagePart);
        Assert.AreEqual("PS0610", sink.Diagnostics.Single().Code.Value, "The failure is reported before it is thrown (FR-DIA-112).");
    }

    private static void AssertSplit(byte[] archive)
    {
        var sink = new CollectingDiagnosticsSink();
        UnsupportedFormatException exception = Assert.ThrowsExactly<UnsupportedFormatException>(() => ReadDirectory(archive, sink));
        Assert.AreEqual("PS0605", exception.Code.Value);
        Assert.AreEqual("PS0605", sink.Diagnostics.Single().Code.Value);
    }

    private static ZipExtraField UnicodePathField(byte[] headerName, string unicodeName, byte version = 1, uint? crc = null)
    {
        byte[] utf8 = Encoding.UTF8.GetBytes(unicodeName);
        byte[] data = new byte[5 + utf8.Length];
        data[0] = version;
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(1), crc ?? ZipCrc32.Compute(headerName));
        utf8.CopyTo(data, 5);
        return new ZipExtraField(0x7075, data);
    }

    private static ZipExtraField Zip64Field(params ulong[] values)
    {
        byte[] data = new byte[values.Length * 8];
        for (int i = 0; i < values.Length; i++)
        {
            BinaryPrimitives.WriteUInt64LittleEndian(data.AsSpan(i * 8), values[i]);
        }

        return new ZipExtraField(0x0001, data);
    }

    // ---- FR-PKG-003: the header fields ----

    [TestMethod]
    public void Read_PlainArchive_ParsesEveryField()
    {
        var builder = new ZipBuilder();
        builder.Add(new ZipEntrySpec("[Content_Types].xml", [1, 2, 3]) { Method = 0, VersionMadeBy = 0x031E, InternalAttributes = 1, ExternalAttributes = 0x81A40000 });
        builder.Add(new ZipEntrySpec("ppt/presentation.xml", new byte[500]) { Method = ZipEntrySpec.MethodDeflate });
        ZipLayout layout = builder.BuildLayout();

        ZipDirectory directory = ReadDirectory(layout.ToArray());

        Assert.AreEqual(2, directory.Entries.Length);
        Assert.AreEqual(2, directory.EndRecords.EntryCount);
        ZipEntryInfo first = directory.Entries[0];
        Assert.AreEqual(0, first.Index);
        Assert.AreEqual("[Content_Types].xml", first.Name);
        Assert.AreEqual(ZipNameSource.Ascii, first.NameSource);
        Assert.AreEqual(layout.Entries[0].CentralHeaderOffset, first.CentralHeaderOffset);
        Assert.AreEqual(layout.Entries[0].LocalHeaderOffset, first.LocalHeaderOffset);
        Assert.AreEqual((ushort)0x031E, first.VersionMadeBy);
        Assert.AreEqual((ushort)0, first.Method);
        Assert.AreEqual(3, first.CompressedSize);
        Assert.AreEqual(3, first.UncompressedSize);
        Assert.AreEqual(ZipCrc32.Compute([1, 2, 3]), first.Crc32);
        Assert.AreEqual((ushort)1, first.InternalAttributes);
        Assert.AreEqual(0x81A40000u, first.ExternalAttributes);
        Assert.IsFalse(first.UsesZip64);

        ZipEntryInfo second = directory.Entries[1];
        Assert.AreEqual(1, second.Index);
        Assert.AreEqual("ppt/presentation.xml", second.Name);
        Assert.AreEqual(ZipEntrySpec.MethodDeflate, second.Method);
        Assert.AreEqual(500, second.UncompressedSize);
        Assert.AreEqual(layout.Entries[1].DataLength, second.CompressedSize);
        Assert.AreEqual(layout.Entries[1].LocalHeaderOffset, second.LocalHeaderOffset);
    }

    [TestMethod]
    public void Read_ArchiveWrittenByZipArchive_AgreesWithTheRuntime()
    {
        using var output = new MemoryStream();
        using (var zip = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            zip.Comment = "written by ZipArchive";
            foreach (string name in new[] { "[Content_Types].xml", "_rels/.rels", "ppt/slides/slide1.xml", "ppt/media/", "ppt/media/image1.png" })
            {
                ZipArchiveEntry entry = zip.CreateEntry(name, CompressionLevel.Optimal);
                entry.Comment = "entry comment of " + name;
                if (!name.EndsWith('/'))
                {
                    using Stream stream = entry.Open();
                    stream.Write(Enumerable.Range(0, 2000).Select(static i => (byte)(i % 7)).ToArray());
                }
            }
        }

        byte[] archive = output.ToArray();
        ZipDirectory directory = ReadDirectory(archive);

        using var read = new ZipArchive(new MemoryStream(archive), ZipArchiveMode.Read);
        Assert.AreEqual(read.Entries.Count, directory.Entries.Length);
        for (int i = 0; i < read.Entries.Count; i++)
        {
            ZipArchiveEntry expected = read.Entries[i];
            ZipEntryInfo actual = directory.Entries[i];
            Assert.AreEqual(expected.FullName, actual.Name);
            Assert.AreEqual(expected.Length, actual.UncompressedSize, expected.FullName);
            Assert.AreEqual(expected.CompressedLength, actual.CompressedSize, expected.FullName);
            Assert.AreEqual(expected.Crc32, actual.Crc32, expected.FullName);
            Assert.AreEqual(expected.LastWriteTime.DateTime.Date, actual.LastModified?.Date, expected.FullName);
        }

        Assert.IsTrue(directory.Entries[3].IsDirectory);
        Assert.IsFalse(directory.Entries[4].IsDirectory);
    }

    [TestMethod]
    public void Read_CentralDirectoryOrderDiffersFromLocalOrder_FollowsTheDirectory()
    {
        ZipBuilder builder = Archive("a.xml", "b.xml", "c.xml");
        builder.CentralDirectoryOrder = [2, 0, 1];
        ZipLayout layout = builder.BuildLayout();

        ZipDirectory directory = ReadDirectory(layout.ToArray());

        string[] expectedNames = ["c.xml", "a.xml", "b.xml"];
        CollectionAssert.AreEqual(expectedNames, directory.Entries.Select(static e => e.Name).ToArray());
        int[] expectedIndexes = [0, 1, 2];
        CollectionAssert.AreEqual(expectedIndexes, directory.Entries.Select(static e => e.Index).ToArray());
        CollectionAssert.AreEqual(
            new[] { layout.Entries[2].LocalHeaderOffset, layout.Entries[0].LocalHeaderOffset, layout.Entries[1].LocalHeaderOffset },
            directory.Entries.Select(static e => e.LocalHeaderOffset).ToArray());
    }

    [TestMethod]
    public void Read_EmptyArchive_HasNoEntries()
    {
        ZipDirectory directory = ReadDirectory(new ZipBuilder().Build());

        Assert.IsEmpty(directory.Entries);
    }

    [TestMethod]
    public void Read_EndRecordsOverload_UsesTheGivenRecords()
    {
        byte[] archive = Archive("a.xml", "b.xml").Build();
        using var stream = new MemoryStream(archive);
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()));
        var records = ZipEndRecords.Read(stream, scope);

        var directory = ZipDirectory.Read(stream, scope, records);

        Assert.AreSame(records, directory.EndRecords);
        Assert.AreEqual(2, directory.Entries.Length);
    }

    [TestMethod]
    public void Read_NullArguments_AreRejected()
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()));
        using var stream = new MemoryStream(Archive("a.xml").Build());
        var records = ZipEndRecords.Read(stream, scope);

        Assert.ThrowsExactly<ArgumentNullException>(() => ZipDirectory.Read(null!, scope));
        Assert.ThrowsExactly<ArgumentNullException>(() => ZipDirectory.Read(stream, null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => ZipDirectory.Read(null!, scope, records));
        Assert.ThrowsExactly<ArgumentNullException>(() => ZipDirectory.Read(stream, null!, records));
        Assert.ThrowsExactly<ArgumentNullException>(() => ZipDirectory.Read(stream, scope, null!));
    }

    [TestMethod]
    public void Read_SourcePositionedElsewhere_StillReadsTheDirectory()
    {
        using var stream = new MemoryStream(Archive("a.xml", "b.xml").Build());
        stream.Position = stream.Length;

        Assert.AreEqual(2, ReadDirectory(stream).Entries.Length);
    }

    [TestMethod]
    public void Read_SourceThatReturnsOneByteAtATime_ReadsTheSameDirectory()
    {
        ZipBuilder builder = Archive("a.xml", "b/c.xml", "d.xml");
        builder.Entries[1].Comment = new byte[300];
        byte[] archive = builder.Build();

        ZipDirectory expected = ReadDirectory(archive);
        using Stream slow = TestStreams.Slow(new MemoryStream(archive), 1);
        ZipDirectory actual = ReadDirectory(slow);

        CollectionAssert.AreEqual(expected.Entries.ToArray(), actual.Entries.ToArray());
    }

    [TestMethod]
    public void Read_NonSeekableSource_IsAnArgumentError()
    {
        using Stream stream = TestStreams.NonSeekable(new MemoryStream(Archive("a.xml").Build()));

        Assert.ThrowsExactly<ArgumentException>(() => ReadDirectory(stream));
    }

    [TestMethod]
    public void Read_ManyEntriesAcrossTheBufferBoundaries_ParsesEveryHeader()
    {
        // 70,000 entries need the Zip64 end record; the directory is several megabytes, so headers straddle many buffer refills.
        var builder = new ZipBuilder { Zip64EndOfCentralDirectory = true };
        for (int i = 0; i < 70_000; i++)
        {
            builder.Add("p/" + i + ".xml", []);
        }

        ZipLayout layout = builder.BuildLayout();

        ZipDirectory directory = ReadDirectory(layout.ToArray());

        Assert.AreEqual(70_000, directory.Entries.Length);
        for (int i = 0; i < directory.Entries.Length; i++)
        {
            ZipEntryInfo entry = directory.Entries[i];
            if (entry.Index != i || entry.Name != "p/" + i + ".xml" || entry.CentralHeaderOffset != layout.Entries[i].CentralHeaderOffset
                || entry.LocalHeaderOffset != layout.Entries[i].LocalHeaderOffset)
            {
                Assert.Fail("Entry " + i + " was parsed wrongly: " + entry);
            }
        }
    }

    [TestMethod]
    public void Read_VariableNamesExtrasAndComments_ParsesEveryHeader()
    {
        var random = new Random(20261211);
        var builder = new ZipBuilder();
        var expectedNames = new List<string>();
        for (int i = 0; i < 2000; i++)
        {
            string name = new string(Enumerable.Range(0, random.Next(1, 300)).Select(_ => (char)('a' + random.Next(26))).ToArray()) + i;
            var entry = new ZipEntrySpec(name, new byte[random.Next(0, 5)]) { Comment = new byte[random.Next(0, 200)] };
            entry.CentralExtraFields.Add(new ZipExtraField(0x9999, new byte[random.Next(0, 50)]));
            builder.Add(entry);
            expectedNames.Add(name);
        }

        ZipLayout layout = builder.BuildLayout();

        ZipDirectory directory = ReadDirectory(layout.ToArray());

        CollectionAssert.AreEqual(expectedNames, directory.Entries.Select(static e => e.Name).ToList());
        CollectionAssert.AreEqual(
            layout.Entries.Select(static e => e.CentralHeaderOffset).ToArray(),
            directory.Entries.Select(static e => e.CentralHeaderOffset).ToArray());
    }

    [TestMethod]
    public void Read_LongestNameExtraFieldAndComment_AreParsedAndSkipped()
    {
        var entry = new ZipEntrySpec(new string('n', ushort.MaxValue), s_payload) { Comment = new byte[ushort.MaxValue] };
        entry.CentralExtraFields.Add(new ZipExtraField(0x9999, new byte[ushort.MaxValue - 4]));
        ZipBuilder builder = new ZipBuilder().Add(entry);
        builder.Add("after.xml", s_payload);

        ZipDirectory directory = ReadDirectory(builder.Build());

        Assert.AreEqual(2, directory.Entries.Length);
        Assert.AreEqual(ushort.MaxValue, directory.Entries[0].Name.Length);
        Assert.AreEqual("after.xml", directory.Entries[1].Name);
    }

    [TestMethod]
    public void Read_HeadersBeyondTheCount_AreIgnored()
    {
        // The count of the end record decides how many headers are read; further bytes of the directory are not looked at.
        ZipBuilder builder = Archive("a.xml", "b.xml", "c.xml");
        builder.EndEntriesOnDisk = 1;
        builder.EndTotalEntries = 1;

        ZipDirectory directory = ReadDirectory(builder.Build());

        Assert.AreEqual("a.xml", directory.Entries.Single().Name);
    }

    // ---- FR-PKG-016 and FR-PKG-017: comments are skipped, the rest is only kept ----

    [TestMethod]
    [Requirement("FR-PKG-016")]
    public void Read_CommentsWithFakeHeaderSignatures_AreSkipped()
    {
        byte[] fake = [0x50, 0x4B, 0x01, 0x02, 0x50, 0x4B, 0x05, 0x06, 0xFF, 0xFF, 0xFF, 0xFF];
        ZipBuilder builder = Archive("a.xml", "b.xml");
        builder.Entries[0].Comment = fake;
        builder.Entries[1].Comment = [.. "text"u8, .. fake];
        builder.Add("c.xml", s_payload);
        builder.Comment = fake;

        ZipDirectory directory = ReadDirectory(builder.Build());

        string[] expectedNames = ["a.xml", "b.xml", "c.xml"];
        CollectionAssert.AreEqual(expectedNames, directory.Entries.Select(static e => e.Name).ToArray());
    }

    [TestMethod]
    [Requirement("FR-PKG-016")]
    public void Read_CommentThatLeavesTheDirectory_IsCorrupt()
    {
        ZipBuilder builder = Archive("a.xml");
        builder.Entries[0].CentralCommentLength = 1000;

        AssertCorrupt(builder.Build(), "does not fit in the central directory");
    }

    [TestMethod]
    [Requirement("FR-PKG-017")]
    public void Read_FlagsMethodAndVersionsAreKeptAsWritten()
    {
        ZipEntryInfo entry = ReadSingle(Single(new ZipEntrySpec("a.xml", s_payload)
        {
            Flags = 0x0049,
            Method = 99,
            VersionNeeded = 63,
            VersionMadeBy = 0x0A2D,
        }));

        Assert.AreEqual((ushort)0x0049, entry.Flags);
        Assert.AreEqual((ushort)99, entry.Method);
        Assert.AreEqual((ushort)63, entry.VersionNeeded);
        Assert.AreEqual((ushort)0x0A2D, entry.VersionMadeBy);
        Assert.IsTrue(entry.IsEncrypted);
        Assert.IsTrue(entry.HasDataDescriptor);
    }

    [TestMethod]
    [Requirement("FR-PKG-017")]
    public void Read_FlagBits_TellEncryptionAndDescriptors()
    {
        Assert.IsFalse(ReadSingle(Single(new ZipEntrySpec("a.xml", s_payload) { Flags = 0 })).IsEncrypted);
        Assert.IsTrue(ReadSingle(Single(new ZipEntrySpec("a.xml", s_payload) { Flags = 0x0001 })).IsEncrypted);
        Assert.IsTrue(ReadSingle(Single(new ZipEntrySpec("a.xml", s_payload) { Flags = 0x0040 })).IsEncrypted);
        Assert.IsFalse(ReadSingle(Single(new ZipEntrySpec("a.xml", s_payload) { Flags = 0x0800 })).IsEncrypted);
        Assert.IsTrue(ReadSingle(Single(new ZipEntrySpec("a.xml", s_payload) { Flags = 0x0008 })).HasDataDescriptor);
    }

    [TestMethod]
    [Requirement("FR-PKG-017")]
    public void LastModified_DosFields_DecodeToADateTime()
    {
        ZipEntryInfo defaults = ReadSingle(Archive("a.xml"));
        ZipEntryInfo custom = ReadSingle(Single(new ZipEntrySpec("a.xml", s_payload) { DosDate = 22767, DosTime = 28078 }));
        ZipEntryInfo noDate = ReadSingle(Single(new ZipEntrySpec("a.xml", s_payload) { DosDate = 0, DosTime = 0 }));
        ZipEntryInfo badDay = ReadSingle(Single(new ZipEntrySpec("a.xml", s_payload) { DosDate = (2 << 9) | (2 << 5) | 31, DosTime = 0 }));
        ZipEntryInfo badTime = ReadSingle(Single(new ZipEntrySpec("a.xml", s_payload) { DosDate = 0x0021, DosTime = 25 << 11 }));

        Assert.AreEqual(new DateTime(1980, 1, 1, 0, 0, 0, DateTimeKind.Unspecified), defaults.LastModified);
        Assert.AreEqual(new DateTime(2024, 7, 15, 13, 45, 28, DateTimeKind.Unspecified), custom.LastModified);
        Assert.IsNull(noDate.LastModified);
        Assert.IsNull(badDay.LastModified);
        Assert.IsNull(badTime.LastModified);
    }

    [TestMethod]
    public void IsDirectory_NameEndingWithASlash_IsAFolder()
    {
        ZipDirectory directory = ReadDirectory(Archive("a/", "a/b.xml", "c").Build());

        bool[] expected = [true, false, false];
        CollectionAssert.AreEqual(expected, directory.Entries.Select(static e => e.IsDirectory).ToArray());
    }

    // ---- FR-PKG-003: the Zip64 extended information extra field ----

    [TestMethod]
    public void Read_Zip64SizesAndOffset_AreTakenFromTheExtraField()
    {
        var entry = new ZipEntrySpec("big.bin", s_payload)
        {
            Zip64 = true,
            Zip64Offset = true,
            CompressedSize = 5_000_000_000,
            UncompressedSize = 6_000_000_000,
            CentralLocalHeaderOffset = 7_000_000_000,
        };

        ZipEntryInfo info = ReadSingle(Single(entry));

        Assert.AreEqual(5_000_000_000, info.CompressedSize);
        Assert.AreEqual(6_000_000_000, info.UncompressedSize);
        Assert.AreEqual(7_000_000_000, info.LocalHeaderOffset);
        Assert.IsTrue(info.UsesZip64);
    }

    [TestMethod]
    public void Read_Zip64FieldWithOnlyTheSizes_KeepsTheOffsetOfTheHeader()
    {
        var entry = new ZipEntrySpec("a.xml", s_payload) { Zip64 = true, CompressedSize = 4_294_967_296, UncompressedSize = 4_294_967_297 };
        ZipLayout layout = Single(entry).BuildLayout();

        ZipEntryInfo info = ReadDirectory(layout.ToArray()).Entries.Single();

        Assert.AreEqual(4_294_967_296, info.CompressedSize);
        Assert.AreEqual(4_294_967_297, info.UncompressedSize);
        Assert.AreEqual(layout.Entries[0].LocalHeaderOffset, info.LocalHeaderOffset);
    }

    [TestMethod]
    public void Read_Zip64FieldWithOnlyTheOffset_KeepsTheSizesOfTheHeader()
    {
        var entry = new ZipEntrySpec("a.xml", s_payload) { Zip64Offset = true, CentralLocalHeaderOffset = 9_000_000_000 };

        ZipEntryInfo info = ReadSingle(Single(entry));

        Assert.AreEqual(9_000_000_000, info.LocalHeaderOffset);
        Assert.AreEqual(s_payload.Length, info.CompressedSize);
        Assert.AreEqual(s_payload.Length, info.UncompressedSize);
        Assert.IsTrue(info.UsesZip64);
    }

    [TestMethod]
    public void Read_Zip64FieldWithOnlyTheCompressedSize_ReadsItFromTheFirstValue()
    {
        // Only the compressed size holds the marker, so the field has exactly one value and it is the compressed size.
        var entry = new ZipEntrySpec("a.xml", s_payload) { CompressedSize = 0xFFFFFFFF, UncompressedSize = 8 };
        entry.CentralExtraFields.Add(Zip64Field(12_345_678_901));

        ZipEntryInfo info = ReadSingle(Single(entry));

        Assert.AreEqual(12_345_678_901, info.CompressedSize);
        Assert.AreEqual(8, info.UncompressedSize);
        Assert.IsTrue(info.UsesZip64);
    }

    [TestMethod]
    public void Read_Zip64FieldWithOnlyTheUncompressedSize_ReadsItFromTheFirstValue()
    {
        var entry = new ZipEntrySpec("a.xml", s_payload) { CompressedSize = 8, UncompressedSize = 0xFFFFFFFF };
        entry.CentralExtraFields.Add(Zip64Field(99_000_000_000));

        ZipEntryInfo info = ReadSingle(Single(entry));

        Assert.AreEqual(99_000_000_000, info.UncompressedSize);
        Assert.AreEqual(8, info.CompressedSize);
    }

    [TestMethod]
    public void Read_Zip64FieldLongerThanTheMarkersNeed_IgnoresTheRest()
    {
        var entry = new ZipEntrySpec("a.xml", s_payload) { Zip64 = true, CompressedSize = 5_000_000_000, UncompressedSize = 6_000_000_000 };
        entry.OmitZip64Extra = true;
        entry.CentralExtraFields.Add(Zip64Field(6_000_000_000, 5_000_000_000, 111, 222));

        ZipEntryInfo info = ReadSingle(Single(entry));

        Assert.AreEqual(6_000_000_000, info.UncompressedSize);
        Assert.AreEqual(5_000_000_000, info.CompressedSize);
    }

    [TestMethod]
    public void Read_Zip64FieldAfterOtherExtraFields_IsFound()
    {
        var entry = new ZipEntrySpec("a.xml", s_payload) { Zip64 = true, Zip64ExtraFirst = false, CompressedSize = 5_000_000_000, UncompressedSize = 6_000_000_000 };
        entry.CentralExtraFields.Add(new ZipExtraField(0x5455, [1, 2, 3, 4, 5]));
        entry.CentralExtraFields.Add(new ZipExtraField(0x7875, [9, 9]));

        ZipEntryInfo info = ReadSingle(Single(entry));

        Assert.AreEqual(5_000_000_000, info.CompressedSize);
        Assert.AreEqual(6_000_000_000, info.UncompressedSize);
    }

    [TestMethod]
    public void Read_Zip64FieldPresentWithoutMarkers_IsIgnored()
    {
        var entry = new ZipEntrySpec("a.xml", s_payload);
        entry.CentralExtraFields.Add(Zip64Field(1, 2, 3));

        ZipEntryInfo info = ReadSingle(Single(entry));

        Assert.AreEqual(s_payload.Length, info.CompressedSize);
        Assert.AreEqual(s_payload.Length, info.UncompressedSize);
        Assert.IsFalse(info.UsesZip64);
    }

    [TestMethod]
    public void Read_MarkerValuesWithoutAZip64Field_AreGenuineValues()
    {
        var entry = new ZipEntrySpec("a.xml", s_payload) { CompressedSize = 0xFFFFFFFF, UncompressedSize = 0xFFFFFFFF };

        ZipEntryInfo info = ReadSingle(Single(entry));

        Assert.AreEqual(uint.MaxValue, info.CompressedSize);
        Assert.AreEqual(uint.MaxValue, info.UncompressedSize);
        Assert.IsFalse(info.UsesZip64);
    }

    [TestMethod]
    public void Read_MarkerValuesWithATruncatedZip64Field_AreGenuineValues()
    {
        // A field whose declared size runs past the extra area is not a field; the walk ends there.
        var entry = new ZipEntrySpec("a.xml", s_payload) { CompressedSize = 0xFFFFFFFF };
        entry.CentralExtraFields.Add(new ZipExtraField(0x0001, new byte[8]) { DeclaredSize = 100 });

        ZipEntryInfo info = ReadSingle(Single(entry));

        Assert.AreEqual(uint.MaxValue, info.CompressedSize);
    }

    [TestMethod]
    public void Read_Zip64FieldShorterThanTheMarkersAnnounce_IsCorrupt()
    {
        var entry = new ZipEntrySpec("a.xml", s_payload) { Zip64 = true, OmitZip64Extra = true };
        entry.CentralExtraFields.Add(Zip64Field(5_000_000_000));

        AssertCorrupt(Single(entry).Build(), "shorter than its markers announce");
    }

    [TestMethod]
    public void Read_Zip64FieldThatLacksTheOffset_IsCorrupt()
    {
        var entry = new ZipEntrySpec("a.xml", s_payload) { Zip64Offset = true, OmitZip64Extra = true };
        entry.CentralExtraFields.Add(new ZipExtraField(0x0001, new byte[7]));

        AssertCorrupt(Single(entry).Build(), "shorter than its markers announce");
    }

    [TestMethod]
    public void Read_Zip64ValueAbove63Bits_IsCorrupt()
    {
        var entry = new ZipEntrySpec("a.xml", s_payload) { Zip64 = true, CompressedSize = ulong.MaxValue, UncompressedSize = 1 };

        AssertCorrupt(Single(entry).Build(), "no source can contain");
    }

    [TestMethod]
    public void Read_Zip64OffsetAbove63Bits_IsCorrupt()
    {
        var entry = new ZipEntrySpec("a.xml", s_payload) { CentralLocalHeaderOffset = 1UL << 63 };

        AssertCorrupt(Single(entry).Build(), "no source can contain");
    }

    [TestMethod]
    public void Read_Zip64EndRecordWithZip64Entries_ParsesBoth()
    {
        ZipBuilder builder = Archive("a.xml");
        builder.Zip64EndOfCentralDirectory = true;
        builder.Entries[0].Zip64 = true;

        ZipEntryInfo info = ReadSingle(builder);

        Assert.IsTrue(info.UsesZip64);
        Assert.AreEqual(s_payload.Length, info.CompressedSize);
        Assert.AreEqual(s_payload.Length, info.UncompressedSize);
    }

    // ---- FR-PKG-008: entries on another disk ----

    [TestMethod]
    [Requirement("FR-PKG-008")]
    public void Read_EntryOnAnotherDisk_IsRejectedAsMultiDisk()
    {
        AssertSplit(Single(new ZipEntrySpec("a.xml", s_payload) { DiskNumberStart = 1 }).Build());
    }

    [TestMethod]
    [Requirement("FR-PKG-008")]
    public void Read_DiskMarkerWithoutAZip64Field_IsRejectedAsMultiDisk()
    {
        AssertSplit(Single(new ZipEntrySpec("a.xml", s_payload) { DiskNumberStart = 0xFFFF }).Build());
    }

    [TestMethod]
    [Requirement("FR-PKG-008")]
    public void Read_DiskMarkerWithDiskZeroInTheZip64Field_IsAccepted()
    {
        var entry = new ZipEntrySpec("a.xml", s_payload) { DiskNumberStart = 0xFFFF };
        entry.CentralExtraFields.Add(new ZipExtraField(0x0001, [0, 0, 0, 0]));

        Assert.AreEqual("a.xml", ReadSingle(Single(entry)).Name);
    }

    [TestMethod]
    [Requirement("FR-PKG-008")]
    public void Read_DiskMarkerWithAnotherDiskInTheZip64Field_IsRejectedAsMultiDisk()
    {
        var entry = new ZipEntrySpec("a.xml", s_payload) { DiskNumberStart = 0xFFFF };
        entry.CentralExtraFields.Add(new ZipExtraField(0x0001, [2, 0, 0, 0]));

        AssertSplit(Single(entry).Build());
    }

    [TestMethod]
    [Requirement("FR-PKG-008")]
    public void Read_AllMarkersInTheZip64Field_ReadsTheFourValuesInOrder()
    {
        byte[] data = new byte[28];
        BinaryPrimitives.WriteUInt64LittleEndian(data, 6_000_000_000);
        BinaryPrimitives.WriteUInt64LittleEndian(data.AsSpan(8), 5_000_000_000);
        BinaryPrimitives.WriteUInt64LittleEndian(data.AsSpan(16), 7_000_000_000);
        var entry = new ZipEntrySpec("a.xml", s_payload)
        {
            CompressedSize = 0xFFFFFFFF,
            UncompressedSize = 0xFFFFFFFF,
            CentralLocalHeaderOffset = 0xFFFFFFFF,
            DiskNumberStart = 0xFFFF,
        };
        entry.CentralExtraFields.Add(new ZipExtraField(0x0001, data));

        ZipEntryInfo info = ReadSingle(Single(entry));

        Assert.AreEqual(6_000_000_000, info.UncompressedSize);
        Assert.AreEqual(5_000_000_000, info.CompressedSize);
        Assert.AreEqual(7_000_000_000, info.LocalHeaderOffset);
    }

    // ---- FR-PKG-004: names ----

    [TestMethod]
    [Requirement("FR-PKG-004")]
    public void Read_Utf8FlagWithValidUtf8_DecodesAsUtf8WithoutADiagnostic()
    {
        var entry = new ZipEntrySpec("ppt/slides/für-中.xml", s_payload) { NameIsUtf8 = true };
        var sink = new CollectingDiagnosticsSink();

        ZipEntryInfo info = ReadSingle(Single(entry), sink);

        Assert.AreEqual("ppt/slides/für-中.xml", info.Name);
        Assert.AreEqual(ZipNameSource.Utf8Flag, info.NameSource);
        Assert.IsEmpty(sink.Diagnostics);
    }

    [TestMethod]
    [Requirement("FR-PKG-004")]
    public void Read_Utf8FlagWithAsciiName_IsAnUtf8Name()
    {
        ZipEntryInfo info = ReadSingle(Single(new ZipEntrySpec("a.xml", s_payload) { Flags = 0x0800 }));

        Assert.AreEqual("a.xml", info.Name);
        Assert.AreEqual(ZipNameSource.Utf8Flag, info.NameSource);
    }

    [TestMethod]
    [Requirement("FR-PKG-004")]
    public void Read_Utf8FlagWithInvalidUtf8_FallsBackToCodePage437AndReports()
    {
        var sink = new CollectingDiagnosticsSink();
        var entry = new ZipEntrySpec([(byte)'a', 0xC3, (byte)'.', (byte)'x'], s_payload) { Flags = 0x0800 };

        ZipEntryInfo info = ReadSingle(Single(entry), sink);

        Assert.AreEqual("a├.x", info.Name);
        Assert.AreEqual(ZipNameSource.Cp437, info.NameSource);
        Assert.AreEqual("PS0602", sink.Diagnostics.Single().Code.Value);
    }

    [TestMethod]
    [Requirement("FR-PKG-004")]
    public void Read_NoFlagAndHighBytes_DecodesAsCodePage437AndReportsPs0602()
    {
        var sink = new CollectingDiagnosticsSink();
        var entry = new ZipEntrySpec([(byte)'c', (byte)'a', (byte)'f', 0x82, (byte)'.', (byte)'x', (byte)'m', (byte)'l'], s_payload);
        ZipLayout layout = Single(entry).BuildLayout();

        ZipEntryInfo info = ReadDirectory(layout.ToArray(), sink).Entries.Single();

        Assert.AreEqual("café.xml", info.Name);
        Assert.AreEqual(ZipNameSource.Cp437, info.NameSource);
        Diagnostic diagnostic = sink.Diagnostics.Single();
        Assert.AreEqual("PS0602", diagnostic.Code.Value);
        Assert.AreEqual(DiagnosticSeverity.Info, diagnostic.Severity);
        Assert.AreEqual(layout.Entries[0].CentralHeaderOffset, diagnostic.Location?.ByteOffset);
        Assert.AreEqual("café.xml", diagnostic.Location?.PartName);
    }

    [TestMethod]
    [Requirement("FR-PKG-004")]
    public void Read_EveryHighByte_DecodesLikeCodePage437()
    {
        byte[] high = [.. Enumerable.Range(0x80, 0x80).Select(static i => (byte)i)];
        Encoding oracle = CodePagesEncodingProvider.Instance.GetEncoding(437)!;

        ZipEntryInfo info = ReadSingle(Single(new ZipEntrySpec(high, s_payload)));

        Assert.AreEqual(oracle.GetString(high), info.Name);
        Assert.AreEqual(128, info.Name.Distinct().Count(), "Every byte maps to its own character.");
    }

    [TestMethod]
    [Requirement("FR-PKG-004")]
    public void DecodeCp437_AsciiAndControlBytes_StayAsTheyAre()
    {
        byte[] low = [.. Enumerable.Range(0, 0x80).Select(static i => (byte)i)];

        string text = ZipNameDecoder.DecodeCp437(low);

        Assert.AreEqual(128, text.Length);
        for (int i = 0; i < 128; i++)
        {
            Assert.AreEqual((char)i, text[i]);
        }
    }

    [TestMethod]
    [Requirement("FR-PKG-004")]
    public void DecodeCp437_LongName_UsesTheHeapPath()
    {
        byte[] bytes = [.. Enumerable.Repeat((byte)0x82, 5000)];

        string text = ZipNameDecoder.DecodeCp437(bytes);

        Assert.AreEqual(new string('é', 5000), text);
    }

    [TestMethod]
    [Requirement("FR-PKG-004")]
    public void Read_AsciiNames_ReportNothing()
    {
        var sink = new CollectingDiagnosticsSink();

        ReadDirectory(Archive("a.xml", "b/c.rels", "[Content_Types].xml").Build(), sink);

        Assert.IsEmpty(sink.Diagnostics);
    }

    [TestMethod]
    [Requirement("FR-PKG-004")]
    public void Read_SeveralNonUtf8Names_EachIsReported()
    {
        var sink = new CollectingDiagnosticsSink();
        var builder = new ZipBuilder();
        builder.Add(new ZipEntrySpec([0x82, (byte)'1'], s_payload));
        builder.Add(new ZipEntrySpec([0x82, (byte)'2'], s_payload));
        builder.Add(new ZipEntrySpec("plain", s_payload));

        ReadDirectory(builder.Build(), sink);

        Assert.AreEqual(2, sink.Diagnostics.Count);
        string[] expected = ["é1", "é2"];
        CollectionAssert.AreEquivalent(expected, sink.Diagnostics.Select(static d => d.Location?.PartName).ToArray());
    }

    [TestMethod]
    [Requirement("FR-PKG-004")]
    public void Read_ValidUnicodePathField_SuppliesTheName()
    {
        byte[] headerName = [(byte)'c', 0x82, (byte)'.', (byte)'x'];
        var entry = new ZipEntrySpec(headerName, s_payload);
        entry.CentralExtraFields.Add(UnicodePathField(headerName, "c中.xml"));
        var sink = new CollectingDiagnosticsSink();

        ZipEntryInfo info = ReadSingle(Single(entry), sink);

        Assert.AreEqual("c中.xml", info.Name);
        Assert.AreEqual(ZipNameSource.UnicodePathField, info.NameSource);
        Assert.IsEmpty(sink.Diagnostics);
    }

    [TestMethod]
    [Requirement("FR-PKG-004")]
    public void Read_UnicodePathFieldWithABadCrc_IsIgnored()
    {
        byte[] headerName = [(byte)'c', 0x82, (byte)'.', (byte)'x'];
        var entry = new ZipEntrySpec(headerName, s_payload);
        entry.CentralExtraFields.Add(UnicodePathField(headerName, "c中.xml", crc: ZipCrc32.Compute(headerName) ^ 1));
        var sink = new CollectingDiagnosticsSink();

        ZipEntryInfo info = ReadSingle(Single(entry), sink);

        Assert.AreEqual("cé.x", info.Name);
        Assert.AreEqual(ZipNameSource.Cp437, info.NameSource);
        Assert.AreEqual("PS0602", sink.Diagnostics.Single().Code.Value);
    }

    [TestMethod]
    [Requirement("FR-PKG-004")]
    public void Read_UnicodePathFieldOfAnotherVersion_IsIgnored()
    {
        byte[] headerName = [(byte)'c', 0x82, (byte)'.', (byte)'x'];
        var entry = new ZipEntrySpec(headerName, s_payload);
        entry.CentralExtraFields.Add(UnicodePathField(headerName, "c中.xml", version: 2));

        Assert.AreEqual(ZipNameSource.Cp437, ReadSingle(Single(entry)).NameSource);
    }

    [TestMethod]
    [Requirement("FR-PKG-004")]
    public void Read_UnicodePathFieldWithInvalidUtf8OrNoName_IsIgnored()
    {
        byte[] headerName = [(byte)'c', 0x82];
        var invalid = new ZipEntrySpec(headerName, s_payload);
        byte[] data = new byte[7];
        data[0] = 1;
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(1), ZipCrc32.Compute(headerName));
        data[5] = 0xC3;
        data[6] = 0x28;
        invalid.CentralExtraFields.Add(new ZipExtraField(0x7075, data));
        var empty = new ZipEntrySpec(headerName, s_payload);
        empty.CentralExtraFields.Add(UnicodePathField(headerName, string.Empty));
        var tooShort = new ZipEntrySpec(headerName, s_payload);
        tooShort.CentralExtraFields.Add(new ZipExtraField(0x7075, [1, 2, 3]));

        Assert.AreEqual(ZipNameSource.Cp437, ReadSingle(Single(invalid)).NameSource);
        Assert.AreEqual(ZipNameSource.Cp437, ReadSingle(Single(empty)).NameSource);
        Assert.AreEqual(ZipNameSource.Cp437, ReadSingle(Single(tooShort)).NameSource);
    }

    [TestMethod]
    [Requirement("FR-PKG-004")]
    public void Read_SecondUnicodePathFieldWhenTheFirstIsInvalid_IsUsed()
    {
        byte[] headerName = [(byte)'c', 0x82];
        var entry = new ZipEntrySpec(headerName, s_payload);
        entry.CentralExtraFields.Add(UnicodePathField(headerName, "bad", crc: 1));
        entry.CentralExtraFields.Add(UnicodePathField(headerName, "good"));

        Assert.AreEqual("good", ReadSingle(Single(entry)).Name);
    }

    [TestMethod]
    [Requirement("FR-PKG-004")]
    public void Read_UnicodePathFieldAlongsideValidUtf8Flag_TheHeaderNameWins()
    {
        byte[] headerName = Encoding.UTF8.GetBytes("hé.xml");
        var entry = new ZipEntrySpec(headerName, s_payload) { Flags = 0x0800 };
        entry.CentralExtraFields.Add(UnicodePathField(headerName, "other.xml"));

        ZipEntryInfo info = ReadSingle(Single(entry));

        Assert.AreEqual("hé.xml", info.Name);
        Assert.AreEqual(ZipNameSource.Utf8Flag, info.NameSource);
    }

    [TestMethod]
    [Requirement("FR-PKG-004")]
    public void Read_UnicodePathFieldWithAnAsciiHeaderName_SuppliesTheName()
    {
        byte[] headerName = "x.xml"u8.ToArray();
        var entry = new ZipEntrySpec(headerName, s_payload);
        entry.CentralExtraFields.Add(UnicodePathField(headerName, "中.xml"));

        Assert.AreEqual("中.xml", ReadSingle(Single(entry)).Name);
    }

    [TestMethod]
    [Requirement("FR-PKG-004")]
    public void Read_UnicodePathFieldAfterAnotherField_IsFound()
    {
        byte[] headerName = [0x82];
        var entry = new ZipEntrySpec(headerName, s_payload);
        entry.CentralExtraFields.Add(new ZipExtraField(0x5455, [1, 2, 3, 4, 5]));
        entry.CentralExtraFields.Add(UnicodePathField(headerName, "中"));

        Assert.AreEqual("中", ReadSingle(Single(entry)).Name);
    }

    [TestMethod]
    [Requirement("FR-PKG-004")]
    public void Read_EmptyName_IsAnEmptyString()
    {
        ZipEntryInfo info = ReadSingle(Single(new ZipEntrySpec(string.Empty, s_payload)));

        Assert.AreEqual(string.Empty, info.Name);
        Assert.IsFalse(info.IsDirectory);
    }

    // ---- FR-PKG-031: the entry-count limit comes first ----

    [TestMethod]
    [Requirement("FR-PKG-031")]
    public void Read_MoreEntriesThanMaxPackageEntries_FailsWithTheLimit()
    {
        byte[] archive = Archive("a.xml", "b.xml", "c.xml").Build();
        ResourceLimits limits = ResourceLimits.Server with { MaxPackageEntries = 2 };
        var sink = new CollectingDiagnosticsSink();

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => ReadDirectory(archive, sink, limits));

        Assert.AreEqual("PS0511", exception.Code.Value);
        Assert.AreEqual(LimitIds.MaxPackageEntries, exception.LimitId);
        Assert.AreEqual(2, exception.ConfiguredValue);
        Assert.AreEqual(3, exception.ObservedValue);
        Assert.IsNotEmpty(sink.Diagnostics);
    }

    [TestMethod]
    [Requirement("FR-PKG-031")]
    public void Read_EntriesAtMaxPackageEntries_AreAccepted()
    {
        ResourceLimits limits = ResourceLimits.Server with { MaxPackageEntries = 3 };

        Assert.AreEqual(3, ReadDirectory(Archive("a.xml", "b.xml", "c.xml").Build(), limits: limits).Entries.Length);
    }

    [TestMethod]
    [Requirement("FR-PKG-031")]
    public void Read_LimitIsCheckedBeforeAnyHeaderIsRead()
    {
        // The first header is damaged. With the limit exceeded the limit is what fails, because no header is looked at; with room under the
        // limit the damaged header is found.
        ZipBuilder builder = Archive("a.xml", "b.xml", "c.xml");
        ZipLayout layout = builder.BuildLayout();
        byte[] archive = layout.ToArray();
        archive[layout.CentralDirectoryOffset] = 0;
        ResourceLimits tight = ResourceLimits.Server with { MaxPackageEntries = 2 };

        Assert.ThrowsExactly<ResourceLimitExceededException>(() => ReadDirectory(archive, limits: tight));
        Assert.ThrowsExactly<CorruptDocumentException>(() => ReadDirectory(archive));
    }

    [TestMethod]
    [Requirement("FR-PKG-031")]
    public void Read_Zip64ArchiveAboveTheUntrustedPresetLimit_FailsWithTheLimit()
    {
        var builder = new ZipBuilder { Zip64EndOfCentralDirectory = true };
        for (int i = 0; i < 10_001; i++)
        {
            builder.Add("p" + i, []);
        }

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => ReadDirectory(builder.Build(), limits: ResourceLimits.Untrusted));

        Assert.AreEqual(LimitIds.MaxPackageEntries, exception.LimitId);
    }

    [TestMethod]
    public void Read_CancelledOperation_StopsTheParse()
    {
        var builder = new ZipBuilder();
        for (int i = 0; i < 3000; i++)
        {
            builder.Add("e" + i, []);
        }

        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        using var stream = new MemoryStream(builder.Build());
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()), cancellation: cancellation.Token);

        Assert.Throws<OperationCanceledException>(() => ZipDirectory.Read(stream, scope));
    }

    // ---- Corrupt headers ----

    [TestMethod]
    [Requirement("FR-PKG-030")]
    public void Read_WrongHeaderSignature_IsCorrupt()
    {
        ZipLayout layout = Archive("a.xml", "b.xml").BuildLayout();
        byte[] archive = layout.ToArray();
        archive[layout.Entries[1].CentralHeaderOffset + 2] = 0x09;

        AssertCorrupt(archive, "wrong signature");
    }

    [TestMethod]
    [Requirement("FR-PKG-030")]
    public void Read_NameLengthThatLeavesTheDirectory_IsCorrupt()
    {
        ZipBuilder builder = Archive("a.xml");
        builder.Entries[0].CentralNameLength = 60_000;

        AssertCorrupt(builder.Build(), "does not fit in the central directory");
    }

    [TestMethod]
    [Requirement("FR-PKG-030")]
    public void Read_ExtraLengthThatLeavesTheDirectory_IsCorrupt()
    {
        ZipBuilder builder = Archive("a.xml");
        builder.Entries[0].CentralExtraLength = 60_000;

        AssertCorrupt(builder.Build(), "does not fit in the central directory");
    }

    [TestMethod]
    [Requirement("FR-PKG-030")]
    public void Read_DirectoryShorterThanTheSecondHeader_IsCorrupt()
    {
        // Two headers of 66 bytes; the directory size claims 122, enough for the count (2 times 46) but not for the second header.
        ZipBuilder builder = Archive("aaaaaaaaaaaaaaaaaaaa", "bbbbbbbbbbbbbbbbbbbb");
        builder.EndCentralDirectorySize = 122;

        AssertCorrupt(builder.Build(), "does not fit in the central directory");
    }

    [TestMethod]
    [Requirement("FR-PKG-030")]
    public void Read_DirectoryEndingInsideTheSecondFixedPart_IsCorrupt()
    {
        ZipBuilder builder = Archive("aaaaaaaaaaaaaaaaaaaa", "bbbbbbbbbbbbbbbbbbbb");
        builder.EndCentralDirectorySize = 96;

        AssertCorrupt(builder.Build(), "ends inside a file header");
    }

    [TestMethod]
    [Requirement("FR-PKG-030")]
    public void Read_MutatedDirectoryBytes_FailOnlyWithSpecifiedExceptions()
    {
        ZipBuilder builder = new();
        for (int i = 0; i < 12; i++)
        {
            var entry = new ZipEntrySpec("dir" + i + "/entry" + i + ".xml", s_payload) { Comment = new byte[i * 5] };
            if (i % 3 == 0)
            {
                entry.Zip64 = true;
            }

            if (i % 4 == 0)
            {
                entry.CentralExtraFields.Add(UnicodePathField(entry.NameBytes, "u" + i));
            }

            builder.Add(entry);
        }

        ZipLayout layout = builder.BuildLayout();
        byte[] original = layout.ToArray();
        int directoryStart = (int)layout.CentralDirectoryOffset;
        int directoryEnd = directoryStart + (int)layout.CentralDirectoryLength;
        var random = new Random(61);
        for (int iteration = 0; iteration < 3000; iteration++)
        {
            byte[] mutated = (byte[])original.Clone();
            int changes = random.Next(1, 5);
            for (int c = 0; c < changes; c++)
            {
                mutated[random.Next(directoryStart, directoryEnd)] = (byte)random.Next(256);
            }

            try
            {
                ZipDirectory directory = ReadDirectory(mutated);
                Assert.AreEqual(12, directory.Entries.Length);
            }
            catch (CorruptDocumentException)
            {
            }
            catch (UnsupportedFormatException)
            {
            }
            catch (ResourceLimitExceededException)
            {
            }
        }
    }
}
