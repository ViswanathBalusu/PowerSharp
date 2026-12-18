// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Threading;

namespace PowerSharp;

// The sections of the presentation (spec 07 section 3.4, T07.03.01). A separate file keeps this block apart from the page and
// settings members of Presentation.cs.
public sealed partial class Presentation
{
    // Created on first use so that a presentation that never reads its sections pays nothing. Published with a compare-and-swap so
    // that concurrent readers of an unmodified presentation (FR-ARC-070) see one collection.
    private SectionCollection? _sections;

    /// <summary>
    /// Gets the sections of the presentation in slide order (FR-DOM-140, FR-DOM-141). Never <see langword="null"/>; the presentation
    /// owns the collection for its whole life, and it is empty when the presentation has no sections.
    /// </summary>
    public SectionCollection Sections
    {
        get
        {
            SectionCollection? existing = Volatile.Read(ref _sections);
            if (existing is not null)
            {
                return existing;
            }

            var created = new SectionCollection(this);
            return Interlocked.CompareExchange(ref _sections, created, null) ?? created;
        }
    }

    /// <summary>Gets the section collection if it was created, without creating it.</summary>
    internal SectionCollection? SectionsOrNull => Volatile.Read(ref _sections);
}
