// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp;

/// <summary>
/// The notes master (<c>p:notesMaster</c>, spec 07 section 4.4). A presentation has at most one (INV-DOM-4).
/// </summary>
/// <remarks>
/// The members of spec 07 section 3.4 are added by later tasks: the lifecycle (T07.11.03), the notes text style
/// (T07.10.01), header and footer flags (T07.06.04) and the theme and color map (chapter 08).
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
    }

    /// <summary>Gets <see cref="PageKind.NotesMaster"/>.</summary>
    public override PageKind Kind => PageKind.NotesMaster;

    /// <summary>Gets the drawing guides of the notes master (<c>p15:sldGuideLst</c>, FR-DOM-245). Never <see langword="null"/>; the notes master owns the collection for its whole life.</summary>
    public DrawingGuideCollection Guides { get; }
}
