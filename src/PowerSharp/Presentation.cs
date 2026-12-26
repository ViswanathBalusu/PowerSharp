// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Formats.Pptx;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Operations;
using PowerSharp.RichText;
using PowerSharp.Vba;

namespace PowerSharp;

/// <summary>
/// The root of the document model: a presentation and everything it owns (spec 01 section 6.1, spec 07 section 3.4).
/// Every <see cref="ModelNode"/> of the tree reaches its presentation through <see cref="ModelNode.Presentation"/>.
/// </summary>
/// <remarks>
/// <para>
/// The entry points (<c>Create</c>, <c>Load</c>, <c>Save</c>, <c>Inspect</c>) and disposal are in
/// <c>Presentation.EntryPoints.cs</c> (T01.09.02). The presentation is the single root of the pages (FR-DOM-001): it owns
/// the slides, the masters (which own their layouts), the notes master and the handout master, and indexes the slides,
/// layouts and masters by ID for <see cref="FindById"/>, and allocates the IDs of new pages from the ID spaces of INV-DOM-2
/// (T07.01.03). It holds the slide size, the notes size and the first slide number (T07.01.04). The other members of spec 07
/// section 3.4 (changing the slide size with scaling, sections, comments, properties, custom XML, view and show settings)
/// are added by the document-model tasks of E07.
/// </para>
/// <para>
/// The page collections and slots are never <see langword="null"/> and have no public mutators yet: the format readers
/// attach the pages they read through internal members, and the typed <c>Add…</c>, <c>Insert…</c>, <c>Remove…</c>,
/// <c>Move…</c> and <c>Ensure…</c> methods follow with E07 (T07.09.01, T07.09.02, T07.10.02, T07.10.03, T07.11.03).
/// </para>
/// </remarks>
public sealed partial class Presentation
{
    /// <summary>The first slide number of a presentation that declares none (<c>p:presentation@firstSlideNum</c>).</summary>
    private const int DefaultFirstSlideNumber = 1;

    /// <summary>The largest first slide number the setter accepts (FR-DOM-085).</summary>
    internal const int MaxFirstSlideNumber = 9999;

    /// <summary>The notes size of a new presentation: 6,858,000 × 9,144,000 EMU, portrait (FR-DOM-320).</summary>
    private static readonly Size2D s_defaultNotesSize = new(new Length(6_858_000), new Length(9_144_000));

    private readonly PresentationVersion _versionStamp = new();
    private readonly PageIdSpace _pageIds;
    private readonly PageIndex _pageIndex;
    private readonly SlideCollection _slides;
    private readonly MasterCollection _masters;
    private readonly PresentationLayouts _layouts;
    private readonly PresentationSettings _settings;
    private NotesMaster? _notesMaster;
    private HandoutMaster? _handoutMaster;
    private VbaProject? _vbaProject;
    private VbaProjectReader? _vbaProjectReader;
    private Action _releaseDetachedVbaProjects = static () => { };
    private SlideSize _slideSize = SlideSize.Default;
    private Size2D _notesSize = s_defaultNotesSize;
    private int _firstSlideNumber = DefaultFirstSlideNumber;

    /// <summary>Initializes an empty presentation. The public entry points are <c>Create</c> and <c>Load</c>.</summary>
    internal Presentation()
    {
        _pageIds = new PageIdSpace(this);
        _pageIndex = new PageIndex(_pageIds);
        _slides = new SlideCollection(this);
        _masters = new MasterCollection(this);
        _layouts = new PresentationLayouts(_masters);
        _settings = new PresentationSettings();
        _settings.AttachTo(this);
        DefaultTextStyle = new ListStyle();
        DefaultTextStyle.AttachTo(this);
        TextStyles = ModelTextStyleSource.Instance;
    }

    // For Create, before the presentation is given out. The filled style is attached as a whole, because filling the attached one would record changes.
    private void UseBuiltInDefaultTextStyle()
    {
        DefaultTextStyle = DefaultTextStyles.CreateDefaultTextStyle();
        DefaultTextStyle.AttachTo(this);
    }

    /// <summary>
    /// Gets the format the presentation was loaded from, including the PPTX content-type variant and flat XML
    /// (FR-DOM-002), or <see langword="null"/> for a presentation made by <c>Create</c>. Saving in another format does not
    /// change it.
    /// </summary>
    public DocumentFormat? SourceFormat { get; internal set; }

    /// <summary>
    /// Gets the conformance class the presentation was read in (FR-PPTX-181): <see cref="OoxmlConformance.Strict"/> or
    /// <see cref="OoxmlConformance.Transitional"/>, decided by the namespace and the <c>conformance</c> attribute of the root of the main part, or
    /// <see langword="null"/> for a presentation made by <c>Create</c> and for one loaded from a format that has no class (PPT, ODP). It is the class
    /// that a save writes when <c>PptxSaveOptions.Conformance</c> is <see cref="OoxmlConformance.AsLoaded"/>; a file of the ECMA-376 1st edition
    /// cannot be told from Transitional and reads as Transitional.
    /// </summary>
    public OoxmlConformance? SourceConformance { get; internal set; }

    /// <summary>Gets the slides in show order. Never <see langword="null"/>; empty in a presentation without slides.</summary>
    public SlideCollection Slides => _slides;

    /// <summary>Gets the slide masters in file order. Never <see langword="null"/>.</summary>
    public MasterCollection Masters => _masters;

    /// <summary>
    /// Gets every layout of the presentation: the layouts of the first master in their order, then those of the next
    /// master, and so on. A live view of <see cref="Masters"/>; never <see langword="null"/>.
    /// </summary>
    public PresentationLayouts Layouts => _layouts;

    /// <summary>
    /// Gets the notes master, or <see langword="null"/> when the presentation has none (INV-DOM-4). The notes pages of the
    /// slides are based on it.
    /// </summary>
    public NotesMaster? NotesMaster => _notesMaster;

    /// <summary>Gets the handout master, or <see langword="null"/> when the presentation has none (INV-DOM-4).</summary>
    public HandoutMaster? HandoutMaster => _handoutMaster;

    /// <summary>
    /// Gets the presentation-wide settings declared as attributes of <c>p:presentation</c> (FR-DOM-003). Never
    /// <see langword="null"/>; the presentation owns them for its whole life.
    /// </summary>
    public PresentationSettings Settings => _settings;

    /// <summary>
    /// Gets the default text style of the presentation (<c>p:defaultTextStyle</c>, spec 11 FR-TXT-112): the text formatting that applies where nothing nearer to the text declares it. Never
    /// <see langword="null"/>; the presentation owns it for its whole life, and it declares nothing when the file does not hold it. A new presentation has the built-in style of
    /// PowerSharp (spec 11 section 6.1.8).
    /// </summary>
    public ListStyle DefaultTextStyle { get; private set; }

    /// <summary>
    /// Gets the size of the slides (<c>p:sldSz</c>, FR-DOM-080): 12,192,000 × 6,858,000 EMU
    /// (<see cref="SlideSizePreset.Widescreen"/>) unless the presentation was loaded with another size. Notes pages and
    /// handouts use <see cref="NotesSize"/> instead.
    /// </summary>
    /// <remarks>
    /// The format readers assign the size they read through the internal setter, which keeps it as read. A caller changes the size with
    /// <see cref="SetSlideSize"/>.
    /// </remarks>
    public SlideSize SlideSize
    {
        get => _slideSize;
        internal set
        {
            if (_slideSize == value)
            {
                return;
            }

            using var mutation = MutationScope.Begin(_versionStamp);
            JournalField(ref _slideSize);
            _slideSize = value;
            _versionStamp.Record(ChangeKind.Property, this, null);
        }
    }

    /// <summary>
    /// Gets or sets the size of the notes pages and handouts (<c>p:notesSz</c>, FR-DOM-084): 6,858,000 × 9,144,000 EMU
    /// unless the presentation was loaded with another size. A size read from a file is kept as read. Changing it does not
    /// scale the content of the notes pages.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The width or height of the new value is not positive or exceeds 51,206,400 EMU (56 inches). Nothing changes.
    /// </exception>
    public Size2D NotesSize
    {
        get => _notesSize;
        set
        {
            if (!IsNotesExtent(value.Width) || !IsNotesExtent(value.Height))
            {
                throw new ArgumentOutOfRangeException(
                    nameof(value),
                    value,
                    "The notes size must be positive and at most 51206400 EMU (56 inches) per side (FR-DOM-084).");
            }

            SetNotesSizeCore(value);
        }
    }

    /// <summary>
    /// Gets or sets the number of the first slide (<c>p:presentation@firstSlideNum</c>, FR-DOM-085): 1 unless the presentation
    /// was loaded with another value, which is kept as read. <see cref="Slide.Number"/> is this value plus the slide's index.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The new value is less than 0 or greater than 9999. Nothing changes.</exception>
    public int FirstSlideNumber
    {
        get => _firstSlideNumber;
        set
        {
            if (value is < 0 or > MaxFirstSlideNumber)
            {
                throw new ArgumentOutOfRangeException(nameof(value), value, "The first slide number must be between 0 and 9999 (FR-DOM-085).");
            }

            SetFirstSlideNumberCore(value);
        }
    }

    /// <summary>Gets the index of the slides, layouts and masters by file ID that the page collections maintain.</summary>
    internal PageIndex PageIndex => _pageIndex;

    /// <summary>
    /// Gets the ID spaces of the slides and of the masters and layouts (INV-DOM-2, T07.01.03): the typed <c>Add…</c>,
    /// <c>Insert…</c> and clone methods allocate the IDs of new pages from it, and the format readers reserve the IDs they read.
    /// </summary>
    internal PageIdSpace PageIds => _pageIds;

    /// <summary>
    /// Gets the version of the presentation: a counter that increases on every mutation of the model, by one unless an
    /// agent dry run or rejected batch came before, never decreases between two calls and is not reset by undo. A batch of
    /// agent operations that is rolled back exactly (a dry run, or a rejected batch) leaves it as it was, and the versions it
    /// used inside are not handed out again. Two reads that return the same value saw the same model (spec 01 section 6.3,
    /// FR-ARC-031, spec 38 FR-AIX-032); agents pass it back as <c>ifMatchVersion</c> to reject edits made against a stale read.
    /// </summary>
    public long Version => _versionStamp.Current;

    /// <summary>
    /// Gets or sets the embedded VBA project, or <see langword="null"/> when the presentation has none (spec 33
    /// FR-VBA-003). Assigning <see langword="null"/> removes the project from the model and is the explicit way to drop
    /// macros while staying in a macro-enabled format (FR-VBA-103). Use <see cref="EnsureVbaProject"/> to create a
    /// project on a presentation that has none.
    /// </summary>
    /// <remarks>
    /// A loaded project is opened lazily (FR-VBA-004, NFR-VBA-003): the first read of this property opens its compound file
    /// and maps its entries (<see cref="VbaProjectReader"/>), which can fail with <c>CorruptDocumentException</c> when the
    /// bytes are damaged; loading the presentation does not touch the bytes. The VBA
    /// project does not yet derive from the model node base type, so assigning it does not change <see cref="Version"/>.
    /// </remarks>
    public VbaProject? VbaProject
    {
        get => _vbaProjectReader is { } reader ? reader.GetProject() : _vbaProject;
        set
        {
            if (_vbaProjectReader?.Holds(value) == true)
            {
                // The project still reads from the file that the reader holds open.
                return;
            }

            _vbaProject = value;
            DropVbaProjectReader();
        }
    }

    /// <summary>
    /// Attaches the reader that holds the bytes of the loaded VBA project; the project is opened when
    /// <see cref="VbaProject"/> is first read. The format readers call it instead of assigning the property.
    /// </summary>
    /// <param name="reader">The reader. The presentation owns it and disposes it with the presentation.</param>
    internal void AttachVbaProjectReader(VbaProjectReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);
        _vbaProject = null;
        DropVbaProjectReader();
        _vbaProjectReader = reader;
    }

    /// <summary>
    /// Gets a value that tells whether the loaded VBA project has not been opened, so that it is as it was in the file. A save then copies its part, or drops it, without parsing it.
    /// </summary>
    internal bool IsVbaProjectUntouched => _vbaProjectReader is { ParseCount: 0 };

    /// <summary>Gets a value that tells whether the VBA project is the one the presentation was loaded with, edited or not, and no other one was assigned.</summary>
    internal bool IsVbaProjectLoaded => _vbaProjectReader is not null;

    /// <summary>Makes a reader of the loaded VBA project that leaves the project of the presentation unopened (<see cref="IsVbaProjectUntouched"/>).</summary>
    /// <param name="scope">The operation of the look, which must outlive the reader.</param>
    /// <returns>The reader, which the caller disposes, or <see langword="null"/> when no project was loaded.</returns>
    internal VbaProjectReader? OpenVbaProjectAside(OperationScope scope)
    {
        return _vbaProjectReader?.OpenAnother(scope);
    }

    /// <summary>
    /// Takes the VBA project out of the presentation without reading it, so that a damaged one goes too (T40.14.04). Unlike <see cref="RemoveVbaProject"/> the change is
    /// in the journal of an open transaction: the reader of the file stays open until the presentation is disposed, because a rollback brings it back.
    /// </summary>
    internal void DetachVbaProject()
    {
        ReplaceVbaProject(null);
    }

    /// <summary>Puts another VBA project in the place of the one that the presentation has, in the journal of an open transaction like <see cref="DetachVbaProject"/>.</summary>
    /// <param name="project">The project, or <see langword="null"/> for none. The one that it replaces must not be changed afterwards.</param>
    internal void ReplaceVbaProject(VbaProject? project)
    {
        using var mutation = MutationScope.Begin(_versionStamp);
        if (_versionStamp.Journal is { } journal)
        {
            journal.OnFieldChanging(this, ref _vbaProject);
            journal.OnFieldChanging(this, ref _vbaProjectReader);
            _versionStamp.MarkJournaled();
            if (_vbaProjectReader is { } reader)
            {
                _releaseDetachedVbaProjects += reader.Dispose;
            }
        }
        else
        {
            _vbaProjectReader?.Dispose();
        }

        _vbaProject = project;
        _vbaProjectReader = null;
        _versionStamp.Record(ChangeKind.Property, this, null);
    }

    private void DropVbaProjectReader()
    {
        _vbaProjectReader?.Dispose();
        _vbaProjectReader = null;
    }

    /// <summary>
    /// Returns the VBA project of the presentation, creating an empty one with the default name <c>VBAProject</c> and the
    /// host code page 1252 when there is none (FR-VBA-003, FR-VBA-087).
    /// </summary>
    /// <returns>The existing project, or the newly created project, which is now <see cref="VbaProject"/>.</returns>
    public VbaProject EnsureVbaProject()
    {
        return VbaProject ??= new VbaProject();
    }

    /// <summary>Removes the VBA project from the model; the same as assigning <see langword="null"/> to <see cref="VbaProject"/> (FR-VBA-103).</summary>
    /// <returns><see langword="true"/> when a project was removed; <see langword="false"/> when there was none.</returns>
    public bool RemoveVbaProject()
    {
        if (VbaProject is null)
        {
            return false;
        }

        VbaProject = null;
        return true;
    }

    /// <summary>Gets the version stamp and change feed that every mutation of the model reports to.</summary>
    internal PresentationVersion VersionStamp => _versionStamp;

    /// <summary>
    /// Returns the slide, layout or master with the file ID <paramref name="id"/> (FR-DOM-004). The lookup uses an index
    /// that the page collections maintain on every insert and removal, so it takes constant time. Notes slides, the notes
    /// master and the handout master have no file ID and are never returned.
    /// </summary>
    /// <param name="id">A slide ID (<c>p:sldId@id</c>), layout ID (<c>p:sldLayoutId@id</c>) or master ID (<c>p:sldMasterId@id</c>).</param>
    /// <returns>The page, or <see langword="null"/> when no slide, layout or master of the presentation has the ID.</returns>
    public SlideBase? FindById(uint id)
    {
        return _pageIndex.Find(id);
    }

    /// <summary>
    /// Assigns the notes size read from a file, keeping it as read even outside the range the <see cref="NotesSize"/> setter
    /// accepts (FR-DOM-084); the format readers call it.
    /// </summary>
    /// <param name="value">The size from the file (<c>p:notesSz@cx@cy</c>).</param>
    internal void LoadNotesSize(Size2D value)
    {
        SetNotesSizeCore(value);
    }

    /// <summary>
    /// Assigns the first slide number read from a file, keeping it as read even outside the range 0 to 9999 that the
    /// <see cref="FirstSlideNumber"/> setter accepts (FR-DOM-085); the format readers call it.
    /// </summary>
    /// <param name="value">The value from the file (<c>p:presentation@firstSlideNum</c>).</param>
    internal void LoadFirstSlideNumber(int value)
    {
        SetFirstSlideNumberCore(value);
    }

    /// <summary>
    /// Puts <paramref name="value"/> into the notes master slot, detaching the notes master it held; the format readers and
    /// the notes master lifecycle (T07.11.03) call it. Assigning the notes master the slot holds changes nothing.
    /// </summary>
    /// <param name="value">The detached notes master, created for this presentation, or <see langword="null"/> to empty the slot.</param>
    /// <returns><see langword="true"/> when the slot changed; the version then increased by one.</returns>
    /// <exception cref="InvalidOperationException">
    /// <paramref name="value"/> belongs to another presentation or is attached elsewhere. Nothing changes.
    /// </exception>
    internal bool SetNotesMaster(NotesMaster? value)
    {
        return SetPage(ref _notesMaster, value);
    }

    /// <summary>
    /// Puts <paramref name="value"/> into the handout master slot, detaching the handout master it held; the format readers
    /// and the handout master lifecycle (T07.11.03) call it. Assigning the handout master the slot holds changes nothing.
    /// </summary>
    /// <param name="value">The detached handout master, created for this presentation, or <see langword="null"/> to empty the slot.</param>
    /// <returns><see langword="true"/> when the slot changed; the version then increased by one.</returns>
    /// <exception cref="InvalidOperationException">
    /// <paramref name="value"/> belongs to another presentation or is attached elsewhere. Nothing changes.
    /// </exception>
    internal bool SetHandoutMaster(HandoutMaster? value)
    {
        return SetPage(ref _handoutMaster, value);
    }

    private static bool IsNotesExtent(Length extent)
    {
        return extent.Emu is > 0 and <= SlideSize.MaxExtentEmu;
    }

    private void SetNotesSizeCore(Size2D value)
    {
        if (_notesSize == value)
        {
            return;
        }

        JournalField(ref _notesSize);
        _notesSize = value;
        _versionStamp.Record(ChangeKind.Property, this, null);
    }

    private void SetFirstSlideNumberCore(int value)
    {
        if (_firstSlideNumber == value)
        {
            return;
        }

        JournalField(ref _firstSlideNumber);
        _firstSlideNumber = value;
        _versionStamp.Record(ChangeKind.Property, this, null);
    }

    // Tells an open transaction that a field of the presentation is about to change, so that it can be undone.
    private void JournalField<T>(ref T field)
    {
        if (_versionStamp.Journal is { } journal)
        {
            journal.OnFieldChanging(this, ref field);
            _versionStamp.MarkJournaled();
        }
    }

    // A single-page slot owned by the presentation itself; the counterpart of ModelNode.SetChild for top-level pages. The new
    // page is checked and attached before the old one is detached, so a refused page leaves the slot as it was.
    private bool SetPage<TPage>(ref TPage? slot, TPage? value)
        where TPage : SlideBase
    {
        if (ReferenceEquals(slot, value))
        {
            return false;
        }

        using var mutation = MutationScope.Begin(_versionStamp);
        if (value is not null)
        {
            value.ThrowIfCannotAttachTo(this);
            value.ThrowIfFromAnotherPresentation(this);
            value.AttachTo(this);
        }

        TPage? old = slot;
        PresentationVersion? journaled = _versionStamp.Journal is null ? null : _versionStamp;
        if (journaled is not null)
        {
            journaled.Journal!.OnPageSlotChanging(this, ref slot);
            journaled.MarkJournaled();
        }

        old?.Detach(journaled);
        slot = value;
        if (old is null)
        {
            _versionStamp.Record(ChangeKind.Insert, this, value);
        }
        else if (value is null)
        {
            _versionStamp.Record(ChangeKind.Remove, this, old);
        }
        else
        {
            _versionStamp.Record(ChangeKind.Replace, this, value, previous: old);
        }

        return true;
    }
}
