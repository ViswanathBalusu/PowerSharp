// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Rendering.Scene;

/// <summary>Makes the paints of path gradients (FR-SCN-094, FR-SCN-095, spec 24 section 6.4).</summary>
internal static class PathGradientMapper
{
    // A focus on the end circle leaves half of the plane without a color and makes the equation of the circles degenerate, so that rounding
    // decides what is drawn. The end circle is therefore a little larger than the distance to the focus.
    private const float Margin = 1 + (1f / 4096);

    /// <summary>Gets the paint of a path gradient.</summary>
    /// <param name="fill">The gradient.</param>
    /// <param name="shading">Its shading.</param>
    /// <param name="stops">Its stops.</param>
    /// <param name="rotation">Where the fill lies.</param>
    /// <param name="addBoundary">Adds the outline of the fill box to the display list, in the space of the box; only a gradient that follows the shape calls it.</param>
    internal static Paint Map(GradientFill fill, PathShading shading, GradientStops stops, in FillRotation rotation, Func<PathId> addBoundary)
    {
        if (shading.Kind is not (PathShadeKind.Circle or PathShadeKind.Rectangle))
        {
            // PowerPoint turns this one with the shape in any case and does not use the tile rectangle.
            PaintFrame shape = rotation.GetFrame(rotateWithShape: true);
            return new ShapeGradientPaint(addBoundary(), GradientBox.Focus(shape.Box, shading.FocusRect), stops, transform: shape.Transform);
        }

        PaintFrame frame = rotation.GetFrame(fill.RotateWithShape ?? true);
        RectangleF box = GradientBox.Tile(frame.Box, fill.TileRect);
        return shading.Kind == PathShadeKind.Rectangle
            ? new RectGradientPaint(GradientBox.Focus(box, shading.FocusRect), box, stops, transform: frame.Transform)
            : Circle(box, GradientBox.FocusPoint(box, shading.FocusRect), stops, frame.Transform);
    }

    // The circles run from the focus point to the circle around the box; their centers move from the focus to the center of the box.
    private static RadialGradientPaint Circle(RectangleF box, PointF focus, GradientStops stops, Matrix3x2 transform)
    {
        var center = new PointF(box.X + (box.Width / 2), box.Y + (box.Height / 2));
        float radius = MathF.Sqrt((box.Width * box.Width) + (box.Height * box.Height)) / 2;
        float distance = Vector2.Distance(new(focus.X, focus.Y), new(center.X, center.Y));
        return new RadialGradientPaint(focus, 0, center, Math.Max(radius, distance * Margin), stops, transform: transform);
    }
}