// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Rendering.Tables;

/// <summary>Divides the width of a table among its columns (spec 13 section 6.10, step 3 and 4).</summary>
internal static class ColumnWidthAllocator
{
    /// <summary>Gets the widths in EMU. They add up to the target; the remainder of rounding down is in the last column.</summary>
    /// <param name="columns">What the content of the columns needs.</param>
    /// <param name="target">The width of the table.</param>
    /// <param name="allowNarrower">Whether the table gets narrower than the target when no paragraph wraps.</param>
    internal static long[] Allocate(IReadOnlyList<ContentWidth> columns, long target, bool allowNarrower)
    {
        Int128 minimum = 0;
        Int128 maximum = 0;
        foreach (ContentWidth column in columns)
        {
            minimum += column.Minimum;
            maximum += column.Maximum;
        }

        long[] widths = new long[columns.Count];
        if (maximum <= target && allowNarrower)
        {
            for (int i = 0; i < widths.Length; i++)
            {
                widths[i] = columns[i].Maximum;
            }

            return widths;
        }

        long rest = target;
        for (int i = 0; i < widths.Length; i++)
        {
            (long least, long most) = columns[i];
            widths[i] = (long)(maximum <= target ? most + Share(target - maximum, most, maximum)
                : minimum <= target ? least + Share(target - minimum, most - least, maximum - minimum)
                : Share(target, least, minimum));
            rest -= widths[i];
        }

        if (widths.Length > 0)
        {
            widths[^1] += rest;
        }

        return widths;
    }

    private static Int128 Share(Int128 amount, long part, Int128 total)
    {
        return total == 0 ? 0 : amount * part / total;
    }
}
