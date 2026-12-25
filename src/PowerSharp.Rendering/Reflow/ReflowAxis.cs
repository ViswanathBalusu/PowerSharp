// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Rendering.Reflow;

/// <summary>
/// The rule of FR-ENH-121 for one direction: a span keeps its distance to the nearer edge of the slide and grows or shrinks with the room between two such margins, so that spans which filled that
/// room fill it again and columns side by side keep the proportion of their gap. A span further than a quarter of the slide from both edges has no edge to hold on to: it keeps its place in proportion.
/// </summary>
/// <param name="From">The old size of the slide in EMU.</param>
/// <param name="To">The new size of the slide in EMU.</param>
internal readonly record struct ReflowAxis(long From, long To)
{
    /// <summary>Maps a span.</summary>
    /// <param name="start">Its start in EMU.</param>
    /// <param name="extent">Its length in EMU.</param>
    /// <returns>The start and the length for the new size.</returns>
    public (long Start, long Extent) Map(long start, long extent)
    {
        if (From == To || From <= 0 || To <= 0)
        {
            return (start, extent);
        }

        long end = From - start - extent;
        long margin = Math.Min(start, end);
        if (margin > Math.Min(From, To) / 4)
        {
            long middle = Scale((2 * start) + extent, To, 2 * From);
            long scaled = Scale(extent, To, From);
            return (middle - (scaled / 2), scaled);
        }

        long size = Scale(extent, To - (2 * margin), From - (2 * margin));
        return (start <= end ? start : To - end - size, size);
    }

    /// <summary>Finds the place of a span that has a given length for the new size: at the edge that it is near, or with its middle in proportion.</summary>
    /// <param name="start">Its start in EMU.</param>
    /// <param name="extent">Its length in EMU.</param>
    /// <param name="size">Its new length in EMU.</param>
    /// <returns>The start for the new size.</returns>
    public long Place(long start, long extent, long size)
    {
        if (From <= 0 || To <= 0 || (From == To && size == extent))
        {
            return start + ((extent - size) / 2);
        }

        long end = From - start - extent;
        long margin = Math.Min(start, end);
        return margin > Math.Min(From, To) / 4 || start == end
            ? Scale((2 * start) + extent, To, 2 * From) - (size / 2)
            : start < end ? start : To - end - size;
    }

    // Rounds to the nearest integer, ties away from zero; the divisor is positive.
    private static long Scale(long value, long numerator, long denominator)
    {
        Int128 product = (Int128)value * numerator;
        Int128 rounded = (Int128.Abs(product) + (denominator / 2)) / denominator;
        return (long)(product < 0 ? -rounded : rounded);
    }
}
