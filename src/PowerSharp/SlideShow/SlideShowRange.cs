// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp;

/// <summary>
/// The slides a slide show runs (<c>p:sldAll</c> and <c>p:sldRg@st@end</c> of <c>p:showPr</c>, spec 07 section 4.14,
/// FR-DOM-261, SR-DOM-100): all slides, or an inclusive range of slide numbers with 1 ≤ start ≤ end. <c>default</c> is
/// <see cref="All"/>.
/// </summary>
/// <remarks>
/// The numbers count slides from 1 in show order, hidden slides included. The range does not check them against the slide
/// count: a range that ends after the last slide runs to the last slide, and the editor adjusts it when slides are removed.
/// </remarks>
public readonly record struct SlideShowRange
{
    private SlideShowRange(SlideShowRangeKind kind, int start, int end)
    {
        Kind = kind;
        Start = start;
        End = end;
    }

    /// <summary>Gets the range that runs every slide.</summary>
    public static SlideShowRange All => default;

    /// <summary>Gets the kind of the range.</summary>
    public SlideShowRangeKind Kind { get; }

    /// <summary>Gets the number of the first slide of a <see cref="SlideShowRangeKind.Slides"/> range, 1 or more; 0 for <see cref="SlideShowRangeKind.All"/>.</summary>
    public int Start { get; }

    /// <summary>Gets the number of the last slide of a <see cref="SlideShowRangeKind.Slides"/> range, <see cref="Start"/> or more; 0 for <see cref="SlideShowRangeKind.All"/>.</summary>
    public int End { get; }

    /// <summary>Creates the range of the slides from <paramref name="start"/> to <paramref name="end"/>, both included.</summary>
    /// <param name="start">The number of the first slide, 1 or more.</param>
    /// <param name="end">The number of the last slide, <paramref name="start"/> or more.</param>
    /// <returns>The range.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="start"/> is less than 1, or <paramref name="end"/> is less than <paramref name="start"/>.</exception>
    public static SlideShowRange FromSlides(int start, int end)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(start, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(end, start);
        return new SlideShowRange(SlideShowRangeKind.Slides, start, end);
    }
}
