// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Rendering.Charts.Axes;

/// <summary>
/// The range that a stacked group scales on: every partial sum of every category, from the first series on (FR-CHR-039).
/// Bars add positive and negative values apart; lines and areas add them together.
/// </summary>
internal static class StackedRangeCalculator
{
    /// <summary>Gets the range of the sums, or <see langword="null"/> when no value is plottable.</summary>
    /// <param name="series">The values of every series by category. NaN is a blank; a series may be shorter than the others.</param>
    /// <param name="bySign">Whether positive and negative values add up apart, as bars do.</param>
    internal static DataRange? Stacked(IReadOnlyList<ReadOnlyMemory<double>> series, bool bySign = true)
    {
        return Range(series, bySign, isPercent: false);
    }

    /// <summary>Gets the range of the shares of a group that is stacked to 100 percent, or <see langword="null"/> when no value is plottable. A share is a part of the sum of the sizes of the category.</summary>
    /// <param name="series">The values of every series by category. NaN is a blank; a series may be shorter than the others.</param>
    /// <param name="bySign">Whether positive and negative values add up apart, as bars do.</param>
    internal static DataRange? Percent(IReadOnlyList<ReadOnlyMemory<double>> series, bool bySign = true)
    {
        return Range(series, bySign, isPercent: true);
    }

    private static DataRange? Range(IReadOnlyList<ReadOnlyMemory<double>> series, bool bySign, bool isPercent)
    {
        ArgumentNullException.ThrowIfNull(series);
        int categories = 0;
        foreach (ReadOnlyMemory<double> values in series)
        {
            categories = Math.Max(categories, values.Length);
        }

        DataRange? range = null;
        for (int category = 0; category < categories; category++)
        {
            double total = isPercent ? Total(series, category) : 1;
            double positive = 0;
            double negative = 0;
            foreach (ReadOnlyMemory<double> values in series)
            {
                if (category >= values.Length || !DataRange.IsPlottable(values.Span[category]))
                {
                    continue;
                }

                double value = total > 0 ? values.Span[category] / total : 0;
                if (value >= 0 || !bySign)
                {
                    positive = Clamp(positive + value);
                    range = DataRange.Include(range, positive);
                }
                else
                {
                    negative = Clamp(negative + value);
                    range = DataRange.Include(range, negative);
                }
            }
        }

        // Shares add up to 1 but for the last digits.
        return isPercent && range is { } shares ? new DataRange(Math.Round(shares.Minimum, 12), Math.Round(shares.Maximum, 12)) : range;
    }

    private static double Total(IReadOnlyList<ReadOnlyMemory<double>> series, int category)
    {
        double total = 0;
        foreach (ReadOnlyMemory<double> values in series)
        {
            if (category < values.Length && DataRange.IsPlottable(values.Span[category]))
            {
                total = Clamp(total + Math.Abs(values.Span[category]));
            }
        }

        return total;
    }

    // Kept inside the plottable sizes, so that a sum of huge values neither overflows nor drops the category.
    private static double Clamp(double sum)
    {
        return Math.Clamp(sum, -DataRange.MaxMagnitude, DataRange.MaxMagnitude);
    }
}
