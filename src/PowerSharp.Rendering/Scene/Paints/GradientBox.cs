// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Rendering.Scene;

/// <summary>The rectangles of a gradient (spec 24 section 6.4).</summary>
internal static class GradientBox
{
    /// <summary>Gets the rectangle that the gradient is computed in: the fill box inset by <c>a:tileRect</c>, whose negative insets extend it.</summary>
    /// <remarks>Insets that leave nothing are ignored.</remarks>
    internal static RectangleF Tile(RectangleF box, RelativeRect? tile)
    {
        if (tile is not { } insets)
        {
            return box;
        }

        var result = RectangleF.FromEdges(
            box.X + (box.Width * Fraction(insets.Left)),
            box.Y + (box.Height * Fraction(insets.Top)),
            box.X + (box.Width * (1 - Fraction(insets.Right))),
            box.Y + (box.Height * (1 - Fraction(insets.Bottom))));
        return result.Width > 0 && result.Height > 0 ? result : box;
    }

    /// <summary>Gets the rectangle where the first stop lies: the insets of <c>a:fillToRect</c> in the fill box, or one point of it when the insets meet or cross.</summary>
    /// <remarks>Measured in PowerPoint: the insets count from the fill box also when a tile rectangle is declared, and where they cross the left and the top one decide.</remarks>
    internal static RectangleF Focus(RectangleF box, RelativeRect? focus)
    {
        RelativeRect insets = focus.GetValueOrDefault();
        (float left, float right) = Span(Fraction(insets.Left), Fraction(insets.Right));
        (float top, float bottom) = Span(Fraction(insets.Top), Fraction(insets.Bottom));
        float x = box.X + (box.Width * left);
        float y = box.Y + (box.Height * top);
        return new RectangleF(x, y, box.Width * (right - left), box.Height * (bottom - top));
    }

    /// <summary>Gets the point that divides the box as the two insets of each axis do, or the left and top inset where they cross; without insets it is the center.</summary>
    internal static PointF FocusPoint(RectangleF box, RelativeRect? focus)
    {
        RelativeRect insets = focus.GetValueOrDefault();
        return new PointF(
            box.X + (box.Width * Divide(Fraction(insets.Left), Fraction(insets.Right))),
            box.Y + (box.Height * Divide(Fraction(insets.Top), Fraction(insets.Bottom))));
    }

    private static (float Start, float End) Span(float start, float end)
    {
        if (start + end < 1)
        {
            return (start, 1 - end);
        }

        return (start, start);
    }

    private static float Divide(float start, float end)
    {
        float sum = start + end;
        return sum == 0 ? 0.5f : sum < 1 ? Math.Clamp(start / sum, 0, 1) : start;
    }

    private static float Fraction(Ratio value)
    {
        return (float)value.ToFraction();
    }
}
