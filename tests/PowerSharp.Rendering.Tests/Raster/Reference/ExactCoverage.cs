// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Rendering.Tests.Raster.Reference;

/// <summary>
/// The double-precision coverage reference (TR-RAS-001, T25.14.01): a polygon clipped against each pixel square with Sutherland–Hodgman.
/// The signed area of the clipped polygon is the integral of the winding number over the pixel, also for a polygon that overlaps itself.
/// </summary>
internal static class ExactCoverage
{
    /// <summary>Gets the signed area of the polygon inside the square [x, x + 1] × [y, y + 1].</summary>
    internal static double SignedArea(IReadOnlyList<(double X, double Y)> polygon, int x, int y)
    {
        List<(double X, double Y)> clipped = Clip(polygon, 0, x, 1);
        clipped = Clip(clipped, 0, x + 1, -1);
        clipped = Clip(clipped, 1, y, 1);
        clipped = Clip(clipped, 1, y + 1, -1);
        double twice = 0;
        for (int i = 0; i < clipped.Count; i++)
        {
            (double X, double Y) p = clipped[i];
            (double X, double Y) q = clipped[(i + 1) % clipped.Count];
            twice += ((p.X - x) * (q.Y - y)) - ((q.X - x) * (p.Y - y));
        }

        return twice / 2;
    }

    /// <summary>
    /// Gets the signed area of every pixel of a width × height grid. Only the pixels that an edge passes through are clipped; the others
    /// are wholly inside or outside and take the winding number of their centre.
    /// </summary>
    internal static double[] Grid(IReadOnlyList<(double X, double Y)> polygon, int width, int height)
    {
        bool[] touched = new bool[width * height];
        for (int i = 0; i < polygon.Count; i++)
        {
            (double X, double Y) p = polygon[i];
            (double X, double Y) q = polygon[(i + 1) % polygon.Count];
            int steps = (int)Math.Ceiling(Math.Max(Math.Abs(q.X - p.X), Math.Abs(q.Y - p.Y)) * 2) + 1;
            for (int s = 0; s <= steps; s++)
            {
                double t = (double)s / steps;
                int cx = (int)Math.Floor(p.X + ((q.X - p.X) * t));
                int cy = (int)Math.Floor(p.Y + ((q.Y - p.Y) * t));

                // Steps of half a pixel: the neighbours take in every pixel that the edge passes between two of them.
                for (int y = Math.Max(0, cy - 1); y <= Math.Min(height - 1, cy + 1); y++)
                {
                    for (int x = Math.Max(0, cx - 1); x <= Math.Min(width - 1, cx + 1); x++)
                    {
                        touched[(y * width) + x] = true;
                    }
                }
            }
        }

        double[] areas = new double[width * height];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                int i = (y * width) + x;

                // No edge lies between the centres of two untouched neighbours, so their winding numbers are equal.
                areas[i] = touched[i] ? SignedArea(polygon, x, y)
                    : x > 0 && !touched[i - 1] ? areas[i - 1]
                    : Winding(polygon, x + 0.5, y + 0.5);
            }
        }

        return areas;
    }

    /// <summary>Gets the winding number of a point.</summary>
    internal static int Winding(IReadOnlyList<(double X, double Y)> polygon, double x, double y)
    {
        int winding = 0;
        for (int i = 0; i < polygon.Count; i++)
        {
            (double X, double Y) p = polygon[i];
            (double X, double Y) q = polygon[(i + 1) % polygon.Count];
            if ((p.Y <= y) != (q.Y <= y) && p.X + ((y - p.Y) / (q.Y - p.Y) * (q.X - p.X)) > x)
            {
                winding += q.Y > p.Y ? 1 : -1;
            }
        }

        return winding;
    }

    /// <summary>The coverage of spec 25 section 6.3 step 5 from a signed area.</summary>
    internal static double Coverage(double signedArea, bool evenOdd)
    {
        double a = Math.Abs(signedArea);
        if (!evenOdd)
        {
            return Math.Min(1.0, a);
        }

        double f = a % 2.0;
        return f <= 1.0 ? f : 2.0 - f;
    }

    // Keeps the part where sign * (coordinate[axis] - bound) >= 0.
    private static List<(double X, double Y)> Clip(IReadOnlyList<(double X, double Y)> polygon, int axis, double bound, int sign)
    {
        var output = new List<(double X, double Y)>(polygon.Count + 4);
        for (int i = 0; i < polygon.Count; i++)
        {
            (double X, double Y) p = polygon[i];
            (double X, double Y) q = polygon[(i + 1) % polygon.Count];
            double dp = sign * ((axis == 0 ? p.X : p.Y) - bound);
            double dq = sign * ((axis == 0 ? q.X : q.Y) - bound);
            if (dp >= 0)
            {
                output.Add(p);
            }

            if ((dp >= 0) != (dq >= 0))
            {
                double t = dp / (dp - dq);
                output.Add((p.X + ((q.X - p.X) * t), p.Y + ((q.Y - p.Y) * t)));
            }
        }

        return output;
    }
}
