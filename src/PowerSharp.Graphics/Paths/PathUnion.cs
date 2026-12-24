// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Threading;

namespace PowerSharp.Graphics.Paths;

/// <summary>
/// The implementation of <see cref="PathGeometry.Union(IReadOnlyList{Path}, float)"/>: flattening, the choice of the snapping grid,
/// one <see cref="SweepLine"/> pass per path and one over all paths, and the assembly of the labelled edges into canonical contours
/// (spec 03 section 4.2, FR-DLS-100).
/// </summary>
internal static class PathUnion
{
    /// <summary>The grid step is the largest power of two not above the tolerance divided by this.</summary>
    internal const int ToleranceDivisor = 16;

    /// <summary>Snapped coordinates stay below 2^24 in magnitude, so a grid point converts to <see cref="float"/> and back exactly.</summary>
    internal const int GridBits = 24;

    // The smallest exponent of a positive float (the least subnormal, 2^-149).
    private const int MinExponent = -149;

    internal static Path Union(IReadOnlyList<Path> paths, float tolerance, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(paths);
        if (!(tolerance > 0f) || !float.IsFinite(tolerance))
        {
            throw new ArgumentOutOfRangeException(nameof(tolerance), tolerance, "The tolerance must be positive and finite (FR-DLS-100).");
        }

        cancellationToken.ThrowIfCancellationRequested();

        // Flatten every path into one point buffer; ranges[i] is the run of subpaths of path i.
        var points = new ArrayBufferWriter<Vector2>();
        var subpaths = new List<FlatSubpath>();
        var ranges = new List<(int Start, int Count)>();
        var scratch = new ArrayBufferWriter<FlatSubpath>();
        for (int i = 0; i < paths.Count; i++)
        {
            Path path = paths[i] ?? throw new ArgumentException("The list of paths contains null.", nameof(paths));
            if (path.IsEmpty)
            {
                continue;
            }

            int pointBase = points.WrittenCount;
            scratch.ResetWrittenCount();
            Flattener.Flatten(path, tolerance, points, scratch);
            int first = subpaths.Count;
            foreach (FlatSubpath subpath in scratch.WrittenSpan)
            {
                subpaths.Add(subpath with { Start = subpath.Start + pointBase });
            }

            ranges.Add((first, subpaths.Count - first));
        }

        if (ranges.Count == 0)
        {
            return Path.Empty;
        }

        ReadOnlySpan<Vector2> flat = points.WrittenSpan;
        float step = GridStep(tolerance, MaxAbs(flat));
        ReadOnlySpan<FlatSubpath> runs = CollectionsMarshal.AsSpan(subpaths);
        var edges = new ArrayBufferWriter<SweepEdge>();
        if (ranges.Count == 1)
        {
            SweepLine.Split(flat, runs, step, edges, cancellationToken);
            return ToPath(Assemble(edges.WrittenSpan), step);
        }

        // Normalize each path to winding 1 inside and 0 outside, so that the second sweep counts the paths covering a point.
        var normalizedPoints = new List<Vector2>();
        var normalizedRuns = new List<FlatSubpath>();
        foreach ((int start, int count) in ranges)
        {
            edges.ResetWrittenCount();
            SweepLine.Split(flat, runs.Slice(start, count), step, edges, cancellationToken);
            foreach (GridPoint[] contour in Assemble(edges.WrittenSpan))
            {
                normalizedRuns.Add(new FlatSubpath(normalizedPoints.Count, contour.Length, IsClosed: true));
                foreach (GridPoint vertex in contour)
                {
                    // Exact: the coordinate is an integer below 2^24 times a power of two, and snapping it again gives the integer back.
                    normalizedPoints.Add(SweepLine.ToPoint(vertex, step));
                }
            }
        }

        edges.ResetWrittenCount();
        SweepLine.Split(CollectionsMarshal.AsSpan(normalizedPoints), CollectionsMarshal.AsSpan(normalizedRuns), step, edges, cancellationToken);
        return ToPath(Assemble(edges.WrittenSpan), step);
    }

    /// <summary>
    /// Chooses the grid step: the largest power of two not above <paramref name="tolerance"/> / <see cref="ToleranceDivisor"/>,
    /// raised when needed so that <paramref name="maxAbs"/> snaps below 2^<see cref="GridBits"/> grid units.
    /// </summary>
    internal static float GridStep(float tolerance, float maxAbs)
    {
        int exponent = Math.ILogB(tolerance / (double)ToleranceDivisor);
        if (maxAbs > 0f)
        {
            // maxAbs < 2^(ILogB + 1), so maxAbs / 2^(ILogB + 1 - GridBits) < 2^GridBits.
            exponent = Math.Max(exponent, Math.ILogB((double)maxAbs) + 1 - GridBits);
        }

        return (float)Math.ScaleB(1.0, Math.Max(exponent, MinExponent));
    }

    internal static float MaxAbs(ReadOnlySpan<Vector2> points)
    {
        float max = 0f;
        foreach (Vector2 point in points)
        {
            max = Math.Max(max, Math.Max(Math.Abs(point.X), Math.Abs(point.Y)));
        }

        return max;
    }

    // ---- Assembly -----------------------------------------------------------------------------------------------------

    /// <summary>
    /// Chains the edges between nonzero and zero winding into closed contours with the nonzero side on their left, merges collinear
    /// edges and returns the contours in canonical form and order.
    /// </summary>
    internal static List<GridPoint[]> Assemble(ReadOnlySpan<SweepEdge> edges)
    {
        var directed = new List<Directed>();
        foreach (SweepEdge edge in edges)
        {
            bool left = edge.WindingLeft != 0;
            if (left != (edge.WindingRight != 0))
            {
                directed.Add(left ? new Directed(edge.From, edge.To) : new Directed(edge.To, edge.From));
            }
        }

        // Sorted by start point, then counterclockwise by direction from the +x axis, so a vertex's outgoing edges are one run.
        Span<Directed> sorted = CollectionsMarshal.AsSpan(directed);
        sorted.Sort(static (a, b) => Directed.Compare(a, b));

        var contours = new List<GridPoint[]>();
        bool[] used = new bool[sorted.Length];
        var ring = new List<GridPoint>();
        for (int start = 0; start < sorted.Length; start++)
        {
            if (used[start])
            {
                continue;
            }

            ring.Clear();
            int current = start;
            while (true)
            {
                used[current] = true;
                ring.Add(sorted[current].From);
                int next = NextEdge(sorted, current);
                if (next == start)
                {
                    break;
                }

                if (used[next])
                {
                    throw new InvalidOperationException("The boundary edges do not form closed contours; this is a defect of PathUnion.");
                }

                current = next;
            }

            GridPoint[]? contour = Simplify(ring);
            if (contour is not null)
            {
                contours.Add(contour);
            }
        }

        contours.Sort(static (a, b) =>
        {
            int order = Compare(a[0], b[0]);
            return order != 0 ? order : Compare(a[1], b[1]);
        });
        return contours;
    }

    // Picks the edge that leaves the end of edge `current` along the same piece of area. The area lies left of the incoming edge,
    // which is the sector clockwise from the direction back along it; the first outgoing edge clockwise from that direction bounds
    // the same sector. Going clockwise is going down the counterclockwise order of the run, wrapping from its start to its end.
    private static int NextEdge(ReadOnlySpan<Directed> sorted, int current)
    {
        GridPoint vertex = sorted[current].To;
        int lo = LowerBound(sorted, vertex);
        int hi = lo;
        while (hi < sorted.Length && hi < lo + 4 && sorted[hi].From == vertex)
        {
            hi++;
        }

        if (hi == lo + 4)
        {
            hi += LowerBound(sorted[hi..], new GridPoint(vertex.X, vertex.Y + 1));
        }

        if (hi == lo)
        {
            throw new InvalidOperationException("A boundary edge ends at a vertex that no boundary edge leaves; this is a defect of PathUnion.");
        }

        if (hi - lo == 1)
        {
            return lo;
        }

        GridPoint back = sorted[current].From;
        long bx = (long)back.X - vertex.X;
        long by = (long)back.Y - vertex.Y;
        int first = lo;
        int end = hi;
        while (first < end)
        {
            int mid = (int)((uint)(first + end) >> 1);
            GridPoint to = sorted[mid].To;
            if (CompareDirections((long)to.X - vertex.X, (long)to.Y - vertex.Y, bx, by) < 0)
            {
                first = mid + 1;
            }
            else
            {
                end = mid;
            }
        }

        return first > lo ? first - 1 : hi - 1;
    }

    private static int LowerBound(ReadOnlySpan<Directed> sorted, GridPoint from)
    {
        int lo = 0;
        int hi = sorted.Length;
        while (lo < hi)
        {
            int mid = (int)((uint)(lo + hi) >> 1);
            if (Compare(sorted[mid].From, from) < 0)
            {
                lo = mid + 1;
            }
            else
            {
                hi = mid;
            }
        }

        return lo;
    }

    // Drops the vertices where a contour goes straight on, then rotates it to start at its smallest directed edge. Returns null for
    // a contour without area, which a consistent labelling never produces.
    private static GridPoint[]? Simplify(List<GridPoint> ring)
    {
        int n = ring.Count;
        int anchor = -1;
        for (int i = 0; i < n; i++)
        {
            if (!IsStraight(ring[(i + n - 1) % n], ring[i], ring[(i + 1) % n]))
            {
                anchor = i;
                break;
            }
        }

        if (anchor < 0)
        {
            return null;
        }

        // The anchor is a corner and stays one, because the vertices dropped next to it lie on the lines of its two edges.
        var kept = new List<GridPoint>(n);
        for (int k = 0; k < n; k++)
        {
            GridPoint vertex = ring[(anchor + k) % n];
            while (kept.Count >= 2 && IsStraight(kept[^2], kept[^1], vertex))
            {
                kept.RemoveAt(kept.Count - 1);
            }

            kept.Add(vertex);
        }

        while (kept.Count >= 3 && IsStraight(kept[^2], kept[^1], kept[0]))
        {
            kept.RemoveAt(kept.Count - 1);
        }

        if (kept.Count < 3)
        {
            return null;
        }

        int m = kept.Count;
        int best = 0;
        for (int i = 1; i < m; i++)
        {
            int order = Compare(kept[i], kept[best]);
            if (order < 0 || (order == 0 && Compare(kept[(i + 1) % m], kept[(best + 1) % m]) < 0))
            {
                best = i;
            }
        }

        var contour = new GridPoint[m];
        for (int i = 0; i < m; i++)
        {
            contour[i] = kept[(best + i) % m];
        }

        return contour;
    }

    // True when b lies on the segment from a to c and the contour goes on in the same direction there.
    private static bool IsStraight(GridPoint a, GridPoint b, GridPoint c)
    {
        long ux = (long)b.X - a.X;
        long uy = (long)b.Y - a.Y;
        long vx = (long)c.X - b.X;
        long vy = (long)c.Y - b.Y;
        return (ux * vy) - (uy * vx) == 0 && (ux * vx) + (uy * vy) > 0;
    }

    // Orders nonzero directions counterclockwise from the +x axis: the half plane y > 0 (with the +x axis) first, then by the sign
    // of the cross product. Coordinates differ by less than 2^26, so the products are exact.
    private static int CompareDirections(long ax, long ay, long bx, long by)
    {
        int halfA = ay > 0 || (ay == 0 && ax > 0) ? 0 : 1;
        int halfB = by > 0 || (by == 0 && bx > 0) ? 0 : 1;
        if (halfA != halfB)
        {
            return halfA.CompareTo(halfB);
        }

        long cross = (ax * by) - (ay * bx);
        return cross > 0 ? -1 : cross < 0 ? 1 : 0;
    }

    private static int Compare(GridPoint a, GridPoint b)
    {
        return a.X != b.X ? a.X.CompareTo(b.X) : a.Y.CompareTo(b.Y);
    }

    // ---- Output -------------------------------------------------------------------------------------------------------

    internal static Path ToPath(List<GridPoint[]> contours, float step)
    {
        if (contours.Count == 0)
        {
            return Path.Empty;
        }

        int pointCount = 0;
        foreach (GridPoint[] contour in contours)
        {
            pointCount += contour.Length;
        }

        var verbs = new PathVerb[pointCount + contours.Count];
        var points = new Vector2[pointCount];
        int v = 0;
        int p = 0;
        foreach (GridPoint[] contour in contours)
        {
            for (int i = 0; i < contour.Length; i++)
            {
                verbs[v++] = i == 0 ? PathVerb.MoveTo : PathVerb.LineTo;
                points[p++] = SweepLine.ToPoint(contour[i], step);
            }

            verbs[v++] = PathVerb.Close;
        }

        return new Path(verbs, points, contours.Count);
    }

    // A boundary edge directed so that the covered area lies on its left.
    private readonly record struct Directed(GridPoint From, GridPoint To)
    {
        public static int Compare(Directed a, Directed b)
        {
            int order = PathUnion.Compare(a.From, b.From);
            if (order != 0)
            {
                return order;
            }

            return CompareDirections(
                (long)a.To.X - a.From.X,
                (long)a.To.Y - a.From.Y,
                (long)b.To.X - b.From.X,
                (long)b.To.Y - b.From.Y);
        }
    }
}
