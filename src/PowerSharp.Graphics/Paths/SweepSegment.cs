// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Graphics.Paths;

/// <summary>
/// A segment of <see cref="SweepLine"/> in canonical form: its start comes before its end in the order of x, then y.
/// </summary>
/// <param name="X0">The x coordinate of the start, in grid units.</param>
/// <param name="Y0">The y coordinate of the start.</param>
/// <param name="X1">The x coordinate of the end.</param>
/// <param name="Y1">The y coordinate of the end.</param>
/// <param name="Weight">The number of input edges that run from the start to the end, minus those that run the other way.</param>
internal readonly record struct SweepSegment(int X0, int Y0, int X1, int Y1, int Weight)
{
    /// <summary>Gets a value indicating whether the segment runs along y.</summary>
    public bool IsVertical => X0 == X1;

    /// <summary>Gets twice the signed area of the triangle of the segment and a point: positive when the point is left of the segment, which is above it unless it is vertical. At most 2^62 in magnitude.</summary>
    public long Side(long x, long y)
    {
        return (((long)X1 - X0) * (y - Y0)) - (((long)Y1 - Y0) * (x - X0));
    }

    /// <summary>Compares two segments by the points where they start.</summary>
    public static int CompareStarts(SweepSegment a, SweepSegment b)
    {
        return a.X0 != b.X0 ? a.X0.CompareTo(b.X0) : a.Y0.CompareTo(b.Y0);
    }

    /// <summary>Finds the crossing of two segments when it lies inside both of them and they are not collinear.</summary>
    /// <param name="s">The first segment.</param>
    /// <param name="t">The second segment.</param>
    /// <param name="crossing">Receives the crossing, rounded to the grid with halves toward +infinity.</param>
    /// <param name="ceiling">Receives the smallest whole x at or after the exact crossing.</param>
    /// <param name="isExact">Receives whether the x coordinate of the exact crossing is that whole number.</param>
    /// <returns>Whether there is such a crossing.</returns>
    public static bool TryCross(in SweepSegment s, in SweepSegment t, out GridPoint crossing, out int ceiling, out bool isExact)
    {
        crossing = default;
        ceiling = 0;
        isExact = false;
        long d1 = t.Side(s.X0, s.Y0);
        long d2 = t.Side(s.X1, s.Y1);
        if (d1 == 0 || d2 == 0 || (d1 > 0) == (d2 > 0))
        {
            return false;
        }

        long d3 = s.Side(t.X0, t.Y0);
        long d4 = s.Side(t.X1, t.Y1);
        if (d3 == 0 || d4 == 0 || (d3 > 0) == (d4 > 0))
        {
            return false;
        }

        // The crossing is a + (b − a)·u/v with u = cross(c − a, d − c) and v = cross(b − a, d − c); 0 < u/v < 1 here.
        long ex = (long)t.X1 - t.X0;
        long ey = (long)t.Y1 - t.Y0;
        long dx = (long)s.X1 - s.X0;
        long dy = (long)s.Y1 - s.Y0;
        long u = (((long)t.X0 - s.X0) * ey) - (((long)t.Y0 - s.Y0) * ex);
        long v = (dx * ey) - (dy * ex);
        if (v < 0)
        {
            u = -u;
            v = -v;
        }

        long stepX;
        long stepY;
        long whole;
        if (v < (1L << 60) / Math.Max(dx, Math.Abs(dy)))
        {
            // 0 < u < v, so every product stays below 2^62.
            stepX = FloorDivide((2 * dx * u) + v, 2 * v);
            stepY = FloorDivide((2 * dy * u) + v, 2 * v);
            whole = FloorDivide(dx * u, v);
            isExact = whole * v == dx * u;
        }
        else
        {
            Int128 x = (Int128)dx * u;
            Int128 y = (Int128)dy * u;
            stepX = (long)FloorDivide((2 * x) + v, 2 * (Int128)v);
            stepY = (long)FloorDivide((2 * y) + v, 2 * (Int128)v);
            whole = (long)FloorDivide(x, v);
            isExact = (Int128)whole * v == x;
        }

        crossing = new GridPoint((int)(s.X0 + stepX), (int)(s.Y0 + stepY));
        ceiling = (int)(s.X0 + whole + (isExact ? 0 : 1));
        return true;
    }

    private static long FloorDivide(long n, long d)
    {
        long quotient = n / d;
        return n < 0 && quotient * d != n ? quotient - 1 : quotient;
    }

    private static Int128 FloorDivide(Int128 n, Int128 d)
    {
        Int128 quotient = n / d;
        return n < 0 && quotient * d != n ? quotient - 1 : quotient;
    }
}
