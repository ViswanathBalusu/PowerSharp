// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp;

/// <summary>A slide of the presentation (<c>p:sld</c>, spec 07 section 4.2).</summary>
/// <remarks>
/// The slide-specific members of spec 07 section 3.4 are added by later tasks: the ID, index, number and flags
/// (T07.01.03, T07.01.05), the layout binding with <c>ApplyLayout</c> and <c>Reset</c> (T07.09.04), notes (T07.11.01),
/// comments, section membership and header and footer (E07), the theme override (chapter 08) and the transition and
/// timing (chapter 20).
/// </remarks>
public sealed class Slide : SlideBase
{
    /// <summary>Initializes a detached slide that belongs to <paramref name="presentation"/>.</summary>
    /// <param name="presentation">The presentation the slide is created for.</param>
    /// <exception cref="System.ArgumentNullException"><paramref name="presentation"/> is <see langword="null"/>.</exception>
    internal Slide(Presentation presentation)
        : base(presentation)
    {
    }

    /// <summary>Gets <see cref="PageKind.Slide"/>.</summary>
    public override PageKind Kind => PageKind.Slide;
}
