// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Threading;

namespace PowerSharp;

// The header and footer items of the notes slide (spec 07 sections 4.7 and 6.2, T07.06.02, FR-DOM-121, FR-DOM-122, FR-DOM-126).
public sealed partial class NotesSlide
{
    // Created on first use and published with a compare-and-swap, like the comments of a slide, so that concurrent readers of an unmodified presentation see one view.
    private SlideHeaderFooter? _headerFooter;

    /// <summary>
    /// Gets the date, footer, slide-number and header items of the notes slide (<see cref="SlideHeaderFooter"/>): visible when the notes slide has a placeholder of their type,
    /// shown by copying it from the notes master, hidden by deleting it. Never <see langword="null"/>; the view is the same object on every call.
    /// </summary>
    public SlideHeaderFooter HeaderFooter
    {
        get
        {
            SlideHeaderFooter? existing = Volatile.Read(ref _headerFooter);
            if (existing is not null)
            {
                return existing;
            }

            var created = new SlideHeaderFooter(this);
            return Interlocked.CompareExchange(ref _headerFooter, created, null) ?? created;
        }
    }
}
