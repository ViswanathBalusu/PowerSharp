// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Shapes;

namespace PowerSharp;

/// <summary>
/// The common base of the six page kinds of a presentation: <see cref="Slide"/>, <see cref="SlideLayout"/>,
/// <see cref="SlideMaster"/>, <see cref="NotesSlide"/>, <see cref="NotesMaster"/> and <see cref="HandoutMaster"/>
/// (spec 07 sections 3.1 and 3.4, FR-DOM-005, IR-DOM-001). It holds the common slide data of a page (<c>p:cSld</c>)
/// and its identity.
/// </summary>
/// <remarks>
/// <para>
/// Pages are model nodes. Only the presentation's collections, its format readers and its importer create pages, and a
/// page belongs to the presentation it was created for for its whole life (INV-DOM-1): it can be removed and inserted
/// again in that presentation, but never attached to another one. Copying a page into another presentation goes through
/// that presentation's importer (spec 07 section 6.7).
/// </para>
/// <para>
/// Every setter that changes a value records one mutation, so <see cref="PowerSharp.Presentation.Version"/> increases by
/// exactly one; assigning the current value changes nothing.
/// </para>
/// <para>
/// The other members of a page listed in spec 07 section 3.4 are added by the epics that own their content: the background (chapter 10, T10.01.08),
/// the controls (chapter 15, T15.09.01), <c>GetTitle</c> (FR-DOM-007, after the
/// shape tree exists) and <c>GetEffectiveTheme</c> (chapter 08, T08.02.03).
/// </para>
/// </remarks>
[ModelHierarchy]
public abstract partial class SlideBase : ModelNode
{
    private string? _name;
    private uint? _creationId;
    private uint _pageId;

    // Created on first use; published with a compare-and-swap so that concurrent readers of an unmodified page see one instance.
    private CustomData? _customData;

    /// <summary>Initializes a detached page that belongs to <paramref name="presentation"/>.</summary>
    /// <param name="presentation">The presentation the page is created for; the page can only ever be attached to it.</param>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> is <see langword="null"/>.</exception>
    private protected SlideBase(Presentation presentation)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        HomePresentation = presentation;
        Shapes = Adopt(new ShapeTree());
    }

    /// <summary>Gets the kind of the page, which is also its sealed type.</summary>
    public abstract PageKind Kind { get; }

    /// <summary>
    /// Gets the shape tree of the page (<c>p:cSld/p:spTree</c>, spec 09): every page owns exactly one, created with the page
    /// and never replaced (FR-SHP-001).
    /// </summary>
    public ShapeTree Shapes { get; }

    /// <summary>
    /// Gets the customer data of the page: the custom XML parts it refers to and its tags (<c>p:custDataLst</c> of <c>p:cSld</c>,
    /// FR-DOM-203). Never <see langword="null"/>; the page owns them for its whole life and creates them when they are first read.
    /// </summary>
    public CustomData CustomData => Volatile.Read(ref _customData) ?? CreateCustomData();

    /// <summary>Gets the customer data of the page if they were created, without creating them: a save of an untouched page creates none.</summary>
    internal CustomData? ExistingCustomData => Volatile.Read(ref _customData);

    /// <summary>
    /// Gets or sets what the entry of the page in the list of the presentation holds beside its identifiers, such as the <c>p:extLst</c> of <c>p:sldId</c> in which PowerPoint Designer keeps its tags;
    /// <see langword="null"/> when it holds nothing. It is set by the load and goes with the page, but not into a copy of it.
    /// </summary>
    internal ModelNode? ListEntryContent { get; set; }

    /// <summary>
    /// Gets the query over the hyperlinks of the page: the click and hover actions of its shapes and the hyperlinks of their text
    /// (FR-DOM-224). It reads the model whenever it is enumerated.
    /// </summary>
    public HyperlinkQuery Hyperlinks => new(this);

    /// <summary>
    /// Gets or sets the name of the page (<c>p:cSld@name</c>), or <see langword="null"/> when the file declares none.
    /// Names need not be unique (FR-DOM-032). An empty string is a declared, empty name and is kept as such.
    /// </summary>
    public string? Name
    {
        get => _name;
        set
        {
            if (string.Equals(_name, value, StringComparison.Ordinal))
            {
                return;
            }

            ModelProperty.WillSet(this, ref _name);
            _name = value;
            OnChanged(ChangeKind.Property);
        }
    }

    /// <summary>
    /// Gets the creation ID of the page (<c>p14:creationId</c>), or <see langword="null"/> when the page has none. A
    /// loaded value round-trips unchanged; new pages and clones receive a fresh value from the presentation's
    /// deterministic identifier service (FR-DOM-006, spec 07 section 6.10).
    /// </summary>
    public uint? CreationId
    {
        get => _creationId;
        internal set
        {
            if (_creationId == value)
            {
                return;
            }

            ModelProperty.WillSet(this, ref _creationId);
            _creationId = value;
            OnChanged(ChangeKind.Property);
        }
    }

    /// <summary>
    /// Gets the presentation this page was created for. Unlike <see cref="ModelNode.Presentation"/>, which is
    /// <see langword="null"/> while the page is detached, it never changes.
    /// </summary>
    internal Presentation HomePresentation { get; }

    /// <summary>
    /// Gets or sets the file ID of a slide (<c>p:sldId@id</c>), a layout (<c>p:sldLayoutId@id</c>) or a master
    /// (<c>p:sldMasterId@id</c>), or 0 while none is assigned; the public <c>Id</c> of those kinds reads it. The presentation's
    /// ID index (<see cref="PageIndex"/>) is keyed by it, so it can only be assigned while the page is detached: readers and
    /// the presentation's ID space (<see cref="PageIdSpace"/>) assign it before they attach the page. A removed page keeps its ID.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// The page is attached, or it is a notes slide, notes master or handout master, which have no file ID.
    /// </exception>
    internal uint PageId
    {
        get => _pageId;
        set
        {
            if (Kind is not (PageKind.Slide or PageKind.Layout or PageKind.Master))
            {
                throw new InvalidOperationException(DiagnosticName + " has no file ID; only slides, layouts and masters have one.");
            }

            if (IsAttached)
            {
                throw new InvalidOperationException(
                    "Cannot change the ID of " + DiagnosticName + " while it is attached: the presentation indexes pages by ID. "
                    + "Assign the ID before the page is attached.");
            }

            // Not versioned: the page is detached. A removed page that the transaction or history tracks goes back under the ID it had.
            ModelJournal.UnversionedFieldChanging(this, ref _pageId);
            _pageId = value;
        }
    }

    /// <summary>Sets <see cref="PageId"/> to an ID that was just allocated, so that a rollback that gives the ID back also takes it from the page.</summary>
    /// <param name="id">The ID.</param>
    /// <param name="journal">The journal that the allocation was reported to, or <see langword="null"/>.</param>
    internal void AssignPageId(uint id, IAllocatorJournal? journal)
    {
        journal?.IdAssigning(this, ref _pageId);
        PageId = id;
    }

    /// <inheritdoc/>
    internal override string DiagnosticName => _name is null ? GetType().Name : GetType().Name + " '" + _name + "'";

    /// <inheritdoc/>
    /// <remarks>
    /// The drawing guides of a page are in its extension list, not among the known children whose positions the anchors count,
    /// so they take no part in the anchors of the page's preserved content.
    /// </remarks>
    internal override int PreservedChildBase(object collection)
    {
        return collection is DrawingGuideCollection ? -1 : base.PreservedChildBase(collection);
    }

    /// <summary>
    /// Checks that this page may be attached in <paramref name="target"/>: a page belongs only to the presentation it
    /// was created for (decision D-150). The page collections, the single-page slots and the readers call this before
    /// they attach a page; the ownership checks of <see cref="ModelNode"/> (one owner at a time) still apply after it.
    /// </summary>
    /// <param name="target">The presentation the page is about to join.</param>
    /// <exception cref="ArgumentNullException"><paramref name="target"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The page belongs to another presentation; the message names the importer.</exception>
    internal void ThrowIfFromAnotherPresentation(Presentation target)
    {
        ArgumentNullException.ThrowIfNull(target);
        if (!ReferenceEquals(HomePresentation, target))
        {
            throw new InvalidOperationException(
                "Cannot attach " + DiagnosticName + " to this presentation: it belongs to another presentation. "
                + "Copy it with the target presentation's Importer instead.");
        }
    }

    // Creating a child the page holds for its whole life is not a mutation, so it records nothing; the customer data refer to the
    // custom XML parts of the home presentation, which a page that is not attached has too.
    private CustomData CreateCustomData()
    {
        CustomData created = Adopt(new CustomData(HomePresentation));
        return Interlocked.CompareExchange(ref _customData, created, null) ?? created;
    }
}
