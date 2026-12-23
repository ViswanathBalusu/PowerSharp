// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;

namespace PowerSharp.Rendering.Charts;

/// <summary>The curve through the points of a smoothed line (T17.11.02, spec 17 section 6.9.2), as measured in PowerPoint.</summary>
internal static class ChartSpline
{
    // A control point is at most this share of the segment away from its end.
    private const double MaxReach = 0.5;

    /// <summary>Gets the control points of the segment between two points.</summary>
    /// <param name="before">The point before the first one; see <see cref="GetMissing"/>.</param>
    /// <param name="start">The first point.</param>
    /// <param name="end">The second point.</param>
    /// <param name="after">The point after the second one.</param>
    /// <param name="tension">The share of the distance of the two neighbours of a point that its control points are away from it.</param>
    internal static (Vector2 First, Vector2 Second) GetControls(Vector2 before, Vector2 start, Vector2 end, Vector2 after, double tension)
    {
        Vector2 leave = (end - before) * (float)tension;
        Vector2 arrive = (after - start) * (float)tension;
        double reach = Math.Max(leave.Length(), arrive.Length());
        double limit = MaxReach * (end - start).Length();
        float scale = reach > limit ? (float)(limit / reach) : 1;
        return (start + (leave * scale), end - (arrive * scale));
    }

    /// <summary>Gets the neighbour that a point at the end of a line does not have: at the end of the series it is the mirror image of the other neighbour, at a blank the point itself.</summary>
    internal static Vector2 GetMissing(Vector2 point, Vector2 other, bool isSeriesEnd)
    {
        return isSeriesEnd ? point + point - other : point;
    }
}
