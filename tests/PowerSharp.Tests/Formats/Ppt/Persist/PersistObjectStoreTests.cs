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
/// Tests of <see cref="PersistObjectStore"/> and <see cref="LastViewTable"/> (T22.02.03, FR-PPT-025, FR-PPT-030, SR-PPT-020): lazy access
/// to persist objects, their classification by record type, the kind-mismatch path, and the values recorded from the newest user edit.
/// The streams are written record by record by <see cref="StreamBuilder"/>; every expected offset is a position the builder returned.
/// The record types are the numbers of [MS-PPT], not the names of the enumeration under test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PPT-025")]
[Requirement("FR-PPT-030")]
[Requirement("SR-PPT-020")]
public sealed class PersistObjectStoreTests
{
    private const ushort DocumentType = 0x03E8;
    private const ushort SlideType = 0x03EE;
    private const ushort NotesType = 0x03F0;
    private const ushort MainMasterType = 0x03F8;
    private const ushort HandoutType = 0x0FC9;
    private const ushort UserEditType = 0x0FF5;
    private const ushort ExternalOleObjectStgType = 0x1011;
    private const ushort PersistDirectoryType = 0x1772;
    private const ushort CryptSessionType = 0x2F14;

    private static readonly string[] s_ps2203 = ["PS2203"];

    private sealed class StreamBuilder
    {
        private readonly List<byte> _bytes = [];

        public int Position => _bytes.Count;

        public int Record(ushort type, byte version, byte[] body)
        {
            int at = Position;
            byte[] header = new byte[8];
            BinaryPrimitives.WriteUInt16LittleEndian(header, version);
            BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(2), type);
            BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(4), (uint)body.Length);
            _bytes.AddRange(header);
            _bytes.AddRange(body);
            return at;
        }

        public int Container(ushort type)
        {
            return Record(type, 0xF, []);
        }

        public int Atom(ushort type)
        {
            return Record(type, 0, [1, 2, 3, 4]);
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

            return Record(PersistDirectoryType, 0, [.. body]);
        }

        public int UserEdit(int offsetPersistDirectory, uint lastSlideIdRef, uint persistIdSeed, ushort lastView, uint? encryptSession = null)
        {
            byte[] body = new byte[encryptSession is null ? 0x1C : 0x20];
            Span<byte> span = body;
            BinaryPrimitives.WriteUInt32LittleEndian(span, lastSlideIdRef);
            span[7] = 3;
            BinaryPrimitives.WriteUInt32LittleEndian(span[12..], (uint)offsetPersistDirectory);
            BinaryPrimitives.WriteUInt32LittleEndian(span[16..], 1);
            BinaryPrimitives.WriteUInt32LittleEndian(span[20..], persistIdSeed);
            BinaryPrimitives.WriteUInt16LittleEndian(span[24..], lastView);
            if (encryptSession is uint session)
            {
                BinaryPrimitives.WriteUInt32LittleEndian(span[28..], session);
            }

            return Record(UserEditType, 0, body);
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

    /// <summary>A file with one persist object of each kind: ids 1 to 8, in the order document, slide, slide, main master, notes, handout, storage, session.</summary>
    private sealed class Fixture
    {
        public Fixture(bool encrypted = false)
        {
            var b = new StreamBuilder();
            Document = b.Container(DocumentType);
            SlideA = b.Container(SlideType);
            SlideB = b.Container(SlideType);
            Master = b.Container(MainMasterType);
            Notes = b.Container(NotesType);
            Handout = b.Container(HandoutType);
            Storage = b.Atom(ExternalOleObjectStgType);
            Session = b.Container(CryptSessionType);
            int directory = b.Directory((1, [Document, SlideA, SlideB, Master, Notes, Handout, Storage, Session]));
            int edit = b.UserEdit(directory, lastSlideIdRef: 0x103, persistIdSeed: 9, lastView: 0x0008, encryptSession: encrypted ? 8u : null);

            Sink = new CollectingDiagnosticsSink();
            var reporter = new DiagnosticsReporter(Sink);
            var reader = new RecordReader(new ReadOnlySequence<byte>(b.ToArray()), reporter, PptStreamSet.PowerPointDocumentName);
            Assert.IsTrue(
                PersistDirectory.TryBuild(reader, edit, encrypted, reporter, null, CancellationToken.None, out PersistDirectory? built, out PersistDirectoryError error),
                error.ToString());
            Reader = reader;
            Store = new PersistObjectStore(reader, built!, reporter);
        }

        public CollectingDiagnosticsSink Sink { get; }

        public RecordReader Reader { get; }

        public PersistObjectStore Store { get; }

        public int Document { get; }

        public int SlideA { get; }

        public int SlideB { get; }

        public int Master { get; }

        public int Notes { get; }

        public int Handout { get; }

        public int Storage { get; }

        public int Session { get; }

        public string[] Codes => [.. Sink.Diagnostics.Select(static d => d.Code.Value)];
    }

    [TestMethod]
    public void TryClassify_EachKind_IsTheOneOfItsRecordType()
    {
        var file = new Fixture();

        (uint Id, PersistObjectRecordKind Kind)[] expected =
        [
            (1, PersistObjectRecordKind.Document),
            (2, PersistObjectRecordKind.Slide),
            (3, PersistObjectRecordKind.Slide),
            (4, PersistObjectRecordKind.MainMaster),
            (5, PersistObjectRecordKind.Notes),
            (6, PersistObjectRecordKind.Handout),
            (7, PersistObjectRecordKind.Storage),
            (8, PersistObjectRecordKind.CryptSession),
        ];
        foreach ((uint id, PersistObjectRecordKind kind) in expected)
        {
            Assert.AreEqual(PersistLookupStatus.Found, file.Store.TryClassify(id, out PersistObjectRecordKind actual), $"id {id}");
            Assert.AreEqual(kind, actual, $"id {id}");
        }

        Assert.AreEqual(8, file.Store.ClassifiedCount);
        Assert.AreEqual(0, file.Store.ParsedCount, "classifying reads no record");
        Assert.AreEqual(0, file.Sink.Count);
    }

    [TestMethod]
    public void KindOf_RecordTypesThatNoPersistObjectHas_IsNone()
    {
        Assert.AreEqual(PersistObjectRecordKind.None, PersistObjectStore.KindOf(0x03E9)); // DocumentAtom
        Assert.AreEqual(PersistObjectRecordKind.None, PersistObjectStore.KindOf(UserEditType));
        Assert.AreEqual(PersistObjectRecordKind.None, PersistObjectStore.KindOf(0xF000));
        Assert.AreEqual(PersistObjectRecordKind.None, PersistObjectStore.KindOf(0));
    }

    [TestMethod]
    public void TryGet_ObjectsOneAtATime_ParsesEachRecordOnceOnFirstUse()
    {
        var file = new Fixture();
        Assert.AreEqual(0, file.Store.ParsedCount);
        Assert.AreEqual(0, file.Store.ClassifiedCount);
        long recordsBefore = file.Reader.RecordCount;

        Assert.AreEqual(PersistLookupStatus.Found, file.Store.TryGet(3, PersistObjectRecordKind.Slide, out PersistObject slide));

        Assert.AreEqual(1, file.Store.ParsedCount);
        Assert.AreEqual(1, file.Store.ClassifiedCount);
        Assert.AreEqual(recordsBefore + 1, file.Reader.RecordCount);
        Assert.AreEqual(3u, slide.PersistId);
        Assert.AreEqual(PersistObjectRecordKind.Slide, slide.Kind);
        Assert.AreEqual(file.SlideB, slide.Offset);
        Assert.AreEqual(file.SlideB, slide.Record.Offset);
        Assert.AreEqual(SlideType, slide.Record.Header.Type);

        // The same object again costs nothing.
        Assert.AreEqual(PersistLookupStatus.Found, file.Store.TryGet(3, PersistObjectRecordKind.Slide, out PersistObject again));
        Assert.AreEqual(slide, again);
        Assert.AreEqual(1, file.Store.ParsedCount);
        Assert.AreEqual(recordsBefore + 1, file.Reader.RecordCount);

        Assert.AreEqual(PersistLookupStatus.Found, file.Store.TryGet(5, PersistObjectRecordKind.Notes, out PersistObject notes));
        Assert.AreEqual(2, file.Store.ParsedCount);
        Assert.AreEqual(2, file.Store.ClassifiedCount);
        Assert.AreEqual(file.Notes, notes.Offset);
        Assert.AreEqual(0, file.Sink.Count);
    }

    [TestMethod]
    public void TryGet_ClassifiedButNotYetRead_ReadsTheRecordOnTheFirstSuccessfulGet()
    {
        var file = new Fixture();
        _ = file.Store.TryClassify(4, out _);
        Assert.AreEqual(0, file.Store.ParsedCount);

        Assert.AreEqual(PersistLookupStatus.Found, file.Store.TryGet(4, PersistObjectRecordKind.MainMaster, out PersistObject master));

        Assert.AreEqual(1, file.Store.ParsedCount);
        Assert.AreEqual(1, file.Store.ClassifiedCount);
        Assert.AreEqual(file.Master, master.Offset);
    }

    [TestMethod]
    public void TryGet_StorageKind_ServesExOleObjStgVbaProjectStgAndExControlStgAlike()
    {
        var file = new Fixture();

        Assert.AreEqual(PersistLookupStatus.Found, file.Store.TryGet(7, PersistObjectRecordKind.Storage, out PersistObject storage));

        Assert.AreEqual(file.Storage, storage.Offset);
        Assert.AreEqual(4, storage.Record.BodyLength);
        Assert.AreEqual(PersistObjectRecordKind.Storage, storage.Kind);
    }

    [TestMethod]
    public void TryGet_KindMismatch_DropsTheReferenceWithPS2203AndReadsNoRecord()
    {
        var file = new Fixture();

        // A notes reference that names a slide.
        PersistLookupStatus status = file.Store.TryGet(2, PersistObjectRecordKind.Notes, out PersistObject dropped);

        Assert.AreEqual(PersistLookupStatus.KindMismatch, status);
        Assert.AreEqual(default, dropped);
        CollectionAssert.AreEqual(s_ps2203, file.Codes);
        Assert.AreEqual((long?)file.SlideA, file.Sink.Diagnostics[0].Location?.ByteOffset);
        Assert.AreEqual(0, file.Store.ParsedCount);
        Assert.AreEqual(1, file.Store.ClassifiedCount);

        // The object is still there for a reference that expects its kind.
        Assert.AreEqual(PersistLookupStatus.Found, file.Store.TryGet(2, PersistObjectRecordKind.Slide, out PersistObject slide));
        Assert.AreEqual(file.SlideA, slide.Offset);
        Assert.AreEqual(1, file.Sink.Count);
    }

    [TestMethod]
    public void TryGet_ObjectWhoseRecordIsNoPersistKind_IsAMismatchForEveryExpectation()
    {
        // A persist directory may point at any record that can lie at the top level of the stream, here a UserEditAtom.
        var b = new StreamBuilder();
        int document = b.Container(DocumentType);
        int stray = b.Record(UserEditType, 0, new byte[0x1C]);
        int directory = b.Directory((1, [document, stray]));
        int edit = b.UserEdit(directory, 0x100, 3, 1);
        var sink = new CollectingDiagnosticsSink();
        var reporter = new DiagnosticsReporter(sink);
        var reader = new RecordReader(new ReadOnlySequence<byte>(b.ToArray()), reporter, PptStreamSet.PowerPointDocumentName);
        Assert.IsTrue(PersistDirectory.TryBuild(reader, edit, false, reporter, null, CancellationToken.None, out PersistDirectory? built, out _));
        var store = new PersistObjectStore(reader, built!, reporter);

        Assert.AreEqual(PersistLookupStatus.Found, store.TryClassify(2, out PersistObjectRecordKind kind));
        Assert.AreEqual(PersistObjectRecordKind.None, kind);
        Assert.AreEqual(PersistLookupStatus.KindMismatch, store.TryGet(2, PersistObjectRecordKind.Any, out _));
        Assert.AreEqual(1, sink.Count);
        Assert.AreEqual(0, store.ParsedCount);
    }

    [TestMethod]
    public void TryGet_CombinedExpectation_AcceptsEitherKind()
    {
        var file = new Fixture();
        const PersistObjectRecordKind MasterOrSlide = PersistObjectRecordKind.MainMaster | PersistObjectRecordKind.Slide;

        Assert.AreEqual(PersistLookupStatus.Found, file.Store.TryGet(4, MasterOrSlide, out PersistObject master));
        Assert.AreEqual(PersistLookupStatus.Found, file.Store.TryGet(2, MasterOrSlide, out PersistObject slide));
        Assert.AreEqual(PersistLookupStatus.KindMismatch, file.Store.TryGet(5, MasterOrSlide, out _));

        Assert.AreEqual(PersistObjectRecordKind.MainMaster, master.Kind);
        Assert.AreEqual(PersistObjectRecordKind.Slide, slide.Kind);
        Assert.AreEqual(1, file.Sink.Count);
    }

    [TestMethod]
    public void TryGet_AnyExpectation_AcceptsEveryKind()
    {
        var file = new Fixture();

        for (uint id = 1; id <= 8; id++)
        {
            Assert.AreEqual(PersistLookupStatus.Found, file.Store.TryGet(id, PersistObjectRecordKind.Any, out _), $"id {id}");
        }

        Assert.AreEqual(8, file.Store.ParsedCount);
        Assert.AreEqual(0, file.Sink.Count);
    }

    [TestMethod]
    public void TryGet_NoExpectedKind_AcceptsNothing()
    {
        var file = new Fixture();

        Assert.AreEqual(PersistLookupStatus.KindMismatch, file.Store.TryGet(1, PersistObjectRecordKind.None, out _));
    }

    [TestMethod]
    public void TryGet_IdentifierNotInTheDirectory_ReportsPS2203ButIdentifierZeroIsQuiet()
    {
        var file = new Fixture();

        Assert.AreEqual(PersistLookupStatus.NotInDirectory, file.Store.TryGet(0, PersistObjectRecordKind.Slide, out PersistObject none));
        Assert.AreEqual(default, none);
        Assert.AreEqual(0, file.Sink.Count);

        Assert.AreEqual(PersistLookupStatus.NotInDirectory, file.Store.TryGet(99, PersistObjectRecordKind.Slide, out _));
        Assert.AreEqual(PersistLookupStatus.NotInDirectory, file.Store.TryClassify(99, out PersistObjectRecordKind kind));
        Assert.AreEqual(PersistObjectRecordKind.None, kind);
        CollectionAssert.AreEqual(s_ps2203, file.Codes);
        Assert.AreEqual(0, file.Store.ClassifiedCount);
    }

    [TestMethod]
    public void Store_RecordsTheValuesOfTheNewestUserEdit()
    {
        var file = new Fixture();

        Assert.AreEqual(9u, file.Store.PersistIdSeed);
        Assert.AreEqual(0x103u, file.Store.LastSlideIdRef);
        Assert.AreEqual((ushort)0x0008, file.Store.LastView);
        Assert.AreEqual(ViewType.SlideSorter, file.Store.LastViewType);
        Assert.AreEqual(0, file.Store.ClassifiedCount, "reading the recorded values classifies nothing");
    }

    [TestMethod]
    public void TryGet_EncryptedFile_ClassifiesTheSessionOnlyAndReportsNothing()
    {
        var file = new Fixture(encrypted: true);

        Assert.IsTrue(file.Store.Directory.IsEncrypted);
        Assert.AreEqual(PersistLookupStatus.Found, file.Store.TryGet(8, PersistObjectRecordKind.CryptSession, out PersistObject session));
        Assert.AreEqual(file.Session, session.Offset);
        Assert.AreEqual(PersistLookupStatus.Encrypted, file.Store.TryGet(2, PersistObjectRecordKind.Slide, out PersistObject slide));
        Assert.AreEqual(default, slide);
        Assert.AreEqual(PersistLookupStatus.Encrypted, file.Store.TryClassify(1, out PersistObjectRecordKind kind));
        Assert.AreEqual(PersistObjectRecordKind.None, kind);
        Assert.AreEqual(0, file.Sink.Count);
        Assert.AreEqual(1, file.Store.ParsedCount);
    }

    [TestMethod]
    public void Constructor_NullArguments_Throw()
    {
        var file = new Fixture();
        var reporter = new DiagnosticsReporter(new CollectingDiagnosticsSink());

        Assert.ThrowsExactly<ArgumentNullException>(() => new PersistObjectStore(null!, file.Store.Directory, reporter));
        Assert.ThrowsExactly<ArgumentNullException>(() => new PersistObjectStore(file.Reader, null!, reporter));
        Assert.ThrowsExactly<ArgumentNullException>(() => new PersistObjectStore(file.Reader, file.Store.Directory, null!));
    }

    [TestMethod]
    public void LastViewTable_ToViewType_FollowsTable522()
    {
        // [MS-PPT] ViewTypeEnum values 0x0001 to 0x0012 and three values outside it; the expectation is table 5.2.2 written out by hand.
        ViewType[] expected =
        [
            ViewType.Slide,          // 0 (not an enumeration value)
            ViewType.Slide,          // 1 V_Slide
            ViewType.SlideMaster,    // 2 V_SlideMaster
            ViewType.Notes,          // 3 V_Notes
            ViewType.Handout,        // 4 V_Handout
            ViewType.NotesMaster,    // 5 V_NotesMaster
            ViewType.Slide,          // 6 V_OutlineMaster
            ViewType.Outline,        // 7 V_Outline
            ViewType.SlideSorter,    // 8 V_SlideSorter
            ViewType.Slide,          // 9 V_VisualBasic
            ViewType.SlideMaster,    // 10 V_TitleMaster
            ViewType.Slide,          // 11 V_SlideShow
            ViewType.Slide,          // 12 V_SlideShowFullScreen
            ViewType.Notes,          // 13 V_NotesText
            ViewType.Slide,          // 14 V_PrintPreview
            ViewType.SlideThumbnail, // 15 V_Thumbnails
            ViewType.Slide,          // 16 V_MasterThumbnails
            ViewType.Slide,          // 17 V_PodiumSlideView
            ViewType.Slide,          // 18 V_PodiumNotesView
            ViewType.Slide,          // 19 (not an enumeration value)
        ];

        for (int value = 0; value < expected.Length; value++)
        {
            Assert.AreEqual(expected[value], LastViewTable.ToViewType((ushort)value), $"lastView {value}");
        }

        Assert.AreEqual(ViewType.Slide, LastViewTable.ToViewType(0xFFFF));
    }

    [TestMethod]
    public void LastViewTable_FromViewType_IsTheLeftInverseOfTheForwardTable()
    {
        // SR-PPT-020: forward(reverse(v)) == v for every view the forward table produces.
        ViewType[] produced =
        [
            ViewType.Slide, ViewType.SlideMaster, ViewType.Notes, ViewType.Handout,
            ViewType.NotesMaster, ViewType.Outline, ViewType.SlideSorter, ViewType.SlideThumbnail,
        ];
        foreach (ViewType view in produced)
        {
            Assert.AreEqual(view, LastViewTable.ToViewType(LastViewTable.FromViewType(view)), view.ToString());
        }

        ushort[] written = [.. produced.Select(LastViewTable.FromViewType)];
        CollectionAssert.AreEqual(new ushort[] { 1, 2, 3, 4, 5, 7, 8, 15 }, written);
        Assert.AreEqual((ushort)1, LastViewTable.FromViewType(ViewType.NotDefined));
        Assert.AreEqual((ushort)1, LastViewTable.FromViewType((ViewType)99));
    }
}
