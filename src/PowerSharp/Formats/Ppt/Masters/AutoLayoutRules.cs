// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formats.Ppt.Tables;

namespace PowerSharp.Formats.Ppt.Masters;

/// <summary>A rectangle in master units (1/576 inch).</summary>
/// <param name="Left">The left edge.</param>
/// <param name="Top">The top edge.</param>
/// <param name="Right">The right edge.</param>
/// <param name="Bottom">The bottom edge.</param>
internal readonly record struct MasterRect(long Left, long Top, long Right, long Bottom)
{
    /// <summary>Gets the width.</summary>
    internal long Width => Right - Left;

    /// <summary>Gets the height.</summary>
    internal long Height => Bottom - Top;
}

/// <summary>
/// Where the placeholders of a slide geometry lie, given the title and the body placeholder of the master (spec 22 section 6.6, FR-PPT-067).
/// </summary>
/// <remarks>
/// <para>
/// Every rule was measured with PowerPoint 16.0: it converted files without round-trip records that have one slide per geometry, and the bounds below are
/// those of the layouts it made. The slides had two sizes (5760 x 4320 and 7200 x 4000 master units) with different master placeholders, and moving the
/// placeholders of the slides did not change the layouts, so the bounds come from the master alone.
/// </para>
/// <list type="bullet">
/// <item><description>Two columns or two rows split the body rectangle with a gap of 96 master units, which does not depend on the slide size
/// (396..5364 gives 396..2832 and 2928..5364; 560..6168 gives 560..3316 and 3412..6168). The first part is rounded down (2741 high gives 1322 and 1323).</description></item>
/// <item><description>One object, and the vertical layouts, use the union of the title and the body rectangle (title 800..4000 and body 480..5280 give a
/// vertical title 4080..5280).</description></item>
/// <item><description>A vertical title takes the right quarter of that union, and the text the rest with the same gap.</description></item>
/// <item><description>The title slide has fixed shares of the slide: 1/8 to 7/8 of the width, and the heights below (707, 2211, 2269 and 3312 of 4320; 655,
/// 2047, 2101 and 3067 of 4000).</description></item>
/// </list>
/// </remarks>
internal static class AutoLayoutRules
{
    /// <summary>The distance between two placeholders in master units.</summary>
    internal const long Gap = 96;

    /// <summary>The most placeholders a geometry has.</summary>
    internal const int MaxPlaceholders = 5;

    /// <summary>Computes the rectangles of the placeholders of a geometry.</summary>
    /// <param name="geometry">The geometry.</param>
    /// <param name="slideWidth">The width of the slide in master units.</param>
    /// <param name="slideHeight">The height of the slide in master units.</param>
    /// <param name="title">The title placeholder of the master.</param>
    /// <param name="body">The body placeholder of the master.</param>
    /// <param name="destination">Receives the rectangles in the order of <c>rgPlaceholderTypes</c>; at least <see cref="MaxPlaceholders"/> long.</param>
    /// <returns>The number of rectangles; 0 for a blank slide and for a geometry that [MS-PPT] does not define.</returns>
    internal static int Compute(PptSlideGeometry geometry, long slideWidth, long slideHeight, MasterRect title, MasterRect body, Span<MasterRect> destination)
    {
        (MasterRect left, MasterRect right) = SplitColumns(body);
        (MasterRect upper, MasterRect lower) = SplitRows(body);
        var all = new MasterRect(
            Math.Min(title.Left, body.Left),
            Math.Min(title.Top, body.Top),
            Math.Max(title.Right, body.Right),
            Math.Max(title.Bottom, body.Bottom));
        MasterRect verticalTitle = all with { Left = all.Right - (all.Width / 4) };
        MasterRect verticalBody = all with { Right = Math.Max(all.Left, verticalTitle.Left - Gap) };
        ReadOnlySpan<MasterRect> result = geometry switch
        {
            PptSlideGeometry.TitleSlide or PptSlideGeometry.MasterTitle => [Share(0.163657, 0.511806), Share(0.525232, 0.766667)],
            PptSlideGeometry.TitleBody => [title, body],
            PptSlideGeometry.TitleOnly => [title],
            PptSlideGeometry.TwoColumns => [title, left, right],
            PptSlideGeometry.TwoRows => [title, upper, lower],
            PptSlideGeometry.ColumnTwoRows => [title, left, SplitRows(right).First, SplitRows(right).Second],
            PptSlideGeometry.TwoRowsColumn => [title, SplitRows(left).First, SplitRows(left).Second, right],
            PptSlideGeometry.TwoColumnsRow => [title, SplitColumns(upper).First, SplitColumns(upper).Second, lower],
            PptSlideGeometry.FourObjects => [title, SplitColumns(upper).First, SplitColumns(upper).Second, SplitColumns(lower).First, SplitColumns(lower).Second],
            PptSlideGeometry.BigObject => [all],
            PptSlideGeometry.VerticalTitleBody => [verticalTitle, verticalBody],
            PptSlideGeometry.VerticalTwoRows => [verticalTitle, SplitRows(verticalBody).First, SplitRows(verticalBody).Second],
            _ => [],
        };
        result.CopyTo(destination);
        return result.Length;

        MasterRect Share(double top, double bottom)
        {
            return new MasterRect(Round(slideWidth * 0.125), Round(slideHeight * top), Round(slideWidth * 0.875), Round(slideHeight * bottom));
        }
    }

    private static long Round(double value)
    {
        return (long)Math.Round(value, MidpointRounding.AwayFromZero);
    }

    private static (MasterRect First, MasterRect Second) SplitColumns(MasterRect rect)
    {
        long size = Math.Max(0, rect.Width - Gap) / 2;
        return (rect with { Right = rect.Left + size }, rect with { Left = Math.Min(rect.Right, rect.Left + size + Gap) });
    }

    private static (MasterRect First, MasterRect Second) SplitRows(MasterRect rect)
    {
        long size = Math.Max(0, rect.Height - Gap) / 2;
        return (rect with { Bottom = rect.Top + size }, rect with { Top = Math.Min(rect.Bottom, rect.Top + size + Gap) });
    }
}
