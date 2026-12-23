// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Charts;

namespace PowerSharp.Rendering.Charts;

/// <summary>Computes how long error bars are (T17.18.05, FR-CHR-110, FR-CHR-111, FR-CHR-114), as measured in PowerPoint.</summary>
internal static class ErrorBarMath
{
    /// <summary>Computes the amounts.</summary>
    /// <param name="plotted">The values that the points are drawn at, NaN for none; for stacked series they are the sums.</param>
    /// <param name="own">The values of the points alone, whose percentages are taken.</param>
    /// <param name="spec">How to compute them.</param>
    /// <param name="units">What a number of the file is multiplied with for each point, or nothing for 1.</param>
    internal static ErrorAmounts Compute(ReadOnlySpan<double> plotted, ReadOnlySpan<double> own, ErrorBarSpec spec, ReadOnlySpan<double> units = default)
    {
        ArgumentNullException.ThrowIfNull(spec);
        double[] plus = new double[plotted.Length];
        double[] minus = new double[plotted.Length];
        double? center = null;
        double common = double.NaN;
        if (spec.ValueType is ErrorBarValueType.StandardDeviation or ErrorBarValueType.StandardError && GetDeviation(plotted) is var (mean, deviation, count))
        {
            bool isError = spec.ValueType == ErrorBarValueType.StandardError;
            common = isError ? deviation / Math.Sqrt(count) : spec.Value * deviation;
            center = isError ? null : mean;
        }

        for (int i = 0; i < plus.Length; i++)
        {
            double unit = i < units.Length ? units[i] : 1;
            (plus[i], minus[i]) = !double.IsFinite(plotted[i]) ? (double.NaN, double.NaN) : spec.ValueType switch
            {
                ErrorBarValueType.Fixed => (spec.Value * unit, spec.Value * unit),

                // The amount has the sign of the value: "plus" is away from 0.
                ErrorBarValueType.Percentage => (own[i] * spec.Value / 100, own[i] * spec.Value / 100),
                ErrorBarValueType.Custom => (Get(spec.Plus, i) * unit, Get(spec.Minus, i) * unit),
                _ => (common, common),
            };
        }

        return new ErrorAmounts(plus, minus, center);
    }

    private static double Get(IReadOnlyList<double> amounts, int point)
    {
        return amounts.Count == 1 ? amounts[0] : point < amounts.Count ? amounts[point] : double.NaN;
    }

    // Large numbers are made smaller by a power of two, so that their squares stay in range and no digit changes.
    private static (double Mean, double Deviation, int Count)? GetDeviation(ReadOnlySpan<double> values)
    {
        double largest = 0;
        int count = 0;
        foreach (double value in values)
        {
            if (double.IsFinite(value))
            {
                count++;
                largest = Math.Max(largest, Math.Abs(value));
            }
        }

        if (count < 2)
        {
            return null;
        }

        int exponent = largest > 0 ? Math.ILogB(largest) : 0;
        double mean = 0;
        foreach (double value in values)
        {
            mean += double.IsFinite(value) ? Math.ScaleB(value, -exponent) / count : 0;
        }

        double squares = 0;
        foreach (double value in values)
        {
            double distance = double.IsFinite(value) ? Math.ScaleB(value, -exponent) - mean : 0;
            squares += distance * distance;
        }

        return (Math.ScaleB(mean, exponent), Math.ScaleB(Math.Sqrt(squares / (count - 1)), exponent), count);
    }
}
