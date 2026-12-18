// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp;

/// <summary>The notes page of one slide (<c>p:notes</c>, spec 07 section 4.4).</summary>
/// <remarks>
/// The notes-specific members of spec 07 section 3.4 are added by later tasks: the slide link and lifecycle
/// (T07.11.01), the notes text (T07.11.02), header and footer (E07) and the theme override
/// (chapter 08).
/// </remarks>
public sealed partial class NotesSlide : SlideBase
{
    private bool _showMasterShapes = true;
    private bool _showMasterPlaceholderAnimations = true;

    /// <summary>Initializes a detached notes slide that belongs to <paramref name="presentation"/>.</summary>
    /// <param name="presentation">The presentation the notes slide is created for.</param>
    /// <exception cref="System.ArgumentNullException"><paramref name="presentation"/> is <see langword="null"/>.</exception>
    internal NotesSlide(Presentation presentation)
        : base(presentation)
    {
    }

    /// <summary>Gets <see cref="PageKind.NotesSlide"/>.</summary>
    public override PageKind Kind => PageKind.NotesSlide;

    /// <summary>
    /// Gets or sets a value indicating whether the shapes of the notes master are drawn on the notes page
    /// (<c>p:notes@showMasterSp</c>, default <see langword="true"/>, FR-DOM-031).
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
    /// Gets or sets a value indicating whether the animations of the notes master's placeholders run on the notes page
    /// (<c>p:notes@showMasterPhAnim</c>, default <see langword="true"/>, FR-DOM-031).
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
}
