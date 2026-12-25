// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Resources;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Rendering.Scene;

/// <summary>Draws the paths of a shape, one command for each (FR-SCN-091, FR-SCN-092). The caller has pushed the transform of the shape.</summary>
internal static class ShapePathEmitter
{
    /// <summary>Fills the paths of a shape in their order.</summary>
    /// <param name="builder">The builder.</param>
    /// <param name="outline">The outline.</param>
    /// <param name="paintOf">
    /// Makes the paint for a mode, whose colors <see cref="PathFillModeColors"/> has changed. It is called once for each mode that occurs and
    /// returns <see langword="null"/> to draw nothing.
    /// </param>
    internal static void Fill(DisplayListBuilder builder, ShapeOutline outline, Func<PathFillMode, Paint?> paintOf)
    {
        Span<int> paints = stackalloc int[(int)PathFillMode.DarkenLess + 1];
        const int Unknown = -2;
        const int Nothing = -1;
        paints.Fill(Unknown);
        foreach (ShapePath path in outline.Paths)
        {
            if (path.Fill == PathFillMode.None || path.Path.IsEmpty)
            {
                continue;
            }

            ref int paint = ref paints[(int)path.Fill];
            if (paint == Unknown)
            {
                paint = paintOf(path.Fill) is { } made ? builder.AddPaint(made).Index : Nothing;
            }

            if (paint != Nothing)
            {
                builder.FillPath(builder.AddPath(path.Path), new PaintId(paint), ShapeOutline.FillRule);
            }
        }
    }

    /// <summary>Draws a line along the paths of a shape that have one.</summary>
    internal static void Stroke(DisplayListBuilder builder, ShapeOutline outline, StrokeId stroke, PaintId paint)
    {
        foreach (ShapePath path in outline.Paths)
        {
            if (path.IsStroked && !path.Path.IsEmpty)
            {
                builder.StrokePath(builder.AddPath(path.Path), stroke, paint);
            }
        }
    }
}
