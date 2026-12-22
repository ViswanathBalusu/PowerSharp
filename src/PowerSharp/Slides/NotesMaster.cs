// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.RichText;

namespace PowerSharp;

/// <summary>
/// The notes master (<c>p:notesMaster</c>, spec 07 section 4.4). A presentation has at most one (INV-DOM-4).
/// </summary>
/// <remarks>
/// The header and footer flags (T07.06.04) and the theme and color map (chapter 08) are in other parts of the class; the lifecycle is
/// added by T07.11.03.
/// </remarks>
public sealed partial class NotesMaster : SlideBase
{
    /// <summary>Initializes a detached notes master that belongs to <paramref name="presentation"/>.</summary>
    /// <param name="presentation">The presentation the notes master is created for.</param>
    /// <exception cref="System.ArgumentNullException"><paramref name="presentation"/> is <see langword="null"/>.</exception>
    internal NotesMaster(Presentation presentation)
        : base(presentation)
    {
        Guides = new DrawingGuideCollection(this);
        NotesStyle = Adopt(new ListStyle());
    }

    /// <summary>Gets <see cref="PageKind.NotesMaster"/>.</summary>
    public override PageKind Kind => PageKind.NotesMaster;

    /// <summary>Gets the drawing guides of the notes master (<c>p15:sldGuideLst</c>, FR-DOM-245). Never <see langword="null"/>; the notes master owns the collection for its whole life.</summary>
    public DrawingGuideCollection Guides { get; }

    /// <summary>
    /// Gets the list style of the text of notes pages (<c>p:notesStyle</c>, FR-DOM-064, spec 11 FR-TXT-112). Never <see langword="null"/>; the notes master owns it for its whole life, and it
    /// declares nothing when the file does not hold it.
    /// </summary>
    public ListStyle NotesStyle { get; }
}
