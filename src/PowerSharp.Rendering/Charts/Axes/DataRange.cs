// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Rendering.Charts.Axes;

/// <summary>The smallest and the largest plotted value of an axis.</summary>
/// <param name="Minimum">The smallest value.</param>
/// <param name="Maximum">The largest value.</param>
internal readonly record struct DataRange(double Minimum, double Maximum)
{
    /// <summary>The largest size of a value that is plotted (spec 17 section 8.3).</summary>
    internal const double MaxMagnitude = 1e307;

    /// <summary>Gets a value indicating whether a value takes part in scaling and drawing.</summary>
    internal static bool IsPlottable(double value)
    {
        return Math.Abs(value) <= MaxMagnitude;
    }

    /// <summary>Gets the range of the plottable values, or <see langword="null"/> when there are none.</summary>
    internal static DataRange? Of(ReadOnlySpan<double> values)
    {
        DataRange? range = null;
        foreach (double value in values)
        {
            range = Include(range, value);
        }

        return range;
    }

    /// <summary>Gets the range that covers both, where <see langword="null"/> is an empty one.</summary>
    internal static DataRange? Union(DataRange? first, DataRange? second)
    {
        return first is { } a && second is { } b
            ? new DataRange(Math.Min(a.Minimum, b.Minimum), Math.Max(a.Maximum, b.Maximum))
            : first ?? second;
    }

    /// <summary>Gets the range with one more value; a value that is not plottable changes nothing.</summary>
    internal static DataRange? Include(DataRange? range, double value)
    {
        return IsPlottable(value) ? Union(range, new DataRange(value, value)) : range;
    }
}
