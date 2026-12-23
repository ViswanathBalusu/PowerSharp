// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Rendering.Charts;

/// <summary>The box of a solid in a chart, or the room between two of its places.</summary>
internal readonly record struct SceneCell(double X1, double X2, double Y1, double Y2, double Z1, double Z2)
{
    internal ScenePoint Middle => new((X1 + X2) / 2, (Y1 + Y2) / 2, (Z1 + Z2) / 2);

    /// <summary>Gets the eight corners.</summary>
    internal ScenePoint[] GetCorners()
    {
        return [new(X1, Y1, Z1), new(X2, Y1, Z1), new(X1, Y2, Z1), new(X2, Y2, Z1), new(X1, Y1, Z2), new(X2, Y1, Z2), new(X1, Y2, Z2), new(X2, Y2, Z2)];
    }
}

/// <summary>
/// Orders the solids of a chart from the back to the front (T17.14.03, RR-CHR-152). Solids in the slots of a grid hide each other only in the order of their
/// slots from the camera, so that no depth has to be compared; everything else goes by the depth of its middle.
/// </summary>
internal static class FaceOrdering
{
    /// <summary>Gets the order in which solids of a grid are drawn. Equal ones keep their order.</summary>
    /// <param name="cells">The boxes of the solids. Those in the same row, column or layer have the same limits, or do not overlap.</param>
    /// <param name="projection">The view.</param>
    internal static int[] GetOrder(IReadOnlyList<SceneCell> cells, ChartProjection projection)
    {
        ArgumentNullException.ThrowIfNull(cells);
        ArgumentNullException.ThrowIfNull(projection);
        var keys = new (double Z, double X, double Y, int Index)[cells.Count];
        for (int i = 0; i < keys.Length; i++)
        {
            SceneCell cell = cells[i];
            ScenePoint low = projection.ToCamera(new ScenePoint(cell.X1, cell.Y1, cell.Z1));
            ScenePoint high = projection.ToCamera(new ScenePoint(cell.X2, cell.Y2, cell.Z2));
            bool isParallel = low == high;
            ScenePoint middle = cell.Middle;
            keys[i] = isParallel
                ? (-low.Z * middle.Z, -low.X * middle.X, -low.Y * middle.Y, i)
                : (GetDistance(low.Z, high.Z), GetDistance(low.X, high.X), GetDistance(low.Y, high.Y), i);
        }

        Array.Sort(keys, static (a, b) => Compare(b.Z, a.Z) ?? Compare(b.X, a.X) ?? Compare(b.Y, a.Y) ?? a.Index.CompareTo(b.Index));
        return Array.ConvertAll(keys, static key => key.Index);
    }

    /// <summary>Gets the order of faces by the depth of their middle, the farthest first. Equal ones keep their order.</summary>
    internal static int[] GetOrder(ReadOnlySpan<double> depths)
    {
        var keys = new (double Depth, int Index)[depths.Length];
        for (int i = 0; i < keys.Length; i++)
        {
            keys[i] = (depths[i], i);
        }

        Array.Sort(keys, static (a, b) => Compare(b.Depth, a.Depth) ?? a.Index.CompareTo(b.Index));
        return Array.ConvertAll(keys, static key => key.Index);
    }

    // The distance to the camera along one axis from the middle of what lies beside it; between both ends there is none.
    private static double GetDistance(double low, double high)
    {
        return low <= 0 && high >= 0 ? 0 : Math.Abs(low + high) / 2;
    }

    // Rounding must not decide between two solids of one row.
    private static int? Compare(double a, double b)
    {
        return Math.Abs(a - b) <= 1e-9 * Math.Max(1, Math.Abs(a)) ? null : a.CompareTo(b);
    }
}
