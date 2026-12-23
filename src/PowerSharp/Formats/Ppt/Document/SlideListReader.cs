// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Ppt.Persist;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Formats.Ppt.Document;

/// <summary>
/// One <c>MasterPersistAtom</c> of the <c>MasterListWithTextContainer</c> (FR-PPT-044): a main master or a title master, in the order of the
/// list.
/// </summary>
/// <param name="Index">The position of the atom in the list, counted over all atoms including those that were dropped.</param>
/// <param name="PersistIdRef">The persist identifier of the master object.</param>
/// <param name="MasterId">The identifier that a <c>SlideAtom.masterIdRef</c> names.</param>
/// <param name="IsTitleMaster">
/// <see langword="true"/> when the persist object is a <c>SlideContainer</c> (a title master) and <see langword="false"/> for a
/// <c>MainMasterContainer</c>.
/// </param>
/// <param name="Offset">The offset of the atom in the stream.</param>
internal sealed record MasterListEntry(int Index, uint PersistIdRef, uint MasterId, bool IsTitleMaster, long Offset);

/// <summary>
/// One text block of a slide in the slide list: the records from a <c>TextHeaderAtom</c> up to the next one, which are the text of one
/// placeholder in the outline (FR-PPT-045). A shape refers to the block by its index through an <c>OutlineTextRefAtom</c> (FR-PPT-090).
/// </summary>
/// <param name="Index">The index of the block in the slide, from 0.</param>
/// <param name="TextType">The <c>txType</c> of the <c>TextHeaderAtom</c> (table 5.3.1 of spec 22).</param>
/// <param name="StartOffset">The offset of the <c>TextHeaderAtom</c>; walk the block with <see cref="RecordReader.Walk"/>.</param>
/// <param name="EndOffset">The offset after the last record of the block.</param>
internal sealed record OutlineTextBlock(int Index, uint TextType, long StartOffset, long EndOffset);

/// <summary>One <c>NotesPersistAtom</c> of the notes list (FR-PPT-046) with the slide that the notes slide names.</summary>
/// <param name="Index">The position of the atom in the list.</param>
/// <param name="PersistIdRef">The persist identifier of the notes object.</param>
/// <param name="NotesId">The <c>notesId</c> of the atom, which a <c>SlideAtom.notesIdRef</c> names.</param>
/// <param name="SlideIdRef"><c>NotesAtom.slideIdRef</c> of the notes object: the slide identifier it names, 0 for none.</param>
/// <param name="Offset">The offset of the atom in the stream.</param>
internal sealed record NotesListEntry(int Index, uint PersistIdRef, uint NotesId, uint SlideIdRef, long Offset);

/// <summary>One <c>SlidePersistAtom</c> of the slide list with the text blocks that follow it and the references of its <c>SlideAtom</c>.</summary>
internal sealed class SlideListEntry
{
    private readonly List<OutlineTextBlock> _textBlocks;

    internal SlideListEntry(
        int index,
        uint persistIdRef,
        uint slideId,
        int textCount,
        bool shouldCollapse,
        bool nonOutlineData,
        long offset,
        List<OutlineTextBlock> textBlocks,
        uint masterIdRef,
        uint notesIdRef)
    {
        Index = index;
        PersistIdRef = persistIdRef;
        SlideId = slideId;
        TextCount = textCount;
        ShouldCollapse = shouldCollapse;
        NonOutlineData = nonOutlineData;
        Offset = offset;
        _textBlocks = textBlocks;
        MasterIdRef = masterIdRef;
        NotesIdRef = notesIdRef;
    }

    /// <summary>Gets the position of the atom in the list, counted over all atoms including those that were dropped; the slide order is the order of the entries.</summary>
    internal int Index { get; }

    /// <summary>Gets the persist identifier of the slide object.</summary>
    internal uint PersistIdRef { get; }

    /// <summary>Gets <c>slideId</c>: the identifier of the slide, which a <c>NotesAtom.slideIdRef</c> names (FR-PPT-074 keeps it).</summary>
    internal uint SlideId { get; }

    /// <summary>Gets <c>cTexts</c> as stored.</summary>
    internal int TextCount { get; }

    /// <summary>Gets <c>fShouldCollapse</c>.</summary>
    internal bool ShouldCollapse { get; }

    /// <summary>Gets <c>fNonOutlineData</c>.</summary>
    internal bool NonOutlineData { get; }

    /// <summary>Gets the offset of the atom in the stream.</summary>
    internal long Offset { get; }

    /// <summary>Gets the text blocks that follow the atom, in order: the blocks that an <c>OutlineTextRefAtom</c> of the slide indexes.</summary>
    internal IReadOnlyList<OutlineTextBlock> TextBlocks => _textBlocks;

    /// <summary>Gets <c>SlideAtom.masterIdRef</c>: the <c>masterId</c> of the master or title master of the slide.</summary>
    internal uint MasterIdRef { get; }

    /// <summary>Gets <c>SlideAtom.notesIdRef</c>: the <c>notesId</c> of the notes of the slide, 0 for none. It is kept when the notes disagree.</summary>
    internal uint NotesIdRef { get; }

    /// <summary>Gets the notes entry that <see cref="NotesIdRef"/> names in the notes list, or <see langword="null"/>.</summary>
    internal NotesListEntry? Notes { get; set; }
}

/// <summary>
/// The three lists of the document container: the masters, the slides and the notes, in file order, with the references between them
/// resolved (FR-PPT-044, FR-PPT-045, FR-PPT-046).
/// </summary>
internal sealed class SlideLists
{
    private Dictionary<uint, SlideListEntry>? _slidesById;
    private Dictionary<uint, MasterListEntry>? _mastersById;
    private Dictionary<uint, NotesListEntry>? _notesById;

    internal SlideLists(List<MasterListEntry> masters, List<SlideListEntry> slides, List<NotesListEntry> notes)
    {
        Masters = masters;
        Slides = slides;
        Notes = notes;
    }

    /// <summary>Gets the main masters and title masters in the order of the master list.</summary>
    internal IReadOnlyList<MasterListEntry> Masters { get; }

    /// <summary>Gets the slides in the order of the slide list.</summary>
    internal IReadOnlyList<SlideListEntry> Slides { get; }

    /// <summary>Gets the notes slides in the order of the notes list.</summary>
    internal IReadOnlyList<NotesListEntry> Notes { get; }

    /// <summary>Finds a slide by its <c>slideId</c>; the first slide wins when the identifier is repeated.</summary>
    /// <param name="slideId">The slide identifier.</param>
    /// <param name="slide">The slide, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when a slide has the identifier.</returns>
    internal bool TryGetSlide(uint slideId, [NotNullWhen(true)] out SlideListEntry? slide)
    {
        _slidesById ??= Index(Slides, static s => s.SlideId);
        return _slidesById.TryGetValue(slideId, out slide);
    }

    /// <summary>Finds a master by its <c>masterId</c>, the value that <see cref="SlideListEntry.MasterIdRef"/> names.</summary>
    /// <param name="masterId">The master identifier.</param>
    /// <param name="master">The master, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when a master has the identifier.</returns>
    internal bool TryGetMaster(uint masterId, [NotNullWhen(true)] out MasterListEntry? master)
    {
        _mastersById ??= Index(Masters, static m => m.MasterId);
        return _mastersById.TryGetValue(masterId, out master);
    }

    /// <summary>Finds a notes entry by its <c>notesId</c>, the value that <see cref="SlideListEntry.NotesIdRef"/> names.</summary>
    /// <param name="notesId">The identifier.</param>
    /// <param name="notes">The entry, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when the notes list has the identifier.</returns>
    internal bool TryGetNotes(uint notesId, [NotNullWhen(true)] out NotesListEntry? notes)
    {
        _notesById ??= Index(Notes, static n => n.NotesId);
        return _notesById.TryGetValue(notesId, out notes);
    }

    private static Dictionary<uint, T> Index<T>(IReadOnlyList<T> items, Func<T, uint> key)
    {
        var map = new Dictionary<uint, T>(items.Count);
        foreach (T item in items)
        {
            _ = map.TryAdd(key(item), item);
        }

        return map;
    }
}

/// <summary>
/// Reads the master, slide and notes lists of the document container (FR-PPT-044, FR-PPT-045, FR-PPT-046): the order of the masters from the
/// <c>MasterPersistAtom</c>s, the order and identifiers of the slides from the <c>SlidePersistAtom</c>s with the outline text blocks that follow
/// them, and the notes slides, which are matched to the slides.
/// </summary>
/// <remarks>
/// <para>
/// The three lists are <c>SlideListWithTextContainer</c> records (<c>RT_SlideListWithText</c> 0x0FF0) told apart by <c>recInstance</c>: 0 the
/// slides, 1 the masters, 2 the notes. A second list of an instance is ignored and reported as PS2206, as is a list of another instance. Every
/// persist atom (<c>RT_SlidePersistAtom</c> 0x03F3, 20 bytes) is resolved against the persist object store: an atom whose object is missing
/// or is of another kind than a slide (a master or a title master for the master list, a notes object for the notes list) is dropped and
/// reported as PS2203 by the store, so the entries that remain are those the later stages can build.
/// </para>
/// <para>
/// A slide's text blocks are the records that follow its atom up to the next atom: each <c>TextHeaderAtom</c> starts a block and the records
/// after it, up to the next header, belong to it. <c>cTexts</c> is the number of blocks the file says follows; when the blocks found differ
/// the blocks found are kept and PS2206 is reported.
/// </para>
/// <para>
/// Notes attach to slides through the slide: <c>SlideAtom.notesIdRef</c> names the <c>notesId</c> of an entry of the notes list ([MS-PPT] section 2.2.19), and the
/// notes' <c>NotesAtom.slideIdRef</c> must name the slide back. The slide's reference is the one that is kept. A slide whose reference names no
/// entry of the notes list, a notes slide that names a slide back differently, and a notes slide that no slide refers to but that names a
/// slide, are reported as PS2208 and the slide keeps its own reference; the notes are attached through it whenever it names a notes entry.
/// </para>
/// <para>
/// The layouts are those of [MS-PPT]. <c>SlidePersistAtom</c> is read as <c>persistIdRef</c> (offset 0), flags
/// (offset 4: bit 0 reserved, bit 1 <c>fShouldCollapse</c>, bit 2 <c>fNonOutlineData</c>), <c>cTexts</c> (offset 8), <c>slideId</c> (offset 12) and a reserved
/// field; <c>MasterPersistAtom</c> and <c>NotesPersistAtom</c> are read at the same offsets with <c>masterId</c> and <c>notesId</c> at offset 12. <c>SlideAtom</c>
/// (0x03EF, 24 bytes) is read with <c>masterIdRef</c> at offset 12 and <c>notesIdRef</c> at offset 16, <c>NotesAtom</c> (0x03F1) with
/// <c>slideIdRef</c> at offset 0. A title master is a <c>SlideContainer</c> in the master list.
/// </para>
/// </remarks>
internal static class SlideListReader
{
    /// <summary>The <c>recInstance</c> of the slide list.</summary>
    internal const ushort SlidesInstance = 0;

    /// <summary>The <c>recInstance</c> of the master list.</summary>
    internal const ushort MastersInstance = 1;

    /// <summary>The <c>recInstance</c> of the notes list.</summary>
    internal const ushort NotesInstance = 2;

    /// <summary>The size of a persist atom in bytes (<c>recLen</c> 0x14).</summary>
    internal const int PersistAtomLength = 20;

    private const int PersistIdRefOffset = 0;
    private const int FlagsOffset = 4;
    private const int TextCountOffset = 8;
    private const int IdOffset = 12;
    private const uint ShouldCollapseFlag = 0x2;
    private const uint NonOutlineDataFlag = 0x4;

    private const int SlideAtomLength = 24;
    private const int SlideAtomMasterIdRefOffset = 12;
    private const int SlideAtomNotesIdRefOffset = 16;
    private const int NotesAtomLength = 8;
    private const int NotesAtomSlideIdRefOffset = 0;

    private const string DocumentPath = "DocumentContainer/SlideListWithTextContainer";

    /// <summary>Resolves the document container of the newest user edit and reads its lists.</summary>
    /// <param name="store">The persist object store of the file.</param>
    /// <param name="reporter">The reporter of the load operation.</param>
    /// <param name="lists">The lists, or <see langword="null"/> when the document container could not be resolved (PS2203 was reported).</param>
    /// <returns><see langword="true"/> when the document container was found.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="store"/> or <paramref name="reporter"/> is <see langword="null"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">A container exceeds a record limit.</exception>
    internal static bool TryRead(PersistObjectStore store, DiagnosticsReporter reporter, out SlideLists? lists)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(reporter);
        lists = null;
        if (store.TryGet(store.Directory.DocumentPersistId, PersistObjectRecordKind.Document, out PersistObject document) != PersistLookupStatus.Found)
        {
            return false;
        }

        lists = Read(store, document, reporter);
        return true;
    }

    /// <summary>Reads the master, slide and notes lists of a document container.</summary>
    /// <param name="store">The persist object store of the file, which resolves the persist identifiers of the atoms.</param>
    /// <param name="document">The persist object of kind <see cref="PersistObjectRecordKind.Document"/>.</param>
    /// <param name="reporter">The reporter of the load operation.</param>
    /// <returns>The lists.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="store"/> or <paramref name="reporter"/> is <see langword="null"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">A container exceeds a record limit.</exception>
    internal static SlideLists Read(PersistObjectStore store, in PersistObject document, DiagnosticsReporter reporter)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(reporter);
        RecordReader reader = document.Reader;
        RecordEntry? slideList = null;
        RecordEntry? masterList = null;
        RecordEntry? notesList = null;
        foreach (RecordEntry child in reader.Children(document.Record))
        {
            if (child.Header.Type != (ushort)RecordType.SlideListWithText || !child.Header.IsContainer)
            {
                continue;
            }

            switch (child.Header.Instance)
            {
                case SlidesInstance:
                    Claim(ref slideList, child, reporter);
                    break;
                case MastersInstance:
                    Claim(ref masterList, child, reporter);
                    break;
                case NotesInstance:
                    Claim(ref notesList, child, reporter);
                    break;
                default:
                    DocumentReports.Report(reporter, DiagnosticDescriptors.UnexpectedRecordVersionInstanceOrDuplicate, child.Offset, "SlideListWithTextContainer instance", DocumentPath + "[" + child.Header.Instance.ToString(CultureInfo.InvariantCulture) + "]");
                    break;
            }
        }

        List<MasterListEntry> masters = masterList is { } masterRecord ? ReadMasters(store, reader, masterRecord, reporter) : [];
        List<NotesListEntry> notes = notesList is { } notesRecord ? ReadNotes(store, reader, notesRecord, reporter) : [];
        List<SlideListEntry> slides = slideList is { } slideRecord ? ReadSlides(store, reader, slideRecord, reporter) : [];
        var lists = new SlideLists(masters, slides, notes);
        LinkNotes(lists, reporter);
        return lists;
    }

    private static void Claim(ref RecordEntry? slot, in RecordEntry record, DiagnosticsReporter reporter)
    {
        if (slot is null)
        {
            slot = record;
            return;
        }

        DocumentReports.Report(reporter, DiagnosticDescriptors.UnexpectedRecordVersionInstanceOrDuplicate, record.Offset, "duplicate SlideListWithTextContainer", DocumentPath);
    }

    private static List<MasterListEntry> ReadMasters(PersistObjectStore store, RecordReader reader, in RecordEntry list, DiagnosticsReporter reporter)
    {
        var masters = new List<MasterListEntry>();
        int index = 0;
        foreach (RecordEntry child in reader.Children(list))
        {
            if (child.Header.Type != (ushort)RecordType.SlidePersistAtom)
            {
                continue;
            }

            int position = index++;
            if (!TryReadPersistAtom(reader, child, out PersistAtom atom))
            {
                continue;
            }

            if (store.TryGet(atom.PersistIdRef, PersistObjectRecordKind.MainMaster | PersistObjectRecordKind.Slide, out PersistObject master) != PersistLookupStatus.Found)
            {
                continue;
            }

            masters.Add(new MasterListEntry(position, atom.PersistIdRef, atom.Id, master.Kind == PersistObjectRecordKind.Slide, child.Offset));
        }

        return masters;
    }

    private static List<NotesListEntry> ReadNotes(PersistObjectStore store, RecordReader reader, in RecordEntry list, DiagnosticsReporter reporter)
    {
        var notes = new List<NotesListEntry>();
        int index = 0;
        foreach (RecordEntry child in reader.Children(list))
        {
            if (child.Header.Type != (ushort)RecordType.SlidePersistAtom)
            {
                continue;
            }

            int position = index++;
            if (!TryReadPersistAtom(reader, child, out PersistAtom atom))
            {
                continue;
            }

            if (store.TryGet(atom.PersistIdRef, PersistObjectRecordKind.Notes, out PersistObject notesObject) != PersistLookupStatus.Found)
            {
                continue;
            }

            uint slideIdRef = 0;
            if (TryFindAtom(notesObject, RecordType.NotesAtom, NotesAtomLength, reporter, out ReadOnlySequence<byte> body))
            {
                slideIdRef = DocumentReports.ReadUInt32(body, NotesAtomSlideIdRefOffset);
            }

            notes.Add(new NotesListEntry(position, atom.PersistIdRef, atom.Id, slideIdRef, child.Offset));
        }

        return notes;
    }

    private static List<SlideListEntry> ReadSlides(PersistObjectStore store, RecordReader reader, in RecordEntry list, DiagnosticsReporter reporter)
    {
        var slides = new List<SlideListEntry>();
        int index = 0;
        PersistAtom pending = default;
        RecordEntry pendingRecord = default;
        int pendingIndex = 0;
        bool hasPending = false;
        List<OutlineTextBlock> blocks = [];
        long blockStart = 0;
        long blockEnd = 0;
        uint blockType = 0;
        bool inBlock = false;

        foreach (RecordEntry child in reader.Children(list))
        {
            if (child.Header.Type == (ushort)RecordType.SlidePersistAtom)
            {
                CloseBlock(blocks, ref inBlock, blockType, blockStart, blockEnd);
                Finish(store, pendingRecord, pending, pendingIndex, blocks, hasPending, slides, reporter);
                blocks = [];
                pendingIndex = index++;
                pendingRecord = child;
                hasPending = TryReadPersistAtom(reader, child, out pending);
                continue;
            }

            if (!hasPending)
            {
                continue;
            }

            if (child.Header.Type == (ushort)RecordType.TextHeaderAtom)
            {
                CloseBlock(blocks, ref inBlock, blockType, blockStart, blockEnd);
                if (reader.TryGetBody(child, sizeof(uint), out ReadOnlySequence<byte> body))
                {
                    blockType = DocumentReports.ReadUInt32(body, 0);
                    blockStart = child.Offset;
                    blockEnd = child.EndOffset;
                    inBlock = true;
                }

                continue;
            }

            if (inBlock)
            {
                blockEnd = child.EndOffset;
            }
        }

        CloseBlock(blocks, ref inBlock, blockType, blockStart, blockEnd);
        Finish(store, pendingRecord, pending, pendingIndex, blocks, hasPending, slides, reporter);
        return slides;
    }

    private static void CloseBlock(List<OutlineTextBlock> blocks, ref bool inBlock, uint type, long start, long end)
    {
        if (!inBlock)
        {
            return;
        }

        blocks.Add(new OutlineTextBlock(blocks.Count, type, start, end));
        inBlock = false;
    }

    // Resolves the slide object of a persist atom once its text blocks are known, and adds the entry.
    private static void Finish(
        PersistObjectStore store,
        in RecordEntry atomRecord,
        in PersistAtom atom,
        int index,
        List<OutlineTextBlock> blocks,
        bool hasAtom,
        List<SlideListEntry> slides,
        DiagnosticsReporter reporter)
    {
        if (!hasAtom)
        {
            return;
        }

        if (store.TryGet(atom.PersistIdRef, PersistObjectRecordKind.Slide, out PersistObject slide) != PersistLookupStatus.Found)
        {
            return;
        }

        uint masterIdRef = 0;
        uint notesIdRef = 0;
        if (TryFindAtom(slide, RecordType.SlideAtom, SlideAtomLength, reporter, out ReadOnlySequence<byte> body))
        {
            masterIdRef = DocumentReports.ReadUInt32(body, SlideAtomMasterIdRefOffset);
            notesIdRef = DocumentReports.ReadUInt32(body, SlideAtomNotesIdRefOffset);
        }

        if (blocks.Count != atom.TextCount)
        {
            DocumentReports.Report(reporter, DiagnosticDescriptors.UnexpectedRecordVersionInstanceOrDuplicate, atomRecord.Offset, "SlidePersistAtom.cTexts", RecordPathOf(SlidesInstance, index));
        }

        slides.Add(new SlideListEntry(
            index,
            atom.PersistIdRef,
            atom.Id,
            atom.TextCount,
            (atom.Flags & ShouldCollapseFlag) != 0,
            (atom.Flags & NonOutlineDataFlag) != 0,
            atomRecord.Offset,
            blocks,
            masterIdRef,
            notesIdRef));
    }

    // Matches the notes to the slides (FR-PPT-046). The slide's reference is the one that is kept.
    private static void LinkNotes(SlideLists lists, DiagnosticsReporter reporter)
    {
        var claimed = new HashSet<uint>();
        foreach (SlideListEntry slide in lists.Slides)
        {
            if (slide.NotesIdRef == 0)
            {
                continue;
            }

            if (!lists.TryGetNotes(slide.NotesIdRef, out NotesListEntry? notes))
            {
                DocumentReports.Report(reporter, DiagnosticDescriptors.BrokenSlideMasterOrNotesReference, slide.Offset, "SlideAtom.notesIdRef names no notes", RecordPathOf(SlidesInstance, slide.Index));
                continue;
            }

            slide.Notes = notes;
            if (notes.SlideIdRef != slide.SlideId)
            {
                DocumentReports.Report(reporter, DiagnosticDescriptors.BrokenSlideMasterOrNotesReference, slide.Offset, "NotesAtom.slideIdRef differs from the slide", RecordPathOf(SlidesInstance, slide.Index));
            }

            if (!claimed.Add(notes.PersistIdRef))
            {
                DocumentReports.Report(reporter, DiagnosticDescriptors.BrokenSlideMasterOrNotesReference, slide.Offset, "notes referenced by two slides", RecordPathOf(SlidesInstance, slide.Index));
            }
        }

        foreach (NotesListEntry notes in lists.Notes)
        {
            if (notes.SlideIdRef == 0 || claimed.Contains(notes.PersistIdRef))
            {
                continue;
            }

            DocumentReports.Report(reporter, DiagnosticDescriptors.BrokenSlideMasterOrNotesReference, notes.Offset, "notes slide is referenced by no slide", RecordPathOf(NotesInstance, notes.Index));
        }
    }

    // The path of FR-PPT-383: DocumentContainer/SlideListWithTextContainer[<instance>]/SlidePersistAtom[<index>].
    private static string RecordPathOf(ushort instance, int index)
    {
        return string.Create(CultureInfo.InvariantCulture, $"{DocumentPath}[{instance}]/SlidePersistAtom[{index}]");
    }

    private static bool TryReadPersistAtom(RecordReader reader, in RecordEntry record, out PersistAtom atom)
    {
        if (!reader.TryGetBody(record, PersistAtomLength, out ReadOnlySequence<byte> body))
        {
            atom = default;
            return false;
        }

        _ = reader.CheckVersionAndInstance(record, 0, 0);
        Span<byte> data = stackalloc byte[PersistAtomLength];
        body.Slice(0, PersistAtomLength).CopyTo(data);
        atom = new PersistAtom(
            BinaryPrimitives.ReadUInt32LittleEndian(data[PersistIdRefOffset..]),
            BinaryPrimitives.ReadUInt32LittleEndian(data[FlagsOffset..]),
            BinaryPrimitives.ReadInt32LittleEndian(data[TextCountOffset..]),
            BinaryPrimitives.ReadUInt32LittleEndian(data[IdOffset..]));
        return true;
    }

    // The first child of a persist object of a type: the SlideAtom of a slide, the NotesAtom of a notes slide.
    private static bool TryFindAtom(in PersistObject persistObject, RecordType type, int length, DiagnosticsReporter reporter, out ReadOnlySequence<byte> body)
    {
        if (DocumentReports.TryFindAtom(persistObject.Reader, persistObject.Record, (ushort)type, length, out RecordEntry atom, out body))
        {
            return true;
        }

        if (atom.Header.Type == 0)
        {
            DocumentReports.Report(reporter, DiagnosticDescriptors.RecordLengthExceedsItsParent, persistObject.Offset, type.ToString() + " missing");
        }

        return false;
    }

    private readonly record struct PersistAtom(uint PersistIdRef, uint Flags, int TextCount, uint Id);
}
