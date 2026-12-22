// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Graphics.Paths;

namespace PowerSharp.Rendering.Charts;

/// <summary>The chart area (T17.03.01, FR-CHR-010, SR-CHR-001).</summary>
/// <param name="Area">All of the frame.</param>
/// <param name="Content">Where the title and the legend may be.</param>
/// <param name="Outline">The outline that is filled and drawn.</param>
internal sealed record ChartAreaLayout(ChartRect Area, ChartRect Content, Path Outline)
{
    // The control points of a quarter of a circle.
    private const float Kappa = 0.5522848f;

    internal static ChartAreaLayout Create(double width, double height, bool hasRoundedCorners, ChartLayoutParameters parameters)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        var area = new ChartRect(0, 0, width, height);
        double radius = hasRoundedCorners ? Math.Min(parameters.RoundedCornerRadius, Math.Min(width, height) / 2) : 0;
        return new ChartAreaLayout(area, area.Deflate(parameters.ChartAreaPadding), GetOutline(area, (float)radius));
    }

    internal static Path GetOutline(ChartRect rect, float radius = 0)
    {
        (float left, float top, float right, float bottom) = ((float)rect.X, (float)rect.Y, (float)rect.Right, (float)rect.Bottom);
        var builder = new PathBuilder();
        if (!(radius > 0))
        {
            return builder.MoveTo(new(left, top)).LineTo(new(right, top)).LineTo(new(right, bottom)).LineTo(new(left, bottom)).Close().ToPath();
        }

        float near = radius * (1 - Kappa);
        return builder
            .MoveTo(new Vector2(left + radius, top))
            .LineTo(new Vector2(right - radius, top))
            .CubicTo(new Vector2(right - near, top), new Vector2(right, top + near), new Vector2(right, top + radius))
            .LineTo(new Vector2(right, bottom - radius))
            .CubicTo(new Vector2(right, bottom - near), new Vector2(right - near, bottom), new Vector2(right - radius, bottom))
            .LineTo(new Vector2(left + radius, bottom))
            .CubicTo(new Vector2(left + near, bottom), new Vector2(left, bottom - near), new Vector2(left, bottom - radius))
            .LineTo(new Vector2(left, top + radius))
            .CubicTo(new Vector2(left, top + near), new Vector2(left + near, top), new Vector2(left + radius, top))
            .Close()
            .ToPath();
    }
}
