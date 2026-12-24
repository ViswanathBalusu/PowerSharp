// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Threading;

namespace PowerSharp.Graphics.Paths;

/// <summary>Finds the area that all of several filled paths cover, with the sweep of <see cref="PathUnion"/> (spec 31 section 6.6.3).</summary>
internal static class PathIntersection
{
    /// <summary>Intersects areas.</summary>
    /// <param name="areas">The paths, each with the rule that says what is inside of it.</param>
    /// <param name="tolerance">The flattening tolerance in the space of the paths; it must be positive and finite.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>The common area as closed polygons that do not overlap, so that both fill rules show the same; empty when there is none.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The tolerance is not positive and finite, or a coordinate is not finite.</exception>
    internal static Path Intersect(IReadOnlyList<(Path Path, FillRule Rule)> areas, float tolerance, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(areas);
        if (!(tolerance > 0f) || !float.IsFinite(tolerance))
        {
            throw new ArgumentOutOfRangeException(nameof(tolerance), tolerance, "The tolerance must be positive and finite (FR-DLS-100).");
        }

        cancellationToken.ThrowIfCancellationRequested();
        var flat = new (Vector2[] Points, FlatSubpath[] Runs)[areas.Count];
        float largest = 0f;
        for (int i = 0; i < flat.Length; i++)
        {
            var points = new ArrayBufferWriter<Vector2>();
            var runs = new ArrayBufferWriter<FlatSubpath>();
            Flattener.Flatten(areas[i].Path, tolerance, points, runs);
            if (points.WrittenCount == 0)
            {
                return Path.Empty;
            }

            flat[i] = (points.WrittenSpan.ToArray(), runs.WrittenSpan.ToArray());
            largest = Math.Max(largest, PathUnion.MaxAbs(points.WrittenSpan));
        }

        // Each area is first made one with winding 1 inside and 0 outside; the second sweep then counts the areas around a point.
        float step = PathUnion.GridStep(tolerance, largest);
        var edges = new ArrayBufferWriter<SweepEdge>();
        var corners = new List<Vector2>();
        var outlines = new List<FlatSubpath>();
        List<GridPoint[]> contours = [];
        for (int i = 0; i < flat.Length; i++)
        {
            edges.ResetWrittenCount();
            SweepLine.Split(flat[i].Points, flat[i].Runs, step, edges, cancellationToken);
            contours = PathUnion.Assemble(Select(edges.WrittenSpan, areas[i].Rule, 1));
            if (contours.Count == 0)
            {
                return Path.Empty;
            }

            foreach (GridPoint[] contour in contours)
            {
                outlines.Add(new FlatSubpath(corners.Count, contour.Length, IsClosed: true));
                foreach (GridPoint corner in contour)
                {
                    corners.Add(SweepLine.ToPoint(corner, step));
                }
            }
        }

        if (flat.Length > 1)
        {
            edges.ResetWrittenCount();
            SweepLine.Split(CollectionsMarshal.AsSpan(corners), CollectionsMarshal.AsSpan(outlines), step, edges, cancellationToken);
            contours = PathUnion.Assemble(Select(edges.WrittenSpan, FillRule.NonZero, flat.Length));
        }

        return PathUnion.ToPath(contours, step);
    }

    // The edges with winding 1 on the sides that count and 0 on the others.
    private static SweepEdge[] Select(ReadOnlySpan<SweepEdge> edges, FillRule rule, int least)
    {
        SweepEdge[] result = edges.ToArray();
        foreach (ref SweepEdge edge in result.AsSpan())
        {
            edge = edge with { WindingLeft = Count(edge.WindingLeft), WindingRight = Count(edge.WindingRight) };
        }

        return result;

        int Count(int winding)
        {
            return rule == FillRule.EvenOdd ? winding & 1 : Math.Abs(winding) >= least ? 1 : 0;
        }
    }
}
