// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using PowerSharp.Charts;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Paths;

namespace PowerSharp.Rendering.Charts;

/// <summary>The symbols of points (T17.13.04, spec 17 section 6.9.12), as measured in PowerPoint.</summary>
internal static class MarkerGeometry
{
    // The share of a quarter of a circle at which its control points are.
    private const float Kappa = 0.5522848f;

    // The thickness of a dash and a dot as a share of the size.
    private const float BarShare = 0.2f;

    /// <summary>Makes the path of a symbol around the origin.</summary>
    /// <param name="symbol">The symbol; one that is not known is a square, as a picture is.</param>
    /// <param name="size">The size in points.</param>
    internal static Path Create(MarkerSymbol symbol, float size)
    {
        float half = size / 2;
        float bar = size * BarShare / 2;
        var path = new PathBuilder();
        switch (symbol)
        {
            case MarkerSymbol.None:
                return path.ToPath();
            case MarkerSymbol.Circle:
                float near = half * Kappa;
                return path
                    .MoveTo(new(half, 0))
                    .CubicTo(new(half, near), new(near, half), new(0, half))
                    .CubicTo(new(-near, half), new(-half, near), new(-half, 0))
                    .CubicTo(new(-half, -near), new(-near, -half), new(0, -half))
                    .CubicTo(new(near, -half), new(half, -near), new(half, 0))
                    .Close().ToPath();
            case MarkerSymbol.Diamond:
                return path.MoveTo(new(0, -half)).LineTo(new(half, 0)).LineTo(new(0, half)).LineTo(new(-half, 0)).Close().ToPath();
            case MarkerSymbol.Triangle:
                return path.MoveTo(new(0, -half)).LineTo(new(half, half)).LineTo(new(-half, half)).Close().ToPath();
            case MarkerSymbol.X:
                return Cross(path, half).ToPath();
            case MarkerSymbol.Star:
                return Cross(path, half).MoveTo(new(0, -half)).LineTo(new(0, half)).ToPath();
            case MarkerSymbol.Plus:
                return path.MoveTo(new(0, -half)).LineTo(new(0, half)).MoveTo(new(-half, 0)).LineTo(new(half, 0)).ToPath();
            case MarkerSymbol.Dash:
                return Box(-half, -bar, half, bar);
            case MarkerSymbol.Dot:

                // PowerPoint draws the right half of a dash.
                return Box(0, -bar, half, bar);
            default:
                return Box(-half, -half, half, half);
        }
    }

    /// <summary>Draws the symbol of a point.</summary>
    /// <param name="scene">The drawing.</param>
    /// <param name="marker">The symbol.</param>
    /// <param name="position">Its middle.</param>
    /// <param name="drawnSize">The size where it is not that of the symbol, as in a legend.</param>
    internal static void Draw(ChartScene scene, PlottedMarker marker, Vector2 position, float? drawnSize = null)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(marker);
        float size = drawnSize ?? marker.Size;
        ChartElementStyle style = marker.Style;
        if (ChartAutomaticFormat.IsStroked(marker.Symbol))
        {
            // A fill makes no difference to the lines: it is a square behind them, with an edge of its own color as thick as they are.
            if (style.Fill is { } fill and not NoFill)
            {
                LineProperties edge = style.Line is { Fill: not (null or NoFill) } line ? line : ChartDecorationFormat.Hairline;
                ChartFormatCache.Draw(scene, Get(scene, MarkerSymbol.Square, size), position, new ChartElementStyle(fill, new LineProperties(edge.Width, fill: fill)));
            }

            style = style with { Fill = null };
        }

        ChartFormatCache.Draw(scene, Get(scene, marker.Symbol, size), position, style);
    }

    private static Path Get(ChartScene scene, MarkerSymbol symbol, float size)
    {
        return scene.Formats.GetPath((symbol, size), static key => Create(key.symbol, key.size));
    }

    private static PathBuilder Cross(PathBuilder path, float half)
    {
        return path.MoveTo(new(-half, -half)).LineTo(new(half, half)).MoveTo(new(-half, half)).LineTo(new(half, -half));
    }

    private static Path Box(float left, float top, float right, float bottom)
    {
        return ChartAreaLayout.GetOutline(ChartRect.FromEdges(left, top, right, bottom));
    }
}
