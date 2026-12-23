// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Rendering.Charts.Axes;

namespace PowerSharp.Rendering.Charts;

/// <summary>
/// Adds up the series of a group. Bars add positive and negative values apart (T17.10.02, spec 17 section 6.9.1), lines and areas together (section 6.9.2).
/// Both ends are values of the axis; shares are parts of 1.
/// </summary>
internal static class BarStacking
{
    /// <summary>Gets where every value starts and ends.</summary>
    /// <param name="series">The values of every series by category; NaN is a blank. A series may be shorter than the others.</param>
    /// <param name="stacking">How the values add up.</param>
    /// <param name="start">Where all start when they do not add up.</param>
    /// <param name="bySign">Whether positive and negative values add up apart.</param>
    /// <param name="blanksAreZero">Whether a blank ends where the series before it does; otherwise its ends are NaN.</param>
    internal static (double Start, double End)[][] Stack(IReadOnlyList<ReadOnlyMemory<double>> series, AxisStacking stacking, double start, bool bySign = true, bool blanksAreZero = false)
    {
        ArgumentNullException.ThrowIfNull(series);
        var ends = new (double Start, double End)[series.Count][];
        int categories = 0;
        for (int i = 0; i < ends.Length; i++)
        {
            categories = Math.Max(categories, series[i].Length);
        }

        for (int i = 0; i < ends.Length; i++)
        {
            ends[i] = new (double, double)[blanksAreZero && stacking != AxisStacking.None ? categories : series[i].Length];
        }

        for (int category = 0; category < categories; category++)
        {
            double total = stacking == AxisStacking.Percent ? GetTotal(series, category) : 1;
            double positive = 0;
            double negative = 0;
            for (int i = 0; i < ends.Length; i++)
            {
                if (category >= ends[i].Length)
                {
                    continue;
                }

                double value = category < series[i].Length ? series[i].Span[category] : double.NaN;
                if (stacking == AxisStacking.None)
                {
                    ends[i][category] = (double.IsNaN(value) ? double.NaN : start, value);
                    continue;
                }

                if (double.IsNaN(value))
                {
                    if (!blanksAreZero)
                    {
                        ends[i][category] = (double.NaN, double.NaN);
                        continue;
                    }

                    value = 0;
                }

                value = total > 0 ? value / total : 0;
                ref double sum = ref positive;
                if (bySign && value < 0)
                {
                    sum = ref negative;
                }

                double from = sum;
                sum = Clamp(sum + value);
                ends[i][category] = (from, sum);
            }
        }

        return ends;
    }

    internal static double GetTotal(IReadOnlyList<ReadOnlyMemory<double>> series, int category)
    {
        double total = 0;
        for (int i = 0; i < series.Count; i++)
        {
            if (category < series[i].Length && series[i].Span[category] is var value && !double.IsNaN(value))
            {
                total = Clamp(total + Math.Abs(value));
            }
        }

        return total;
    }

    private static double Clamp(double sum)
    {
        return Math.Clamp(sum, -DataRange.MaxMagnitude, DataRange.MaxMagnitude);
    }
}
