// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Numerics;
using System.Threading;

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
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>The path itself when both rules fill the same, or when its coordinates are too large for the grid of the union.</returns>
    internal static Path Create(Path path, FillRule rule, float tolerance, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (rule == FillRule.EvenOdd || Split(path, tolerance, out float step, cancellationToken) is not { } edges || !HasOverlap(edges.WrittenSpan))
        {
            return path;
        }

        // The union of the one path (PathUnion.Union), whose edges are at hand.
        return PathUnion.ToPath(PathUnion.Assemble(edges.WrittenSpan), step);
    }

    /// <summary>Tells whether the nonzero rule fills a part of a path that the even-odd rule leaves out.</summary>
    internal static bool HasOverlap(Path path, float tolerance, CancellationToken cancellationToken)
    {
        return Split(path, tolerance, out _, cancellationToken) is { } edges && HasOverlap(edges.WrittenSpan);
    }

    // The labelled edges of a path, or null for one that cannot wind around a point twice or lies outside the grid.
    private static ArrayBufferWriter<SweepEdge>? Split(Path path, float tolerance, out float step, CancellationToken cancellationToken)
    {
        // Up to three lines cannot wind around a point twice.
        step = 0f;
        if (path.SubpathCount <= 1 && path.PointCount <= 4 && !path.Verbs.ContainsAny(PathVerb.QuadTo, PathVerb.CubicTo))
        {
            return null;
        }

        var points = new ArrayBufferWriter<Vector2>(Math.Max(4 * path.PointCount, 16));
        var runs = new ArrayBufferWriter<FlatSubpath>(Math.Max(path.SubpathCount, 1));
        var edges = new ArrayBufferWriter<SweepEdge>();
        try
        {
            Flattener.Flatten(path, tolerance, points, runs);
            step = PathUnion.GridStep(tolerance, PathUnion.MaxAbs(points.WrittenSpan));
            SweepLine.Split(points.WrittenSpan, runs.WrittenSpan, step, edges, cancellationToken);
            return edges;
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    private static bool HasOverlap(ReadOnlySpan<SweepEdge> edges)
    {
        foreach (SweepEdge edge in edges)
        {
            if ((edge.WindingLeft != 0 && (edge.WindingLeft & 1) == 0) || (edge.WindingRight != 0 && (edge.WindingRight & 1) == 0))
            {
                return true;
            }
        }

        return false;
    }
}
