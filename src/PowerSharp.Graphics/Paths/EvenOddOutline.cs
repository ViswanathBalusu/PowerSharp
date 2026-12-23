// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Numerics;

namespace PowerSharp.Graphics.Paths;

/// <summary>
/// Outlines for formats that know the even-odd rule only (EMF+ paths, DrawingML custom geometry): a path whose nonzero fill differs is replaced by the
/// outline of that fill, every other path stays as it is with its curves.
/// </summary>
internal static class EvenOddOutline
{
    /// <summary>Gets a path whose even-odd fill is the fill of a path.</summary>
    /// <param name="path">The path.</param>
    /// <param name="rule">The rule of its fill.</param>
    /// <param name="tolerance">The largest distance between an outline that has to be made and the exact one, in the units of the path.</param>
    /// <returns>The path itself when both rules fill the same.</returns>
    internal static Path Create(Path path, FillRule rule, float tolerance)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (rule == FillRule.EvenOdd || !HasOverlap(path, tolerance))
        {
            return path;
        }

        try
        {
            return PathGeometry.Union([path], tolerance);
        }
        catch (ArgumentException)
        {
            // Coordinates too large for the grid of the union; the path is the best there is.
            return path;
        }
    }

    /// <summary>Tells whether the nonzero rule fills a part of a path that the even-odd rule leaves out.</summary>
    internal static bool HasOverlap(Path path, float tolerance)
    {
        // Up to three lines cannot wind around a point twice.
        if (path.SubpathCount <= 1 && path.PointCount <= 4 && !path.Verbs.ContainsAny(PathVerb.QuadTo, PathVerb.CubicTo))
        {
            return false;
        }

        var points = new ArrayBufferWriter<Vector2>(Math.Max(4 * path.PointCount, 16));
        var runs = new ArrayBufferWriter<FlatSubpath>(Math.Max(path.SubpathCount, 1));
        var edges = new ArrayBufferWriter<SweepEdge>();
        try
        {
            Flattener.Flatten(path, tolerance, points, runs);
            float largest = 0f;
            foreach (Vector2 point in points.WrittenSpan)
            {
                largest = Math.Max(largest, Math.Max(Math.Abs(point.X), Math.Abs(point.Y)));
            }

            SweepLine.Split(points.WrittenSpan, runs.WrittenSpan, PathUnion.GridStep(tolerance, largest), edges);
        }
        catch (ArgumentException)
        {
            return false;
        }

        foreach (SweepEdge edge in edges.WrittenSpan)
        {
            if ((edge.WindingLeft != 0 && (edge.WindingLeft & 1) == 0) || (edge.WindingRight != 0 && (edge.WindingRight & 1) == 0))
            {
                return true;
            }
        }

        return false;
    }
}
