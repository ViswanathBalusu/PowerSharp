// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp;

// The section membership of a slide (spec 07 section 3.4, FR-DOM-020, T07.03.01).
public sealed partial class Slide
{
    /// <summary>
    /// Gets the section the slide belongs to, or <see langword="null"/> when the presentation has no sections or the slide is not one
    /// of its slides (FR-DOM-020). A slide is in exactly one section while sections exist (INV-DOM-5). It is derived from the runs
    /// of the sections, so reading it never records a change.
    /// </summary>
    /// <remarks>
    /// The section is found by binary search over the runs, O(log n) of the number of sections, once the position of the slide is known.
    /// </remarks>
    public Section? Section
    {
        get
        {
            SectionCollection? sections = HomePresentation.SectionsOrNull;
            return sections is null ? null : sections.Index.SectionOf(this);
        }
    }
}
