// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp;

/// <summary>
/// The slides a slide show runs (<c>p:sldAll</c>, <c>p:sldRg@st@end</c> and <c>p:custShow@id</c> of <c>p:showPr</c>, spec 07
/// section 4.14, FR-DOM-261, SR-DOM-100): all slides, an inclusive range of slide numbers with 1 ≤ start ≤ end, or a custom
/// show of the presentation. <c>default</c> is <see cref="All"/>.
/// </summary>
/// <remarks>
/// The numbers count slides from 1 in show order, hidden slides included. The range does not check them against the slide
/// count: a range that ends after the last slide runs to the last slide, and the editor adjusts it when slides are removed. A
/// custom show range refers to the show itself; removing the show resets the range to <see cref="All"/> (FR-DOM-263), and the
/// slide show settings accept only a show of their own presentation.
/// </remarks>
public readonly record struct SlideShowRange
{
    private SlideShowRange(SlideShowRangeKind kind, int start, int end, CustomShow? show = null)
    {
        Kind = kind;
        Start = start;
        End = end;
        Show = show;
    }

    /// <summary>Gets the range that runs every slide.</summary>
    public static SlideShowRange All => default;

    /// <summary>Gets the kind of the range.</summary>
    public SlideShowRangeKind Kind { get; }

    /// <summary>Gets the number of the first slide of a <see cref="SlideShowRangeKind.Slides"/> range, 1 or more; 0 for the other kinds.</summary>
    public int Start { get; }

    /// <summary>Gets the number of the last slide of a <see cref="SlideShowRangeKind.Slides"/> range, <see cref="Start"/> or more; 0 for the other kinds.</summary>
    public int End { get; }

    /// <summary>Gets the custom show of a <see cref="SlideShowRangeKind.CustomShow"/> range; <see langword="null"/> for the other kinds.</summary>
    public CustomShow? Show { get; }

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

    /// <summary>Creates the range that runs the slides of <paramref name="show"/>, in the order of the show (FR-DOM-261).</summary>
    /// <param name="show">The custom show; the slide show settings accept it only when it belongs to their presentation.</param>
    /// <returns>The range.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="show"/> is <see langword="null"/>.</exception>
    public static SlideShowRange FromCustomShow(CustomShow show)
    {
        ArgumentNullException.ThrowIfNull(show);
        return new SlideShowRange(SlideShowRangeKind.CustomShow, 0, 0, show);
    }
}
