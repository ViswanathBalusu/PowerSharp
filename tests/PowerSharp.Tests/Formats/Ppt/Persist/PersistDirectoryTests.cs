// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers;
using System.Buffers.Binary;
using PowerSharp.Formats.Ppt;
using PowerSharp.Formats.Ppt.Persist;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Ppt.Persist;

/// <summary>
/// Tests of <see cref="PersistDirectory"/> and <see cref="UserEditAtom"/> (T22.02.02, FR-PPT-020 to FR-PPT-024, FR-PPT-029): the user-edit
/// chain walk of spec 22 section 6.2 over synthetic <c>PowerPoint Document</c> streams. Each stream is written record by record by
/// <see cref="StreamBuilder"/>, which returns the offset of every record it writes; the expected offsets of the tests are those positions,
/// worked out by the builder and never by the code under test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PPT-020")]
[Requirement("FR-PPT-021")]
[Requirement("FR-PPT-022")]
[Requirement("FR-PPT-023")]
[Requirement("FR-PPT-024")]
[Requirement("FR-PPT-029")]
public sealed class PersistDirectoryTests
{
    private const ushort DocumentType = 0x03E8;
    private const ushort DocumentAtomType = 0x03E9;
    private const ushort SlideType = 0x03EE;
    private const ushort NotesType = 0x03F0;
    private const ushort MainMasterType = 0x03F8;
    private const ushort UserEditType = 0x0FF5;
    private const ushort PersistDirectoryType = 0x1772;

    private static readonly string[] s_ps2202 = ["PS2202"];
    private static readonly string[] s_ps2203 = ["PS2203"];
    private static readonly string[] s_ps2204 = ["PS2204"];
    private static readonly string[] s_ps2206 = ["PS2206"];
    private static readonly string[] s_fourPs2203 = ["PS2203", "PS2203", "PS2203", "PS2203"];
    private static readonly string[] s_fourPs2206 = ["PS2206", "PS2206", "PS2206", "PS2206"];
    private static readonly uint[] s_idsOneToFour = [1, 2, 3, 4];
    private static readonly uint[] s_idOne = [1];

    /// <summary>Writes a <c>PowerPoint Document</c> stream record by record; every method returns the offset of the record it wrote.</summary>
    private sealed class StreamBuilder
    {
        private readonly List<byte> _bytes = [];

        public int Position => _bytes.Count;

        public int Record(ushort type, byte version, ushort instance, byte[] body, uint? recLen = null)
        {
            int at = Position;
            byte[] header = new byte[8];
            BinaryPrimitives.WriteUInt16LittleEndian(header, (ushort)(version | (instance << 4)));
            BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(2), type);
            BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(4), recLen ?? (uint)body.Length);
            _bytes.AddRange(header);
            _bytes.AddRange(body);
            return at;
        }

        // An empty container stands for a persist object: only its header is looked at by the directory.
        public int Container(ushort type)
        {
            return Record(type, 0xF, 0, []);
        }

        public int Bytes(params byte[] bytes)
        {
            int at = Position;
            _bytes.AddRange(bytes);
            return at;
        }

        public int Directory(params (uint PersistId, int[] Offsets)[] entries)
        {
            var body = new List<byte>();
            foreach ((uint persistId, int[] offsets) in entries)
            {
                body.AddRange(UInt32(persistId | ((uint)offsets.Length << 20)));
                foreach (int offset in offsets)
                {
                    body.AddRange(UInt32((uint)offset));
                }
            }

            return Record(PersistDirectoryType, 0, 0, [.. body]);
        }

        public int UserEdit(
            int offsetLastEdit,
            int offsetPersistDirectory,
            uint docPersistIdRef = 1,
            uint? encryptSession = null,
            uint lastSlideIdRef = 0x100,
            uint persistIdSeed = 10,
            ushort lastView = 1,
            ushort version = 0,
            byte minor = 0,
            byte major = 3,
            byte[]? extra = null,
            byte recVer = 0)
        {
            byte[] body = new byte[encryptSession is null ? 0x1C : 0x20];
            Span<byte> span = body;
            BinaryPrimitives.WriteUInt32LittleEndian(span, lastSlideIdRef);
            BinaryPrimitives.WriteUInt16LittleEndian(span[4..], version);
            span[6] = minor;
            span[7] = major;
            BinaryPrimitives.WriteUInt32LittleEndian(span[8..], (uint)offsetLastEdit);
            BinaryPrimitives.WriteUInt32LittleEndian(span[12..], (uint)offsetPersistDirectory);
            BinaryPrimitives.WriteUInt32LittleEndian(span[16..], docPersistIdRef);
            BinaryPrimitives.WriteUInt32LittleEndian(span[20..], persistIdSeed);
            BinaryPrimitives.WriteUInt16LittleEndian(span[24..], lastView);
            if (encryptSession is uint session)
            {
                BinaryPrimitives.WriteUInt32LittleEndian(span[28..], session);
            }

            return Record(UserEditType, recVer, 0, [.. body, .. extra ?? []]);
        }

        // Overwrites offsetLastEdit of the UserEditAtom at an offset: header (8) + lastSlideIdRef (4) + version fields (4).
        public void PatchOffsetLastEdit(int userEdit, int offsetLastEdit)
        {
            byte[] value = UInt32((uint)offsetLastEdit);
            for (int i = 0; i < 4; i++)
            {
                _bytes[userEdit + 16 + i] = value[i];
            }
        }

        public byte[] ToArray()
        {
            return [.. _bytes];
        }

        private static byte[] UInt32(uint value)
        {
            byte[] bytes = new byte[4];
            BinaryPrimitives.WriteUInt32LittleEndian(bytes, value);
            return bytes;
        }
    }

    private sealed class Run
    {
        public Run(ReadOnlySequence<byte> stream, long currentEdit, bool encryptedToken = false, PptLimits? limits = null, CancellationToken cancellationToken = default)
        {
            Sink = new CollectingDiagnosticsSink();
            var reporter = new DiagnosticsReporter(Sink);
            var reader = new RecordReader(stream, reporter, PptStreamSet.PowerPointDocumentName, limits);
            Succeeded = PersistDirectory.TryBuild(reader, currentEdit, encryptedToken, reporter, limits, cancellationToken, out PersistDirectory? directory, out PersistDirectoryError error);
            Directory = directory;
            Error = error;
        }

        public Run(byte[] stream, long currentEdit, bool encryptedToken = false, PptLimits? limits = null, CancellationToken cancellationToken = default)
            : this(new ReadOnlySequence<byte>(stream), currentEdit, encryptedToken, limits, cancellationToken)
        {
        }

        public CollectingDiagnosticsSink Sink { get; }

        public bool Succeeded { get; }

        public PersistDirectory? Directory { get; }

        public PersistDirectoryError Error { get; }

        public string[] Codes => [.. Sink.Diagnostics.Select(static d => d.Code.Value)];

        public long OffsetOf(uint persistId)
        {
            Assert.IsTrue(Directory!.TryGetOffset(persistId, out long offset), $"persist id {persistId}");
            return offset;
        }
    }

    private sealed class Segment : ReadOnlySequenceSegment<byte>
    {
        public Segment(byte[] memory, long runningIndex)
        {
            Memory = memory;
            RunningIndex = runningIndex;
        }

        public Segment Append(byte[] memory)
        {
            var next = new Segment(memory, RunningIndex + Memory.Length);
            Next = next;
            return next;
        }
    }

    /// <summary>The three-edit stream of the main scenario and the offsets of its records.</summary>
    private sealed record ThreeEdits(
        byte[] Stream,
        int Document,
        int SlideA,
        int Master,
        int SlideB,
        int SlideC,
        int Notes,
        int Edit1,
        int Edit2,
        int Edit3);

    // Edit 1 (the oldest, a full save) stores the document as 1, a slide as 2 and a master as 4; edit 2 replaces slide 2; edit 3 replaces
    // slide 2 again and adds notes as 3 in one run of two identifiers.
    private static ThreeEdits BuildThreeEdits()
    {
        var b = new StreamBuilder();
        int document = b.Container(DocumentType);
        int slideA = b.Container(SlideType);
        int master = b.Container(MainMasterType);
        int directory1 = b.Directory((1, [document]), (2, [slideA]), (4, [master]));
        int edit1 = b.UserEdit(0, directory1, lastSlideIdRef: 0x100, persistIdSeed: 4);

        int slideB = b.Container(SlideType);
        int directory2 = b.Directory((2, [slideB]));
        int edit2 = b.UserEdit(edit1, directory2, persistIdSeed: 4);

        int slideC = b.Container(SlideType);
        int notes = b.Container(NotesType);
        int directory3 = b.Directory((2, [slideC, notes]));
        int edit3 = b.UserEdit(edit2, directory3, lastSlideIdRef: 0x101, persistIdSeed: 5, lastView: 2);
        return new ThreeEdits(b.ToArray(), document, slideA, master, slideB, slideC, notes, edit1, edit2, edit3);
    }

    [TestMethod]
    public void TryBuild_ThreeEditsOverridingOneObject_NewestEntryWins()
    {
        ThreeEdits file = BuildThreeEdits();

        var run = new Run(file.Stream, file.Edit3);

        Assert.IsTrue(run.Succeeded);
        Assert.AreEqual(PersistDirectoryError.None, run.Error);
        PersistDirectory directory = run.Directory!;
        CollectionAssert.AreEqual(s_idsOneToFour, directory.PersistIds.ToArray());
        Assert.AreEqual(4, directory.Count);
        Assert.AreEqual(file.Document, run.OffsetOf(1));
        Assert.AreEqual(file.SlideC, run.OffsetOf(2));
        Assert.AreEqual(file.Notes, run.OffsetOf(3));
        Assert.AreEqual(file.Master, run.OffsetOf(4));
        Assert.AreEqual(3, directory.UserEditCount);
        Assert.AreEqual(1u, directory.DocumentPersistId);
        Assert.AreEqual(file.Document, directory.DocumentOffset);
        Assert.IsFalse(directory.IsEncrypted);
        Assert.AreEqual(0, run.Sink.Count);
    }

    [TestMethod]
    public void TryBuild_SupersededObjects_AreNotInTheDirectory()
    {
        // FR-PPT-029: the two older versions of slide 2 are reachable only from superseded entries.
        ThreeEdits file = BuildThreeEdits();

        var run = new Run(file.Stream, file.Edit3);

        foreach (uint id in run.Directory!.PersistIds)
        {
            Assert.AreNotEqual(file.SlideA, run.OffsetOf(id));
            Assert.AreNotEqual(file.SlideB, run.OffsetOf(id));
        }

        Assert.IsFalse(run.Directory.TryGetOffset(5, out long missing));
        Assert.AreEqual(0, missing);
    }

    [TestMethod]
    public void TryBuild_StartingAtAnOlderEdit_SeesThatEditAsNewest()
    {
        ThreeEdits file = BuildThreeEdits();

        var run = new Run(file.Stream, file.Edit2);

        Assert.IsTrue(run.Succeeded);
        Assert.AreEqual(file.SlideB, run.OffsetOf(2));
        Assert.IsFalse(run.Directory!.TryGetOffset(3, out _));
        Assert.AreEqual(2, run.Directory.UserEditCount);
    }

    [TestMethod]
    public void TryBuild_ReadsEveryFieldOfTheNewestUserEdit()
    {
        ThreeEdits file = BuildThreeEdits();

        var run = new Run(file.Stream, file.Edit3);

        UserEditAtom edit = run.Directory!.CurrentEdit;
        Assert.AreEqual(file.Edit3, edit.Offset);
        Assert.AreEqual(0x101u, edit.LastSlideIdRef);
        Assert.AreEqual((ushort)0, edit.Version);
        Assert.AreEqual((byte)0, edit.MinorVersion);
        Assert.AreEqual((byte)3, edit.MajorVersion);
        Assert.AreEqual((uint)file.Edit2, edit.OffsetLastEdit);
        Assert.AreEqual((uint)(file.Notes + 8), edit.OffsetPersistDirectory);
        Assert.AreEqual(1u, edit.DocPersistIdRef);
        Assert.AreEqual(5u, edit.PersistIdSeed);
        Assert.AreEqual((ushort)2, edit.LastView);
        Assert.IsNull(edit.EncryptSessionPersistIdRef);
        Assert.IsFalse(edit.HasEncryptSession);
    }

    [TestMethod]
    public void TryBuild_CycleBackToTheNewestEdit_StopsWithPS2202AndKeepsTheEditsRead()
    {
        // offsetLastEdit of the oldest edit points back at the newest: 3 -> 2 -> 1 -> 3.
        ThreeEdits file = BuildThreeEdits();
        byte[] stream = Patched(file.Stream, file.Edit1, file.Edit3);

        var run = new Run(stream, file.Edit3);

        Assert.IsTrue(run.Succeeded);
        CollectionAssert.AreEqual(s_ps2202, run.Codes);
        Assert.AreEqual(file.Edit3, run.Sink.Diagnostics[0].Location!.ByteOffset);
        Assert.AreEqual(3, run.Directory!.UserEditCount);
        Assert.AreEqual(file.SlideC, run.OffsetOf(2));
        Assert.AreEqual(file.Master, run.OffsetOf(4));
    }

    [TestMethod]
    public void TryBuild_EditPointingAtItself_StopsWithPS2202()
    {
        var b = new StreamBuilder();
        int document = b.Container(DocumentType);
        int directory = b.Directory((1, [document]));
        int edit = b.Position;
        _ = b.UserEdit(edit, directory);

        var run = new Run(b.ToArray(), edit);

        Assert.IsTrue(run.Succeeded);
        CollectionAssert.AreEqual(s_ps2202, run.Codes);
        Assert.AreEqual(1, run.Directory!.UserEditCount);
        Assert.AreEqual(document, run.Directory.DocumentOffset);
    }

    [TestMethod]
    public void TryBuild_ChainLongerThanMaxUserEdits_StopsWithPS2202()
    {
        // With a limit of 2 the oldest edit, the only one that stores the master (4), is not read.
        ThreeEdits file = BuildThreeEdits();
        PptLimits two = PptLimits.Default with { MaxUserEdits = 2 };
        PptLimits three = PptLimits.Default with { MaxUserEdits = 3 };

        var limited = new Run(file.Stream, file.Edit3, limits: two);
        var exact = new Run(file.Stream, file.Edit3, limits: three);

        Assert.IsFalse(limited.Succeeded);
        Assert.AreEqual(PersistDirectoryError.DocumentNotFound, limited.Error);
        CollectionAssert.AreEqual(s_ps2202, limited.Codes);
        Assert.AreEqual(file.Edit1, limited.Sink.Diagnostics[0].Location!.ByteOffset);
        Assert.IsTrue(exact.Succeeded);
        Assert.AreEqual(3, exact.Directory!.UserEditCount);
        Assert.AreEqual(0, exact.Sink.Count);
    }

    [TestMethod]
    public void TryBuild_ChainLongerThanMaxUserEdits_KeepsTheEntriesOfTheEditsRead()
    {
        // Every edit re-stores the document, so the directory resolves after the limit; the master of the oldest edit is missing.
        var b = new StreamBuilder();
        int document = b.Container(DocumentType);
        int master = b.Container(MainMasterType);
        int edit1 = b.UserEdit(0, b.Directory((1, [document]), (4, [master])));
        int edit2 = b.UserEdit(edit1, b.Directory((1, [document])));
        int edit3 = b.UserEdit(edit2, b.Directory((1, [document])));

        var run = new Run(b.ToArray(), edit3, limits: PptLimits.Default with { MaxUserEdits = 2 });

        Assert.IsTrue(run.Succeeded);
        CollectionAssert.AreEqual(s_ps2202, run.Codes);
        Assert.AreEqual(2, run.Directory!.UserEditCount);
        Assert.IsFalse(run.Directory.TryGetOffset(4, out _));
    }

    [TestMethod]
    public void TryBuild_OutOfRangeOffset_IsIgnoredWithPS2203AndAnOlderEntryWins()
    {
        // The newest edit gives slide 2 an offset beyond the stream; by section 6.2 the valid entry of the older edit is used.
        var b = new StreamBuilder();
        int document = b.Container(DocumentType);
        int slide = b.Container(SlideType);
        int edit1 = b.UserEdit(0, b.Directory((1, [document]), (2, [slide])));
        int directory2 = b.Directory((2, [0x7FFF_0000]));
        int edit2 = b.UserEdit(edit1, directory2);

        var run = new Run(b.ToArray(), edit2);

        Assert.IsTrue(run.Succeeded);
        CollectionAssert.AreEqual(s_ps2203, run.Codes);
        Assert.AreEqual(directory2 + 8 + 4, run.Sink.Diagnostics[0].Location!.ByteOffset);
        Assert.AreEqual(slide, run.OffsetOf(2));
    }

    [TestMethod]
    public void TryBuild_OffsetsWithoutAValidRecordHeader_AreIgnoredWithPS2203()
    {
        // Four bad offsets: 3 bytes before the end (no room for a header), at 8 bytes whose recType 0xFFFF is unknown, at a DocumentAtom
        // (known, but never at the top level of a stream) and exactly at the end of the stream.
        var b = new StreamBuilder();
        int document = b.Container(DocumentType);
        int documentAtom = b.Record(DocumentAtomType, 1, 0, new byte[40]);
        int garbage = b.Bytes(0xFF, 0xFF, 0xFF, 0xFF, 0x00, 0x00, 0x00, 0x00);
        int directoryOffset = b.Position;
        int length = directoryOffset + 8 + (5 * 8) + 8 + 0x1C;
        _ = b.Directory((1, [document]), (2, [length - 3]), (3, [garbage]), (4, [documentAtom]), (5, [length]));
        int edit = b.UserEdit(0, directoryOffset);
        byte[] stream = b.ToArray();

        var run = new Run(stream, edit);

        Assert.AreEqual(length, stream.Length);
        Assert.IsTrue(run.Succeeded);
        CollectionAssert.AreEqual(s_fourPs2203, run.Codes);
        CollectionAssert.AreEqual(s_idOne, run.Directory!.PersistIds.ToArray());
    }

    [TestMethod]
    public void TryBuild_DocPersistIdRef2_ResolvesTheDocumentWithPS2206()
    {
        var b = new StreamBuilder();
        int slide = b.Container(SlideType);
        int document = b.Container(DocumentType);
        int edit = b.UserEdit(0, b.Directory((1, [slide, document])), docPersistIdRef: 2);

        var run = new Run(b.ToArray(), edit);

        Assert.IsTrue(run.Succeeded);
        Assert.AreEqual(2u, run.Directory!.DocumentPersistId);
        Assert.AreEqual(document, run.Directory.DocumentOffset);
        Assert.AreEqual(slide, run.OffsetOf(1));
        CollectionAssert.AreEqual(s_ps2206, run.Codes);
        Assert.AreEqual(edit, run.Sink.Diagnostics[0].Location!.ByteOffset);
    }

    [TestMethod]
    public void TryBuild_DocumentMissingOrOfAnotherKind_Fails()
    {
        var b = new StreamBuilder();
        int slide = b.Container(SlideType);
        int directory = b.Directory((1, [slide]));
        int missing = b.UserEdit(0, directory, docPersistIdRef: 7);
        int wrongKind = b.UserEdit(0, directory);
        byte[] stream = b.ToArray();

        var missingRun = new Run(stream, missing);
        var wrongRun = new Run(stream, wrongKind);

        Assert.IsFalse(missingRun.Succeeded);
        Assert.IsNull(missingRun.Directory);
        Assert.AreEqual(PersistDirectoryError.DocumentNotFound, missingRun.Error);
        CollectionAssert.AreEqual(s_ps2206, missingRun.Codes);
        Assert.IsFalse(wrongRun.Succeeded);
        Assert.AreEqual(PersistDirectoryError.DocumentNotFound, wrongRun.Error);
        CollectionAssert.AreEqual(s_ps2203, wrongRun.Codes);
        Assert.AreEqual(slide, wrongRun.Sink.Diagnostics[0].Location!.ByteOffset);
    }

    [TestMethod]
    public void TryBuild_InvalidCurrentEdit_FailsWithoutADirectory()
    {
        // FR-PPT-020: offset 0, beyond the stream, at a record other than RT_UserEditAtom, and at a UserEditAtom shorter than 0x1C.
        ThreeEdits file = BuildThreeEdits();
        var b = new StreamBuilder();
        int document = b.Container(DocumentType);
        _ = b.Directory((1, [document]));
        int shortEdit = b.Record(UserEditType, 0, 0, new byte[0x18]);
        byte[] shortStream = b.ToArray();

        var zero = new Run(file.Stream, 0);
        var beyond = new Run(file.Stream, file.Stream.Length - 4);
        var negative = new Run(file.Stream, -1);
        var notAnEdit = new Run(file.Stream, file.Document);
        var tooShort = new Run(shortStream, shortEdit);

        foreach (Run run in new[] { zero, beyond, negative, notAnEdit, tooShort })
        {
            Assert.IsFalse(run.Succeeded);
            Assert.IsNull(run.Directory);
            Assert.AreEqual(PersistDirectoryError.InvalidCurrentEdit, run.Error);
        }

        Assert.AreEqual(0, notAnEdit.Sink.Count);
        CollectionAssert.AreEqual(s_ps2204, tooShort.Codes);
    }

    [TestMethod]
    public void TryBuild_CurrentEditWithoutAPersistDirectory_Fails()
    {
        var b = new StreamBuilder();
        int document = b.Container(DocumentType);
        int intoTheVoid = b.UserEdit(0, 0x7FFF_0000);
        int atTheDocument = b.UserEdit(0, document);

        var voidRun = new Run(b.ToArray(), intoTheVoid);
        var documentRun = new Run(b.ToArray(), atTheDocument);

        Assert.AreEqual(PersistDirectoryError.InvalidCurrentPersistDirectory, voidRun.Error);
        Assert.AreEqual(PersistDirectoryError.InvalidCurrentPersistDirectory, documentRun.Error);
        Assert.IsFalse(voidRun.Succeeded || documentRun.Succeeded);
    }

    [TestMethod]
    public void TryBuild_OlderEditWithABrokenLink_EndsTheWalkWithPS2203()
    {
        // offsetLastEdit of edit 2 points at the first slide instead of edit 1, so the document, stored only by edit 1, is lost.
        ThreeEdits file = BuildThreeEdits();
        byte[] stream = Patched(file.Stream, file.Edit2, file.SlideA);

        var run = new Run(stream, file.Edit3);

        Assert.IsFalse(run.Succeeded);
        Assert.AreEqual(PersistDirectoryError.DocumentNotFound, run.Error);
        CollectionAssert.AreEqual(s_ps2203, run.Codes);
        Assert.AreEqual(file.SlideA, run.Sink.Diagnostics[0].Location!.ByteOffset);
    }

    [TestMethod]
    public void TryBuild_OlderEditWithoutAPersistDirectory_IsSkippedWithPS2203()
    {
        // Edit 2 names a persist directory beyond the stream; the walk goes on to edit 1, whose entries are used.
        var b = new StreamBuilder();
        int document = b.Container(DocumentType);
        int slideA = b.Container(SlideType);
        int edit1 = b.UserEdit(0, b.Directory((1, [document]), (2, [slideA])));
        int edit2 = b.UserEdit(edit1, 0x7FFF_0000);
        int slideC = b.Container(SlideType);
        int edit3 = b.UserEdit(edit2, b.Directory((3, [slideC])));

        var run = new Run(b.ToArray(), edit3);

        Assert.IsTrue(run.Succeeded);
        CollectionAssert.AreEqual(s_ps2203, run.Codes);
        Assert.AreEqual(0x7FFF_0000L, run.Sink.Diagnostics[0].Location!.ByteOffset);
        Assert.AreEqual(3, run.Directory!.UserEditCount);
        Assert.AreEqual(slideA, run.OffsetOf(2));
        Assert.AreEqual(slideC, run.OffsetOf(3));
    }

    [TestMethod]
    public void TryBuild_DuplicateIdentifierInOneDirectory_KeepsTheFirstWithPS2203()
    {
        var b = new StreamBuilder();
        int document = b.Container(DocumentType);
        int first = b.Container(SlideType);
        int second = b.Container(SlideType);
        int directory = b.Directory((1, [document, first]), (2, [second]));
        int edit = b.UserEdit(0, directory);

        var run = new Run(b.ToArray(), edit);

        Assert.IsTrue(run.Succeeded);
        Assert.AreEqual(first, run.OffsetOf(2));
        CollectionAssert.AreEqual(s_ps2203, run.Codes);
        // The repeated entry is the third: after the word and two offsets of the first entry (12 bytes) and the word of the second (4).
        Assert.AreEqual(directory + 8 + 16, run.Sink.Diagnostics[0].Location!.ByteOffset);
    }

    [TestMethod]
    public void TryBuild_EntryHeldOnlyInPart_IsSkippedWithPS2204()
    {
        // Entry 1 is whole; entry 5 announces 3 offsets but the atom holds one, and its word starts 8 bytes into the body.
        var b = new StreamBuilder();
        int document = b.Container(DocumentType);
        int slide = b.Container(SlideType);
        byte[] body = new byte[16];
        BinaryPrimitives.WriteUInt32LittleEndian(body, 1u | (1u << 20));
        BinaryPrimitives.WriteUInt32LittleEndian(body.AsSpan(4), (uint)document);
        BinaryPrimitives.WriteUInt32LittleEndian(body.AsSpan(8), 5u | (3u << 20));
        BinaryPrimitives.WriteUInt32LittleEndian(body.AsSpan(12), (uint)slide);
        int directory = b.Record(PersistDirectoryType, 0, 0, body);
        int edit = b.UserEdit(0, directory);

        var run = new Run(b.ToArray(), edit);

        Assert.IsTrue(run.Succeeded);
        CollectionAssert.AreEqual(s_idOne, run.Directory!.PersistIds.ToArray());
        CollectionAssert.AreEqual(s_ps2204, run.Codes);
        Assert.AreEqual(directory + 8 + 8, run.Sink.Diagnostics[0].Location!.ByteOffset);
    }

    [TestMethod]
    public void TryBuild_TrailingBytesShorterThanAnEntry_AreReportedWithPS2204()
    {
        var b = new StreamBuilder();
        int document = b.Container(DocumentType);
        byte[] body = new byte[10];
        BinaryPrimitives.WriteUInt32LittleEndian(body, 1u | (1u << 20));
        BinaryPrimitives.WriteUInt32LittleEndian(body.AsSpan(4), (uint)document);
        int directory = b.Record(PersistDirectoryType, 0, 0, body);
        int edit = b.UserEdit(0, directory);

        var run = new Run(b.ToArray(), edit);

        Assert.IsTrue(run.Succeeded);
        CollectionAssert.AreEqual(s_ps2204, run.Codes);
        Assert.AreEqual(directory + 8 + 8, run.Sink.Diagnostics[0].Location!.ByteOffset);
    }

    [TestMethod]
    public void TryBuild_EncryptSessionPersistIdRef_MarksTheFileEncryptedAndChecksOffsetsAgainstTheStreamOnly()
    {
        // The persist objects of an encrypted file start with encrypted headers: here 8 bytes that are no record type, which a plain
        // file would reject. An offset beyond the stream is still rejected.
        var b = new StreamBuilder();
        int document = b.Bytes(0x13, 0x57, 0x9B, 0xDF, 0x02, 0x46, 0x8A, 0xCE);
        int session = b.Record(0x2F14, 0xF, 0, []);
        int directory = b.Directory((1, [document, session]), (3, [0x7FFF_0000]));
        int edit = b.UserEdit(0, directory, encryptSession: 2);
        byte[] stream = b.ToArray();

        var run = new Run(stream, edit);
        var plainRun = new Run(stream, edit, encryptedToken: false);

        Assert.IsTrue(run.Succeeded);
        Assert.IsTrue(run.Directory!.IsEncrypted);
        Assert.AreEqual(2u, run.Directory.CurrentEdit.EncryptSessionPersistIdRef);
        Assert.IsTrue(run.Directory.CurrentEdit.HasEncryptSession);
        Assert.AreEqual(document, run.Directory.DocumentOffset);
        Assert.AreEqual(session, run.OffsetOf(2));
        CollectionAssert.AreEqual(s_ps2203, run.Codes);
        Assert.IsTrue(plainRun.Succeeded);
    }

    [TestMethod]
    public void TryBuild_EncryptedHeaderToken_MarksTheFileEncrypted()
    {
        var b = new StreamBuilder();
        int document = b.Bytes(0x13, 0x57, 0x9B, 0xDF, 0x02, 0x46, 0x8A, 0xCE);
        int edit = b.UserEdit(0, b.Directory((1, [document])));
        byte[] stream = b.ToArray();

        var encrypted = new Run(stream, edit, encryptedToken: true);
        var plain = new Run(stream, edit, encryptedToken: false);

        Assert.IsTrue(encrypted.Succeeded);
        Assert.IsTrue(encrypted.Directory!.IsEncrypted);
        Assert.IsNull(encrypted.Directory.CurrentEdit.EncryptSessionPersistIdRef);
        Assert.IsFalse(plain.Succeeded);
        Assert.AreEqual(PersistDirectoryError.DocumentNotFound, plain.Error);
        CollectionAssert.AreEqual(s_ps2203, plain.Codes);
    }

    [TestMethod]
    public void TryBuild_UnexpectedUserEditValues_AreAcceptedWithPS2206()
    {
        // recVer 1, version 1, minorVersion 1, majorVersion 4 and recLen 0x1E (2 trailing bytes, too few for encryptSessionPersistIdRef)
        // come here; all but version, which the format says is ignored, are reported.
        var b = new StreamBuilder();
        int document = b.Container(DocumentType);
        int edit = b.UserEdit(0, b.Directory((1, [document])), version: 1, minor: 1, major: 4, extra: new byte[2], recVer: 1);

        var run = new Run(b.ToArray(), edit);

        Assert.IsTrue(run.Succeeded);
        Assert.AreEqual((ushort)1, run.Directory!.CurrentEdit.Version);
        Assert.AreEqual((byte)1, run.Directory.CurrentEdit.MinorVersion);
        Assert.AreEqual((byte)4, run.Directory.CurrentEdit.MajorVersion);
        Assert.IsNull(run.Directory.CurrentEdit.EncryptSessionPersistIdRef);
        Assert.IsFalse(run.Directory.IsEncrypted);
        CollectionAssert.AreEqual(s_fourPs2206, run.Codes);
    }

    [TestMethod]
    public void TryBuild_MorePersistObjectsThanTheLimit_Throws()
    {
        var b = new StreamBuilder();
        int document = b.Container(DocumentType);
        int slide = b.Container(SlideType);
        int edit = b.UserEdit(0, b.Directory((1, [document, slide, slide])));
        byte[] stream = b.ToArray();

        var sink = new CollectingDiagnosticsSink();
        var reporter = new DiagnosticsReporter(sink);
        PptLimits limits = PptLimits.Default with { MaxPersistObjects = 2 };
        var reader = new RecordReader(new ReadOnlySequence<byte>(stream), reporter, null, limits);

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(
            () => PersistDirectory.TryBuild(reader, edit, false, reporter, limits, default, out _, out _));
        Assert.AreEqual(PptLimits.PersistObjectsId, exception.LimitId);

        var exact = new Run(stream, edit, limits: PptLimits.Default with { MaxPersistObjects = 3 });
        Assert.IsTrue(exact.Succeeded);
    }

    [TestMethod]
    public void TryBuild_CanceledToken_Throws()
    {
        ThreeEdits file = BuildThreeEdits();
        using var source = new CancellationTokenSource();
        source.Cancel();

        Assert.ThrowsExactly<OperationCanceledException>(() => new Run(file.Stream, file.Edit3, cancellationToken: source.Token));
    }

    [TestMethod]
    public void TryBuild_StreamSplitOverSegments_BuildsTheSameDirectory()
    {
        ThreeEdits file = BuildThreeEdits();
        byte[] s = file.Stream;
        int[] cuts = [3, file.Edit1 + 5, file.Edit2 + 13, file.Edit3 - 2, s.Length];
        var first = new Segment(s[..cuts[0]], 0);
        Segment last = first;
        for (int i = 1; i < cuts.Length; i++)
        {
            last = last.Append(s[cuts[i - 1]..cuts[i]]);
        }

        var sequence = new ReadOnlySequence<byte>(first, 0, last, last.Memory.Length);
        var split = new Run(sequence, file.Edit3);
        var whole = new Run(s, file.Edit3);

        Assert.IsFalse(sequence.IsSingleSegment);
        Assert.IsTrue(split.Succeeded);
        CollectionAssert.AreEqual(whole.Directory!.PersistIds.ToArray(), split.Directory!.PersistIds.ToArray());
        foreach (uint id in whole.Directory.PersistIds)
        {
            Assert.AreEqual(whole.OffsetOf(id), split.OffsetOf(id));
        }

        Assert.AreEqual(whole.Directory.CurrentEdit, split.Directory.CurrentEdit);
        Assert.AreEqual(0, split.Sink.Count);
    }

    [TestMethod]
    public void TryBuild_EveryTruncationAndFlippedByte_NeverThrows()
    {
        // Damaged input ends in a directory or a typed error, never in an exception or a read beyond the stream.
        ThreeEdits file = BuildThreeEdits();
        for (int length = 0; length <= file.Stream.Length; length++)
        {
            var run = new Run(file.Stream[..length], file.Edit3);

            Assert.AreEqual(run.Succeeded, run.Directory is not null);
            Assert.AreEqual(run.Succeeded, run.Error == PersistDirectoryError.None);
        }

        for (int index = 0; index < file.Stream.Length; index++)
        {
            byte[] damaged = [.. file.Stream];
            damaged[index] ^= 0xFF;

            var run = new Run(damaged, file.Edit3);

            Assert.AreEqual(run.Succeeded, run.Directory is not null);
        }
    }

    [TestMethod]
    public void TryBuild_NullArguments_Throw()
    {
        ThreeEdits file = BuildThreeEdits();
        var reporter = new DiagnosticsReporter(new CollectingDiagnosticsSink());
        var reader = new RecordReader(new ReadOnlySequence<byte>(file.Stream), reporter);

        Assert.ThrowsExactly<ArgumentNullException>(() => PersistDirectory.TryBuild(null!, file.Edit3, false, reporter, null, default, out _, out _));
        Assert.ThrowsExactly<ArgumentNullException>(() => PersistDirectory.TryBuild(reader, file.Edit3, false, null!, null, default, out _, out _));
        Assert.ThrowsExactly<ArgumentNullException>(() => UserEditAtom.TryRead(reader, file.Edit3, null!, out _, out _));
    }

    [TestMethod]
    public void UserEditAtomTryRead_ReportsWhyNoAtomWasRead()
    {
        ThreeEdits file = BuildThreeEdits();
        var reporter = new DiagnosticsReporter(new CollectingDiagnosticsSink());
        var reader = new RecordReader(new ReadOnlySequence<byte>(file.Stream), reporter);

        Assert.IsTrue(UserEditAtom.TryRead(reader, file.Edit1, reporter, out UserEditAtom? atom, out UserEditParseError none));
        Assert.AreEqual(UserEditParseError.None, none);
        Assert.AreEqual(0u, atom.OffsetLastEdit);
        Assert.AreEqual(4u, atom.PersistIdSeed);
        Assert.IsFalse(UserEditAtom.TryRead(reader, file.Stream.Length - 7, reporter, out _, out UserEditParseError outside));
        Assert.AreEqual(UserEditParseError.OutsideStream, outside);
        Assert.IsFalse(UserEditAtom.TryRead(reader, file.SlideA, reporter, out _, out UserEditParseError other));
        Assert.AreEqual(UserEditParseError.NotUserEditAtom, other);
    }

    [TestMethod]
    public void RecordReaderTryPeekHeader_ReadsWithinTheStreamOnlyAndCountsNothing()
    {
        ThreeEdits file = BuildThreeEdits();
        var sink = new CollectingDiagnosticsSink();
        var reader = new RecordReader(new ReadOnlySequence<byte>(file.Stream), new DiagnosticsReporter(sink));

        Assert.IsTrue(reader.TryPeekHeader(file.Edit3, out RecordHeader header));
        Assert.AreEqual(UserEditType, header.Type);
        Assert.AreEqual(0x1Cu, header.Length);
        Assert.IsTrue(reader.TryPeekHeader(file.Stream.Length - 8, out _));
        Assert.IsFalse(reader.TryPeekHeader(file.Stream.Length - 7, out RecordHeader none));
        Assert.AreEqual(default(RecordHeader), none);
        Assert.IsFalse(reader.TryPeekHeader(-1, out _));
        Assert.IsFalse(reader.TryPeekHeader(long.MaxValue, out _));
        Assert.AreEqual(0L, reader.RecordCount);
        Assert.AreEqual(0, sink.Count);
    }

    private static byte[] Patched(byte[] stream, int userEdit, int offsetLastEdit)
    {
        byte[] copy = [.. stream];
        BinaryPrimitives.WriteUInt32LittleEndian(copy.AsSpan(userEdit + 16), (uint)offsetLastEdit);
        return copy;
    }
}
