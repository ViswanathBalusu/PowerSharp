// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.Rendering.Scene;

namespace PowerSharp.Rendering;

/// <summary>Names one page that a <see cref="RenderSession"/> can build (spec 24 section 3.3).</summary>
/// <param name="Kind">The kind of page.</param>
/// <param name="Index">The zero-based index of the page among the pages of its kind; for a slide, its position in the presentation.</param>
/// <param name="Source">The ref of the element that the page shows, for example <c>slide:257</c>. It selects the content of the page.</param>
/// <param name="SubPage">The zero-based number of the page among the pages that one source takes; 0 unless content continues on further pages.</param>
public readonly record struct PageRef(ScenePageKind Kind, int Index, ElementRef Source, int SubPage = 0)
{
    /// <summary>
    /// Gets the slides of a handout page, or <see langword="null"/> when they are those that it has without a selection: the slides that are not hidden, in the order
    /// of the presentation. A page with their comments has all slides of the handout.
    /// </summary>
    internal HandoutSlides? Slides { get; init; }
}
