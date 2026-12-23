// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Graphics.Paths;

namespace PowerSharp.Rendering.Charts;

/// <summary>The lines from points to labels that are away from them (T17.17.04, FR-CHR-090, RR-CHR-201), as measured in PowerPoint.</summary>
internal static class LeaderLines
{
    // The line bends so far from the side of the box.
    private const double Elbow = 4.5;

    /// <summary>Gets the line from a place to a box, or <see langword="null"/> when the box is near.</summary>
    /// <param name="start">The place that the label belongs to.</param>
    /// <param name="box">The box of the label.</param>
    /// <param name="minDistance">The distance from which on there is a line.</param>
    internal static Path? Create(ChartPlace start, ChartRect box, double minDistance)
    {
        double left = Math.Max(0, Math.Max(box.X - start.X, start.X - box.Right));
        double top = Math.Max(0, Math.Max(box.Y - start.Y, start.Y - box.Bottom));
        if (Math.Sqrt((left * left) + (top * top)) <= minDistance)
        {
            return null;
        }

        PathBuilder path = new PathBuilder().MoveTo(start.ToVector());
        if (left == 0)
        {
            return path.LineTo(new((float)box.CenterX, (float)(start.Y < box.Y ? box.Y : box.Bottom))).ToPath();
        }

        bool isBefore = start.X < box.X;
        double side = isBefore ? box.X : box.Right;
        if (left > Elbow)
        {
            _ = path.LineTo(new((float)(side + (isBefore ? -Elbow : Elbow)), (float)box.CenterY));
        }

        return path.LineTo(new((float)side, (float)box.CenterY)).ToPath();
    }
}
