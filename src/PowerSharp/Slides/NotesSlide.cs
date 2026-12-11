// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp;

/// <summary>The notes page of one slide (<c>p:notes</c>, spec 07 section 4.4).</summary>
/// <remarks>
/// The notes-specific members of spec 07 section 3.4 are added by later tasks: the slide link and lifecycle
/// (T07.11.01), the notes text (T07.11.02), the master-shape flags (FR-DOM-031), header and footer (E07) and the theme
/// override (chapter 08).
/// </remarks>
public sealed class NotesSlide : SlideBase
{
    /// <summary>Initializes a detached notes slide that belongs to <paramref name="presentation"/>.</summary>
    /// <param name="presentation">The presentation the notes slide is created for.</param>
    /// <exception cref="System.ArgumentNullException"><paramref name="presentation"/> is <see langword="null"/>.</exception>
    internal NotesSlide(Presentation presentation)
        : base(presentation)
    {
    }

    /// <summary>Gets <see cref="PageKind.NotesSlide"/>.</summary>
    public override PageKind Kind => PageKind.NotesSlide;
}
