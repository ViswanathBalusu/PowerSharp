// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp;

/// <summary>
/// The outline view's record of one slide (<c>p:sld@r:id@collapse</c> of <c>CT_OutlineViewSlideEntry</c>, ECMA-376 part 1
/// section 19.2.2, spec 07 FR-DOM-243, SR-DOM-093): the slide and whether its outline text is collapsed.
/// </summary>
/// <param name="Slide">The slide of the presentation (the file's <c>r:id</c> relationship to the slide part).</param>
/// <param name="Collapsed">Whether the slide's outline text is collapsed; the schema default of <c>collapse</c> is <see langword="false"/>.</param>
public readonly record struct OutlineSlideEntry(Slide Slide, bool Collapsed);
