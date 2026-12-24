// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Xml;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Formats.Pptx.Text;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Progress;
using PowerSharp.Primitives.Values;

namespace PowerSharp.Formats.Pptx.Parts;

/// <summary>A page that an ID list of <c>p:presentation</c> names, with the part that holds its content and the relationship that leads to it.</summary>
/// <typeparam name="TPage">The kind of page.</typeparam>
/// <param name="Page">The page the reader created; masters and slides are attached, the notes and handout masters are in their slots.</param>
/// <param name="Part">The part of the page, as a node of the part graph; the page mappers read its content.</param>
/// <param name="RelationshipId">The <c>r:id</c> of the entry, as written.</param>
internal readonly record struct PresentationPagePart<TPage>(TPage Page, PartGraphNode Part, string RelationshipId)
    where TPage : SlideBase;

/// <summary>What <see cref="PresentationPartReader.Read"/> found besides the model it filled: the parts of the pages for the page mappers, and the extension list layouts.</summary>
internal sealed class PresentationPartReadResult
{
    internal PresentationPartReadResult(
        IReadOnlyList<PresentationPagePart<SlideMaster>> masters,
        PresentationPagePart<NotesMaster>? notesMaster,
        PresentationPagePart<HandoutMaster>? handoutMaster,
        IReadOnlyList<PresentationPagePart<Slide>> slides,
        IReadOnlyList<PartGraphNode> extraMasterParts,
        IReadOnlyDictionary<ModelNode, ExtensionListLayout> extensionLists)
    {
        Masters = masters;
        NotesMaster = notesMaster;
        HandoutMaster = handoutMaster;
        Slides = slides;
        ExtraMasterParts = extraMasterParts;
        ExtensionLists = extensionLists;
    }

    /// <summary>Gets the slide masters of <c>p:sldMasterIdLst</c> in list order, attached to <see cref="Presentation.Masters"/>.</summary>
    public IReadOnlyList<PresentationPagePart<SlideMaster>> Masters { get; }

    /// <summary>Gets the notes master of <c>p:notesMasterIdLst</c>, now <see cref="Presentation.NotesMaster"/>, or <see langword="null"/> when the list names none.</summary>
    public PresentationPagePart<NotesMaster>? NotesMaster { get; }

    /// <summary>Gets the handout master of <c>p:handoutMasterIdLst</c>, now <see cref="Presentation.HandoutMaster"/>, or <see langword="null"/> when the list names none.</summary>
    public PresentationPagePart<HandoutMaster>? HandoutMaster { get; }

    /// <summary>Gets the slides of <c>p:sldIdLst</c> in slide order, attached to <see cref="Presentation.Slides"/>.</summary>
    public IReadOnlyList<PresentationPagePart<Slide>> Slides { get; }

    /// <summary>
    /// Gets the parts of the notes and handout masters that a list named after its first entry (PS0723): they are not read into the model, and the loader keeps
    /// them as preserved parts.
    /// </summary>
    public IReadOnlyList<PartGraphNode> ExtraMasterParts { get; }

    /// <summary>
    /// Gets the order of the extension lists that were read, by the node that holds their preserved extensions: <see cref="Presentation.Settings"/> for the
    /// <c>p:extLst</c> of <c>p:presentation</c>, the custom show or the photo album settings for theirs (spec 21 open question 13). The writer gives each back to
    /// <see cref="ExtensionListHandler.Write"/>.
    /// </summary>
    public IReadOnlyDictionary<ModelNode, ExtensionListLayout> ExtensionLists { get; }
}

/// <summary>
/// Reads the presentation part, <c>p:presentation</c>, into the chapter 07 model (spec 21 section 5.2, FR-PPTX-130, FR-PPTX-131, spec 07 SR-DOM-001 to SR-DOM-011,
/// SR-PPTX-024): the attributes into <see cref="Presentation.Settings"/> and the first slide number, the ID lists into attached masters and slides and the notes
/// and handout master slots, the slide and notes sizes, the custom shows, the photo album and the kinsoku settings. The children that chapter 07 does not own go
/// through the element hand-off table of spec 21 section 6.2 (<c>p:embeddedFontLst</c> to chapter 12, <c>p:defaultTextStyle</c> to chapter 11,
/// <c>p:modifyVerifier</c> to chapter 32); a row without a handler preserves its child, as it does <c>p:smartTags</c> and every unknown child and attribute.
/// </summary>
/// <remarks>
/// <para>
/// <b>Pages.</b> Each entry of an ID list names its part through <c>r:id</c>, resolved through the part graph. An entry whose relationship is missing or leads to a
/// part of another kind is dropped (PS2104, unless the part graph already reported the relationship); an entry that names a part an earlier entry of the list named
/// is dropped (PS2109). The pages are made when the part is read through: slide IDs that are out of range or repeated get new IDs (PS0701), as do master IDs
/// (PS0702), all valid IDs being reserved before any new one is given (<see cref="PageIdSpace.ReserveFileIds"/>); a master without an <c>id</c>, which the schema
/// allows, gets the next ID without a diagnostic. The notes and handout master lists hold one entry each; the reader keeps the first and reports the others
/// (PS0723), whose parts it returns in <see cref="PresentationPartReadResult.ExtraMasterParts"/>. <c>MaxSlides</c>, <c>MaxMasters</c> and <c>MaxCustomShows</c> are
/// checked before anything is made for an entry.
/// </para>
/// <para>
/// <b>Preserved content.</b> One <see cref="PreservedXmlRecorder"/> serves the part. The payloads of <c>p:presentation</c> go to <see cref="Presentation.Settings"/>,
/// the node that stands for the element (the PPT reader does the same), which owns no collection, so inserting slides or masters never moves their anchors (spec 21
/// open question 19). Their child anchors count the slots of the child order of SR-PPTX-020, not the children of the file, so that the writer can place them
/// whatever children the model writes: slot 0 is <c>p:sldMasterIdLst</c>, 1 <c>p:notesMasterIdLst</c>, 2 <c>p:handoutMasterIdLst</c>, 3 <c>p:sldIdLst</c>,
/// 4 <c>p:sldSz</c>, 5 <c>p:notesSz</c>, 6 <c>p:smartTags</c>, 7 <c>p:embeddedFontLst</c>, 8 <c>p:custShowLst</c>, 9 <c>p:photoAlbum</c>, 10 <c>p:custDataLst</c>,
/// 11 <c>p:kinsoku</c>, 12 <c>p:defaultTextStyle</c>, 13 <c>p:modifyVerifier</c> and 14 <c>p:extLst</c>. A preserved element of the schema, such as
/// <c>p:smartTags</c>, sits at <c>BeforeChild</c> of its own slot; an unknown element and what markup compatibility leaves out sit at <c>BeforeChild</c> of the slot
/// after the last element of the schema in front of them. A custom show, the photo album settings and the kinsoku settings receive the payloads of their elements.
/// Every node that ends up with payloads is registered with <see cref="Presentation.RegisterPreservedHolder"/>.
/// </para>
/// <para>
/// <b>Customer data.</b> <c>p:custDataLst</c> belongs to the customer-data mapper of T07.17.05. The reader hands it to the delegate it was given, with the
/// presentation as owner, and preserves it when it has none.
/// </para>
/// <para>A reader reads one part once, on one thread.</para>
/// </remarks>
internal sealed class PresentationPartReader
{
    private const string P = PptxNames.PresentationMl;
    private const string R = PptxNames.Relationships;
    private const int SlotSlideMasters = 0;
    private const int SlotNotesMasters = 1;
    private const int SlotHandoutMasters = 2;
    private const int SlotSlides = 3;
    private const int SlotSlideSize = 4;
    private const int SlotNotesSize = 5;
    private const int SlotSmartTags = 6;
    private const int SlotEmbeddedFonts = 7;
    private const int SlotCustomShows = 8;
    private const int SlotPhotoAlbum = 9;
    private const int SlotCustomerData = 10;
    private const int SlotKinsoku = 11;
    private const int SlotDefaultTextStyle = 12;
    private const int SlotModifyVerifier = 13;
    private const int SlotExtensionList = 14;

    // The width and height that a p:sldSz without a type reads as Widescreen with (SR-DOM-005).
    private const long WidescreenWidthEmu = 12_192_000;
    private const long WidescreenHeightEmu = 6_858_000;

    private static readonly DiagnosticDescriptor s_invalidValue = new(
        DiagnosticCode.Parse("PS0410", CultureInfo.InvariantCulture),
        "InvalidValue",
        DiagnosticSeverity.Warning,
        DiagnosticCategory.SourceCorruption,
        CompositeFormatTemplate.Parse("A value could not be parsed for its type, or a required value is missing; the default is used."),
        "ps0410");

    // The walk over the children of an element that has no rows in the hand-off table.
    private static readonly PptxElementHandlerTable s_noRows = new([]);

    private readonly PptxReadContext _context;
    private readonly Presentation _presentation;
    private readonly PartGraphNode _part;
    private readonly LoadReportBuilder? _report;
    private readonly PptxElementHandlerTable _handlers;
    private readonly ExtensionListHandler _extensions;
    private readonly PptxElementReadHandler? _customerData;
    private readonly string _partName;

    private readonly List<ListEntry> _masterEntries = [];
    private readonly List<ListEntry> _slideEntries = [];
    private readonly List<ListEntry> _notesMasterEntries = [];
    private readonly List<ListEntry> _handoutMasterEntries = [];
    private readonly List<PendingShow> _shows = [];
    private readonly List<PresentationPagePart<Slide>> _slidePages = [];
    private readonly List<ModelNode> _holders = [];
    private readonly Dictionary<ModelNode, ExtensionListLayout> _extensionLists = new(ReferenceEqualityComparer.Instance);

    private PreservedXmlRecorder? _recorder;
    private PptxPartReader? _reader;
    private CancellationCheckpoint _checkpoint;
    private int _lastSlot = -1;
    private int _mappedSlot = -1;
    private int _generatedShowNames;
    private bool _defaultTextStyleSeen;
    private bool _read;

    /// <summary>Initializes a reader of the presentation part of a load.</summary>
    /// <param name="context">The read context of the load.</param>
    /// <param name="presentation">The presentation to fill: new, without pages.</param>
    /// <param name="part">The presentation part, as a node of the part graph, whose relationships resolve the <c>r:id</c> of the ID lists and custom shows.</param>
    /// <param name="report">The report of the load, whose repair log takes PS2104 and PS2109 and which counts what is preserved; <see langword="null"/> to report through the reporter of the operation only.</param>
    /// <param name="handlers">The element hand-off table; <see cref="PptxElementHandlers.Default"/> when <see langword="null"/>.</param>
    /// <param name="extensions">The extension list handler; <see cref="ExtensionListHandler.Default"/> when <see langword="null"/>.</param>
    /// <param name="customerData">
    /// The mapper of <c>p:custDataLst</c> (T07.17.05), which gets the reader on the element and the presentation as owner and leaves the reader on the end of the
    /// element; <see langword="null"/> to preserve the element.
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="context"/>, <paramref name="presentation"/> or <paramref name="part"/> is <see langword="null"/>.</exception>
    public PresentationPartReader(
        PptxReadContext context,
        Presentation presentation,
        PartGraphNode part,
        LoadReportBuilder? report = null,
        PptxElementHandlerTable? handlers = null,
        ExtensionListHandler? extensions = null,
        PptxElementReadHandler? customerData = null)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(part);
        _context = context;
        _presentation = presentation;
        _part = part;
        _report = report;
        _handlers = TrackHandledChildren(handlers ?? PptxElementHandlers.Default);
        _extensions = extensions ?? ExtensionListHandler.Default;
        _customerData = customerData;
        _partName = part.Name.Value;
    }

    // The slot of SR-PPTX-020 of a child of p:presentation, or -1 for an element that is not a child of the schema.
    internal static int SlotOf(string localName)
    {
        return localName switch
        {
            "sldMasterIdLst" => SlotSlideMasters,
            "notesMasterIdLst" => SlotNotesMasters,
            "handoutMasterIdLst" => SlotHandoutMasters,
            "sldIdLst" => SlotSlides,
            "sldSz" => SlotSlideSize,
            "notesSz" => SlotNotesSize,
            "smartTags" => SlotSmartTags,
            PptxNames.EmbeddedFontLst => SlotEmbeddedFonts,
            "custShowLst" => SlotCustomShows,
            "photoAlbum" => SlotPhotoAlbum,
            PptxNames.CustDataLst => SlotCustomerData,
            "kinsoku" => SlotKinsoku,
            PptxNames.DefaultTextStyle => SlotDefaultTextStyle,
            PptxNames.ModifyVerifier => SlotModifyVerifier,
            PptxNames.ExtLst => SlotExtensionList,
            _ => -1,
        };
    }

    /// <summary>Reads the part into the presentation.</summary>
    /// <param name="reader">
    /// The reader of the presentation part, before its first node or on its root element <c>p:presentation</c>. Before the first node is better: the recorder then
    /// also receives the attributes of the root in ignored namespaces, which markup compatibility hands out while it moves to the root. On return it is on the end
    /// tag of the root, or on its start tag when the root is empty.
    /// </param>
    /// <returns>The pages with their parts, and the extension list layouts.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="reader"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The root element of the part is not <c>p:presentation</c>; the loader checks it first (PS2108).</exception>
    /// <exception cref="InvalidOperationException">The reader was used before.</exception>
    /// <exception cref="CorruptDocumentException">A repair under <see cref="RepairPolicy.Strict"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">A limit of the operation was exceeded.</exception>
    /// <exception cref="XmlException">The part is not well-formed; the loader turns it into the failure of the main part.</exception>
    public PresentationPartReadResult Read(PptxPartReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);
        if (_read)
        {
            throw new InvalidOperationException("A presentation part reader reads one part once.");
        }

        _read = true;
        _reader = reader;
        _checkpoint = _context.Scope.CreateCheckpoint();
        PresentationSettings settings = _presentation.Settings;
        _recorder = new PreservedXmlRecorder(reader, settings, _context.Scope, _report);
        _holders.Add(settings);

        if (reader.MoveToContent() != XmlNodeType.Element
            || !string.Equals(reader.NamespaceURI, P, StringComparison.Ordinal)
            || !string.Equals(reader.LocalName, PptxNames.Presentation, StringComparison.Ordinal))
        {
            _recorder.Complete();
            throw new ArgumentException("The reader must be on the p:presentation root of the presentation part.", nameof(reader));
        }

        using (_recorder.Enter(settings, MapRootChild))
        {
            ReadRootAttributes(reader, settings);
            _ = _handlers.ReadChildren(_context, reader, PartKind.Presentation, _presentation, OnRootChild);
        }

        PresentationPartReadResult result = BuildPages();
        ResolveCustomShows();
        _ = SectionListMapper.Resolve(_context, _presentation, SlidesByFileId(), _partName);
        _recorder.Complete();
        foreach (ModelNode holder in _holders)
        {
            if (holder.HasPreserved)
            {
                _presentation.RegisterPreservedHolder(holder);
            }
        }

        return result;
    }

    // ---- attributes -----------------------------------------------------------------------------------------------------------------------------------------------

    private static bool IsKnownRootAttribute(string namespaceUri, string localName)
    {
        return namespaceUri.Length == 0 && localName is "serverZoom" or "firstSlideNum" or "showSpecialPlsOnTitleSld" or "rtl" or "removePersonalInfoOnSave"
            or "compatMode" or "strictFirstAndLastChars" or "embedTrueTypeFonts" or "saveSubsetFonts" or "autoCompressPictures" or "bookmarkIdSeed" or "conformance";
    }

    // SR-DOM-001. conformance is read by the conformance detection of the loader (FR-PPTX-181) and written by the writer (FR-PPTX-075), so it is known here.
    private void ReadRootAttributes(PptxPartReader reader, PresentationSettings settings)
    {
        var values = new PptxValueReader(_context, reader);
        if (values.TryReadPercentage("serverZoom", PercentageType.Percentage, out Ratio zoom))
        {
            settings.ServerZoom = zoom;
        }

        if (values.TryReadInteger("firstSlideNum", int.MinValue, int.MaxValue, out long first))
        {
            _presentation.LoadFirstSlideNumber((int)first);
        }

        if (values.TryReadBoolean("showSpecialPlsOnTitleSld", out bool flag))
        {
            settings.ShowSpecialPlaceholdersOnTitleSlide = flag;
        }

        if (values.TryReadBoolean("rtl", out flag))
        {
            settings.RightToLeft = flag;
        }

        if (values.TryReadBoolean("removePersonalInfoOnSave", out flag))
        {
            settings.RemovePersonalInfoOnSave = flag;
        }

        if (values.TryReadBoolean("compatMode", out flag))
        {
            settings.CompatibilityMode = flag;
        }

        if (values.TryReadBoolean("strictFirstAndLastChars", out flag))
        {
            settings.StrictFirstAndLastChars = flag;
        }

        if (values.TryReadBoolean("embedTrueTypeFonts", out flag))
        {
            settings.EmbedTrueTypeFonts = flag;
        }

        if (values.TryReadBoolean("saveSubsetFonts", out flag))
        {
            settings.SaveSubsetFonts = flag;
        }

        if (values.TryReadBoolean("autoCompressPictures", out flag))
        {
            settings.AutoCompressPictures = flag;
        }

        if (values.TryReadInteger("bookmarkIdSeed", 1, PresentationSettings.MaxBookmarkIdSeed, out long seed))
        {
            settings.BookmarkIdSeed = (uint)seed;
        }

        _ = _recorder!.RecordUnknownAttributes(IsKnownRootAttribute);
    }

    // ---- children ---------------------------------------------------------------------------------------------------------------------------------------------------

    // The anchor position of a payload of p:presentation: the slot that OnRootChild chose for the child it hands to the recorder, or the slot after the last element of
    // the schema read so far for an unknown child and for what markup compatibility leaves out.
    private int MapRootChild(int childIndex)
    {
        return _mappedSlot >= 0 ? _mappedSlot : _lastSlot + 1;
    }

    // Wraps the read delegates of the rows of p:presentation so that a child read by its owner chapter counts as the last element of the schema for the anchors.
    private PptxElementHandlerTable TrackHandledChildren(PptxElementHandlerTable table)
    {
        bool any = false;
        var rows = new List<PptxElementHandlerRow>(table.Rows.Length);
        foreach (PptxElementHandlerRow row in table.Rows)
        {
            if (row.Read is { } read && row.ParentLocalName is null && row.Kinds.Contains(PartKind.Presentation))
            {
                any = true;
                int slot = SlotOf(row.ChildLocalName);
                rows.Add(new PptxElementHandlerRow(
                    [PartKind.Presentation],
                    null,
                    row.ChildLocalName,
                    row.Owner,
                    (context, reader, owner) =>
                    {
                        if (slot >= 0)
                        {
                            _lastSlot = slot;
                        }

                        read(context, reader, owner);
                    },
                    row.Write));
                ImmutableArray<PartKind> others = row.Kinds.Remove(PartKind.Presentation);
                if (!others.IsEmpty)
                {
                    rows.Add(new PptxElementHandlerRow(others, row.ParentLocalName, row.ChildLocalName, row.Owner, row.Read, row.Write));
                }
            }
            else
            {
                rows.Add(row);
            }
        }

        return any ? new PptxElementHandlerTable(rows) : table;
    }

    private void OnRootChild(in PptxUnhandledChild child, PptxPartReader reader)
    {
        _checkpoint.Tick();
        if (!string.Equals(child.Namespace, P, StringComparison.Ordinal))
        {
            Preserve(child, reader, -1);
            return;
        }

        int slot = SlotOf(child.LocalName);
        if (slot == SlotDefaultTextStyle && !_defaultTextStyleSeen)
        {
            // SR-TXT-143: mapped here unless a table registers a reader for it, which is called before this; a second one is preserved.
            _defaultTextStyleSeen = true;
            DefaultTextStyleMapper.Read(_context, reader, _presentation, _recorder);
            _holders.AddRange(DefaultTextStyleMapper.NodesOf(_presentation));
            _lastSlot = slot;
            return;
        }

        if (child.Owner != 0)
        {
            // A row of the hand-off table without a handler: p:embeddedFontLst, p:modifyVerifier (FR-PPTX-130).
            Preserve(child, reader, slot);
            return;
        }

        switch (child.LocalName)
        {
            case "sldMasterIdLst":
                ReadIdList(reader, "sldMasterId", PartKind.SlideMaster, LimitIds.MaxMasters, _masterEntries);
                break;
            case "notesMasterIdLst":
                ReadIdList(reader, "notesMasterId", PartKind.NotesMaster, null, _notesMasterEntries);
                break;
            case "handoutMasterIdLst":
                ReadIdList(reader, "handoutMasterId", PartKind.HandoutMaster, null, _handoutMasterEntries);
                break;
            case "sldIdLst":
                ReadIdList(reader, "sldId", PartKind.Slide, LimitIds.MaxSlides, _slideEntries);
                break;
            case "sldSz":
                ReadSlideSize(reader);
                break;
            case "notesSz":
                if (new PptxValueReader(_context, reader).TryReadPositiveSize2D("cx", "cy", out Size2D notes, required: true))
                {
                    _presentation.LoadNotesSize(notes);
                }

                break;
            case "custShowLst":
                ReadCustomShows(reader);
                break;
            case "photoAlbum":
                ReadPhotoAlbum(reader);
                break;
            case PptxNames.CustDataLst when _customerData is not null:
                _customerData(_context, reader, _presentation);
                break;
            case "kinsoku":
                ReadKinsoku(reader);
                break;
            case PptxNames.ExtLst:
                _extensionLists[_presentation.Settings] = _extensions.Read(_context, reader, _recorder!, P, PptxNames.Presentation, _presentation);
                break;
            default:
                // p:smartTags (FR-PPTX-131), p:custDataLst without its mapper, and elements of the namespace that the schema does not have.
                Preserve(child, reader, slot);
                return;
        }

        _lastSlot = slot;
    }

    // Keeps a child of p:presentation as raw XML on the settings: at its own slot when it is an element of the schema, otherwise after the last one read.
    private void Preserve(in PptxUnhandledChild child, PptxPartReader reader, int slot)
    {
        _mappedSlot = slot >= 0 ? slot : _lastSlot + 1;
        try
        {
            _recorder!.UnhandledChild(in child, reader);
        }
        finally
        {
            _mappedSlot = -1;
        }

        if (slot >= 0)
        {
            _lastSlot = slot;
        }
    }

    // ---- ID lists ---------------------------------------------------------------------------------------------------------------------------------------------------

    // Reads the entries of the ID list the reader is on, up to its end tag (or on its start tag when it is empty). Other elements are passed over: no model node owns them.
    private void ReadIdList(PptxPartReader reader, string entryName, PartKind kind, LimitId? limit, List<ListEntry> entries)
    {
        if (reader.IsEmptyElement)
        {
            return;
        }

        int depth = reader.Depth;
        var seen = new HashSet<PartGraphNode>(ReferenceEqualityComparer.Instance);
        foreach (ListEntry entry in entries)
        {
            _ = seen.Add(entry.Part);
        }

        bool full = false;
        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.EndElement && reader.Depth == depth)
            {
                return;
            }

            if (reader.NodeType != XmlNodeType.Element || reader.Depth != depth + 1
                || !string.Equals(reader.NamespaceURI, P, StringComparison.Ordinal) || !string.Equals(reader.LocalName, entryName, StringComparison.Ordinal))
            {
                continue;
            }

            _checkpoint.Tick();
            DiagnosticLocation location = reader.CurrentLocation();
            if (!TryResolve(reader, kind, location, out PartGraphEdge? edge))
            {
                continue;
            }

            if (!seen.Add(edge.Target))
            {
                ReportRepair(DiagnosticDescriptors.IdListDuplicate, location);
                continue;
            }

            if (full)
            {
                continue;
            }

            if (limit is { } id && _context.Scope.Budget.Check(id, entries.Count + 1L, location) == LimitDecision.Clamp)
            {
                // The entries over the limit are left out (PS0510 was reported).
                full = true;
                continue;
            }

            string? idText = reader.GetAttribute("id");
            uint fileId = 0;
            bool hasId = idText is not null;
            if (hasId && !uint.TryParse(idText, NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite, CultureInfo.InvariantCulture, out fileId))
            {
                fileId = 0;
            }

            entries.Add(new ListEntry(edge.Target, edge.Relationship.Id, hasId, fileId, location, ReadEntryContent(reader, entryName)));
        }
    }

    // Keeps the children of the entry the reader is on, which are p:extLst and unknown ones, for the page (SR-DOM-004, FR-PPTX-102). It ends on the end of the entry, or on its start tag when it is empty.
    private ListEntryContent? ReadEntryContent(PptxPartReader reader, string entryName)
    {
        if (reader.IsEmptyElement)
        {
            return null;
        }

        ListEntryContent? content = null;
        int depth = reader.Depth;
        while (reader.Read() && !(reader.NodeType == XmlNodeType.EndElement && reader.Depth == depth))
        {
            if (reader.NodeType != XmlNodeType.Element || reader.Depth != depth + 1)
            {
                continue;
            }

            content ??= new ListEntryContent();
            using PreservedXmlRecorder.FrameScope frame = _recorder!.Enter(content, static _ => 0, isForParent: true);
            if (string.Equals(reader.NamespaceURI, P, StringComparison.Ordinal) && string.Equals(reader.LocalName, PptxNames.ExtLst, StringComparison.Ordinal) && !_extensionLists.ContainsKey(content))
            {
                _extensionLists[content] = _extensions.Read(_context, reader, _recorder, P, entryName, content);
            }
            else
            {
                _ = _recorder.RecordElement(PreservedAnchor.BeforeChild(0));
            }
        }

        if (content is not null)
        {
            _holders.Add(content);
        }

        return content;
    }

    // Resolves the r:id of the entry the reader is on to an edge of the part graph that leads to a part of the kind.
    private bool TryResolve(PptxPartReader reader, PartKind kind, DiagnosticLocation location, [NotNullWhen(true)] out PartGraphEdge? edge)
    {
        edge = null;
        string? relationshipId = reader.GetAttribute("id", R);
        if (string.IsNullOrEmpty(relationshipId))
        {
            _context.Scope.Diagnostics.Report(s_invalidValue, reader.CurrentLocation("r:id"), default, "r:id");
            return false;
        }

        edge = _part.FindOutgoing(relationshipId);
        if (edge is null)
        {
            // A relationship that the part graph dropped was reported there (PS2104, PS2107); one that the part does not have at all is reported here.
            if (_part.Part.Relationships.GetById(relationshipId) is null)
            {
                ReportRepair(DiagnosticDescriptors.RelationshipTargetMissing, location);
            }

            return false;
        }

        if (!IsKind(edge, kind))
        {
            ReportRepair(DiagnosticDescriptors.RelationshipTargetMissing, location);
            edge = null;
            return false;
        }

        return true;
    }

    // The relationship type decides the kind of the target, as in the dispatch of the parts (FR-PPTX-022); the content type is the witness when the type is unknown.
    // The page mappers resolve the relationships of the pages with it too.
    internal static bool IsKind(PartGraphEdge edge, PartKind kind)
    {
        if (PptxPartTable.TryGetByRelationshipType(edge.Relationship.Type, out PptxPartRow? byRelationship))
        {
            return byRelationship.Kind == kind;
        }

        return PptxPartTable.TryGetByContentType(edge.Target.Part.ContentType, out PptxPartRow? byContent) && byContent.Kind == kind;
    }

    // ---- sizes ------------------------------------------------------------------------------------------------------------------------------------------------------

    // SR-DOM-005: the sides are kept in ST_SlideSizeCoordinate (PS0712), and a missing type reads as Custom unless the size is that of Widescreen.
    private void ReadSlideSize(PptxPartReader reader)
    {
        if (!new PptxValueReader(_context, reader).TryReadPositiveSize2D("cx", "cy", out Size2D size, required: true))
        {
            return;
        }

        long width = Math.Clamp(size.Width.Emu, SlideSize.MinExtentEmu, SlideSize.MaxExtentEmu);
        long height = Math.Clamp(size.Height.Emu, SlideSize.MinExtentEmu, SlideSize.MaxExtentEmu);
        if (width != size.Width.Emu || height != size.Height.Emu)
        {
            _context.Scope.Diagnostics.Report(DiagnosticDescriptors.SlideSizeClamped, reader.CurrentLocation(), default, _partName);
        }

        SlideSizePreset preset;
        string? type = reader.GetAttribute("type");
        if (type is null)
        {
            preset = width == WidescreenWidthEmu && height == WidescreenHeightEmu ? SlideSizePreset.Widescreen : SlideSizePreset.Custom;
        }
        else if (!TryParseSlideSizeType(type, out preset))
        {
            ReportInvalid(reader, "type");
            preset = SlideSizePreset.Custom;
        }

        _presentation.SlideSize = new SlideSize(new Length(width), new Length(height), preset);
    }

    // The ST_SlideSizeType tokens of spec 07 section 6.4. Widescreen has none: it is written as a size without a type.
    internal static bool TryParseSlideSizeType(string token, out SlideSizePreset preset)
    {
        ArgumentNullException.ThrowIfNull(token);
        SlideSizePreset? found = token switch
        {
            "screen4x3" => SlideSizePreset.Screen4x3,
            "letter" => SlideSizePreset.Letter,
            "A4" => SlideSizePreset.A4,
            "35mm" => SlideSizePreset.Slide35mm,
            "overhead" => SlideSizePreset.Overhead,
            "banner" => SlideSizePreset.Banner,
            "custom" => SlideSizePreset.Custom,
            "ledger" => SlideSizePreset.Ledger,
            "A3" => SlideSizePreset.A3,
            "B4ISO" => SlideSizePreset.B4Iso,
            "B5ISO" => SlideSizePreset.B5Iso,
            "B4JIS" => SlideSizePreset.B4Jis,
            "B5JIS" => SlideSizePreset.B5Jis,
            "hagakiCard" => SlideSizePreset.HagakiCard,
            "screen16x9" => SlideSizePreset.Screen16x9,
            "screen16x10" => SlideSizePreset.Screen16x10,
            _ => null,
        };

        preset = found ?? SlideSizePreset.Custom;
        return found is not null;
    }

    // ---- custom shows -----------------------------------------------------------------------------------------------------------------------------------------------

    private void ReadCustomShows(PptxPartReader reader)
    {
        if (reader.IsEmptyElement)
        {
            return;
        }

        int depth = reader.Depth;
        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.EndElement && reader.Depth == depth)
            {
                return;
            }

            if (reader.NodeType == XmlNodeType.Element && reader.Depth == depth + 1
                && string.Equals(reader.NamespaceURI, P, StringComparison.Ordinal) && string.Equals(reader.LocalName, "custShow", StringComparison.Ordinal))
            {
                _checkpoint.Tick();
                ReadCustomShow(reader);
            }
        }
    }

    // SR-DOM-007: the show is made on its start tag, so that its preserved content has a node; its slides are resolved once the slide list is known.
    private void ReadCustomShow(PptxPartReader reader)
    {
        DiagnosticLocation location = reader.CurrentLocation();
        CustomShowCollection shows = _presentation.CustomShows;
        if (_context.Scope.Budget.Check(LimitIds.MaxCustomShows, shows.Count + 1L, location) == LimitDecision.Clamp)
        {
            return;
        }

        bool repaired = false;
        string? name = reader.GetAttribute("name");
        if (string.IsNullOrEmpty(name))
        {
            name = NextGeneratedShowName(shows);
            repaired = true;
        }
        else if (shows.IsNameInUse(name))
        {
            name = UniqueShowName(shows, name);
            repaired = true;
        }

        uint? id = null;
        string? idText = reader.GetAttribute("id");
        if (idText is not null
            && uint.TryParse(idText, NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite, CultureInfo.InvariantCulture, out uint parsed)
            && !shows.IsIdUsed(parsed))
        {
            id = parsed;
        }
        else
        {
            repaired = true;
        }

        if (repaired)
        {
            _context.Scope.Diagnostics.Report(DiagnosticDescriptors.CustomShowRepaired, location, default, _partName);
        }

        CustomShow show = shows.AddLoaded(name, id, []);
        var pending = new PendingShow(this, show, location);
        _shows.Add(pending);
        _holders.Add(show);
        using (_recorder!.Enter(show))
        {
            _ = _recorder.RecordUnknownAttributes(static (namespaceUri, localName) => namespaceUri.Length == 0 && localName is "name" or "id");
            _ = s_noRows.ReadChildren(_context, reader, PartKind.Presentation, show, pending.OnChild);
        }
    }

    private string NextGeneratedShowName(CustomShowCollection shows)
    {
        string name;
        do
        {
            _generatedShowNames++;
            name = "Custom Show " + _generatedShowNames.ToString(CultureInfo.InvariantCulture);
        }
        while (shows.IsNameInUse(name));

        return name;
    }

    private static string UniqueShowName(CustomShowCollection shows, string name)
    {
        for (int suffix = 2; ; suffix++)
        {
            string candidate = name + " (" + suffix.ToString(CultureInfo.InvariantCulture) + ")";
            if (!shows.IsNameInUse(candidate))
            {
                return candidate;
            }
        }
    }

    // SR-PPTX-024: each r:id names a slide of p:sldIdLst through the relationships of the part; the others are dropped with PS0706.
    private void ResolveCustomShows()
    {
        if (_shows.Count == 0)
        {
            return;
        }

        var slidesByPart = new Dictionary<PartGraphNode, Slide>(ReferenceEqualityComparer.Instance);
        foreach (PresentationPagePart<Slide> page in _slidePages)
        {
            slidesByPart[page.Part] = page.Page;
        }

        foreach (PendingShow pending in _shows)
        {
            var slides = new List<Slide>(pending.RelationshipIds.Count);
            bool dropped = false;
            foreach (string relationshipId in pending.RelationshipIds)
            {
                _checkpoint.Tick();
                if (_part.FindOutgoing(relationshipId) is { } edge && slidesByPart.TryGetValue(edge.Target, out Slide? slide))
                {
                    slides.Add(slide);
                }
                else
                {
                    dropped = true;
                }
            }

            if (dropped)
            {
                _context.Scope.Diagnostics.Report(DiagnosticDescriptors.CustomShowRepaired, pending.Location, default, _partName);
            }

            pending.Show.SetSlides(slides);
        }
    }

    // The slides by the ID that the file gave them, for the section list (SR-DOM-012): a slide whose ID was repaired (PS0701) is not the slide that its old ID names.
    private Dictionary<uint, Slide> SlidesByFileId()
    {
        var slides = new Dictionary<uint, Slide>(_slidePages.Count);
        for (int i = 0; i < _slidePages.Count; i++)
        {
            ListEntry entry = _slideEntries[i];
            Slide slide = _slidePages[i].Page;
            if (entry.HasId && slide.PageId == entry.FileId)
            {
                slides[entry.FileId] = slide;
            }
        }

        return slides;
    }

    // ---- photo album and kinsoku ------------------------------------------------------------------------------------------------------------------------------------

    // SR-DOM-008.
    private void ReadPhotoAlbum(PptxPartReader reader)
    {
        var values = new PptxValueReader(_context, reader);
        var album = new PhotoAlbumSettings();
        if (values.TryReadBoolean("bw", out bool flag))
        {
            album.BlackAndWhite = flag;
        }

        if (values.TryReadBoolean("showCaptions", out flag))
        {
            album.ShowCaptions = flag;
        }

        if (reader.GetAttribute("layout") is { } layoutText)
        {
            if (PrintAlbumTokens.TryParse(layoutText, out PhotoAlbumLayout layout))
            {
                album.Layout = layout;
            }
            else
            {
                ReportInvalid(reader, "layout");
            }
        }

        if (reader.GetAttribute("frame") is { } frameText)
        {
            if (PrintAlbumTokens.TryParse(frameText, out PhotoAlbumFrameShape frame))
            {
                album.FrameShape = frame;
            }
            else
            {
                ReportInvalid(reader, "frame");
            }
        }

        _presentation.PhotoAlbum = album;
        _holders.Add(album);
        PreservedXmlRecorder recorder = _recorder!;
        using (recorder.Enter(album))
        {
            _ = recorder.RecordUnknownAttributes(static (namespaceUri, localName) => namespaceUri.Length == 0 && localName is "bw" or "showCaptions" or "layout" or "frame");
            _ = s_noRows.ReadChildren(_context, reader, PartKind.Presentation, album, (in PptxUnhandledChild child, PptxPartReader r) =>
            {
                if (string.Equals(child.Namespace, P, StringComparison.Ordinal) && string.Equals(child.LocalName, PptxNames.ExtLst, StringComparison.Ordinal))
                {
                    _extensionLists[album] = _extensions.Read(_context, r, recorder, P, "photoAlbum", album);
                    return;
                }

                recorder.UnhandledChild(in child, r);
            });
        }
    }

    // SR-DOM-009. The character lists are required by the schema; a missing one is reported and read as empty.
    private void ReadKinsoku(PptxPartReader reader)
    {
        var kinsoku = new KinsokuSettings { Language = reader.GetAttribute("lang") };
        string? start = reader.GetAttribute("invalStChars");
        if (start is null)
        {
            ReportInvalid(reader, "invalStChars");
        }
        else
        {
            kinsoku.InvalidLineStartChars = start;
        }

        string? end = reader.GetAttribute("invalEndChars");
        if (end is null)
        {
            ReportInvalid(reader, "invalEndChars");
        }
        else
        {
            kinsoku.InvalidLineEndChars = end;
        }

        _presentation.Kinsoku = kinsoku;
        _holders.Add(kinsoku);
        using (_recorder!.Enter(kinsoku))
        {
            _ = _recorder.RecordUnknownAttributes(static (namespaceUri, localName) => namespaceUri.Length == 0 && localName is "lang" or "invalStChars" or "invalEndChars");
            _ = s_noRows.ReadChildren(_context, reader, PartKind.Presentation, kinsoku, _recorder.UnhandledChild);
        }
    }

    // ---- pages ------------------------------------------------------------------------------------------------------------------------------------------------------

    // Makes the pages of the ID lists, repairs their IDs and attaches them (SR-DOM-002 to SR-DOM-004, INV-DOM-2).
    private PresentationPartReadResult BuildPages()
    {
        var masters = new List<PresentationPagePart<SlideMaster>>(_masterEntries.Count);
        var withFileIds = new List<SlideMaster>(_masterEntries.Count);
        var withoutIds = new List<SlideMaster>();
        foreach (ListEntry entry in _masterEntries)
        {
            var master = new SlideMaster(_presentation) { ListEntryContent = entry.Content };
            if (entry.HasId)
            {
                master.PageId = entry.FileId;
                withFileIds.Add(master);
            }
            else
            {
                withoutIds.Add(master);
            }

            masters.Add(new PresentationPagePart<SlideMaster>(master, entry.Part, entry.RelationshipId));
        }

        ReportIdRepairs(_presentation.PageIds.ReserveFileIds(withFileIds), DiagnosticDescriptors.MasterLayoutIdRepaired, masters, _masterEntries);
        foreach (SlideMaster master in withoutIds)
        {
            _ = _presentation.PageIds.AssignNewId(master);
        }

        var slidePages = new List<Slide>(_slideEntries.Count);
        foreach (ListEntry entry in _slideEntries)
        {
            var slide = new Slide(_presentation) { PageId = entry.FileId, ListEntryContent = entry.Content };
            slidePages.Add(slide);
            _slidePages.Add(new PresentationPagePart<Slide>(slide, entry.Part, entry.RelationshipId));
        }

        ReportIdRepairs(_presentation.PageIds.ReserveFileIds(slidePages), DiagnosticDescriptors.SlideIdRepaired, _slidePages, _slideEntries);

        var masterPages = new List<SlideMaster>(masters.Count);
        foreach (PresentationPagePart<SlideMaster> master in masters)
        {
            masterPages.Add(master.Page);
        }

        _presentation.Masters.AttachRangeAt(_presentation.Masters.Count, masterPages);
        _presentation.Slides.AttachRangeAt(_presentation.Slides.Count, slidePages);

        var extras = new List<PartGraphNode>();
        PresentationPagePart<NotesMaster>? notesMaster = null;
        if (TakeFirst(_notesMasterEntries, extras) is { } notesEntry)
        {
            var page = new NotesMaster(_presentation) { ListEntryContent = notesEntry.Content };
            _ = _presentation.SetNotesMaster(page);
            notesMaster = new PresentationPagePart<NotesMaster>(page, notesEntry.Part, notesEntry.RelationshipId);
        }

        PresentationPagePart<HandoutMaster>? handoutMaster = null;
        if (TakeFirst(_handoutMasterEntries, extras) is { } handoutEntry)
        {
            var page = new HandoutMaster(_presentation) { ListEntryContent = handoutEntry.Content };
            _ = _presentation.SetHandoutMaster(page);
            handoutMaster = new PresentationPagePart<HandoutMaster>(page, handoutEntry.Part, handoutEntry.RelationshipId);
        }

        return new PresentationPartReadResult(masters, notesMaster, handoutMaster, _slidePages, extras, _extensionLists);
    }

    // The first entry of a notes or handout master list; the others are reported (PS0723) and their parts returned for preservation.
    private ListEntry? TakeFirst(List<ListEntry> entries, List<PartGraphNode> extras)
    {
        if (entries.Count == 0)
        {
            return null;
        }

        for (int i = 1; i < entries.Count; i++)
        {
            _context.Scope.Diagnostics.Report(DiagnosticDescriptors.ExtraMasterIgnored, entries[i].Location, default, _partName);
            extras.Add(entries[i].Part);
        }

        return entries[0];
    }

    // PS0701 or PS0702, at the entry of the page; once per part, as the repairs of a part are one fault (FR-DIA-042).
    private void ReportIdRepairs<TPage>(IReadOnlyList<PageIdRepair> repairs, DiagnosticDescriptor descriptor, List<PresentationPagePart<TPage>> pages, List<ListEntry> entries)
        where TPage : SlideBase
    {
        foreach (PageIdRepair repair in repairs)
        {
            DiagnosticLocation? location = null;
            for (int i = 0; i < pages.Count; i++)
            {
                if (ReferenceEquals(pages[i].Page, repair.Page))
                {
                    location = entries[i].Location;
                    break;
                }
            }

            _context.Scope.Diagnostics.Report(descriptor, location, default, _partName);
        }
    }

    // ---- diagnostics ------------------------------------------------------------------------------------------------------------------------------------------------

    // A repair of the catalog of spec 21 section 6.10: through the repair log of the load when there is one, once per part (FR-PPTX-240).
    private void ReportRepair(DiagnosticDescriptor descriptor, DiagnosticLocation location)
    {
        if (_report is not null)
        {
            _ = _report.Repairs.Report(descriptor, _partName);
            return;
        }

        _context.Scope.Diagnostics.Report(descriptor, location, default, _partName);
    }

    private void ReportInvalid(PptxPartReader reader, string attribute)
    {
        _context.Scope.Diagnostics.Report(s_invalidValue, reader.CurrentLocation(attribute), default, attribute);
    }

    // ---- state ------------------------------------------------------------------------------------------------------------------------------------------------------

    // One entry of an ID list: the part it names, the r:id, the id attribute as read (0 when it is missing or not a number), and its content.
    private readonly record struct ListEntry(PartGraphNode Part, string RelationshipId, bool HasId, uint FileId, DiagnosticLocation Location, ListEntryContent? Content);

    // Holds the payloads of the content of an entry.
    private sealed class ListEntryContent : ModelNode
    {
    }

    // A custom show whose slide references wait for the slide list.
    private sealed class PendingShow
    {
        private readonly PresentationPartReader _owner;

        public PendingShow(PresentationPartReader owner, CustomShow show, DiagnosticLocation location)
        {
            _owner = owner;
            Show = show;
            Location = location;
        }

        public CustomShow Show { get; }

        public DiagnosticLocation Location { get; }

        public List<string> RelationshipIds { get; } = [];

        // The children of p:custShow: p:sldLst, p:extLst, and unknown ones, which are preserved on the show.
        public void OnChild(in PptxUnhandledChild child, PptxPartReader reader)
        {
            if (string.Equals(child.Namespace, P, StringComparison.Ordinal))
            {
                if (string.Equals(child.LocalName, "sldLst", StringComparison.Ordinal))
                {
                    ReadSlideList(reader);
                    return;
                }

                if (string.Equals(child.LocalName, PptxNames.ExtLst, StringComparison.Ordinal))
                {
                    _owner._extensionLists[Show] = _owner._extensions.Read(_owner._context, reader, _owner._recorder!, P, "custShow", Show);
                    return;
                }
            }

            _owner._recorder!.UnhandledChild(in child, reader);
        }

        private void ReadSlideList(PptxPartReader reader)
        {
            if (reader.IsEmptyElement)
            {
                return;
            }

            int depth = reader.Depth;
            while (reader.Read())
            {
                if (reader.NodeType == XmlNodeType.EndElement && reader.Depth == depth)
                {
                    return;
                }

                if (reader.NodeType != XmlNodeType.Element || reader.Depth != depth + 1
                    || !string.Equals(reader.NamespaceURI, P, StringComparison.Ordinal) || !string.Equals(reader.LocalName, "sld", StringComparison.Ordinal))
                {
                    continue;
                }

                _owner._checkpoint.Tick();
                string? relationshipId = reader.GetAttribute("id", R);
                if (string.IsNullOrEmpty(relationshipId))
                {
                    _owner.ReportInvalid(reader, "r:id");
                    continue;
                }

                RelationshipIds.Add(relationshipId);
            }
        }
    }
}
