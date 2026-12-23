// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Text;
using PowerSharp.Formats.Ppt.Document;
using PowerSharp.Formats.Ppt.Persist;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Ppt.Document;

/// <summary>
/// Tests of <see cref="SlideListReader"/> (T22.03.03, FR-PPT-044, FR-PPT-045, FR-PPT-046): the order of the masters, the order and identifiers
/// of the slides, the outline text blocks that follow each <c>SlidePersistAtom</c> and the notes that are matched to the slides. The lists and the
/// persist objects they name are written record by record; the persist atom is 20 bytes (<c>persistIdRef</c>, flags, <c>cTexts</c>, id,
/// reserved), the <c>SlideAtom</c> 24 bytes and the <c>NotesAtom</c> 8 bytes, and every record type and expected value is a literal.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PPT-044")]
[Requirement("FR-PPT-045")]
[Requirement("FR-PPT-046")]
public sealed class SlideListReaderTests
{
    private const ushort SlideListType = 0x0FF0;
    private const ushort TextHeaderType = 0x0F9F;
    private const ushort TextCharsType = 0x0FA0;
    private const ushort StylePropType = 0x0FA1;
    private const ushort TextBytesType = 0x0FA8;
    private const ushort SlidesInstance = 0;
    private const ushort MastersInstance = 1;
    private const ushort NotesInstance = 2;

    private static readonly string[] s_ps2203 = ["PS2203"];
    private static readonly string[] s_ps2204 = ["PS2204"];
    private static readonly string[] s_ps2206 = ["PS2206"];
    private static readonly int[] s_indexes012 = [0, 1, 2];
    private static readonly uint[] s_ids256And259 = [256u, 259u];
    private static readonly int[] s_indexes03 = [0, 3];
    private static readonly string[] s_ps2206Twice = ["PS2206", "PS2206"];
    private static readonly string[] s_ps2208 = ["PS2208"];
    private static readonly byte[] s_damage = [0x00, 0xFF];

    private static byte[] PersistAtom(uint persistIdRef, uint id, int textCount = 0, uint flags = 0)
    {
        return PptRecords.Atom(PptRecords.SlidePersistAtomType, PptRecords.U32(persistIdRef, flags, (uint)textCount, id, 0));
    }

    // geom, two words of placeholder types, masterIdRef, notesIdRef, flags and unused: 24 bytes.
    private static byte[] SlideObject(uint masterIdRef, uint notesIdRef)
    {
        return PptRecords.Container(PptRecords.SlideType, 0, PptRecords.Atom(PptRecords.SlideAtomType, PptRecords.U32(1, 0, 0, masterIdRef, notesIdRef, 0)));
    }

    private static byte[] NotesObject(uint slideIdRef)
    {
        return PptRecords.Container(PptRecords.NotesType, 0, PptRecords.Atom(PptRecords.NotesAtomType, PptRecords.U32(slideIdRef, 0)));
    }

    private static byte[] MasterObject()
    {
        return PptRecords.Container(PptRecords.MainMasterType, 0, PptRecords.CString(0, "master"));
    }

    private static byte[] TextHeader(uint type)
    {
        return PptRecords.Atom(TextHeaderType, PptRecords.U32(type));
    }

    private static byte[] Chars(string text)
    {
        return PptRecords.Atom(TextCharsType, Encoding.Unicode.GetBytes(text));
    }

    private static byte[] List(ushort instance, params byte[][] children)
    {
        return PptRecords.Container(SlideListType, instance, children);
    }

    private static byte[] Document(params byte[][] lists)
    {
        return PptRecords.Container(PptRecords.DocumentType, 0, lists);
    }

    private static SlideLists Read(PptDocumentFile file)
    {
        Assert.IsTrue(SlideListReader.TryRead(file.Store, file.Reporter, out SlideLists? lists));
        return lists!;
    }

    // ---- Order and identifiers (FR-PPT-044, FR-PPT-045) ----

    [TestMethod]
    public void Read_TheSlideOrderIsTheOrderOfTheListNotTheOrderOfTheIds()
    {
        var file = new PptDocumentFile(
            Document(List(SlidesInstance, PersistAtom(3, 256), PersistAtom(5, 258, flags: 0x1), PersistAtom(4, 257, flags: 0x2))),
            (3, SlideObject(0x80000000, 0)),
            (4, SlideObject(0x80000000, 0)),
            (5, SlideObject(0x80000000, 0)));

        SlideLists lists = Read(file);

        Assert.AreEqual(3, lists.Slides.Count);
        Assert.AreEqual(3u, lists.Slides[0].PersistIdRef);
        Assert.AreEqual(256u, lists.Slides[0].SlideId);
        Assert.AreEqual(5u, lists.Slides[1].PersistIdRef);
        Assert.AreEqual(258u, lists.Slides[1].SlideId);
        Assert.AreEqual(4u, lists.Slides[2].PersistIdRef);
        Assert.AreEqual(257u, lists.Slides[2].SlideId);
        CollectionAssert.AreEqual(s_indexes012, lists.Slides.Select(static s => s.Index).ToArray());
        Assert.IsFalse(lists.Slides[0].ShouldCollapse);
        Assert.IsFalse(lists.Slides[0].NonOutlineData);
        Assert.IsTrue(lists.Slides[1].ShouldCollapse);
        Assert.IsFalse(lists.Slides[1].NonOutlineData);
        Assert.IsFalse(lists.Slides[2].ShouldCollapse);
        Assert.IsTrue(lists.Slides[2].NonOutlineData);
        Assert.IsTrue(lists.TryGetSlide(258, out SlideListEntry? byId));
        Assert.AreEqual(5u, byId.PersistIdRef);
        Assert.IsFalse(lists.TryGetSlide(999, out _));
        Assert.AreEqual(0, file.Sink.Count);
    }

    [TestMethod]
    public void Read_TheMasterOrderComesFromTheMasterPersistAtoms()
    {
        // A main master, a title master (a SlideContainer) and a second main master, listed in that order.
        var file = new PptDocumentFile(
            Document(List(MastersInstance, PersistAtom(12, 0x80000001), PersistAtom(10, 0x80000000), PersistAtom(11, 0x80000002))),
            (10, MasterObject()),
            (11, SlideObject(0x80000000, 0)),
            (12, MasterObject()));

        SlideLists lists = Read(file);

        Assert.AreEqual(3, lists.Masters.Count);
        Assert.AreEqual(12u, lists.Masters[0].PersistIdRef);
        Assert.AreEqual(0x80000001u, lists.Masters[0].MasterId);
        Assert.IsFalse(lists.Masters[0].IsTitleMaster);
        Assert.AreEqual(10u, lists.Masters[1].PersistIdRef);
        Assert.AreEqual(0x80000000u, lists.Masters[1].MasterId);
        Assert.AreEqual(11u, lists.Masters[2].PersistIdRef);
        Assert.IsTrue(lists.Masters[2].IsTitleMaster);
        Assert.IsTrue(lists.TryGetMaster(0x80000002, out MasterListEntry? master));
        Assert.AreEqual(11u, master.PersistIdRef);
        Assert.AreEqual(0, file.Sink.Count);
    }

    [TestMethod]
    public void Read_ASlideKeepsTheMasterAndNotesReferencesOfItsSlideAtom()
    {
        var file = new PptDocumentFile(
            Document(
                List(MastersInstance, PersistAtom(10, 0x80000000)),
                List(SlidesInstance, PersistAtom(3, 256)),
                List(NotesInstance, PersistAtom(20, 20))),
            (3, SlideObject(0x80000000, 20)),
            (10, MasterObject()),
            (20, NotesObject(256)));

        SlideListEntry slide = Read(file).Slides.Single();

        Assert.AreEqual(0x80000000u, slide.MasterIdRef);
        Assert.AreEqual(20u, slide.NotesIdRef);
    }

    // ---- Outline text blocks (FR-PPT-045) ----

    [TestMethod]
    public void Read_AttachesTheTextBlocksThatFollowEachSlidePersistAtomBeforeTheNextOne()
    {
        // Slide 3 has two blocks (title, body), slide 4 none, slide 5 one block (a title again).
        byte[] title = TextHeader(0);
        byte[] titleText = Chars("Title");
        byte[] body = TextHeader(1);
        byte[] bodyText = Chars("One\rTwo");
        byte[] bodyStyle = PptRecords.Atom(StylePropType, [1, 2, 3, 4]);
        byte[] lastTitle = TextHeader(0);
        byte[] lastBytes = PptRecords.Atom(TextBytesType, "Plain"u8.ToArray());
        var file = new PptDocumentFile(
            Document(List(
                SlidesInstance,
                PersistAtom(3, 256, textCount: 2),
                title,
                titleText,
                body,
                bodyText,
                bodyStyle,
                PersistAtom(4, 257),
                PersistAtom(5, 258, textCount: 1),
                lastTitle,
                lastBytes)),
            (3, SlideObject(0x80000000, 0)),
            (4, SlideObject(0x80000000, 0)),
            (5, SlideObject(0x80000000, 0)));

        SlideLists lists = Read(file);

        SlideListEntry first = lists.Slides[0];
        Assert.AreEqual(2, first.TextCount);
        Assert.AreEqual(2, first.TextBlocks.Count);
        Assert.AreEqual(0, first.TextBlocks[0].Index);
        Assert.AreEqual(0u, first.TextBlocks[0].TextType);
        Assert.AreEqual(1, first.TextBlocks[1].Index);
        Assert.AreEqual(1u, first.TextBlocks[1].TextType);
        // The first block is the header (8 + 4 bytes) and the text (8 + 10 bytes); the second adds the style atom (8 + 4).
        Assert.AreEqual((long)(title.Length + titleText.Length), first.TextBlocks[0].EndOffset - first.TextBlocks[0].StartOffset);
        Assert.AreEqual(first.TextBlocks[0].EndOffset, first.TextBlocks[1].StartOffset);
        Assert.AreEqual((long)(body.Length + bodyText.Length + bodyStyle.Length), first.TextBlocks[1].EndOffset - first.TextBlocks[1].StartOffset);
        Assert.AreEqual(TextHeaderType, BinaryPrimitives.ReadUInt16LittleEndian(file.Stream.AsSpan((int)first.TextBlocks[1].StartOffset + 2)));
        CollectionAssert.AreEqual(
            new[] { TextHeaderType, TextCharsType, StylePropType },
            TypesOf(file, first.TextBlocks[1]));
        Assert.AreEqual(0, lists.Slides[1].TextBlocks.Count);
        Assert.AreEqual(0, lists.Slides[1].TextCount);
        Assert.AreEqual(1, lists.Slides[2].TextBlocks.Count);
        CollectionAssert.AreEqual(new[] { TextHeaderType, TextBytesType }, TypesOf(file, lists.Slides[2].TextBlocks[0]));
        Assert.AreEqual(0, file.Sink.Count);
    }

    [TestMethod]
    public void Read_ATextCountThatDiffersFromTheBlocksFoundKeepsTheBlocksAndReportsIt()
    {
        var file = new PptDocumentFile(
            Document(List(SlidesInstance, PersistAtom(3, 256, textCount: 3), TextHeader(0), Chars("Only"))),
            (3, SlideObject(0x80000000, 0)));

        SlideListEntry slide = Read(file).Slides.Single();

        Assert.AreEqual(3, slide.TextCount);
        Assert.AreEqual(1, slide.TextBlocks.Count);
        CollectionAssert.AreEqual(s_ps2206, file.Codes);
    }

    [TestMethod]
    public void Read_RecordsBeforeTheFirstTextHeaderBelongToNoBlock()
    {
        var file = new PptDocumentFile(
            Document(List(SlidesInstance, PersistAtom(3, 256, textCount: 1), Chars("stray"), TextHeader(5), Chars("real"))),
            (3, SlideObject(0x80000000, 0)));

        SlideListEntry slide = Read(file).Slides.Single();

        Assert.AreEqual(1, slide.TextBlocks.Count);
        Assert.AreEqual(5u, slide.TextBlocks[0].TextType);
        CollectionAssert.AreEqual(new[] { TextHeaderType, TextCharsType }, TypesOf(file, slide.TextBlocks[0]));
    }

    // ---- Notes (FR-PPT-046) ----

    [TestMethod]
    public void Read_MatchesTheNotesToTheSlidesThroughNotesIdRefAndSlideIdRef()
    {
        var file = new PptDocumentFile(
            Document(
                List(SlidesInstance, PersistAtom(3, 256), PersistAtom(4, 257), PersistAtom(5, 258)),
                List(NotesInstance, PersistAtom(21, 0x101), PersistAtom(20, 0x100))),
            (3, SlideObject(0x80000000, 0x100)),
            (4, SlideObject(0x80000000, 0x101)),
            (5, SlideObject(0x80000000, 0)),
            (20, NotesObject(256)),
            (21, NotesObject(257)));

        SlideLists lists = Read(file);

        Assert.AreEqual(2, lists.Notes.Count);
        Assert.AreEqual(21u, lists.Notes[0].PersistIdRef, "The notes list keeps its own order.");
        Assert.AreEqual(257u, lists.Notes[0].SlideIdRef);
        Assert.AreEqual(20u, lists.Slides[0].Notes!.PersistIdRef);
        Assert.AreEqual(21u, lists.Slides[1].Notes!.PersistIdRef);
        Assert.IsNull(lists.Slides[2].Notes);
        Assert.AreEqual(0u, lists.Slides[2].NotesIdRef);
        Assert.IsTrue(lists.TryGetNotes(0x100, out NotesListEntry? notes));
        Assert.AreEqual(256u, notes.SlideIdRef);
        Assert.AreEqual(0, file.Sink.Count);
    }

    [TestMethod]
    public void Read_ANotesSlideThatNamesAnotherSlideKeepsTheSlidesReferenceAndReportsIt()
    {
        // The slide says notes 20 are its notes; notes 20 say they belong to slide 999.
        var file = new PptDocumentFile(
            Document(List(SlidesInstance, PersistAtom(3, 256)), List(NotesInstance, PersistAtom(20, 20))),
            (3, SlideObject(0x80000000, 20)),
            (20, NotesObject(999)));

        SlideListEntry slide = Read(file).Slides.Single();

        Assert.AreEqual(20u, slide.NotesIdRef);
        Assert.AreEqual(20u, slide.Notes!.PersistIdRef, "The slide's reference wins.");
        CollectionAssert.AreEqual(s_ps2208, file.Codes);
        Diagnostic diagnostic = file.Sink.Diagnostics.Single();
        Assert.AreEqual("DocumentContainer/SlideListWithTextContainer[0]/SlidePersistAtom[0]", diagnostic.Location!.RecordPath);
    }

    [TestMethod]
    public void Read_ASlideWhoseNotesReferenceIsNotInTheNotesListKeepsItAndReportsIt()
    {
        var file = new PptDocumentFile(
            Document(List(SlidesInstance, PersistAtom(3, 256), PersistAtom(4, 257)), List(NotesInstance, PersistAtom(21, 21))),
            (3, SlideObject(0x80000000, 77)),
            (4, SlideObject(0x80000000, 21)),
            (21, NotesObject(257)));

        SlideLists lists = Read(file);

        Assert.AreEqual(77u, lists.Slides[0].NotesIdRef);
        Assert.IsNull(lists.Slides[0].Notes);
        Assert.AreEqual(21u, lists.Slides[1].Notes!.PersistIdRef);
        CollectionAssert.AreEqual(s_ps2208, file.Codes);
        Assert.AreEqual("DocumentContainer/SlideListWithTextContainer[0]/SlidePersistAtom[0]", file.Sink.Diagnostics.Single().Location!.RecordPath);
    }

    [TestMethod]
    public void Read_ANotesSlideThatNoSlideReferencesIsReportedAndNotAttached()
    {
        // Notes 20 name slide 257, but slide 257 says it has no notes; notes 21 name no slide (like a notes master) and are quiet.
        var file = new PptDocumentFile(
            Document(List(SlidesInstance, PersistAtom(3, 257)), List(NotesInstance, PersistAtom(20, 20), PersistAtom(21, 21))),
            (3, SlideObject(0x80000000, 0)),
            (20, NotesObject(257)),
            (21, NotesObject(0)));

        SlideLists lists = Read(file);

        Assert.IsNull(lists.Slides[0].Notes);
        Assert.AreEqual(0u, lists.Slides[0].NotesIdRef);
        CollectionAssert.AreEqual(s_ps2208, file.Codes);
        Assert.AreEqual("DocumentContainer/SlideListWithTextContainer[2]/SlidePersistAtom[0]", file.Sink.Diagnostics.Single().Location!.RecordPath);
    }

    [TestMethod]
    public void Read_TwoSlidesThatNameTheSameNotesBothKeepThemAndTheSecondIsReported()
    {
        var file = new PptDocumentFile(
            Document(List(SlidesInstance, PersistAtom(3, 256), PersistAtom(4, 257)), List(NotesInstance, PersistAtom(20, 20))),
            (3, SlideObject(0x80000000, 20)),
            (4, SlideObject(0x80000000, 20)),
            (20, NotesObject(256)));

        SlideLists lists = Read(file);

        Assert.AreEqual(20u, lists.Slides[0].Notes!.PersistIdRef);
        Assert.AreEqual(20u, lists.Slides[1].Notes!.PersistIdRef);
        Assert.AreEqual(2, file.Codes.Count(static c => c == "PS2208"), "The mismatch of the second slide and the reuse of the notes.");
    }

    // ---- References that cannot be resolved ----

    [TestMethod]
    public void Read_DropsAnEntryWhoseObjectIsMissingOrOfAnotherKindAndKeepsTheOrderOfTheRest()
    {
        // Slide 6 is not in the directory; slide 4 is a notes object; the master list names a slide-kind object that is a notes object.
        var file = new PptDocumentFile(
            Document(
                List(MastersInstance, PersistAtom(10, 0x80000000), PersistAtom(4, 0x80000001)),
                List(SlidesInstance, PersistAtom(3, 256), PersistAtom(6, 257), PersistAtom(4, 258), PersistAtom(5, 259))),
            (3, SlideObject(0x80000000, 0)),
            (4, NotesObject(0)),
            (5, SlideObject(0x80000000, 0)),
            (10, MasterObject()));

        SlideLists lists = Read(file);

        CollectionAssert.AreEqual(s_ids256And259, lists.Slides.Select(static s => s.SlideId).ToArray());
        CollectionAssert.AreEqual(s_indexes03, lists.Slides.Select(static s => s.Index).ToArray(), "The index is the position in the file's list.");
        Assert.AreEqual(1, lists.Masters.Count);
        Assert.AreEqual(10u, lists.Masters[0].PersistIdRef);
        Assert.AreEqual(3, file.Codes.Count(static c => c == "PS2203"));
        Assert.AreEqual(3, file.Codes.Length);
    }

    [TestMethod]
    public void Read_ANotesEntryThatIsNotANotesObjectIsDropped()
    {
        var file = new PptDocumentFile(
            Document(List(SlidesInstance, PersistAtom(3, 256)), List(NotesInstance, PersistAtom(3, 3))),
            (3, SlideObject(0x80000000, 0)));

        SlideLists lists = Read(file);

        Assert.AreEqual(0, lists.Notes.Count);
        CollectionAssert.AreEqual(s_ps2203, file.Codes);
    }

    [TestMethod]
    public void Read_ASlideWithoutASlideAtomHasNoReferencesAndIsReported()
    {
        var file = new PptDocumentFile(
            Document(List(SlidesInstance, PersistAtom(3, 256))),
            (3, PptRecords.Container(PptRecords.SlideType, 0)));

        SlideListEntry slide = Read(file).Slides.Single();

        Assert.AreEqual(0u, slide.NotesIdRef);
        Assert.AreEqual(0u, slide.MasterIdRef);
        CollectionAssert.AreEqual(s_ps2204, file.Codes);
    }

    [TestMethod]
    public void Read_APersistAtomShorterThanItsFieldsIsSkippedAndReported()
    {
        var file = new PptDocumentFile(
            Document(List(SlidesInstance, PptRecords.Atom(PptRecords.SlidePersistAtomType, new byte[19]), PersistAtom(3, 256))),
            (3, SlideObject(0x80000000, 0)));

        SlideLists lists = Read(file);

        Assert.AreEqual(1, lists.Slides.Count);
        Assert.AreEqual(1, lists.Slides[0].Index, "The skipped atom still takes its position.");
        CollectionAssert.AreEqual(s_ps2204, file.Codes);
    }

    [TestMethod]
    public void Read_ASecondListOfAnInstanceAndAListOfAnotherInstanceAreIgnoredAndReported()
    {
        var file = new PptDocumentFile(
            Document(
                List(SlidesInstance, PersistAtom(3, 256)),
                List(SlidesInstance, PersistAtom(4, 257)),
                List(7, PersistAtom(4, 258))),
            (3, SlideObject(0x80000000, 0)),
            (4, SlideObject(0x80000000, 0)));

        SlideLists lists = Read(file);

        Assert.AreEqual(1, lists.Slides.Count);
        Assert.AreEqual(256u, lists.Slides[0].SlideId);
        CollectionAssert.AreEqual(s_ps2206Twice, file.Codes);
    }

    [TestMethod]
    public void Read_ADocumentWithoutListsHasEmptyLists()
    {
        var file = new PptDocumentFile(Document());

        SlideLists lists = Read(file);

        Assert.AreEqual(0, lists.Masters.Count);
        Assert.AreEqual(0, lists.Slides.Count);
        Assert.AreEqual(0, lists.Notes.Count);
        Assert.AreEqual(0, file.Sink.Count);
    }

    [TestMethod]
    public void Read_AFirstSlideWinsWhenASlideIdRepeats()
    {
        var file = new PptDocumentFile(
            Document(List(SlidesInstance, PersistAtom(3, 256), PersistAtom(4, 256))),
            (3, SlideObject(0x80000000, 0)),
            (4, SlideObject(0x80000000, 0)));

        SlideLists lists = Read(file);

        Assert.AreEqual(2, lists.Slides.Count);
        Assert.IsTrue(lists.TryGetSlide(256, out SlideListEntry? slide));
        Assert.AreEqual(3u, slide.PersistIdRef);
    }

    [TestMethod]
    public void Read_NeverFailsOnAnyDamagedByteOfTheListsAndTheObjectsTheyName()
    {
        byte[] document = Document(
            List(MastersInstance, PersistAtom(10, 0x80000000)),
            List(SlidesInstance, PersistAtom(3, 256, textCount: 1), TextHeader(0), Chars("Title"), PersistAtom(4, 257)),
            List(NotesInstance, PersistAtom(20, 20)));
        (uint, byte[])[] objects =
        [
            (3, SlideObject(0x80000000, 20)),
            (4, SlideObject(0x80000000, 0)),
            (10, MasterObject()),
            (20, NotesObject(256)),
        ];

        for (int i = 8; i < document.Length; i++)
        {
            foreach (byte value in s_damage)
            {
                byte[] copy = (byte[])document.Clone();
                copy[i] = value;
                var file = new PptDocumentFile(copy, objects);
                _ = SlideListReader.TryRead(file.Store, file.Reporter, out _);
            }
        }

        for (int o = 0; o < objects.Length; o++)
        {
            for (int i = 0; i < objects[o].Item2.Length; i++)
            {
                foreach (byte value in s_damage)
                {
                    (uint, byte[])[] changed = [.. objects];
                    byte[] copy = (byte[])objects[o].Item2.Clone();
                    copy[i] = value;
                    changed[o] = (objects[o].Item1, copy);
                    var file = new PptDocumentFile(document, changed);
                    _ = SlideListReader.TryRead(file.Store, file.Reporter, out _);
                }
            }
        }
    }

    private static ushort[] TypesOf(PptDocumentFile file, OutlineTextBlock block)
    {
        var types = new List<ushort>();
        foreach (RecordEntry record in file.Reader.Walk(block.StartOffset, block.EndOffset))
        {
            types.Add(record.Header.Type);
        }

        return [.. types];
    }
}
