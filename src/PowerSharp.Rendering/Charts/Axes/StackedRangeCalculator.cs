// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Rendering.Charts.Axes;

/// <summary>The range that a stacked group scales on: the sums of the positive and of the negative values of every category (FR-CHR-039).</summary>
internal static class StackedRangeCalculator
{
    /// <summary>Gets the range of the sums, or <see langword="null"/> when no value is plottable.</summary>
    /// <param name="series">The values of every series by category. NaN is a blank; a series may be shorter than the others.</param>
    internal static DataRange? Stacked(IReadOnlyList<ReadOnlyMemory<double>> series)
    {
        ArgumentNullException.ThrowIfNull(series);
        DataRange? range = null;
        for (int category = 0; category < CategoryCount(series); category++)
        {
            (double positive, double negative, bool any) = Sums(series, category);
            if (any)
            {
                // A category with values of one sign only spans from the axis' zero, which the scaling rules add where it belongs.
                range = DataRange.Include(range, positive > 0 || negative == 0 ? positive : negative);
                range = DataRange.Include(range, negative < 0 ? negative : positive);
            }
        }

        return range;
    }

    /// <summary>Gets the range of the shares (0 to 1, or down to −1) of a group that is stacked to 100 percent, or <see langword="null"/> when no value is plottable.</summary>
    /// <param name="series">The values of every series by category. NaN is a blank; a series may be shorter than the others.</param>
    internal static DataRange? Percent(IReadOnlyList<ReadOnlyMemory<double>> series)
    {
        ArgumentNullException.ThrowIfNull(series);
        DataRange? range = null;
        for (int category = 0; category < CategoryCount(series); category++)
        {
            (double positive, double negative, bool any) = Sums(series, category);
            if (any)
            {
                double total = positive - negative;
                range = DataRange.Include(range, total > 0 ? positive / total : 0);
                range = DataRange.Include(range, total > 0 ? negative / total : 0);
            }
        }

        return range;
    }

    private static int CategoryCount(IReadOnlyList<ReadOnlyMemory<double>> series)
    {
        int count = 0;
        foreach (ReadOnlyMemory<double> values in series)
        {
            count = Math.Max(count, values.Length);
        }

        return count;
    }

    private static (double Positive, double Negative, bool Any) Sums(IReadOnlyList<ReadOnlyMemory<double>> series, int category)
    {
        double positive = 0;
        double negative = 0;
        bool any = false;
        foreach (ReadOnlyMemory<double> values in series)
        {
            if (category >= values.Length || !DataRange.IsPlottable(values.Span[category]))
            {
                continue;
            }

            any = true;
            double value = values.Span[category];

            // Kept inside the plottable sizes, so that a sum of huge values neither overflows nor drops the category.
            if (value > 0)
            {
                positive = Math.Min(positive + value, DataRange.MaxMagnitude);
            }
            else
            {
                negative = Math.Max(negative + value, -DataRange.MaxMagnitude);
            }
        }

        return (positive, negative, any);
    }
}
