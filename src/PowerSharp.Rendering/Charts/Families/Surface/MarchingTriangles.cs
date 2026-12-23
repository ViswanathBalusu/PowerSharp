// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Rendering.Charts;

/// <summary>A point of a value grid.</summary>
internal readonly record struct SurfacePoint(double X, double Y, double Value);

/// <summary>The part of a cell half that lies in one band.</summary>
/// <param name="Band">The band.</param>
/// <param name="Points">The corners in order.</param>
/// <param name="Diagonal">The index of the corner from which an edge goes along the inner side of the cell, or -1.</param>
internal readonly record struct SurfacePiece(int Band, SurfacePoint[] Points, int Diagonal)
{
    /// <summary>Gets the area, positive when the corners run from the X axis to the Y axis.</summary>
    internal double GetArea()
    {
        double sum = 0;
        for (int i = 1; i + 1 < Points.Length; i++)
        {
            sum += ((Points[i].X - Points[0].X) * (Points[i + 1].Y - Points[0].Y)) - ((Points[i + 1].X - Points[0].X) * (Points[i].Y - Points[0].Y));
        }

        return sum / 2;
    }
}

/// <summary>Cuts the cells of a value grid at the bounds of bands (T17.13.02, RR-CHR-120).</summary>
/// <param name="bounds">The values between two bands, ascending. The first band has no lower end and the last one no upper end.</param>
internal sealed class MarchingTriangles(double[] bounds)
{
    // Kept from triangle to triangle. One cutter serves one layout.
    private readonly List<(SurfacePoint Point, int Side)> _outline = [];
    private readonly List<SurfacePoint> _corners = [];

    /// <summary>Gets the band of a value; one that is a bound belongs to the band above it.</summary>
    internal int GetBand(double value)
    {
        int index = Array.BinarySearch(bounds, value);
        return index >= 0 ? index + 1 : ~index;
    }

    /// <summary>Splits a cell into two triangles, whose corners run in the same direction.</summary>
    /// <returns>The triangles; the last side of the first and the first side of the second are the common one.</returns>
    /// <remarks>The common side joins the two opposite corners with the larger sum, as measured in PowerPoint.</remarks>
    internal static (SurfacePoint[] First, SurfacePoint[] Second) Split(SurfacePoint a, SurfacePoint b, SurfacePoint c, SurfacePoint d)
    {
        return (a.Value / 2) + (c.Value / 2) >= (b.Value / 2) + (d.Value / 2) ? ([a, b, c], [a, c, d]) : ([b, c, d], [b, d, a]);
    }

    /// <summary>Gets the number of pieces that a triangle has at most.</summary>
    internal int CountPieces(ReadOnlySpan<SurfacePoint> triangle)
    {
        int least = int.MaxValue;
        int most = 0;
        foreach (SurfacePoint corner in triangle)
        {
            int band = GetBand(corner.Value);
            (least, most) = (Math.Min(least, band), Math.Max(most, band));
        }

        return most - least + 1;
    }

    /// <summary>Cuts a triangle.</summary>
    /// <param name="triangle">The corners.</param>
    /// <param name="diagonal">The side, by its first corner, that is inside of the cell.</param>
    /// <param name="pieces">Gets the pieces, from the lowest band to the highest.</param>
    internal void Cut(ReadOnlySpan<SurfacePoint> triangle, int diagonal, List<SurfacePiece> pieces)
    {
        ArgumentNullException.ThrowIfNull(pieces);

        // All points of the outline are computed once, so that the pieces on both sides of a bound have the same.
        List<(SurfacePoint Point, int Side)> outline = _outline;
        outline.Clear();
        int least = int.MaxValue;
        int most = 0;
        for (int side = 0; side < triangle.Length; side++)
        {
            SurfacePoint from = triangle[side];
            outline.Add((from, side));
            AddCrossings(from, triangle[(side + 1) % triangle.Length], side, outline);
            int band = GetBand(from.Value);
            (least, most) = (Math.Min(least, band), Math.Max(most, band));
        }

        for (int band = least; band <= most; band++)
        {
            double low = band == 0 ? double.NegativeInfinity : bounds[band - 1];
            double high = band == bounds.Length ? double.PositiveInfinity : bounds[band];
            List<SurfacePoint> points = _corners;
            points.Clear();
            int inner = -1;
            for (int i = 0; i < outline.Count; i++)
            {
                (SurfacePoint point, int side) = outline[i];
                if (point.Value < low || point.Value > high)
                {
                    continue;
                }

                SurfacePoint next = outline[(i + 1) % outline.Count].Point;
                inner = side == diagonal && next.Value >= low && next.Value <= high ? points.Count : inner;
                points.Add(point);
            }

            if (points.Count > 2)
            {
                pieces.Add(new SurfacePiece(band, [.. points], inner));
            }
        }
    }

    // Both triangles at a side compute its points from the same end.
    private void AddCrossings(SurfacePoint from, SurfacePoint to, int side, List<(SurfacePoint Point, int Side)> outline)
    {
        bool isRising = from.Value < to.Value;
        (SurfacePoint low, SurfacePoint high) = isRising ? (from, to) : (to, from);
        int first = GetBand(low.Value);
        int last = GetBand(high.Value) - 1;
        last = last >= 0 && last < bounds.Length && bounds[last] >= high.Value ? last - 1 : last;
        for (int i = 0; i <= last - first; i++)
        {
            double bound = bounds[isRising ? first + i : last - i];
            double share = ((bound / 2) - (low.Value / 2)) / ((high.Value / 2) - (low.Value / 2));
            outline.Add((new SurfacePoint(low.X + ((high.X - low.X) * share), low.Y + ((high.Y - low.Y) * share), bound), side));
        }
    }
}
