// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Animation;

/// <summary>Conversions between the milliseconds of the engine and <see cref="TimeSpan"/>.</summary>
internal static class TimelineTime
{
    // Parts of a millisecond, a power of two: sums of such times are exact, so that the end of an effect and the same moment counted in another way are equal.
    private const double Parts = 1024;

    /// <summary>Puts a time on the grid on which everything happens, which is about a microsecond fine.</summary>
    /// <param name="milliseconds">The time.</param>
    /// <returns>The time on the grid.</returns>
    public static double Snap(double milliseconds)
    {
        return Math.Round(milliseconds * Parts) / Parts;
    }

    /// <summary>Converts milliseconds; what a time span cannot hold is cut off.</summary>
    /// <param name="milliseconds">The time.</param>
    /// <returns>The time span.</returns>
    public static TimeSpan ToTimeSpan(double milliseconds)
    {
        double ticks = Math.Round(milliseconds * TimeSpan.TicksPerMillisecond);
        return ticks >= long.MaxValue ? TimeSpan.MaxValue : ticks <= 0 ? TimeSpan.Zero : new TimeSpan((long)ticks);
    }
}
