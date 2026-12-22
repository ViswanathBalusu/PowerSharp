// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Rendering.Charts;

/// <summary>A rectangle of the chart layout in points, relative to the top-left corner of the chart (spec 17 section 3.1).</summary>
internal readonly record struct ChartRect(double X, double Y, double Width, double Height)
{
    internal double Right => X + Width;

    internal double Bottom => Y + Height;

    internal double CenterX => X + (Width / 2);

    internal double CenterY => Y + (Height / 2);

    internal bool IsEmpty => !(Width > 0 && Height > 0);

    internal static ChartRect FromEdges(double left, double top, double right, double bottom)
    {
        return new ChartRect(left, top, Math.Max(0, right - left), Math.Max(0, bottom - top));
    }

    internal ChartRect Deflate(double distance)
    {
        return Deflate(new ChartInsets(distance, distance, distance, distance));
    }

    internal ChartRect Deflate(ChartInsets insets)
    {
        return FromEdges(X + insets.Left, Y + insets.Top, Right - insets.Right, Bottom - insets.Bottom);
    }

    /// <summary>Gets the largest square in the middle.</summary>
    internal ChartRect CenterSquare()
    {
        double side = Math.Min(Width, Height);
        return new ChartRect(CenterX - (side / 2), CenterY - (side / 2), side, side);
    }

    internal RectangleF ToRectangle()
    {
        return new RectangleF((float)X, (float)Y, (float)Width, (float)Height);
    }
}

/// <summary>Distances from the four sides of a rectangle in points.</summary>
internal readonly record struct ChartInsets(double Left, double Top, double Right, double Bottom);
