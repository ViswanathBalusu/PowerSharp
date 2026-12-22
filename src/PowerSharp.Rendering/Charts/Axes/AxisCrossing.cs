// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Charts;

namespace PowerSharp.Rendering.Charts.Axes;

/// <summary>Where an axis meets the axis that it crosses (spec 17 section 6.3.8).</summary>
internal static class AxisCrossing
{
    /// <summary>Gets the value on a value or date axis where another axis crosses it.</summary>
    /// <param name="crosses">The rule of the axis that crosses (<c>c:crosses</c>).</param>
    /// <param name="crossesAt">The value for <see cref="AxisCrosses.Value"/> (<c>c:crossesAt</c>).</param>
    /// <param name="crossed">The scale of the axis that is crossed.</param>
    internal static double OnValues(AxisCrosses crosses, double? crossesAt, AxisScale crossed)
    {
        ArgumentNullException.ThrowIfNull(crossed);
        return crosses switch
        {
            AxisCrosses.Minimum => crossed.Minimum,
            AxisCrosses.Maximum => crossed.Maximum,
            AxisCrosses.Value when crossesAt is { } value && !double.IsNaN(value) => Clamp(value, crossed),

            // Zero has no place on a logarithmic or a date axis, and Clamp puts it at the near end of a linear one that does not reach it.
            _ => crossed.LogBase is null && crossed.BaseTimeUnit is null ? Clamp(0, crossed) : crossed.Minimum,
        };
    }

    /// <summary>Gets the category of a text axis where another axis crosses it.</summary>
    /// <param name="crosses">The rule of the axis that crosses (<c>c:crosses</c>).</param>
    /// <param name="crossesAt">The 1-based category for <see cref="AxisCrosses.Value"/> (<c>c:crossesAt</c>).</param>
    /// <param name="count">The number of categories.</param>
    internal static CategoryCrossing OnCategories(AxisCrosses crosses, double? crossesAt, int count)
    {
        int last = Math.Max(count, 1);
        return crosses switch
        {
            AxisCrosses.Maximum => new CategoryCrossing(last, true),
            AxisCrosses.Value when crossesAt is { } value && !double.IsNaN(value) => new CategoryCrossing((int)Math.Clamp(value, 1, last), false),
            _ => new CategoryCrossing(1, false),
        };
    }

    /// <summary>Gets the side of the plot area that an axis is on when nothing else decides it: the side of the file, for an axis whose crossing axis is deleted or missing (SR-CHR-012).</summary>
    /// <param name="position">The side in the file (<c>c:axPos</c>).</param>
    /// <param name="hasCrossingAxis">Whether the crossing axis exists and is not deleted.</param>
    /// <returns>The side, or <see langword="null"/> when the crossing decides.</returns>
    internal static AxisPosition? FallbackSide(AxisPosition position, bool hasCrossingAxis)
    {
        return hasCrossingAxis ? null : position;
    }

    private static double Clamp(double value, AxisScale scale)
    {
        return Math.Clamp(value, scale.Minimum, scale.Maximum);
    }
}
