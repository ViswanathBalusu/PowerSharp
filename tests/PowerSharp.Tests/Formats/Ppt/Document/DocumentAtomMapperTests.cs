// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers;
using System.Buffers.Binary;
using PowerSharp.Formats.Ppt;
using PowerSharp.Formats.Ppt.Document;
using PowerSharp.Formats.Ppt.Persist;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Ppt.Document;

/// <summary>
/// Tests of <see cref="DocumentAtomMapper"/> and <see cref="DocumentContainerReader"/> (T22.03.01, FR-PPT-040, FR-PPT-050, FR-PPT-051,
/// SR-PPT-001): each field of the <c>DocumentAtom</c>, the rounding of odd master-unit values to EMU, the slide-size type table, the
/// preservation of the routing slip and of the HTML publish, broadcast and envelope records, and the print options. The streams are
/// written record by record; record type numbers and the expected EMU values are literals (one master unit is 1587.5 EMU), not computed by
/// the code under test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PPT-040")]
[Requirement("FR-PPT-050")]
[Requirement("FR-PPT-051")]
[Requirement("SR-PPT-001")]
public sealed class DocumentAtomMapperTests
{
    private const ushort DocumentType = 0x03E8;
    private const ushort DocumentAtomType = 0x03E9;
    private const ushort SummaryType = 0x0402;
    private const ushort RoutingSlipType = 0x0406;
    private const ushort ProgTagsType = 0x1388;
    private const ushort ProgBinaryTagType = 0x138A;
    private const ushort BinaryTagDataBlobType = 0x138B;
    private const ushort PrintOptionsType = 0x1770;
    private const ushort HtmlPublishInfo9Type = 0x177D;
    private const ushort BroadcastDocInfo9Type = 0x177E;
    private const ushort EnvelopeFlags9Type = 0x1784;
    private const ushort EnvelopeData9Type = 0x1785;
    private const ushort PersistDirectoryType = 0x1772;
    private const ushort UserEditType = 0x0FF5;

    private static readonly string[] s_ps2204 = ["PS2204"];
    private static readonly string[] s_ps2204Twice = ["PS2204", "PS2204"];
    private static readonly string[] s_ps2206 = ["PS2206"];
    private static readonly byte[] s_damage = [0x00, 0xFF];

    private static byte[] Record(ushort type, byte version, ushort instance, byte[] body)
    {
        byte[] bytes = new byte[8 + body.Length];
        BinaryPrimitives.WriteUInt16LittleEndian(bytes, (ushort)(version | (instance << 4)));
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(2), type);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4), (uint)body.Length);
        body.CopyTo(bytes, 8);
        return bytes;
    }

    private static byte[] Join(params byte[][] parts)
    {
        return [.. parts.SelectMany(static p => p)];
    }

    /// <summary>The 40 bytes of a <c>DocumentAtom</c>, field by field in the order of [MS-PPT] 2.4.2.</summary>
    private static byte[] AtomBody(
        int slideWidth = 5760,
        int slideHeight = 4320,
        int notesWidth = 4320,
        int notesHeight = 5760,
        int zoomNumerator = 1,
        int zoomDenominator = 2,
        uint notesMaster = 0,
        uint handoutMaster = 0,
        short firstSlide = 1,
        ushort sizeType = 0,
        bool saveWithFonts = false,
        bool omitTitlePlace = false,
        bool rightToLeft = false,
        bool showComments = true)
    {
        byte[] body = new byte[40];
        Span<byte> span = body;
        BinaryPrimitives.WriteInt32LittleEndian(span, slideWidth);
        BinaryPrimitives.WriteInt32LittleEndian(span[4..], slideHeight);
        BinaryPrimitives.WriteInt32LittleEndian(span[8..], notesWidth);
        BinaryPrimitives.WriteInt32LittleEndian(span[12..], notesHeight);
        BinaryPrimitives.WriteInt32LittleEndian(span[16..], zoomNumerator);
        BinaryPrimitives.WriteInt32LittleEndian(span[20..], zoomDenominator);
        BinaryPrimitives.WriteUInt32LittleEndian(span[24..], notesMaster);
        BinaryPrimitives.WriteUInt32LittleEndian(span[28..], handoutMaster);
        BinaryPrimitives.WriteInt16LittleEndian(span[32..], firstSlide);
        BinaryPrimitives.WriteUInt16LittleEndian(span[34..], sizeType);
        span[36] = (byte)(saveWithFonts ? 1 : 0);
        span[37] = (byte)(omitTitlePlace ? 1 : 0);
        span[38] = (byte)(rightToLeft ? 1 : 0);
        span[39] = (byte)(showComments ? 1 : 0);
        return body;
    }

    private static byte[] DocumentAtom(byte[]? body = null, byte version = 1)
    {
        return Record(DocumentAtomType, version, 0, body ?? AtomBody());
    }

    private sealed class Fixture
    {
        public Fixture(params byte[][] documentChildren)
        {
            byte[] document = Record(DocumentType, 0xF, 0, Join(documentChildren));
            // The directory sits after the document, and the user edit after the directory points at it.
            byte[] directory = Directory(0);
            byte[] edit = UserEdit(document.Length);
            byte[] stream = Join(document, directory, edit);
            Sink = new CollectingDiagnosticsSink();
            Reporter = new DiagnosticsReporter(Sink);
            Reader = new RecordReader(new ReadOnlySequence<byte>(stream), Reporter, PptStreamSet.PowerPointDocumentName);
            Assert.IsTrue(
                PersistDirectory.TryBuild(Reader, document.Length + directory.Length, false, Reporter, null, CancellationToken.None, out PersistDirectory? built, out PersistDirectoryError error),
                error.ToString());
            Store = new PersistObjectStore(Reader, built!, Reporter);
        }

        public CollectingDiagnosticsSink Sink { get; }

        public DiagnosticsReporter Reporter { get; }

        public RecordReader Reader { get; }

        public PersistObjectStore Store { get; }

        public string[] Codes => [.. Sink.Diagnostics.Select(static d => d.Code.Value)];

        public DocumentContainerInfo Read(RecordClassifier? classifier = null)
        {
            Assert.IsTrue(DocumentContainerReader.TryRead(Store, Reporter, out DocumentContainerInfo? info, classifier));
            return info!;
        }

        private static byte[] Directory(int documentOffset)
        {
            // One run: persist id 1 at the document offset.
            byte[] body = new byte[8];
            BinaryPrimitives.WriteUInt32LittleEndian(body, 1u | (1u << 20));
            BinaryPrimitives.WriteUInt32LittleEndian(body.AsSpan(4), (uint)documentOffset);
            return Record(PersistDirectoryType, 0, 0, body);
        }

        private static byte[] UserEdit(int offsetPersistDirectory)
        {
            byte[] body = new byte[0x1C];
            Span<byte> span = body;
            BinaryPrimitives.WriteUInt32LittleEndian(span, 0x100);
            span[7] = 3;
            BinaryPrimitives.WriteUInt32LittleEndian(span[12..], (uint)offsetPersistDirectory);
            BinaryPrimitives.WriteUInt32LittleEndian(span[16..], 1);
            BinaryPrimitives.WriteUInt32LittleEndian(span[20..], 2);
            BinaryPrimitives.WriteUInt16LittleEndian(span[24..], 1);
            return Record(UserEditType, 0, 0, body);
        }
    }

    // ---- DocumentAtom fields (FR-PPT-040) ----

    [TestMethod]
    public void Apply_MapsTheSizesTheSizeTypeAndTheFirstSlideNumber()
    {
        // 5760 x 4320 master units are 10 x 7.5 inches, 9144000 x 6858000 EMU; the notes page is the 7.5 x 10 inch portrait page.
        var file = new Fixture(DocumentAtom(AtomBody(sizeType: 0, firstSlide: 5)));
        var presentation = new Presentation();

        file.Read().ApplyTo(presentation);

        Assert.AreEqual(9_144_000L, presentation.SlideSize.Width.Emu);
        Assert.AreEqual(6_858_000L, presentation.SlideSize.Height.Emu);
        Assert.AreEqual(SlideSizePreset.Screen4x3, presentation.SlideSize.Preset);
        Assert.AreEqual(6_858_000L, presentation.NotesSize.Width.Emu);
        Assert.AreEqual(9_144_000L, presentation.NotesSize.Height.Emu);
        Assert.AreEqual(5, presentation.FirstSlideNumber);
        Assert.AreEqual(0, file.Sink.Count);
    }

    [TestMethod]
    public void Apply_MapsAWidescreenSizeWithoutAPreset()
    {
        // 10080 x 5670 master units are 16002000 x 9001125 EMU (a 16:9 slide of 17.5 x 9.84 inches).
        var file = new Fixture(DocumentAtom(AtomBody(slideWidth: 10080, slideHeight: 5670, sizeType: 6)));
        var presentation = new Presentation();

        file.Read().ApplyTo(presentation);

        Assert.AreEqual(16_002_000L, presentation.SlideSize.Width.Emu);
        Assert.AreEqual(9_001_125L, presentation.SlideSize.Height.Emu);
        Assert.AreEqual(SlideSizePreset.Custom, presentation.SlideSize.Preset);
    }

    [TestMethod]
    public void SlideSize_RoundsOddMasterUnitsAwayFromZero()
    {
        // One unit is 1587.5 EMU: the half rounds away from zero, so 1 -> 1588 and 3 -> 4763 (4762.5), 5761 -> 9145588 (9145587.5).
        var odd = new DocumentAtomInfo(1, 3, 5761, 5763, 1, 1, 0, 0, 1, 6, false, false, false, true);
        var even = new DocumentAtomInfo(2, 4, 6, 8, 1, 1, 0, 0, 1, 6, false, false, false, true);

        Assert.AreEqual(1588L, odd.SlideSize.Width.Emu);
        Assert.AreEqual(4763L, odd.SlideSize.Height.Emu);
        Assert.AreEqual(9_145_588L, odd.NotesSize.Width.Emu);
        Assert.AreEqual(9_148_763L, odd.NotesSize.Height.Emu); // 5763 * 1587.5 = 9148762.5
        Assert.AreEqual(3175L, even.SlideSize.Width.Emu);
        Assert.AreEqual(6350L, even.SlideSize.Height.Emu);
        Assert.AreEqual(9525L, even.NotesSize.Width.Emu);
        Assert.AreEqual(12_700L, even.NotesSize.Height.Emu);
    }

    [TestMethod]
    public void Apply_UsesTheRoundedSizeOfAnOddValue()
    {
        var file = new Fixture(DocumentAtom(AtomBody(slideWidth: 5761, slideHeight: 4321, notesWidth: 4321, notesHeight: 5761)));
        var presentation = new Presentation();

        file.Read().ApplyTo(presentation);

        Assert.AreEqual(9_145_588L, presentation.SlideSize.Width.Emu); // 9145587.5
        Assert.AreEqual(6_859_588L, presentation.SlideSize.Height.Emu); // 6859587.5
        Assert.AreEqual(6_859_588L, presentation.NotesSize.Width.Emu);
        Assert.AreEqual(9_145_588L, presentation.NotesSize.Height.Emu);
    }

    [TestMethod]
    public void TryRead_MapsTheSlideSizeTypeTable()
    {
        (ushort Type, SlideSizePreset Preset)[] table =
        [
            (0, SlideSizePreset.Screen4x3),
            (1, SlideSizePreset.Letter),
            (2, SlideSizePreset.A4),
            (3, SlideSizePreset.Slide35mm),
            (4, SlideSizePreset.Overhead),
            (5, SlideSizePreset.Banner),
            (6, SlideSizePreset.Custom),
        ];
        foreach ((ushort type, SlideSizePreset preset) in table)
        {
            var file = new Fixture(DocumentAtom(AtomBody(sizeType: type)));
            var presentation = new Presentation();

            file.Read().ApplyTo(presentation);

            Assert.AreEqual(preset, presentation.SlideSize.Preset, "type " + type);
            Assert.AreEqual(0, file.Sink.Count, "type " + type);
            Assert.AreEqual(type, SlideSizeTypeTable.FromPreset(preset), "reverse of " + preset);
        }
    }

    [TestMethod]
    public void TryRead_AnUnknownSlideSizeTypeIsCustomAndReported()
    {
        var file = new Fixture(DocumentAtom(AtomBody(sizeType: 99)));
        var presentation = new Presentation();

        file.Read().ApplyTo(presentation);

        Assert.AreEqual(SlideSizePreset.Custom, presentation.SlideSize.Preset);
        Assert.AreEqual(9_144_000L, presentation.SlideSize.Width.Emu);
        CollectionAssert.AreEqual(s_ps2206, file.Codes);
    }

    [TestMethod]
    public void Apply_MapsTheFlags()
    {
        var file = new Fixture(DocumentAtom(AtomBody(saveWithFonts: true, omitTitlePlace: true, rightToLeft: true, showComments: false)));
        var presentation = new Presentation();

        file.Read().ApplyTo(presentation);

        Assert.AreEqual(true, presentation.Settings.RightToLeft);
        Assert.AreEqual(true, presentation.Settings.EmbedTrueTypeFonts);
        Assert.AreEqual(false, presentation.Settings.ShowSpecialPlaceholdersOnTitleSlide, "fOmitTitlePlace hides the special placeholders on the title slide");
        Assert.AreEqual(false, presentation.ViewProperties.ShowComments);
    }

    [TestMethod]
    public void Apply_DeclaresNothingForTheDefaultFlags()
    {
        var file = new Fixture(DocumentAtom(AtomBody()));
        var presentation = new Presentation();

        file.Read().ApplyTo(presentation);

        Assert.IsNull(presentation.Settings.RightToLeft);
        Assert.IsNull(presentation.Settings.EmbedTrueTypeFonts);
        Assert.IsNull(presentation.Settings.ShowSpecialPlaceholdersOnTitleSlide);
        Assert.IsNull(presentation.ViewProperties.ShowComments);
    }

    [TestMethod]
    public void TryRead_ReadsEveryFieldIncludingTheMasterReferencesAndTheZoom()
    {
        var file = new Fixture(DocumentAtom(AtomBody(zoomNumerator: 3, zoomDenominator: 4, notesMaster: 6, handoutMaster: 7, firstSlide: -2)));

        DocumentAtomInfo atom = file.Read().Atom!;

        Assert.AreEqual(5760, atom.SlideWidthUnits);
        Assert.AreEqual(4320, atom.SlideHeightUnits);
        Assert.AreEqual(4320, atom.NotesWidthUnits);
        Assert.AreEqual(5760, atom.NotesHeightUnits);
        Assert.AreEqual(3, atom.ServerZoomNumerator);
        Assert.AreEqual(4, atom.ServerZoomDenominator);
        Assert.AreEqual(6u, atom.NotesMasterPersistIdRef);
        Assert.AreEqual(7u, atom.HandoutMasterPersistIdRef);
        Assert.AreEqual((short)-2, atom.FirstSlideNumber);
        CollectionAssert.AreEqual(new byte[] { 3, 0, 0, 0, 4, 0, 0, 0 }, atom.GetServerZoomBytes());
    }

    [TestMethod]
    public void Apply_KeepsTheServerZoomAsAPreservedRecord()
    {
        var file = new Fixture(DocumentAtom(AtomBody(zoomNumerator: 3, zoomDenominator: 4)));
        var presentation = new Presentation();

        file.Read().ApplyTo(presentation);

        PreservedPayload zoom = presentation.Settings.Preserved.Single(static p => p.LocalName == DocumentContainerInfo.ServerZoomRecordName);
        CollectionAssert.AreEqual(new byte[] { 3, 0, 0, 0, 4, 0, 0, 0 }, zoom.Data.ToArray());
    }

    [TestMethod]
    public void Apply_ReportsASizeThatIsNotPositiveAndKeepsTheDefault()
    {
        var file = new Fixture(DocumentAtom(AtomBody(slideWidth: 0, slideHeight: -5, notesWidth: 0, notesHeight: 100)));
        var presentation = new Presentation();
        SlideSize before = presentation.SlideSize;
        Size2D notesBefore = presentation.NotesSize;

        file.Read().ApplyTo(presentation);

        Assert.AreEqual(before, presentation.SlideSize);
        Assert.AreEqual(notesBefore, presentation.NotesSize);
        CollectionAssert.AreEqual(s_ps2204Twice, file.Codes);
    }

    [TestMethod]
    public void TryRead_AnAtomShorterThanItsFieldsIsReportedAndNotMapped()
    {
        var file = new Fixture(Record(DocumentAtomType, 1, 0, new byte[39]));

        DocumentContainerInfo info = file.Read();

        Assert.IsNull(info.Atom);
        CollectionAssert.AreEqual(s_ps2204, file.Codes);
    }

    [TestMethod]
    public void TryRead_AnAtomWithAnotherVersionIsReadAndReported()
    {
        var file = new Fixture(DocumentAtom(version: 3));

        DocumentContainerInfo info = file.Read();

        Assert.IsNotNull(info.Atom);
        CollectionAssert.AreEqual(s_ps2206, file.Codes);
    }

    [TestMethod]
    public void TryRead_ASecondAtomIsIgnoredAndReported()
    {
        var file = new Fixture(DocumentAtom(AtomBody(firstSlide: 4)), DocumentAtom(AtomBody(firstSlide: 9)));

        DocumentContainerInfo info = file.Read();

        Assert.AreEqual((short)4, info.Atom!.FirstSlideNumber);
        CollectionAssert.AreEqual(s_ps2206, file.Codes);
    }

    [TestMethod]
    public void TryRead_ReadsAnAtomThatIsNotTheFirstChild()
    {
        byte[] other = Record(0x0409, 0, 0, [1, 2, 3, 4]);
        var file = new Fixture(other, DocumentAtom(AtomBody(firstSlide: 6)));

        Assert.AreEqual((short)6, file.Read().Atom!.FirstSlideNumber);
    }

    // ---- Preserved records (FR-PPT-050) ----

    [TestMethod]
    public void Read_PreservesTheRoutingSlipByteForByte()
    {
        byte[] routingSlip = Record(RoutingSlipType, 0, 0, [0xDE, 0xAD, 0xBE, 0xEF, 1, 2, 3]);
        var file = new Fixture(DocumentAtom(), routingSlip);
        var presentation = new Presentation();

        DocumentContainerInfo info = file.Read();
        info.ApplyTo(presentation);

        PreservedDocumentRecord record = info.PreservedRecords.Single();
        Assert.AreEqual("RT_DocRoutingSlipAtom", record.Name);
        Assert.AreEqual(RoutingSlipType, record.RecordType);
        CollectionAssert.AreEqual(routingSlip, record.Bytes);
        PreservedPayload payload = presentation.Settings.Preserved.Single(static p => p.LocalName == "RT_DocRoutingSlipAtom");
        CollectionAssert.AreEqual(routingSlip, payload.Data.ToArray());
        Assert.AreEqual(PreservedAnchor.PartLevel, payload.Anchor);
    }

    [TestMethod]
    public void Read_PreservesTheSummaryContainerWithItsChildren()
    {
        byte[] summary = Record(SummaryType, 0xF, 0, Record(0x0407, 0, 0, [1, 2, 3, 4]));
        var file = new Fixture(DocumentAtom(), summary);

        PreservedDocumentRecord record = file.Read().PreservedRecords.Single();

        Assert.AreEqual(SummaryType, record.RecordType);
        CollectionAssert.AreEqual(summary, record.Bytes);
    }

    [TestMethod]
    public void Read_PreservesHtmlPublishBroadcastAndEnvelopeRecordsThatAreChildrenOfTheDocument()
    {
        byte[] html = Record(HtmlPublishInfo9Type, 0xF, 0, Record(0x177C, 0, 0, [5, 6, 7]));
        byte[] broadcast = Record(BroadcastDocInfo9Type, 0xF, 0, Record(0x177F, 0, 0, [8, 9]));
        byte[] envelopeFlags = Record(EnvelopeFlags9Type, 0, 0, [1, 0, 0, 0]);
        byte[] envelopeData = Record(EnvelopeData9Type, 0, 0, [2, 0, 0, 0, 3, 0, 0, 0]);
        var file = new Fixture(DocumentAtom(), html, broadcast, envelopeFlags, envelopeData);

        IReadOnlyList<PreservedDocumentRecord> records = file.Read().PreservedRecords;

        Assert.AreEqual(4, records.Count);
        CollectionAssert.AreEqual(html, records[0].Bytes);
        CollectionAssert.AreEqual(broadcast, records[1].Bytes);
        CollectionAssert.AreEqual(envelopeFlags, records[2].Bytes);
        CollectionAssert.AreEqual(envelopeData, records[3].Bytes);
        Assert.AreEqual("RT_HtmlPublishInfo9", records[0].Name);
    }

    [TestMethod]
    public void Read_PreservesTheRecordsThatLieInsideTheProgramTagsOfTheDocument()
    {
        byte[] broadcast = Record(BroadcastDocInfo9Type, 0xF, 0, Record(0x177F, 0, 0, [8, 9]));
        byte[] envelope = Record(EnvelopeFlags9Type, 0, 0, [1, 0, 0, 0]);
        byte[] blob = Record(BinaryTagDataBlobType, 0, 0, Join(broadcast, envelope));
        byte[] tag = Record(ProgBinaryTagType, 0xF, 0, Join(Record(0x1389, 0, 0, [1, 2]), blob));
        byte[] progTags = Record(ProgTagsType, 0xF, 0, tag);
        var file = new Fixture(DocumentAtom(), progTags);

        IReadOnlyList<PreservedDocumentRecord> records = file.Read().PreservedRecords;

        Assert.AreEqual(2, records.Count);
        CollectionAssert.AreEqual(broadcast, records[0].Bytes);
        CollectionAssert.AreEqual(envelope, records[1].Bytes);
        Assert.AreEqual(0, file.Sink.Count);
    }

    [TestMethod]
    public void Read_ClampsAPreservedRecordWhoseLengthOverrunsTheDocumentAndPatchesTheLength()
    {
        byte[] routingSlip = Record(RoutingSlipType, 0, 0, [1, 2, 3, 4]);
        BinaryPrimitives.WriteUInt32LittleEndian(routingSlip.AsSpan(4), 0x00FFFFFF);
        var file = new Fixture(DocumentAtom(), routingSlip);

        PreservedDocumentRecord record = file.Read().PreservedRecords.Single();

        Assert.AreEqual(12, record.Bytes.Length);
        Assert.AreEqual(4u, BinaryPrimitives.ReadUInt32LittleEndian(record.Bytes.AsSpan(4)));
        CollectionAssert.AreEqual(new byte[] { 1, 2, 3, 4 }, record.Bytes[8..]);
        Assert.IsTrue(file.Codes.Contains("PS2204"));
    }

    // ---- Print options (FR-PPT-051) ----

    private static byte[] PrintOptions(byte flags, uint printWhat)
    {
        byte[] body = new byte[5];
        body[0] = flags;
        BinaryPrimitives.WriteUInt32LittleEndian(body.AsSpan(1), printWhat);
        return Record(PrintOptionsType, 0, 0, body);
    }

    [TestMethod]
    public void Apply_MapsThePrintOptionsToThePrintSettings()
    {
        // bit 0 black and white, bit 2 scale to fit, bit 3 frame slides, bit 4 print hidden slides; what = 5 notes pages.
        var file = new Fixture(DocumentAtom(), PrintOptions(0x01 | 0x04 | 0x08 | 0x10, 5));
        var presentation = new Presentation();

        file.Read().ApplyTo(presentation);

        Assert.AreEqual(PrintWhat.Notes, presentation.Print.What);
        Assert.AreEqual(PrintColorMode.Grayscale, presentation.Print.ColorMode);
        Assert.AreEqual(true, presentation.Print.PrintHiddenSlides);
        Assert.AreEqual(true, presentation.Print.ScaleToFitPaper);
        Assert.AreEqual(true, presentation.Print.FrameSlides);
    }

    [TestMethod]
    public void Apply_MapsPureBlackAndWhite()
    {
        var file = new Fixture(DocumentAtom(), PrintOptions(0x03, 1));
        var presentation = new Presentation();

        file.Read().ApplyTo(presentation);

        Assert.AreEqual(PrintColorMode.BlackAndWhite, presentation.Print.ColorMode);
        Assert.IsNull(presentation.Print.What, "slides is the default and is not declared");
    }

    [TestMethod]
    public void Apply_DeclaresNothingForDefaultPrintOptions()
    {
        var file = new Fixture(DocumentAtom(), PrintOptions(0, 1));
        var presentation = new Presentation();

        file.Read().ApplyTo(presentation);

        Assert.IsNull(presentation.Print.What);
        Assert.IsNull(presentation.Print.ColorMode);
        Assert.IsNull(presentation.Print.PrintHiddenSlides);
        Assert.IsNull(presentation.Print.ScaleToFitPaper);
        Assert.IsNull(presentation.Print.FrameSlides);
    }

    [TestMethod]
    public void Read_MapsAPrintOptionsAtomThatHasOnlyTheFlagsByte()
    {
        var file = new Fixture(DocumentAtom(), Record(PrintOptionsType, 0, 0, [0x10]));

        PrintOptionsInfo print = file.Read().PrintOptions!;

        Assert.IsTrue(print.PrintHidden);
        Assert.AreEqual(PrintWhat.Slides, print.What);
    }

    [TestMethod]
    public void Read_NeverFailsOnAnyDamagedByteOfTheDocumentContainer()
    {
        byte[] valid = Join(
            DocumentAtom(),
            Record(RoutingSlipType, 0, 0, [1, 2, 3, 4]),
            PrintOptions(0x1F, 5),
            Record(ProgTagsType, 0xF, 0, Record(ProgBinaryTagType, 0xF, 0, Record(BinaryTagDataBlobType, 0, 0, Record(EnvelopeFlags9Type, 0, 0, [1, 0, 0, 0])))));

        for (int i = 0; i < valid.Length; i++)
        {
            foreach (byte value in s_damage)
            {
                byte[] copy = (byte[])valid.Clone();
                copy[i] = value;
                var file = new Fixture(copy);
                if (DocumentContainerReader.TryRead(file.Store, file.Reporter, out DocumentContainerInfo? info))
                {
                    info!.ApplyTo(new Presentation());
                }
            }
        }
    }
}
