// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Rendering.Charts;

/// <summary>
/// The squarified layout of a treemap level (T17.19.02, spec 17 section 6.11.1) as PowerPoint 16.0 build 20625 does it: a tile joins the row at the shorter side as long as the width of the last tile of the row
/// divided by its height comes closer to 1. That decided all 151 rows of 24 treemaps that were measured; the worst ratio of the row, the rule of Bruls et al., decided 124 of them.
/// </summary>
internal static class Squarifier
{
    /// <summary>Divides a rectangle into tiles.</summary>
    internal static void Divide(ReadOnlySpan<double> sizes, RectD bounds, Span<RectD> result)
    {
        double scale = 0;
        foreach (double size in sizes)
        {
            scale = Math.Max(scale, Clean(size));
        }

        // Sums of scaled sizes stay finite.
        double left = 0;
        int count = 0;
        foreach (double size in sizes)
        {
            left += scale > 0 ? Clean(size) / scale : 0;
            count += Clean(size) > 0 ? 1 : 0;
        }

        (double x, double y, double right, double bottom) = (bounds.X, bounds.Y, bounds.X + bounds.Width, bounds.Y + bounds.Height);
        if (!(left > 0 && bounds.Width > 0 && bounds.Height > 0))
        {
            result[..sizes.Length].Fill(new RectD(x, y, 0, 0));
            return;
        }

        for (int first = 0; first < sizes.Length;)
        {
            double width = right - x;
            double height = bottom - y;
            double side = Math.Min(width, height);

            // The area of a scaled size; what is left of the rectangle belongs to what is left of the sizes.
            double factor = left > 0 ? width * height / left : 0;
            bool isColumn = width >= height;
            (double sum, double best) = (0, double.PositiveInfinity);
            int end = first;
            int inRow = 0;
            for (; end < sizes.Length; end++)
            {
                double area = Clean(sizes[end]) / scale * factor;
                if (area <= 0)
                {
                    continue;
                }

                // Along the shorter side the tile is as long as its share of the row, and across as thick as the row.
                double across = (sum + area) / side;
                double along = area / across;
                double distance = Math.Abs((isColumn ? across / along : along / across) - 1);
                if (distance > best)
                {
                    break;
                }

                inRow++;
                (sum, best) = (sum + area, distance);
            }

            double thickness = side > 0 ? sum / side : 0;
            count -= inRow;
            double far = count == 0 ? isColumn ? right : bottom : Math.Min((isColumn ? x : y) + thickness, isColumn ? right : bottom);
            double place = isColumn ? y : x;
            double stop = isColumn ? bottom : right;
            double used = 0;
            for (int i = first; i < end; i++)
            {
                double size = Clean(sizes[i]) / scale;
                used += size * factor;
                inRow -= size * factor > 0 ? 1 : 0;

                // The last tile ends at the edge, whatever was lost to rounding.
                double next = size <= 0 ? place : inRow == 0 ? stop : Math.Min((isColumn ? y : x) + (sum > 0 ? used / sum * (stop - (isColumn ? y : x)) : 0), stop);
                result[i] = isColumn ? new RectD(x, place, size > 0 ? far - x : 0, next - place) : new RectD(place, y, next - place, size > 0 ? far - y : 0);
                place = next;
                left -= size;
            }

            (x, y) = isColumn ? (far, y) : (x, far);
            first = end;
        }
    }

    private static double Clean(double size)
    {
        return double.IsFinite(size) && size > 0 ? size : 0;
    }

}
