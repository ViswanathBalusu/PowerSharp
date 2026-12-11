// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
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
/// layouts and masters by ID for <see cref="FindById"/>. The other members of spec 07 section 3.4 (slide size, sections,
/// comments, properties, custom XML, view and show settings) are added by the document-model tasks of E07.
/// </para>
/// <para>
/// The page collections and slots are never <see langword="null"/> and have no public mutators yet: the format readers
/// attach the pages they read through internal members, and the typed <c>Add…</c>, <c>Insert…</c>, <c>Remove…</c>,
/// <c>Move…</c> and <c>Ensure…</c> methods follow with E07 (T07.09.01, T07.09.02, T07.10.02, T07.10.03, T07.11.03).
/// </para>
/// </remarks>
public sealed partial class Presentation
{
    private readonly PresentationVersion _versionStamp = new();
    private readonly PageIndex _pageIndex = new();
    private readonly SlideCollection _slides;
    private readonly MasterCollection _masters;
    private readonly PresentationLayouts _layouts;
    private readonly PresentationSettings _settings;
    private NotesMaster? _notesMaster;
    private HandoutMaster? _handoutMaster;
    private VbaProject? _vbaProject;

    /// <summary>Initializes an empty presentation. The public entry points are <c>Create</c> and <c>Load</c>.</summary>
    internal Presentation()
    {
        _slides = new SlideCollection(this);
        _masters = new MasterCollection(this);
        _layouts = new PresentationLayouts(_masters);
        _settings = new PresentationSettings();
        _settings.AttachTo(this);
    }

    /// <summary>
    /// Gets the format the presentation was loaded from, including the PPTX content-type variant and flat XML
    /// (FR-DOM-002), or <see langword="null"/> for a presentation made by <c>Create</c>. Saving in another format does not
    /// change it.
    /// </summary>
    public DocumentFormat? SourceFormat { get; internal set; }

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

    /// <summary>Gets the index of the slides, layouts and masters by file ID that the page collections maintain.</summary>
    internal PageIndex PageIndex => _pageIndex;

    /// <summary>
    /// Gets the version of the presentation: a counter that increases by one on every mutation of the model, never
    /// decreases and is not reset by undo. Two reads that return the same value saw the same model (spec 01 section 6.3,
    /// FR-ARC-031); agents pass it back as <c>ifMatchVersion</c> to reject edits made against a stale read.
    /// </summary>
    public long Version => _versionStamp.Current;

    /// <summary>
    /// Gets or sets the embedded VBA project, or <see langword="null"/> when the presentation has none (spec 33
    /// FR-VBA-003). Assigning <see langword="null"/> removes the project from the model and is the explicit way to drop
    /// macros while staying in a macro-enabled format (FR-VBA-103). Use <see cref="EnsureVbaProject"/> to create a
    /// project on a presentation that has none.
    /// </summary>
    /// <remarks>
    /// The lazy parse of a loaded project (FR-VBA-004, NFR-VBA-003) follows with the VBA reader of E33 S33.01. The VBA
    /// project does not yet derive from the model node base type, so assigning it does not change <see cref="Version"/>.
    /// </remarks>
    public VbaProject? VbaProject
    {
        get => _vbaProject;
        set => _vbaProject = value;
    }

    /// <summary>
    /// Returns the VBA project of the presentation, creating an empty one with the default name <c>VBAProject</c> and the
    /// host code page 1252 when there is none (FR-VBA-003, FR-VBA-087).
    /// </summary>
    /// <returns>The existing project, or the newly created project, which is now <see cref="VbaProject"/>.</returns>
    public VbaProject EnsureVbaProject()
    {
        return _vbaProject ??= new VbaProject();
    }

    /// <summary>Removes the VBA project from the model; the same as assigning <see langword="null"/> to <see cref="VbaProject"/> (FR-VBA-103).</summary>
    /// <returns><see langword="true"/> when a project was removed; <see langword="false"/> when there was none.</returns>
    public bool RemoveVbaProject()
    {
        if (_vbaProject is null)
        {
            return false;
        }

        _vbaProject = null;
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
        old?.Detach();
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
