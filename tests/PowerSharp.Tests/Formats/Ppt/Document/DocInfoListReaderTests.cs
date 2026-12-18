// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using PowerSharp.Formats.Ppt.Document;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Ppt.Document;

/// <summary>
/// Tests of <see cref="DocInfoListReader"/> (T22.03.04, FR-PPT-049, FR-PPT-239): the document information list yields the VBA information,
/// the view records and the programmable tags of the document for the mappers of later tasks, and the records that the document container
/// preserved before (HTML publish, broadcast, envelope) are preserved still. The records are written field by field; record type numbers and
/// expected values are literals of the test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PPT-049")]
[Requirement("FR-PPT-239")]
public sealed class DocInfoListReaderTests
{
    private const ushort ListType = 0x07D0;
    private const ushort VbaInfoType = 0x03FF;
    private const ushort VbaInfoAtomType = 0x0400;
    private const ushort SlideViewInfoType = 0x03FA;
    private const ushort OutlineViewInfoType = 0x0407;
    private const ushort SorterViewInfoType = 0x0408;
    private const ushort NotesTextViewInfo9Type = 0x0413;
    private const ushort NormalViewSetInfo9Type = 0x0414;
    private const ushort ProgTagsType = 0x1388;
    private const ushort ProgStringTagType = 0x1389;
    private const ushort ProgBinaryTagType = 0x138A;
    private const ushort BinaryTagDataBlobType = 0x138B;
    private const ushort BroadcastDocInfo9Type = 0x177E;

    private static readonly string[] s_ps2204 = ["PS2204"];
    private static readonly string[] s_ps2206 = ["PS2206"];
    private static readonly string[] s_tagNames = ["inList", "inDocument"];
    private static readonly string[] s_tagNames2 = [string.Empty, "kept"];
    private static readonly byte[] s_damage = [0x00, 0xFF];

    private static byte[] VbaInfo(uint persistIdRef, uint hasMacros, uint version)
    {
        return PptRecords.Container(VbaInfoType, 0, PptRecords.Atom(VbaInfoAtomType, PptRecords.U32(persistIdRef, hasMacros, version)));
    }

    private static byte[] StringTag(string name, string value)
    {
        return PptRecords.Container(ProgStringTagType, 0, PptRecords.CString(0, name), PptRecords.CString(1, value));
    }

    private static byte[] BinaryTag(string name, byte[] data)
    {
        return PptRecords.Container(ProgBinaryTagType, 0, PptRecords.CString(0, name), PptRecords.Atom(BinaryTagDataBlobType, data));
    }

    private static byte[] ProgTags(params byte[][] tags)
    {
        return PptRecords.Container(ProgTagsType, 0, tags);
    }

    private static byte[] List(params byte[][] children)
    {
        return PptRecords.Container(ListType, 0, children);
    }

    private static PptDocumentFile WithChildren(params byte[][] children)
    {
        return new PptDocumentFile(PptRecords.Container(PptRecords.DocumentType, 0, children));
    }

    private static DocumentContainerInfo Read(PptDocumentFile file)
    {
        Assert.IsTrue(DocumentContainerReader.TryRead(file.Store, file.Reporter, out DocumentContainerInfo? info));
        return info!;
    }

    // ---- VBA information (FR-PPT-239) ----

    [TestMethod]
    public void Read_YieldsTheVbaInformationOfTheList()
    {
        PptDocumentFile file = WithChildren(List(VbaInfo(9, 1, 3)));

        VbaInfo? vba = Read(file).DocInfo.Vba;

        Assert.IsNotNull(vba);
        Assert.AreEqual(9u, vba.PersistIdRef);
        Assert.IsTrue(vba.HasMacros);
        Assert.AreEqual(3u, vba.Version);
        Assert.AreEqual(0, file.Sink.Count);
    }

    [TestMethod]
    public void Read_ADocumentWithoutVbaInformationHasNone()
    {
        Assert.IsNull(Read(WithChildren(List())).DocInfo.Vba);
        Assert.IsNull(Read(WithChildren()).DocInfo.Vba);
    }

    [TestMethod]
    public void Read_AVbaProjectWithoutMacrosIsRead()
    {
        VbaInfo? vba = Read(WithChildren(List(VbaInfo(0, 0, 7)))).DocInfo.Vba;

        Assert.IsNotNull(vba);
        Assert.AreEqual(0u, vba.PersistIdRef);
        Assert.IsFalse(vba.HasMacros);
        Assert.AreEqual(7u, vba.Version);
    }

    [TestMethod]
    public void Read_ASecondVbaContainerIsIgnoredAndReported()
    {
        PptDocumentFile file = WithChildren(List(VbaInfo(9, 1, 3), VbaInfo(10, 0, 4)));

        VbaInfo? vba = Read(file).DocInfo.Vba;

        Assert.AreEqual(9u, vba!.PersistIdRef);
        CollectionAssert.AreEqual(s_ps2206, file.Codes);
    }

    [TestMethod]
    public void Read_AVbaAtomShorterThanItsFieldsGivesNoInformationAndIsReported()
    {
        PptDocumentFile file = WithChildren(List(PptRecords.Container(VbaInfoType, 0, PptRecords.Atom(VbaInfoAtomType, new byte[11]))));

        Assert.IsNull(Read(file).DocInfo.Vba);
        CollectionAssert.AreEqual(s_ps2204, file.Codes);
    }

    // ---- View records (FR-PPT-049) ----

    [TestMethod]
    public void Read_YieldsTheViewRecordsInFileOrder()
    {
        PptDocumentFile file = WithChildren(List(
            PptRecords.Container(SlideViewInfoType, 0, PptRecords.Atom(0x03FE, new byte[3])),
            PptRecords.Container(OutlineViewInfoType, 0),
            PptRecords.Container(SorterViewInfoType, 0),
            PptRecords.Container(NormalViewSetInfo9Type, 0),
            PptRecords.Container(NotesTextViewInfo9Type, 0),
            PptRecords.Container(SlideViewInfoType, 0)));

        IReadOnlyList<DocumentViewRecord> views = Read(file).DocInfo.Views;

        CollectionAssert.AreEqual(
            new[]
            {
                DocumentViewKind.Slide,
                DocumentViewKind.Outline,
                DocumentViewKind.Sorter,
                DocumentViewKind.NormalViewSet,
                DocumentViewKind.NotesTextView,
                DocumentViewKind.Slide,
            },
            views.Select(static v => v.Kind).ToArray());
        CollectionAssert.AreEqual(
            new[] { SlideViewInfoType, OutlineViewInfoType, SorterViewInfoType, NormalViewSetInfo9Type, NotesTextViewInfo9Type, SlideViewInfoType },
            views.Select(static v => v.Record.Header.Type).ToArray());
        var children = new List<ushort>();
        foreach (RecordEntry child in file.Reader.Children(views[0].Record))
        {
            children.Add(child.Header.Type);
        }

        CollectionAssert.AreEqual(new ushort[] { 0x03FE }, children, "The record is the container a view mapper walks.");
        Assert.AreEqual(0, file.Sink.Count);
    }

    [TestMethod]
    public void Read_OtherChildrenOfTheListAreHandedBackForPreservation()
    {
        PptDocumentFile file = WithChildren(List(PptRecords.Atom(0x0F77, [1, 2, 3]), PptRecords.Container(OutlineViewInfoType, 0), PptRecords.Container(0x0F78, 0)));

        DocInfoList info = Read(file).DocInfo;

        Assert.AreEqual(1, info.Views.Count);
        CollectionAssert.AreEqual(new ushort[] { 0x0F77, 0x0F78 }, info.OtherRecords.Select(static r => r.Header.Type).ToArray());
    }

    // ---- Programmable tags (FR-PPT-049) ----

    [TestMethod]
    public void Read_YieldsTheProgrammableTagsOfTheDocument()
    {
        byte[] data = PptRecords.Atom(0x0F77, [0xCA, 0xFE, 0xBA, 0xBE, 5]);
        PptDocumentFile file = WithChildren(
            List(VbaInfo(9, 1, 3)),
            ProgTags(StringTag("PowerPoint", "Version 2"), BinaryTag("___PPT10", data), StringTag("empty", string.Empty)));

        DocInfoList info = Read(file).DocInfo;

        Assert.AreEqual(3, info.Tags.Count);
        ProgrammableTag text = info.Tags[0];
        Assert.AreEqual(ProgrammableTagKind.String, text.Kind);
        Assert.AreEqual("PowerPoint", text.Name);
        Assert.AreEqual("Version 2", text.StringValue);
        Assert.IsNull(text.Data);
        ProgrammableTag binary = info.Tags[1];
        Assert.AreEqual(ProgrammableTagKind.Binary, binary.Kind);
        Assert.AreEqual("___PPT10", binary.Name);
        Assert.IsNull(binary.StringValue);
        Assert.AreEqual(BinaryTagDataBlobType, binary.Data!.Value.Header.Type);
        Assert.AreEqual((long)data.Length, binary.Data.Value.BodyLength);
        CollectionAssert.AreEqual(data, file.Stream.AsSpan((int)binary.Data.Value.BodyOffset, data.Length).ToArray(), "The data is located, not copied.");
        Assert.AreEqual(string.Empty, info.Tags[2].StringValue);
        Assert.AreSame(binary, info.FindTag("___PPT10"));
        Assert.IsNull(info.FindTag("___ppt10"));
        Assert.IsNull(info.FindTag("absent"));
        Assert.AreEqual(0, file.Sink.Count);
    }

    [TestMethod]
    public void Read_ProgrammableTagsOfTheListAndOfTheDocumentAreBothYielded()
    {
        PptDocumentFile file = WithChildren(List(ProgTags(StringTag("inList", "a"))), ProgTags(StringTag("inDocument", "b")));

        DocInfoList info = Read(file).DocInfo;

        CollectionAssert.AreEqual(s_tagNames, info.Tags.Select(static t => t.Name).ToArray());
    }

    [TestMethod]
    public void Read_ATagWithoutANameIsKeptWithAnEmptyNameAndNotReported()
    {
        PptDocumentFile file = WithChildren(ProgTags(
            PptRecords.Container(ProgStringTagType, 0),
            StringTag("kept", "v"),
            PptRecords.Atom(0x0F77, [1])));

        DocInfoList info = Read(file).DocInfo;

        CollectionAssert.AreEqual(s_tagNames2, info.Tags.Select(static t => t.Name).ToArray());
        Assert.AreEqual(0, file.Sink.Count);
    }

    [TestMethod]
    public void Read_ATagStringBeyondTheLimitIsCutAndReported()
    {
        string longValue = new('v', 5000);
        PptDocumentFile file = WithChildren(ProgTags(StringTag("long", longValue)));

        ProgrammableTag tag = Read(file).DocInfo.Tags.Single();

        Assert.AreEqual(4096, tag.StringValue!.Length);
        CollectionAssert.AreEqual(s_ps2204, file.Codes);
    }

    [TestMethod]
    public void Read_TheRecordsThatLieInsideABinaryTagArePreservedAndTheTagIsYielded()
    {
        byte[] broadcast = PptRecords.Container(BroadcastDocInfo9Type, 0, PptRecords.Atom(0x177F, [8, 9]));
        PptDocumentFile file = WithChildren(ProgTags(BinaryTag("___PPT9", broadcast)));

        DocumentContainerInfo info = Read(file);

        Assert.AreEqual("___PPT9", info.DocInfo.Tags.Single().Name);
        CollectionAssert.AreEqual(broadcast, info.PreservedRecords.Single().Bytes);
        Assert.AreEqual(0, file.Sink.Count);
    }

    [TestMethod]
    public void Read_ASecondDocumentInformationListIsIgnoredAndReported()
    {
        PptDocumentFile file = WithChildren(List(VbaInfo(1, 1, 1)), List(VbaInfo(2, 1, 2)));

        Assert.AreEqual(1u, Read(file).DocInfo.Vba!.PersistIdRef);
        CollectionAssert.AreEqual(s_ps2206, file.Codes);
    }

    [TestMethod]
    public void Read_ADocumentWithoutAnInformationListHasAnEmptyOne()
    {
        DocInfoList info = Read(WithChildren()).DocInfo;

        Assert.IsNull(info.Vba);
        Assert.AreEqual(0, info.Views.Count);
        Assert.AreEqual(0, info.Tags.Count);
        Assert.AreEqual(0, info.OtherRecords.Count);
    }

    [TestMethod]
    public void Read_TheDocumentAtomIsStillReadNextToTheNewReaders()
    {
        byte[] atom = new byte[40];
        BinaryPrimitives.WriteInt32LittleEndian(atom, 5760);
        BinaryPrimitives.WriteInt32LittleEndian(atom.AsSpan(4), 4320);
        BinaryPrimitives.WriteInt32LittleEndian(atom.AsSpan(8), 4320);
        BinaryPrimitives.WriteInt32LittleEndian(atom.AsSpan(12), 5760);
        atom[39] = 1;
        PptDocumentFile file = WithChildren(PptRecords.Record(0x03E9, 1, 0, atom), List(VbaInfo(1, 1, 1)));

        DocumentContainerInfo info = Read(file);

        Assert.AreEqual(5760, info.Atom!.SlideWidthUnits);
        Assert.IsNotNull(info.DocInfo.Vba);
        Assert.AreEqual(0, file.Sink.Count);
    }

    [TestMethod]
    public void Read_NeverFailsOnAnyDamagedByteOfTheInformationListAndTheTags()
    {
        byte[] document = PptRecords.Container(
            PptRecords.DocumentType,
            0,
            List(VbaInfo(9, 1, 3), PptRecords.Container(OutlineViewInfoType, 0, PptRecords.Atom(0x03FD, [1, 2, 3, 4])), ProgTags(StringTag("a", "b"))),
            ProgTags(BinaryTag("___PPT10", [1, 2, 3, 4, 5, 6]), StringTag("c", "d")));

        for (int i = 8; i < document.Length; i++)
        {
            foreach (byte value in s_damage)
            {
                byte[] copy = (byte[])document.Clone();
                copy[i] = value;
                var file = new PptDocumentFile(copy);
                if (DocumentContainerReader.TryRead(file.Store, file.Reporter, out DocumentContainerInfo? info))
                {
                    foreach (ProgrammableTag tag in info!.DocInfo.Tags)
                    {
                        Assert.IsNotNull(tag.Name);
                        Assert.IsTrue(tag.Data is null || tag.Data.Value.EndOffset <= file.Stream.Length, "A range never leaves the stream.");
                    }
                }
            }
        }
    }
}
