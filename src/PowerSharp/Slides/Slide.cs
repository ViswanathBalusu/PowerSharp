// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Threading;

namespace PowerSharp;

/// <summary>A slide of the presentation (<c>p:sld</c>, spec 07 section 4.2).</summary>
/// <remarks>
/// New slides take their IDs from the presentation's slide ID space (FR-DOM-021, T07.01.03). The slide-specific members of
/// spec 07 section 3.4 are added by later tasks: the layout binding with <c>ApplyLayout</c> and <c>Reset</c> (T07.09.04), notes (T07.11.01), section membership and
/// header and footer (E07), the theme override (chapter 08) and the transition and timing (chapter 20).
/// </remarks>
public sealed partial class Slide : SlideBase
{
    private bool _hidden;
    private bool _showMasterShapes = true;
    private bool _showMasterPlaceholderAnimations = true;

    // Created on first use so that a slide without comments pays nothing. Published with a compare-and-swap so that concurrent
    // readers of an unmodified presentation (FR-ARC-070) see one collection.
    private SlideCommentCollection? _comments;

    /// <summary>Initializes a detached slide that belongs to <paramref name="presentation"/>.</summary>
    /// <param name="presentation">The presentation the slide is created for.</param>
    /// <exception cref="System.ArgumentNullException"><paramref name="presentation"/> is <see langword="null"/>.</exception>
    internal Slide(Presentation presentation)
        : base(presentation)
    {
    }

    /// <summary>Gets <see cref="PageKind.Slide"/>.</summary>
    public override PageKind Kind => PageKind.Slide;

    /// <summary>
    /// Gets the ID of the slide (<c>p:sldId@id</c>): 256 to 2,147,483,647, unique in the presentation and never reused
    /// (INV-DOM-2, FR-DOM-020). <see cref="Presentation.FindById"/> and <see cref="SlideCollection.FindById"/> find the slide
    /// by it. A removed slide keeps its ID.
    /// </summary>
    public uint Id => PageId;

    /// <summary>
    /// Gets the zero-based position of the slide in the presentation's slides, or -1 while the slide is not one of them.
    /// Moving or removing other slides changes it; it is derived, so reading it never records a change (FR-DOM-020).
    /// </summary>
    public int Index
    {
        get
        {
            ISlidePositions? positions = Positions;
            return positions is null ? -1 : positions.IndexOf(this);
        }
    }

    /// <summary>
    /// Gets the number of the slide: <c>FirstSlideNumber</c> plus <see cref="Index"/> for every slide, hidden ones included
    /// (FR-DOM-027), or -1 while the slide is not one of the presentation's slides. It is the value a slide-number field shows.
    /// </summary>
    public int Number
    {
        get
        {
            ISlidePositions? positions = Positions;
            if (positions is null)
            {
                return -1;
            }

            int index = positions.IndexOf(this);
            return index < 0 ? -1 : positions.FirstSlideNumber + index;
        }
    }

    /// <summary>
    /// Gets or sets a value indicating whether the slide is skipped in a slide show: the inverse of <c>p:sld@show</c>, which
    /// defaults to shown. A hidden slide keeps its number and its position (FR-DOM-026).
    /// </summary>
    public bool Hidden
    {
        get => _hidden;
        set
        {
            if (_hidden == value)
            {
                return;
            }

            ModelProperty.WillSet(this, ref _hidden);
            _hidden = value;
            OnChanged(ChangeKind.Property);
        }
    }

    /// <summary>
    /// Gets or sets a value indicating whether the shapes of the layout and the master are drawn on the slide
    /// (<c>p:sld@showMasterSp</c>, default <see langword="true"/>, FR-DOM-031). Placeholders of the layout and master are never
    /// drawn on a slide either way.
    /// </summary>
    public bool ShowMasterShapes
    {
        get => _showMasterShapes;
        set
        {
            if (_showMasterShapes == value)
            {
                return;
            }

            ModelProperty.WillSet(this, ref _showMasterShapes);
            _showMasterShapes = value;
            OnChanged(ChangeKind.Property);
        }
    }

    /// <summary>
    /// Gets or sets a value indicating whether the animations of the layout's and master's placeholders run on the slide
    /// (<c>p:sld@showMasterPhAnim</c>, default <see langword="true"/>, FR-DOM-031).
    /// </summary>
    public bool ShowMasterPlaceholderAnimations
    {
        get => _showMasterPlaceholderAnimations;
        set
        {
            if (_showMasterPlaceholderAnimations == value)
            {
                return;
            }

            ModelProperty.WillSet(this, ref _showMasterPlaceholderAnimations);
            _showMasterPlaceholderAnimations = value;
            OnChanged(ChangeKind.Property);
        }
    }

    /// <summary>
    /// Gets the top-level comments of the slide in file order (FR-DOM-164, FR-DOM-173). Never <see langword="null"/>; the slide owns
    /// the collection for its whole life, and it is empty for a slide without comments.
    /// </summary>
    public SlideCommentCollection Comments
    {
        get
        {
            SlideCommentCollection? existing = Volatile.Read(ref _comments);
            if (existing is not null)
            {
                return existing;
            }

            var created = new SlideCommentCollection(this);
            return Interlocked.CompareExchange(ref _comments, created, null) ?? created;
        }
    }

    /// <summary>
    /// Removes the slide from the presentation with everything that refers to it; see <see cref="SlideCollection.Remove"/>.
    /// </summary>
    /// <exception cref="System.InvalidOperationException">The slide is not one of the slides of the presentation.</exception>
    public void Remove()
    {
        int index = Index;
        if (index < 0)
        {
            throw new System.InvalidOperationException("Cannot remove " + DiagnosticName + ": it is not one of the slides of the presentation.");
        }

        HomePresentation.Slides.RemoveAt(index);
    }

    /// <summary>Gets the comment collection if it was created, without creating it.</summary>
    internal SlideCommentCollection? CommentsOrNull => Volatile.Read(ref _comments);

    /// <summary>Gets or sets the slide order this slide reads its position from; set by the slide collection and by tests.</summary>
    internal ISlidePositions? Positions { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether a hyperlink or a zoom to this slide was ever made. It is set when one is made and never cleared, so that the removal of a slide
    /// that nothing leads to need not look through the presentation (NFR-DOM-004).
    /// </summary>
    internal bool MayBeTarget { get; set; }

    /// <inheritdoc/>
    internal override int PreservedChildBase(object collection)
    {
        // The comments are stored in parts of their own, not among the children of p:sld, so they take no part in the anchors.
        return collection is SlideCommentCollection or Objects.ActiveXControlCollection ? -1 : base.PreservedChildBase(collection);
    }
}
