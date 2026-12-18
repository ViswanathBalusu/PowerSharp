// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Threading;
using PowerSharp.Formatting;

namespace PowerSharp;

// The declared background of a page (spec 10 section 3.3, T10.01.08, FR-FMT-072, IR-FMT-003).
public abstract partial class SlideBase
{
    private SlideBackground? _background;

    /// <summary>
    /// Gets the declared background of the page (<c>p:cSld/p:bg</c>, FR-FMT-072): background properties or a reference to the theme's background style. Never
    /// <see langword="null"/>; the object belongs to the page for its whole life and declares nothing, so that the page inherits its background, until a value is assigned.
    /// </summary>
    /// <remarks>
    /// The value of a background that is inherited is the one of the layout or the master (spec 10 section 6.16); setting the background of a page never changes them (FR-FMT-076).
    /// </remarks>
    public SlideBackground Background => SlideBackground.GetOrCreate(this, ref _background);

    /// <summary>Gets the background if it was created, without creating it; a writer uses it to write no <c>p:bg</c> for a page that never had one.</summary>
    internal SlideBackground? BackgroundOrNull => Volatile.Read(ref _background);
}
