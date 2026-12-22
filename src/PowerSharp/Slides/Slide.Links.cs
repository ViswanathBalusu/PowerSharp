// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp;

// The layout a slide is based on and its notes slide (spec 07 section 3.4). The readers set them; the public members with their rules (ApplyLayout, EnsureNotes and
// the checks of the arguments) are T07.09.04 and T07.11.01, which also makes the notes public.
public sealed partial class Slide
{
    private SlideLayout? _layout;
    private NotesSlide? _notes;

    /// <summary>
    /// Gets the layout the slide is based on (FR-DOM-020), or <see langword="null"/> when it has none, which only a slide whose file names no usable layout has. The layout
    /// belongs to its master; the slide only refers to it.
    /// </summary>
    public SlideLayout? Layout
    {
        get => _layout;
        internal set
        {
            if (ReferenceEquals(_layout, value))
            {
                return;
            }

            ModelProperty.WillSet(this, ref _layout);
            _layout = value;
            if (Positions is not null)
            {
                DependentsIndex.Add(this, value);
            }

            OnChanged(ChangeKind.Property);
        }
    }

    /// <summary>Gets or sets the notes slide, which the slide owns, or <see langword="null"/> when the slide has no notes.</summary>
    internal NotesSlide? Notes
    {
        get => _notes;
        set => _ = SetChild(ref _notes, value);
    }
}
