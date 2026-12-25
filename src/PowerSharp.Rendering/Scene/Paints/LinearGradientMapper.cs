// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Paints;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Rendering.Scene;

/// <summary>Makes the paints of linear gradients (FR-SCN-094, spec 24 section 6.4).</summary>
internal static class LinearGradientMapper
{
    /// <summary>Gets the paint of a linear gradient, or of one that declares no shading, which runs from left to right (FR-FMT-027).</summary>
    /// <param name="fill">The gradient.</param>
    /// <param name="stops">Its stops.</param>
    /// <param name="rotation">Where the fill lies.</param>
    internal static LinearGradientPaint Map(GradientFill fill, GradientStops stops, in FillRotation rotation)
    {
        var shading = fill.Shading as LinearShading;
        PaintFrame frame = rotation.GetFrame(fill.RotateWithShape ?? true);
        RectangleF box = GradientBox.Tile(frame.Box, fill.TileRect);
        (double sin, double cos) = shading?.Angle.SinCos() ?? (0, 1);

        // PowerPoint repeats a tile that does not cover the box as its mirror image, whatever the flip says.
        ExtendMode extend = box.Contains(frame.Box) ? ExtendMode.Pad : ExtendMode.Reflect;
        if (shading?.Scaled != true)
        {
            double length = (box.Width * Math.Abs(cos)) + (box.Height * Math.Abs(sin));
            (PointF start, PointF end) = Axis(box.X + (box.Width / 2.0), box.Y + (box.Height / 2.0), cos, sin, length);
            return new LinearGradientPaint(start, end, stops, extend, transform: frame.Transform);
        }

        // The direction is that of a square, which the transform stretches to the box.
        (PointF first, PointF last) = Axis(0.5, 0.5, cos, sin, Math.Abs(cos) + Math.Abs(sin));
        var stretch = new Matrix3x2(box.Width, 0, 0, box.Height, box.X, box.Y);
        return new LinearGradientPaint(first, last, stops, extend, transform: stretch * frame.Transform);
    }

    private static (PointF Start, PointF End) Axis(double x, double y, double cos, double sin, double length)
    {
        double dx = cos * length / 2;
        double dy = sin * length / 2;
        return (new PointF((float)(x - dx), (float)(y - dy)), new PointF((float)(x + dx), (float)(y + dy)));
    }
}
