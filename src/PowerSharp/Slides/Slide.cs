// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp;

/// <summary>A slide of the presentation (<c>p:sld</c>, spec 07 section 4.2).</summary>
/// <remarks>
/// New slides take their IDs from the presentation's slide ID space (FR-DOM-021, T07.01.03). The slide-specific members of
/// spec 07 section 3.4 are added by later tasks: the layout binding with <c>ApplyLayout</c> and <c>Reset</c> (T07.09.04), notes (T07.11.01), comments, section membership and
/// header and footer (E07), the theme override (chapter 08) and the transition and timing (chapter 20).
/// </remarks>
public sealed class Slide : SlideBase
{
    private bool _hidden;
    private bool _showMasterShapes = true;
    private bool _showMasterPlaceholderAnimations = true;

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

            _showMasterPlaceholderAnimations = value;
            OnChanged(ChangeKind.Property);
        }
    }

    /// <summary>Gets or sets the slide order this slide reads its position from; set by the slide collection and by tests.</summary>
    internal ISlidePositions? Positions { get; set; }
}
