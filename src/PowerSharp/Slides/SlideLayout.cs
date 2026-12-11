// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp;

/// <summary>A slide layout (<c>p:sldLayout</c>, spec 07 section 4.3). Every layout belongs to one slide master.</summary>
/// <remarks>
/// The layout-specific members of spec 07 section 3.4 are added by later tasks: the ID (T07.01.03), the master link
/// (T07.01.02) and <c>MoveToMaster</c> (T07.10.05), the layout type and flags (T07.01.05), header and footer flags
/// (T07.06.04), placeholders, guides and dependent slides (E07) and the theme override (chapter 08).
/// </remarks>
public sealed class SlideLayout : SlideBase
{
    /// <summary>Initializes a detached layout that belongs to <paramref name="presentation"/>.</summary>
    /// <param name="presentation">The presentation the layout is created for.</param>
    /// <exception cref="System.ArgumentNullException"><paramref name="presentation"/> is <see langword="null"/>.</exception>
    internal SlideLayout(Presentation presentation)
        : base(presentation)
    {
    }

    /// <summary>Gets <see cref="PageKind.Layout"/>.</summary>
    public override PageKind Kind => PageKind.Layout;
}
