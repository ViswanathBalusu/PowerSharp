// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp;

/// <summary>
/// A slide master (<c>p:sldMaster</c>, spec 07 section 4.3). It holds the layouts based on it and the theme they share.
/// </summary>
/// <remarks>
/// The master-specific members of spec 07 section 3.4 are added by later tasks: the ID (T07.01.03), the layout
/// collection (T07.01.02), <c>Preserve</c> (T07.01.05), the text styles (T07.10.01), header and footer flags
/// (T07.06.04), guides and dependent slides (E07) and the theme and color map (chapter 08).
/// </remarks>
public sealed class SlideMaster : SlideBase
{
    /// <summary>Initializes a detached master that belongs to <paramref name="presentation"/>.</summary>
    /// <param name="presentation">The presentation the master is created for.</param>
    /// <exception cref="System.ArgumentNullException"><paramref name="presentation"/> is <see langword="null"/>.</exception>
    internal SlideMaster(Presentation presentation)
        : base(presentation)
    {
    }

    /// <summary>Gets <see cref="PageKind.Master"/>.</summary>
    public override PageKind Kind => PageKind.Master;
}
