// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using PowerSharp.Testing.Builders;

namespace PowerSharp.Testing.Tests.Builders;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TST-321")]
[Requirement("TR-TST-010")]
public sealed class ZipBuilderTests
{
    private static readonly byte[] s_hello = "hello"u8.ToArray();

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

    private static byte[] Slice(byte[] bytes, long offset, int length)
    {
        return bytes.AsSpan((int)offset, length).ToArray();
    }

    private static ZipArchive Open(byte[] bytes)
    {
        return new(new MemoryStream(bytes), ZipArchiveMode.Read);
    }

    private static byte[] ReadEntry(ZipArchiveEntry entry)
    {
        using Stream stream = entry.Open();
        using MemoryStream copy = new();
        stream.CopyTo(copy);
        return copy.ToArray();
    }

    // ---- CRC-32 ----

    [TestMethod]
    public void Compute_CheckString_ReturnsTheStandardCheckValue()
    {
        Assert.AreEqual(0xCBF43926u, ZipCrc32.Compute("123456789"u8));
    }

    [TestMethod]
    public void Compute_Empty_ReturnsZero()
    {
        Assert.AreEqual(0u, ZipCrc32.Compute([]));
    }

    [TestMethod]
    public void Update_InTwoParts_EqualsTheWholeChecksum()
    {
        uint part = ZipCrc32.Update(ZipCrc32.Compute("1234"u8), "56789"u8);

        Assert.AreEqual(0xCBF43926u, part);
    }

    // ---- Exact bytes of a valid archive ----

    [TestMethod]
    public void Build_OneStoredEntry_WritesExactlyTheBytesOfAppNote()
    {
        byte[] actual = new ZipBuilder().Add("a.txt", s_hello).Build();

        byte[] expected = Convert.FromHexString(
            "504B0304" + "0A00" + "0000" + "0000" + "0000" + "2100" + "86A61036" + "05000000" + "05000000" + "0500" + "0000" +
            "612E747874" + "68656C6C6F" +
            "504B0102" + "1400" + "0A00" + "0000" + "0000" + "0000" + "2100" + "86A61036" + "05000000" + "05000000" + "0500" +
            "0000" + "0000" + "0000" + "0000" + "00000000" + "00000000" + "612E747874" +
            "504B0506" + "0000" + "0000" + "0100" + "0100" + "33000000" + "28000000" + "0000");
        CollectionAssert.AreEqual(expected, actual);
    }

    [TestMethod]
    public void Build_Empty_IsJustAnEndRecordThatZipArchiveAccepts()
    {
        byte[] actual = new ZipBuilder().Build();

        CollectionAssert.AreEqual(Convert.FromHexString("504B0506" + "000000000000000000000000000000000000"), actual);
        using ZipArchive archive = Open(actual);
        Assert.IsEmpty(archive.Entries);
    }

    [TestMethod]
    public void BuildLayout_TwoEntries_ReportsTheOffsetsOfEveryStructure()
    {
        ZipLayout layout = new ZipBuilder().Add("a", s_hello).Add("bb", "xyz"u8.ToArray()).BuildLayout();

        Assert.AreEqual(0L, layout.Entries[0].LocalHeaderOffset);
        Assert.AreEqual(31L, layout.Entries[0].LocalHeaderLength);
        Assert.AreEqual(31L, layout.Entries[0].DataOffset);
        Assert.AreEqual(36L, layout.Entries[1].LocalHeaderOffset);
        Assert.AreEqual(layout.Entries[1].DataOffset + 3, layout.CentralDirectoryOffset);
        Assert.AreEqual(layout.Entries[0].CentralHeaderOffset + layout.Entries[0].CentralHeaderLength, layout.Entries[1].CentralHeaderOffset);
        Assert.AreEqual(layout.CentralDirectoryOffset + layout.CentralDirectoryLength, layout.EndOfCentralDirectoryOffset);
        Assert.AreEqual(layout.EndOfCentralDirectoryOffset + 22, layout.ToArray().Length);
    }

    [TestMethod]
    public void Build_StoredAndDeflatedEntries_ZipArchiveReadsThemBack()
    {
        byte[] text = Encoding.ASCII.GetBytes(string.Concat(Enumerable.Repeat("PowerSharp ", 500)));
        byte[] archiveBytes = new ZipBuilder()
            .Add(new ZipEntrySpec("stored.txt", text))
            .Add(new ZipEntrySpec("deflated.txt", text) { Method = ZipEntrySpec.MethodDeflate })
            .Add(new ZipEntrySpec("blocks.txt", text) { Method = ZipEntrySpec.MethodDeflate, DeflateMode = ZipDeflateMode.StoredBlocks })
            .Add(new ZipEntrySpec("empty.txt", []) { Method = ZipEntrySpec.MethodDeflate })
            .Build();

        using ZipArchive archive = Open(archiveBytes);

        Assert.HasCount(4, archive.Entries);
        CollectionAssert.AreEqual(text, ReadEntry(archive.GetEntry("stored.txt")!));
        CollectionAssert.AreEqual(text, ReadEntry(archive.GetEntry("deflated.txt")!));
        CollectionAssert.AreEqual(text, ReadEntry(archive.GetEntry("blocks.txt")!));
        Assert.AreEqual(0, ReadEntry(archive.GetEntry("empty.txt")!).Length);
        Assert.IsLessThan(text.Length, archive.GetEntry("deflated.txt")!.CompressedLength);
        Assert.AreEqual(text.Length, archive.GetEntry("deflated.txt")!.Length);
    }

    [TestMethod]
    public void Build_StoredBlocksDeflate_WritesTheStoredBlockHeader()
    {
        ZipLayout layout = new ZipBuilder()
            .Add(new ZipEntrySpec("a", s_hello) { Method = ZipEntrySpec.MethodDeflate, DeflateMode = ZipDeflateMode.StoredBlocks })
            .BuildLayout();

        byte[] payload = Slice(layout.ToArray(), layout.Entries[0].DataOffset, (int)layout.Entries[0].DataLength);

        CollectionAssert.AreEqual(Convert.FromHexString("0105" + "00FAFF" + "68656C6C6F"), payload);
    }

    [TestMethod]
    public void Build_StoredBlocksDeflateOver64KiB_SplitsIntoBlocksAndStaysReadable()
    {
        byte[] data = new byte[70000];
        new Random(1).NextBytes(data);
        ZipLayout layout = new ZipBuilder()
            .Add(new ZipEntrySpec("big", data) { Method = ZipEntrySpec.MethodDeflate, DeflateMode = ZipDeflateMode.StoredBlocks })
            .BuildLayout();
        byte[] bytes = layout.ToArray();
        long payload = layout.Entries[0].DataOffset;

        Assert.AreEqual(0, bytes[payload]);
        Assert.AreEqual((ushort)0xFFFF, U16(bytes, payload + 1));
        Assert.AreEqual(1, bytes[payload + 5 + 0xFFFF]);
        Assert.AreEqual(70000 + 10, layout.Entries[0].DataLength);
        using ZipArchive archive = Open(bytes);
        CollectionAssert.AreEqual(data, ReadEntry(archive.GetEntry("big")!));
    }

    [TestMethod]
    public void Build_NonAsciiStringName_SetsBit11AndZipArchiveDecodesIt()
    {
        ZipLayout layout = new ZipBuilder().Add("café/日.txt", s_hello).Add("plain", s_hello).BuildLayout();
        byte[] bytes = layout.ToArray();

        Assert.AreEqual((ushort)0x0800, U16(bytes, layout.Entries[0].LocalHeaderOffset + 6));
        Assert.AreEqual((ushort)0x0800, U16(bytes, layout.Entries[0].CentralHeaderOffset + 8));
        Assert.AreEqual((ushort)0, U16(bytes, layout.Entries[1].LocalHeaderOffset + 6));
        using ZipArchive archive = Open(bytes);
        Assert.AreEqual("café/日.txt", archive.Entries[0].FullName);
    }

    [TestMethod]
    public void Build_ArchiveAndEntryComments_AreWrittenAndRead()
    {
        byte[] bytes = new ZipBuilder
        {
            Comment = "archive note"u8.ToArray(),
        }.Add(new ZipEntrySpec("a", s_hello) { Comment = "entry note"u8.ToArray() }).Build();

        using ZipArchive archive = Open(bytes);

        Assert.AreEqual("entry note", archive.Entries[0].Comment);
        Assert.AreEqual("archive note", Encoding.ASCII.GetString(bytes.AsSpan(bytes.Length - 12)));
        Assert.AreEqual((ushort)12, U16(bytes, bytes.Length - 14));
    }

    // ---- Names ----

    [TestMethod]
    public void Build_RawNameBytes_AreWrittenVerbatimInBothHeaders()
    {
        byte[] name = [0x2E, 0x2E, 0x2F, 0xFF, 0xFE, 0x00, 0x5C, 0x78];
        ZipLayout layout = new ZipBuilder().Add(new ZipEntrySpec(name, s_hello)).BuildLayout();
        byte[] bytes = layout.ToArray();

        Assert.AreEqual((ushort)8, U16(bytes, layout.Entries[0].LocalHeaderOffset + 26));
        CollectionAssert.AreEqual(name, Slice(bytes, layout.Entries[0].LocalHeaderOffset + 30, 8));
        CollectionAssert.AreEqual(name, Slice(bytes, layout.Entries[0].CentralHeaderOffset + 46, 8));
    }

    [TestMethod]
    public void Build_CentralNameDiffersFromLocalName_WritesBoth()
    {
        ZipLayout layout = new ZipBuilder()
            .Add(new ZipEntrySpec("local.txt", s_hello) { CentralNameBytes = "central.txt"u8.ToArray() })
            .BuildLayout();
        byte[] bytes = layout.ToArray();

        CollectionAssert.AreEqual("local.txt"u8.ToArray(), Slice(bytes, layout.Entries[0].LocalHeaderOffset + 30, 9));
        Assert.AreEqual((ushort)11, U16(bytes, layout.Entries[0].CentralHeaderOffset + 28));
        CollectionAssert.AreEqual("central.txt"u8.ToArray(), Slice(bytes, layout.Entries[0].CentralHeaderOffset + 46, 11));
        using ZipArchive archive = Open(bytes);
        Assert.AreEqual("central.txt", archive.Entries[0].FullName);
    }

    [TestMethod]
    public void Build_LengthOverrides_AreWrittenWithoutChangingTheContent()
    {
        ZipLayout layout = new ZipBuilder()
            .Add(new ZipEntrySpec("abc", s_hello) { LocalNameLength = 200, CentralNameLength = 7, CentralCommentLength = 9, CentralExtraLength = 3, LocalExtraLength = 4 })
            .BuildLayout();
        byte[] bytes = layout.ToArray();
        long local = layout.Entries[0].LocalHeaderOffset;
        long central = layout.Entries[0].CentralHeaderOffset;

        Assert.AreEqual((ushort)200, U16(bytes, local + 26));
        Assert.AreEqual((ushort)4, U16(bytes, local + 28));
        Assert.AreEqual((ushort)7, U16(bytes, central + 28));
        Assert.AreEqual((ushort)3, U16(bytes, central + 30));
        Assert.AreEqual((ushort)9, U16(bytes, central + 32));
        Assert.AreEqual(3L, layout.Entries[0].LocalHeaderLength - 30);
    }

    // ---- Forced fields ----

    [TestMethod]
    public void Build_ForcedCrcAndSizes_AreWrittenToBothHeadersAtTheirOffsets()
    {
        ZipLayout layout = new ZipBuilder()
            .Add(new ZipEntrySpec("a", s_hello) { Crc32 = 0xDEADBEEF, CompressedSize = 0x11223344, UncompressedSize = 7 })
            .BuildLayout();
        byte[] bytes = layout.ToArray();
        long local = layout.Entries[0].LocalHeaderOffset;
        long central = layout.Entries[0].CentralHeaderOffset;

        CollectionAssert.AreEqual(new byte[] { 0xEF, 0xBE, 0xAD, 0xDE }, Slice(bytes, local + 14, 4));
        CollectionAssert.AreEqual(new byte[] { 0x44, 0x33, 0x22, 0x11 }, Slice(bytes, local + 18, 4));
        Assert.AreEqual(7u, U32(bytes, local + 22));
        CollectionAssert.AreEqual(new byte[] { 0xEF, 0xBE, 0xAD, 0xDE }, Slice(bytes, central + 16, 4));
        CollectionAssert.AreEqual(new byte[] { 0x44, 0x33, 0x22, 0x11 }, Slice(bytes, central + 20, 4));
        Assert.AreEqual(7u, U32(bytes, central + 24));
        Assert.AreEqual(5L, layout.Entries[0].DataLength);
    }

    [TestMethod]
    public void Build_LocalOverrides_LeaveTheCentralDirectoryComputed()
    {
        ZipLayout layout = new ZipBuilder()
            .Add(new ZipEntrySpec("a", s_hello) { LocalCrc32 = 1, LocalCompressedSize = 2, LocalUncompressedSize = 3 })
            .BuildLayout();
        byte[] bytes = layout.ToArray();
        long local = layout.Entries[0].LocalHeaderOffset;
        long central = layout.Entries[0].CentralHeaderOffset;

        Assert.AreEqual(1u, U32(bytes, local + 14));
        Assert.AreEqual(2u, U32(bytes, local + 18));
        Assert.AreEqual(3u, U32(bytes, local + 22));
        Assert.AreEqual(0x3610A686u, U32(bytes, central + 16));
        Assert.AreEqual(5u, U32(bytes, central + 20));
        Assert.AreEqual(5u, U32(bytes, central + 24));
    }

    [TestMethod]
    public void Build_ForcedMethodFlagsAndVersions_AreWrittenEvenWhenInconsistent()
    {
        ZipLayout layout = new ZipBuilder()
            .Add(new ZipEntrySpec("a", s_hello)
            {
                Method = 99,
                CentralMethod = 12,
                Flags = 0x0001,
                CentralFlags = 0x2041,
                VersionNeeded = 63,
                CentralVersionNeeded = 20,
                VersionMadeBy = 0x0314,
                DosTime = 0x7BEF,
                DosDate = 0x5A21,
                InternalAttributes = 1,
                ExternalAttributes = 0x81A40000,
                DiskNumberStart = 3,
            })
            .BuildLayout();
        byte[] bytes = layout.ToArray();
        long local = layout.Entries[0].LocalHeaderOffset;
        long central = layout.Entries[0].CentralHeaderOffset;

        Assert.AreEqual((ushort)63, U16(bytes, local + 4));
        Assert.AreEqual((ushort)1, U16(bytes, local + 6));
        Assert.AreEqual((ushort)99, U16(bytes, local + 8));
        Assert.AreEqual((ushort)0x7BEF, U16(bytes, local + 10));
        Assert.AreEqual((ushort)0x5A21, U16(bytes, local + 12));
        Assert.AreEqual((ushort)0x0314, U16(bytes, central + 4));
        Assert.AreEqual((ushort)20, U16(bytes, central + 6));
        Assert.AreEqual((ushort)0x2041, U16(bytes, central + 8));
        Assert.AreEqual((ushort)12, U16(bytes, central + 10));
        Assert.AreEqual((ushort)3, U16(bytes, central + 34));
        Assert.AreEqual((ushort)1, U16(bytes, central + 36));
        Assert.AreEqual(0x81A40000u, U32(bytes, central + 38));
    }

    [TestMethod]
    public void Build_CompressedDataOverride_ReplacesThePayload()
    {
        ZipLayout layout = new ZipBuilder()
            .Add(new ZipEntrySpec("a", s_hello) { Method = ZipEntrySpec.MethodDeflate, CompressedData = [0xFF, 0xFF, 0xFF] })
            .BuildLayout();
        byte[] bytes = layout.ToArray();

        CollectionAssert.AreEqual(new byte[] { 0xFF, 0xFF, 0xFF }, Slice(bytes, layout.Entries[0].DataOffset, 3));
        Assert.AreEqual(3u, U32(bytes, layout.Entries[0].CentralHeaderOffset + 20));
        Assert.AreEqual(5u, U32(bytes, layout.Entries[0].CentralHeaderOffset + 24));
    }

    [TestMethod]
    public void Build_SizeAbove32BitsWithoutZip64_IsTruncatedToTheLowWord()
    {
        ZipLayout layout = new ZipBuilder()
            .Add(new ZipEntrySpec("a", s_hello) { CompressedSize = 0x1_0000_0005UL })
            .BuildLayout();

        Assert.AreEqual(5u, U32(layout.ToArray(), layout.Entries[0].CentralHeaderOffset + 20));
    }

    // ---- Extra fields ----

    [TestMethod]
    public void Build_ExtraFields_AreWrittenInOrderToTheirOwnHeader()
    {
        ZipEntrySpec spec = new("a", s_hello);
        spec.LocalExtraFields.Add(new ZipExtraField(0x7075, [1, 2, 3]));
        spec.CentralExtraFields.Add(new ZipExtraField(0xCAFE, [9]));
        spec.CentralExtraFields.Add(ZipExtraField.Raw([0xAA, 0xBB, 0xCC]));
        ZipLayout layout = new ZipBuilder().Add(spec).BuildLayout();
        byte[] bytes = layout.ToArray();
        long local = layout.Entries[0].LocalHeaderOffset;
        long central = layout.Entries[0].CentralHeaderOffset;

        Assert.AreEqual((ushort)7, U16(bytes, local + 28));
        CollectionAssert.AreEqual(Convert.FromHexString("7570" + "0300" + "010203"), Slice(bytes, local + 31, 7));
        Assert.AreEqual((ushort)8, U16(bytes, central + 30));
        CollectionAssert.AreEqual(Convert.FromHexString("FECA" + "0100" + "09" + "AABBCC"), Slice(bytes, central + 47, 8));
    }

    [TestMethod]
    public void Build_ExtraFieldWithWrongDeclaredSize_WritesTheDeclaredSize()
    {
        ZipEntrySpec spec = new("a", s_hello);
        spec.LocalExtraFields.Add(new ZipExtraField(0x1234, [1, 2]) { DeclaredSize = 0x00FF });
        ZipLayout layout = new ZipBuilder().Add(spec).BuildLayout();
        byte[] bytes = layout.ToArray();

        CollectionAssert.AreEqual(Convert.FromHexString("3412" + "FF00" + "0102"), Slice(bytes, layout.Entries[0].LocalHeaderOffset + 31, 6));
    }

    // ---- Data descriptors ----

    [TestMethod]
    public void Build_DataDescriptor_ZeroesTheLocalHeaderAndAppendsTheDescriptor()
    {
        ZipLayout layout = new ZipBuilder().Add(new ZipEntrySpec("a", s_hello) { DataDescriptor = true }).BuildLayout();
        byte[] bytes = layout.ToArray();
        long local = layout.Entries[0].LocalHeaderOffset;
        long descriptor = layout.Entries[0].DescriptorOffset;

        Assert.AreEqual((ushort)0x0008, U16(bytes, local + 6));
        Assert.AreEqual((ushort)20, U16(bytes, local + 4));
        CollectionAssert.AreEqual(new byte[12], Slice(bytes, local + 14, 12));
        Assert.AreEqual(layout.Entries[0].DataOffset + 5, descriptor);
        CollectionAssert.AreEqual(Convert.FromHexString("504B0708" + "86A61036" + "05000000" + "05000000"), Slice(bytes, descriptor, 16));
        Assert.AreEqual(16L, layout.Entries[0].DescriptorLength);
        Assert.AreEqual(0x3610A686u, U32(bytes, layout.Entries[0].CentralHeaderOffset + 16));
        using ZipArchive archive = Open(bytes);
        CollectionAssert.AreEqual(s_hello, ReadEntry(archive.Entries[0]));
    }

    [TestMethod]
    public void Build_DescriptorWithoutSignature_Has12Bytes()
    {
        ZipLayout layout = new ZipBuilder()
            .Add(new ZipEntrySpec("a", s_hello) { DataDescriptor = true, DescriptorSignature = false })
            .BuildLayout();

        Assert.AreEqual(12L, layout.Entries[0].DescriptorLength);
        CollectionAssert.AreEqual(
            Convert.FromHexString("86A61036" + "05000000" + "05000000"),
            Slice(layout.ToArray(), layout.Entries[0].DescriptorOffset, 12));
    }

    [TestMethod]
    public void Build_DescriptorOverridesAndMissingFlag_AreWrittenExactly()
    {
        ZipLayout layout = new ZipBuilder()
            .Add(new ZipEntrySpec("a", s_hello)
            {
                DataDescriptor = true,
                Flags = 0,
                DescriptorCrc32 = 0x01020304,
                DescriptorCompressedSize = 9,
                DescriptorUncompressedSize = 8,
            })
            .BuildLayout();
        byte[] bytes = layout.ToArray();

        Assert.AreEqual((ushort)0, U16(bytes, layout.Entries[0].LocalHeaderOffset + 6));
        CollectionAssert.AreEqual(
            Convert.FromHexString("504B0708" + "04030201" + "09000000" + "08000000"),
            Slice(bytes, layout.Entries[0].DescriptorOffset, 16));
    }

    // ---- Zip64 ----

    [TestMethod]
    public void Build_Zip64Entry_WritesMarkersAndZip64ExtraFieldsInBothHeaders()
    {
        ZipLayout layout = new ZipBuilder().Add(new ZipEntrySpec("z", "hi"u8.ToArray()) { Zip64 = true }).BuildLayout();
        byte[] bytes = layout.ToArray();
        long local = layout.Entries[0].LocalHeaderOffset;
        long central = layout.Entries[0].CentralHeaderOffset;

        Assert.AreEqual((ushort)45, U16(bytes, local + 4));
        Assert.AreEqual(0xFFFFFFFFu, U32(bytes, local + 18));
        Assert.AreEqual(0xFFFFFFFFu, U32(bytes, local + 22));
        Assert.AreEqual((ushort)20, U16(bytes, local + 28));
        CollectionAssert.AreEqual(
            Convert.FromHexString("0100" + "1000" + "0200000000000000" + "0200000000000000"),
            Slice(bytes, local + 31, 20));
        Assert.AreEqual((ushort)0x002D, U16(bytes, central + 4));
        Assert.AreEqual(0xFFFFFFFFu, U32(bytes, central + 20));
        Assert.AreEqual(0xFFFFFFFFu, U32(bytes, central + 24));
        Assert.AreEqual(0u, U32(bytes, central + 42));
        Assert.AreEqual((ushort)20, U16(bytes, central + 30));
        CollectionAssert.AreEqual(
            Convert.FromHexString("0100" + "1000" + "0200000000000000" + "0200000000000000"),
            Slice(bytes, central + 47, 20));
        using ZipArchive archive = Open(bytes);
        Assert.AreEqual(2L, archive.Entries[0].Length);
        CollectionAssert.AreEqual("hi"u8.ToArray(), ReadEntry(archive.Entries[0]));
    }

    [TestMethod]
    public void Build_Zip64EntryWithOffset_PutsTheOffsetIntoTheCentralZip64Field()
    {
        ZipLayout layout = new ZipBuilder()
            .Add("first", s_hello)
            .Add(new ZipEntrySpec("z", s_hello) { Zip64 = true, Zip64Offset = true })
            .BuildLayout();
        byte[] bytes = layout.ToArray();
        long central = layout.Entries[1].CentralHeaderOffset;

        Assert.AreEqual(0xFFFFFFFFu, U32(bytes, central + 42));
        Assert.AreEqual((ushort)28, U16(bytes, central + 30));
        Assert.AreEqual((ulong)layout.Entries[1].LocalHeaderOffset, U64(bytes, central + 47 + 4 + 16));
        using ZipArchive archive = Open(bytes);
        CollectionAssert.AreEqual(s_hello, ReadEntry(archive.GetEntry("z")!));
    }

    [TestMethod]
    public void Build_Zip64WithoutExtraField_LeavesTheMarkersDangling()
    {
        ZipLayout layout = new ZipBuilder().Add(new ZipEntrySpec("z", s_hello) { Zip64 = true, OmitZip64Extra = true }).BuildLayout();
        byte[] bytes = layout.ToArray();

        Assert.AreEqual(0xFFFFFFFFu, U32(bytes, layout.Entries[0].CentralHeaderOffset + 20));
        Assert.AreEqual((ushort)0, U16(bytes, layout.Entries[0].CentralHeaderOffset + 30));
        Assert.AreEqual((ushort)0, U16(bytes, layout.Entries[0].LocalHeaderOffset + 28));
    }

    [TestMethod]
    public void Build_Zip64ExtraAfterOtherFields_PutsItLast()
    {
        ZipEntrySpec spec = new("z", s_hello) { Zip64 = true, Zip64ExtraFirst = false };
        spec.LocalExtraFields.Add(new ZipExtraField(0x4242, []));
        ZipLayout layout = new ZipBuilder().Add(spec).BuildLayout();
        byte[] bytes = layout.ToArray();

        Assert.AreEqual((ushort)0x4242, U16(bytes, layout.Entries[0].LocalHeaderOffset + 31));
        Assert.AreEqual((ushort)0x0001, U16(bytes, layout.Entries[0].LocalHeaderOffset + 35));
    }

    [TestMethod]
    public void Build_Zip64DataDescriptor_Has8ByteSizes()
    {
        ZipLayout layout = new ZipBuilder()
            .Add(new ZipEntrySpec("z", s_hello) { Zip64 = true, DataDescriptor = true })
            .BuildLayout();
        byte[] bytes = layout.ToArray();
        long descriptor = layout.Entries[0].DescriptorOffset;

        Assert.AreEqual(24L, layout.Entries[0].DescriptorLength);
        Assert.AreEqual(5UL, U64(bytes, descriptor + 8));
        Assert.AreEqual(5UL, U64(bytes, descriptor + 16));
        using ZipArchive archive = Open(bytes);
        CollectionAssert.AreEqual(s_hello, ReadEntry(archive.Entries[0]));
    }

    [TestMethod]
    public void Build_Zip64EndRecord_WritesRecordLocatorAndMarkers()
    {
        ZipLayout layout = new ZipBuilder { Zip64EndOfCentralDirectory = true }.Add("a", s_hello).Add("b", s_hello).BuildLayout();
        byte[] bytes = layout.ToArray();
        long record = layout.Zip64EndOfCentralDirectoryOffset;
        long locator = layout.Zip64LocatorOffset;
        long end = layout.EndOfCentralDirectoryOffset;

        Assert.AreEqual(layout.CentralDirectoryOffset + layout.CentralDirectoryLength, record);
        Assert.AreEqual(record + 56, locator);
        Assert.AreEqual(locator + 20, end);
        Assert.AreEqual(0x06064B50u, U32(bytes, record));
        Assert.AreEqual(44UL, U64(bytes, record + 4));
        Assert.AreEqual((ushort)45, U16(bytes, record + 12));
        Assert.AreEqual((ushort)45, U16(bytes, record + 14));
        Assert.AreEqual(2UL, U64(bytes, record + 24));
        Assert.AreEqual(2UL, U64(bytes, record + 32));
        Assert.AreEqual((ulong)layout.CentralDirectoryLength, U64(bytes, record + 40));
        Assert.AreEqual((ulong)layout.CentralDirectoryOffset, U64(bytes, record + 48));
        Assert.AreEqual(0x07064B50u, U32(bytes, locator));
        Assert.AreEqual((ulong)record, U64(bytes, locator + 8));
        Assert.AreEqual(1u, U32(bytes, locator + 16));
        Assert.AreEqual((ushort)0xFFFF, U16(bytes, end + 8));
        Assert.AreEqual((ushort)0xFFFF, U16(bytes, end + 10));
        Assert.AreEqual(0xFFFFFFFFu, U32(bytes, end + 12));
        Assert.AreEqual(0xFFFFFFFFu, U32(bytes, end + 16));
        using ZipArchive archive = Open(bytes);
        Assert.HasCount(2, archive.Entries);
    }

    [TestMethod]
    public void Build_Zip64EndRecordOverrides_AreWrittenExactly()
    {
        ZipLayout layout = new ZipBuilder
        {
            Zip64EndOfCentralDirectory = true,
            Zip64Markers = false,
            Zip64RecordSize = 99,
            Zip64TotalEntries = 7,
            Zip64CentralDirectoryOffset = 0x1234,
            Zip64ExtensibleData = [1, 2, 3, 4],
            Zip64LocatorRecordOffset = 5,
            Zip64LocatorTotalDisks = 2,
        }.Add("a", s_hello).BuildLayout();
        byte[] bytes = layout.ToArray();
        long record = layout.Zip64EndOfCentralDirectoryOffset;

        Assert.AreEqual(99UL, U64(bytes, record + 4));
        Assert.AreEqual(7UL, U64(bytes, record + 32));
        Assert.AreEqual(0x1234UL, U64(bytes, record + 48));
        CollectionAssert.AreEqual(new byte[] { 1, 2, 3, 4 }, Slice(bytes, record + 56, 4));
        Assert.AreEqual(5UL, U64(bytes, layout.Zip64LocatorOffset + 8));
        Assert.AreEqual(2u, U32(bytes, layout.Zip64LocatorOffset + 16));
        Assert.AreEqual((ushort)1, U16(bytes, layout.EndOfCentralDirectoryOffset + 10));
    }

    // ---- Order, overlap, gaps ----

    [TestMethod]
    public void Build_CentralOrderDiffersFromLocalOrder_ZipArchiveListsTheCentralOrder()
    {
        ZipBuilder builder = new() { CentralDirectoryOrder = [2, 0, 1] };
        builder.Add("a", s_hello).Add("b", s_hello).Add("c", s_hello);
        ZipLayout layout = builder.BuildLayout();

        Assert.IsLessThan(layout.Entries[1].LocalHeaderOffset, layout.Entries[0].LocalHeaderOffset);
        Assert.IsLessThan(layout.Entries[0].CentralHeaderOffset, layout.Entries[2].CentralHeaderOffset);
        Assert.IsLessThan(layout.Entries[1].CentralHeaderOffset, layout.Entries[0].CentralHeaderOffset);
        using ZipArchive archive = Open(layout.ToArray());
        string[] expected = ["c", "a", "b"];
        CollectionAssert.AreEqual(expected, archive.Entries.Select(static e => e.FullName).ToArray());
    }

    [TestMethod]
    public void Build_CentralEntryPointsToAnotherEntry_TwoCentralEntriesShareOneLocalRecord()
    {
        ZipLayout layout = new ZipBuilder()
            .Add("a", s_hello)
            .Add(new ZipEntrySpec("b", "other"u8.ToArray()) { CentralOffsetPointsToEntry = 0 })
            .BuildLayout();
        byte[] bytes = layout.ToArray();

        Assert.AreEqual(0u, U32(bytes, layout.Entries[0].CentralHeaderOffset + 42));
        Assert.AreEqual(0u, U32(bytes, layout.Entries[1].CentralHeaderOffset + 42));
        Assert.AreNotEqual(0L, layout.Entries[1].LocalHeaderOffset);
        using ZipArchive archive = Open(bytes);
        Assert.HasCount(2, archive.Entries);
    }

    [TestMethod]
    public void Build_ForcedLocalHeaderOffset_IsWrittenToTheCentralDirectory()
    {
        ZipLayout layout = new ZipBuilder()
            .Add(new ZipEntrySpec("a", s_hello) { CentralLocalHeaderOffset = 0x7FFFFFF0 })
            .BuildLayout();

        Assert.AreEqual(0x7FFFFFF0u, U32(layout.ToArray(), layout.Entries[0].CentralHeaderOffset + 42));
    }

    [TestMethod]
    public void Build_OverlappingSizes_DeclareARangeThatReachesTheNextEntry()
    {
        ZipLayout layout = new ZipBuilder()
            .Add(new ZipEntrySpec("a", s_hello) { CompressedSize = 1000, UncompressedSize = 1000 })
            .Add("b", s_hello)
            .BuildLayout();
        byte[] bytes = layout.ToArray();

        Assert.AreEqual(1000u, U32(bytes, layout.Entries[0].CentralHeaderOffset + 20));
        Assert.IsGreaterThan(layout.Entries[1].LocalHeaderOffset, layout.Entries[0].DataOffset + 1000);
    }

    [TestMethod]
    public void Build_LocalOnlyAndCentralOnlyEntries_AppearOnlyWhereRequested()
    {
        ZipLayout layout = new ZipBuilder()
            .Add(new ZipEntrySpec("hidden", s_hello) { OmitFromCentralDirectory = true })
            .Add(new ZipEntrySpec("dangling", s_hello) { OmitLocalRecord = true })
            .Add("normal", s_hello)
            .BuildLayout();

        Assert.AreEqual(-1L, layout.Entries[0].CentralHeaderOffset);
        Assert.IsFalse(layout.Entries[1].HasLocalRecord);
        Assert.AreEqual(-1L, layout.Entries[1].DataOffset);
        Assert.AreEqual(layout.Entries[2].LocalHeaderOffset, layout.Entries[1].LocalHeaderOffset);
        using ZipArchive archive = Open(layout.ToArray());
        string[] expected = ["dangling", "normal"];
        CollectionAssert.AreEqual(expected, archive.Entries.Select(static e => e.FullName).ToArray());
    }

    [TestMethod]
    public void Build_GapsPrefixAndSuffix_ShiftOffsetsAndKeepTheBytes()
    {
        ZipBuilder builder = new()
        {
            Prefix = "MZ-stub"u8.ToArray(),
            Suffix = "trailer"u8.ToArray(),
        };
        builder.Add(new ZipEntrySpec("a", s_hello) { GapBefore = [0xEE, 0xEE], GapAfter = [0xDD] });
        ZipLayout layout = builder.BuildLayout();
        byte[] bytes = layout.ToArray();

        Assert.AreEqual(9L, layout.Entries[0].LocalHeaderOffset);
        Assert.AreEqual(0xEE, bytes[8]);
        Assert.AreEqual(0xDD, bytes[layout.Entries[0].DataOffset + 5]);
        Assert.AreEqual((uint)layout.CentralDirectoryOffset, U32(bytes, layout.EndOfCentralDirectoryOffset + 16));
        CollectionAssert.AreEqual("trailer"u8.ToArray(), Slice(bytes, bytes.Length - 7, 7));
        using ZipArchive archive = Open(bytes[..^7]);
        CollectionAssert.AreEqual(s_hello, ReadEntry(archive.Entries[0]));
    }

    // ---- End record ----

    [TestMethod]
    public void Build_EndRecordOverrides_AreWrittenAtTheirOffsets()
    {
        ZipLayout layout = new ZipBuilder
        {
            EndDiskNumber = 1,
            EndCentralDirectoryDisk = 2,
            EndEntriesOnDisk = 3,
            EndTotalEntries = 4,
            EndCentralDirectorySize = 5,
            EndCentralDirectoryOffset = 6,
            EndCommentLength = 7,
        }.Add("a", s_hello).BuildLayout();
        byte[] bytes = layout.ToArray();
        long end = layout.EndOfCentralDirectoryOffset;

        Assert.AreEqual((ushort)1, U16(bytes, end + 4));
        Assert.AreEqual((ushort)2, U16(bytes, end + 6));
        Assert.AreEqual((ushort)3, U16(bytes, end + 8));
        Assert.AreEqual((ushort)4, U16(bytes, end + 10));
        Assert.AreEqual(5u, U32(bytes, end + 12));
        Assert.AreEqual(6u, U32(bytes, end + 16));
        Assert.AreEqual((ushort)7, U16(bytes, end + 20));
    }

    [TestMethod]
    public void Build_WithoutCentralDirectory_ZipArchiveSeesNoEntriesAndOverridesMakeItFail()
    {
        byte[] plain = new ZipBuilder { OmitCentralDirectory = true }.Add("a", s_hello).Build();
        byte[] lying = new ZipBuilder { OmitCentralDirectory = true, EndCentralDirectorySize = 46, EndTotalEntries = 1, EndEntriesOnDisk = 1 }.Add("a", s_hello).Build();

        using (ZipArchive archive = Open(plain))
        {
            Assert.IsEmpty(archive.Entries);
        }

        Assert.AreEqual(0x06054B50u, U32(plain, plain.Length - 22));
        Assert.Throws<InvalidDataException>(() => Open(lying).Entries.Count);
    }
    [TestMethod]
    public void Build_WithoutEndRecord_ZipArchiveCannotOpenIt()
    {
        ZipLayout layout = new ZipBuilder { OmitEndOfCentralDirectory = true }.Add("a", s_hello).BuildLayout();

        Assert.AreEqual(-1L, layout.EndOfCentralDirectoryOffset);
        Assert.AreEqual(layout.CentralDirectoryOffset + layout.CentralDirectoryLength, layout.ToArray().Length);
        Assert.Throws<InvalidDataException>(() => Open(layout.ToArray()).Entries.Count);
    }

    [TestMethod]
    public void Build_CalledTwice_ProducesIdenticalBytes()
    {
        ZipBuilder builder = new();
        builder.Add(new ZipEntrySpec("a", s_hello) { Method = ZipEntrySpec.MethodDeflate });

        CollectionAssert.AreEqual(builder.Build(), builder.Build());
    }

    [TestMethod]
    public void ZipExtraField_NullData_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => new ZipExtraField(1, null!));
    }
}
