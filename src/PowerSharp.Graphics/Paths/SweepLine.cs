// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.InteropServices;

namespace PowerSharp.Graphics.Paths;

/// <summary>A point of the integer grid that <see cref="SweepLine"/> snaps coordinates to, in grid units.</summary>
/// <param name="X">The x coordinate in grid units.</param>
/// <param name="Y">The y coordinate in grid units.</param>
public readonly record struct GridPoint(int X, int Y);

/// <summary>
/// One edge of the planar subdivision that <see cref="SweepLine.Split(ReadOnlySpan{Vector2}, ReadOnlySpan{FlatSubpath}, float, IBufferWriter{SweepEdge})"/>
/// produces, with the nonzero winding numbers of the regions on its two sides.
/// </summary>
/// <param name="From">The start of the edge: the smaller end point in the order of x, then y.</param>
/// <param name="To">The end of the edge: the larger end point in the order of x, then y.</param>
/// <param name="WindingLeft">
/// The winding number of the input around the points just left of the edge, where a point <c>p</c> is left of the edge when
/// <c>cross(To − From, p − From) &gt; 0</c> (above a non-vertical edge in a y-up system, left of a vertical one).
/// </param>
/// <param name="WindingRight">The winding number of the input around the points just right of the edge.</param>
public readonly record struct SweepEdge(GridPoint From, GridPoint To, int WindingLeft, int WindingRight)
{
    /// <summary>
    /// Gets the net number of input edges that run along this edge from <see cref="From"/> to <see cref="To"/>, minus those that run
    /// the other way: the change of the winding number when crossing the edge from its right side to its left side. Never 0.
    /// </summary>
    public int Weight => WindingLeft - WindingRight;
}

/// <summary>
/// Splits the edges of flattened outlines at every intersection and labels the sides of the pieces with their nonzero winding
/// numbers, as the first stage of the boolean union of outlines (spec 03 section 4.2, FR-DLS-100).
/// </summary>
/// <remarks>
/// <para>
/// <b>Input.</b> Every subpath is an outline as a fill sees it: a closed polygon through its points, with the closing edge from the
/// last point back to the first implied whether or not <see cref="FlatSubpath.IsClosed"/> is set. The points are first snapped to a
/// square grid of spacing <c>gridStep</c> (<see cref="Snap(Vector2, float)"/>); everything after that is exact integer arithmetic.
/// </para>
/// <para>
/// <b>Snap rounding.</b> A crossing of two edges rarely falls on the grid, so it is rounded to the nearest grid point (halves
/// toward positive infinity, so the crossing lies in the cell of its grid point) and every edge that passes through the grid cell
/// <c>[c − ½, c + ½)²</c> around a vertex or a rounded crossing <c>c</c> (a hot pixel) is rerouted through <c>c</c>, in the order
/// in which the edge meets the cells (the order of the centers' projections on the edge, as the half-open cells are disjoint).
/// This is Hobby's snap rounding: it cannot create crossings that the input did not have, and one pass moves no point of an edge by
/// more than half a grid unit in x or y. The rerouting is repeated on its own result until a pass changes nothing (iterated snap rounding),
/// which leaves every edge outside the cells of the vertices it does not end at; the repeated passes can add to the drift on
/// contrived inputs, so choose the grid step well below the flattening tolerance.
/// </para>
/// <para>
/// <b>Output.</b> The result is a planar subdivision: two edges meet only at a shared end point, so coincident edges, collinear
/// overlaps, vertices lying on edges and many edges through one point all end up as shared end points. Coincident pieces are merged
/// and their directions summed into <see cref="SweepEdge.Weight"/>; a piece whose input edges cancel out (weight 0) separates
/// regions of equal winding and is dropped. Every edge carries the winding number of the regions on both of its sides, so a union
/// keeps the edges with exactly one nonzero side. The edges are written in the order of <see cref="SweepEdge.From"/>, then
/// <see cref="SweepEdge.To"/> (x before y).
/// </para>
/// <para>
/// <b>Sweep.</b> Crossings are found by a sweep over x that keeps the edges whose x range contains the sweep position and tests a new
/// edge against them with exact orientation predicates. The winding numbers come from a second sweep that sums the weights of the
/// edges below the midpoint of each edge. Both cost O(n log n + n·a) for n edges, where a is the number of edges a vertical line
/// crosses, which stays small for outlines of flattened curves. Hot pixels are looked up in a sorted table along the shorter side
/// of each edge's bounding box.
/// </para>
/// <para>
/// <b>Determinism.</b> Snapping divides in <see cref="double"/> and rounds half to even, both correctly rounded; the rest uses 64-bit
/// and 128-bit integers with no rounding until a crossing is rounded to the grid. The output is therefore bit-identical on every
/// platform and independent of the order of the subpaths (FR-DLS-103).
/// </para>
/// <para>
/// <b>Range and cost.</b> Snapped coordinates must lie within ±<see cref="MaxGridCoordinate"/>, which keeps every orientation test
/// in 64 bits. A call allocates its working memory, proportional to the number of edges.
/// </para>
/// </remarks>
public static class SweepLine
{
    /// <summary>The largest absolute value of a snapped coordinate, in grid units: 2²⁹.</summary>
    public const int MaxGridCoordinate = 1 << 29;

    // Iterated snap rounding settles in two or three passes; the cap only guards against a defect looping forever.
    private const int MaxPasses = 64;

    [ThreadStatic]
    private static Workspace? t_workspace;

    /// <summary>Snaps a point to the grid: each coordinate divided by the grid step and rounded to the nearest integer, halves to even.</summary>
    /// <param name="point">The point.</param>
    /// <param name="gridStep">The grid spacing, in the space of the point; it must be positive and finite.</param>
    /// <returns>The grid point.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="gridStep"/> is not positive and finite, or a coordinate is not finite or snaps outside ±<see cref="MaxGridCoordinate"/>.</exception>
    public static GridPoint Snap(Vector2 point, float gridStep)
    {
        ValidateGridStep(gridStep);
        return SnapCore(point, gridStep, nameof(point));
    }

    /// <summary>Converts a grid point back to the space of the input: each coordinate times the grid step, computed in <see cref="double"/> and rounded to <see cref="float"/> once.</summary>
    /// <param name="point">The grid point.</param>
    /// <param name="gridStep">The grid spacing used to snap; it must be positive and finite.</param>
    /// <returns>The point in the space of the input.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="gridStep"/> is not positive and finite.</exception>
    public static Vector2 ToPoint(GridPoint point, float gridStep)
    {
        ValidateGridStep(gridStep);
        return new Vector2((float)(point.X * (double)gridStep), (float)(point.Y * (double)gridStep));
    }

    /// <summary>Splits the edges of flattened outlines at every intersection and labels each piece with the winding numbers on its sides.</summary>
    /// <param name="points">The flattened points, as <see cref="Flattener"/> writes them.</param>
    /// <param name="subpaths">The subpaths; each one indexes a run of <paramref name="points"/> and is filled as a closed polygon.</param>
    /// <param name="gridStep">The grid spacing that points and crossings are snapped to, in the space of the points; it must be positive and finite. Choose it well below the flattening tolerance.</param>
    /// <param name="edges">Receives the edges of the planar subdivision, in the order of their end points.</param>
    /// <exception cref="ArgumentNullException"><paramref name="edges"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="gridStep"/> is not positive and finite, a subpath's run lies outside <paramref name="points"/>, or a point is not
    /// finite or snaps outside ±<see cref="MaxGridCoordinate"/>.
    /// </exception>
    public static void Split(ReadOnlySpan<Vector2> points, ReadOnlySpan<FlatSubpath> subpaths, float gridStep, IBufferWriter<SweepEdge> edges)
    {
        ArgumentNullException.ThrowIfNull(edges);
        ValidateGridStep(gridStep);

        // Taken from the thread and put back after success, so that a call inside another one or an exception never meets lists in use.
        Workspace space = t_workspace ?? new Workspace();
        t_workspace = null;
        List<Segment> segments = space.Segments;
        List<Segment> spare = space.Spare;
        _ = segments.EnsureCapacity(points.Length);
        foreach (FlatSubpath subpath in subpaths)
        {
            if (subpath.Start < 0 || subpath.Count < 0 || subpath.Start > points.Length - subpath.Count)
            {
                throw new ArgumentOutOfRangeException(nameof(subpaths), subpath, "A subpath's run of points lies outside the point span.");
            }

            ReadOnlySpan<Vector2> run = points.Slice(subpath.Start, subpath.Count);
            if (run.Length < 2)
            {
                continue;
            }

            GridPoint first = SnapCore(run[0], gridStep, nameof(points));
            GridPoint previous = first;
            for (int i = 1; i < run.Length; i++)
            {
                GridPoint current = SnapCore(run[i], gridStep, nameof(points));
                AddPiece(segments, previous, current, 1);
                previous = current;
            }

            AddPiece(segments, previous, first, 1);
        }

        Normalize(segments);
        List<GridPoint> hot = space.Hot;
        _ = hot.EnsureCapacity(2 * segments.Count);
        for (int pass = 0; ; pass++)
        {
            if (pass == MaxPasses)
            {
                throw new InvalidOperationException("Snap rounding did not settle; this is a defect of SweepLine.");
            }

            hot.Clear();
            CollectHotPixels(CollectionsMarshal.AsSpan(segments), hot);
            spare.Clear();
            Route(CollectionsMarshal.AsSpan(segments), hot, space, spare, out bool changed);
            if (!changed)
            {
                break;
            }

            Normalize(spare);
            (segments, spare) = (spare, segments);
        }

        WriteWindings(CollectionsMarshal.AsSpan(segments), edges);
        if (space.TryClear())
        {
            t_workspace = space;
        }
    }

    private static void ValidateGridStep(float gridStep)
    {
        if (!(gridStep > 0f) || !float.IsFinite(gridStep))
        {
            throw new ArgumentOutOfRangeException(nameof(gridStep), gridStep, "The grid step must be positive and finite (FR-DLS-100).");
        }
    }

    private static GridPoint SnapCore(Vector2 point, float gridStep, string paramName)
    {
        return new GridPoint(SnapCoordinate(point.X, gridStep, paramName), SnapCoordinate(point.Y, gridStep, paramName));
    }

    private static int SnapCoordinate(float value, float gridStep, string paramName)
    {
        double scaled = Math.Round(value / (double)gridStep, MidpointRounding.ToEven);
        if (!(Math.Abs(scaled) <= MaxGridCoordinate))
        {
            throw new ArgumentOutOfRangeException(paramName, value, "A coordinate is not finite or lies outside the snapping grid (FR-DLS-100).");
        }

        return (int)scaled;
    }

    // ---- Segments -----------------------------------------------------------------------------------------------------

    // Adds the directed piece from p to q in canonical form (start before end in x, then y), dropping zero-length pieces.
    private static void AddPiece(List<Segment> segments, GridPoint p, GridPoint q, int weight)
    {
        int order = Compare(p, q);
        if (order < 0)
        {
            segments.Add(new Segment(p.X, p.Y, q.X, q.Y, weight));
        }
        else if (order > 0)
        {
            segments.Add(new Segment(q.X, q.Y, p.X, p.Y, -weight));
        }
    }

    private static int Compare(GridPoint a, GridPoint b)
    {
        return a.X != b.X ? a.X.CompareTo(b.X) : a.Y.CompareTo(b.Y);
    }

    // Sorts the segments by their end points, merges coincident ones by summing their weights and drops those that cancel out.
    private static void Normalize(List<Segment> segments)
    {
        Span<Segment> span = CollectionsMarshal.AsSpan(segments);
        SortByEnds(span);
        int write = 0;
        int i = 0;
        while (i < span.Length)
        {
            Segment merged = span[i];
            int weight = 0;
            int j = i;
            while (j < span.Length && Segment.CompareEnds(span[j], merged) == 0)
            {
                weight += span[j].Weight;
                j++;
            }

            if (weight != 0)
            {
                span[write++] = merged with { Weight = weight };
            }

            i = j;
        }

        segments.RemoveRange(write, segments.Count - write);
    }

    // The sorts below work on whole numbers that order as the points do: the runtime sorts those without calling a comparison, and the sorts are most of the work of a sweep.
    private static ulong Key(int high, int low)
    {
        return ((ulong)((uint)high ^ 0x8000_0000u) << 32) | ((uint)low ^ 0x8000_0000u);
    }

    private static void SortPoints(Span<GridPoint> points, bool byY)
    {
        ulong[] rented = ArrayPool<ulong>.Shared.Rent(points.Length);
        Span<ulong> keys = rented.AsSpan(0, points.Length);
        for (int i = 0; i < keys.Length; i++)
        {
            keys[i] = byY ? Key(points[i].Y, points[i].X) : Key(points[i].X, points[i].Y);
        }

        keys.Sort();
        for (int i = 0; i < keys.Length; i++)
        {
            int high = (int)((uint)(keys[i] >> 32) ^ 0x8000_0000u);
            int low = (int)((uint)keys[i] ^ 0x8000_0000u);
            points[i] = byY ? new GridPoint(low, high) : new GridPoint(high, low);
        }

        ArrayPool<ulong>.Shared.Return(rented);
    }

    private static void SortByEnds(Span<Segment> segments)
    {
        ulong[] rented = ArrayPool<ulong>.Shared.Rent(segments.Length);
        Span<ulong> keys = rented.AsSpan(0, segments.Length);
        for (int i = 0; i < keys.Length; i++)
        {
            keys[i] = Key(segments[i].X0, segments[i].Y0);
        }

        keys.Sort(segments);
        for (int i = 0; i < keys.Length;)
        {
            int end = i + 1;
            while (end < keys.Length && keys[end] == keys[i])
            {
                end++;
            }

            // The segments that leave one point: two in most places.
            if (end - i > 1)
            {
                segments[i..end].Sort(static (a, b) => Segment.CompareEnds(a, b));
            }

            i = end;
        }

        ArrayPool<ulong>.Shared.Return(rented);
    }

    // ---- Hot pixels ---------------------------------------------------------------------------------------------------

    // Collects every end point and the rounded point of every proper crossing, by a sweep over x with an active list.
    private static void CollectHotPixels(ReadOnlySpan<Segment> segments, List<GridPoint> hot)
    {
        var active = new List<int>();
        for (int i = 0; i < segments.Length; i++)
        {
            Segment s = segments[i];
            hot.Add(new GridPoint(s.X0, s.Y0));
            hot.Add(new GridPoint(s.X1, s.Y1));

            // An edge that ends at or before the sweep position can meet s only at s's start point, which is no proper crossing.
            int keep = 0;
            for (int k = 0; k < active.Count; k++)
            {
                if (segments[active[k]].X1 > s.X0)
                {
                    active[keep++] = active[k];
                }
            }

            active.RemoveRange(keep, active.Count - keep);
            int sMinY = Math.Min(s.Y0, s.Y1);
            int sMaxY = Math.Max(s.Y0, s.Y1);
            foreach (int k in active)
            {
                Segment t = segments[k];
                if (Math.Max(t.Y0, t.Y1) >= sMinY && Math.Min(t.Y0, t.Y1) <= sMaxY && TryCross(s, t, out GridPoint crossing))
                {
                    hot.Add(crossing);
                }
            }

            active.Add(i);
        }

        Span<GridPoint> span = CollectionsMarshal.AsSpan(hot);
        SortPoints(span, byY: false);
        int write = 0;
        for (int i = 0; i < span.Length; i++)
        {
            if (write == 0 || span[i] != span[write - 1])
            {
                span[write++] = span[i];
            }
        }

        hot.RemoveRange(write, hot.Count - write);
    }

    // Twice the signed area of the triangle (a, b, c): positive when c is left of the directed line a -> b. |result| <= 2^62.
    private static long Orient(long ax, long ay, long bx, long by, long cx, long cy)
    {
        return ((bx - ax) * (cy - ay)) - ((by - ay) * (cx - ax));
    }

    // Finds a proper crossing (interiors of both edges, not collinear) and rounds it to the grid, halves toward +infinity.
    private static bool TryCross(Segment s, Segment t, out GridPoint crossing)
    {
        crossing = default;
        long d1 = Orient(t.X0, t.Y0, t.X1, t.Y1, s.X0, s.Y0);
        long d2 = Orient(t.X0, t.Y0, t.X1, t.Y1, s.X1, s.Y1);
        if (d1 == 0 || d2 == 0 || (d1 > 0) == (d2 > 0))
        {
            return false;
        }

        long d3 = Orient(s.X0, s.Y0, s.X1, s.Y1, t.X0, t.Y0);
        long d4 = Orient(s.X0, s.Y0, s.X1, s.Y1, t.X1, t.Y1);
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
        Int128 x = ((Int128)s.X0 * v) + ((Int128)dx * u);
        Int128 y = ((Int128)s.Y0 * v) + ((Int128)dy * u);
        crossing = new GridPoint(RoundQuotient(x, v), RoundQuotient(y, v));
        return true;
    }

    // Rounds n / d to the nearest integer, halves toward +infinity: floor((2n + d) / 2d) for d > 0.
    private static int RoundQuotient(Int128 n, Int128 d)
    {
        if (d < 0)
        {
            n = -n;
            d = -d;
        }

        Int128 numerator = (2 * n) + d;
        Int128 denominator = 2 * d;
        Int128 quotient = numerator / denominator;
        if (numerator % denominator != 0 && numerator < 0)
        {
            quotient--;
        }

        return (int)quotient;
    }

    // ---- Routing ------------------------------------------------------------------------------------------------------

    // Reroutes every segment through the centers of the hot pixels it touches other than its own end points.
    private static void Route(ReadOnlySpan<Segment> segments, List<GridPoint> hotByX, Workspace space, List<Segment> next, out bool changed)
    {
        List<Touch> touched = space.Touched;
        space.HotByY.Clear();
        space.HotByY.AddRange(hotByX);
        Span<GridPoint> hotByY = CollectionsMarshal.AsSpan(space.HotByY);
        SortPoints(hotByY, byY: true);
        ReadOnlySpan<GridPoint> byX = CollectionsMarshal.AsSpan(hotByX);

        changed = false;
        _ = next.EnsureCapacity(segments.Length);
        foreach (Segment s in segments)
        {
            touched.Clear();
            long dx = (long)s.X1 - s.X0;
            long dy = (long)s.Y1 - s.Y0;
            int minY = Math.Min(s.Y0, s.Y1);
            int maxY = Math.Max(s.Y0, s.Y1);

            // A cell of side 1 around an integer center c meets the segment only if c lies in the segment's integer bounding box;
            // scan the points of its columns or those of its rows, whichever are fewer: a line of text has many points in the rows of every segment. The order does not matter, because
            // the touched points are sorted.
            int column = LowerBoundX(byX, s.X0);
            int columnEnd = UpperBoundX(byX, s.X1);
            int row = LowerBoundY(hotByY, minY);
            int rowEnd = UpperBoundY(hotByY, maxY);
            if (columnEnd - column <= rowEnd - row)
            {
                for (int k = column; k < columnEnd; k++)
                {
                    GridPoint c = byX[k];
                    if (c.Y >= minY && c.Y <= maxY)
                    {
                        Consider(s, dx, dy, c, touched);
                    }
                }
            }
            else
            {
                for (int k = row; k < rowEnd; k++)
                {
                    GridPoint c = hotByY[k];
                    if (c.X >= s.X0 && c.X <= s.X1)
                    {
                        Consider(s, dx, dy, c, touched);
                    }
                }
            }

            if (touched.Count == 0)
            {
                next.Add(s);
                continue;
            }

            changed = true;
            Span<Touch> order = CollectionsMarshal.AsSpan(touched);
            order.Sort(static (a, b) => Touch.Compare(a, b));
            var previous = new GridPoint(s.X0, s.Y0);
            foreach (Touch touch in order)
            {
                AddPiece(next, previous, touch.Center, s.Weight);
                previous = touch.Center;
            }

            AddPiece(next, previous, new GridPoint(s.X1, s.Y1), s.Weight);
        }

    }

    private static void Consider(Segment s, long dx, long dy, GridPoint c, List<Touch> touched)
    {
        if ((c.X == s.X0 && c.Y == s.Y0) || (c.X == s.X1 && c.Y == s.Y1))
        {
            return;
        }

        // Twice the orientation at the corner c + (ox, oy)/2 of the closed cell is 2·side + dx·oy − dy·ox, so the corners lie strictly
        // on both sides of the segment's line when |2·side| < |dx| + |dy| (dx >= 0). The segment's bounding box overlaps the cell, so
        // by separating axes the segment then crosses the cell's interior. When |2·side| equals |dx| + |dy|, which needs dx and dy
        // both nonzero (end points are on the grid, cell edges halfway between), the segment meets the closed cell at one corner
        // only: the half-open cell keeps its corner (−½, −½), which is the touching corner when 2·side is positive and dy negative.
        long twiceSide = 2 * Orient(s.X0, s.Y0, s.X1, s.Y1, c.X, c.Y);
        long reach = dx + Math.Abs(dy);
        bool meets = Math.Abs(twiceSide) < reach || (twiceSide == reach && dy < 0);
        if (meets)
        {
            long along = (((long)c.X - s.X0) * dx) + (((long)c.Y - s.Y0) * dy);
            touched.Add(new Touch(along, c));
        }
    }

    // The coordinates end far below the largest integer (MaxGridCoordinate).
    private static int UpperBoundX(ReadOnlySpan<GridPoint> sorted, int x)
    {
        return LowerBoundX(sorted, x + 1);
    }

    private static int UpperBoundY(ReadOnlySpan<GridPoint> sorted, int y)
    {
        return LowerBoundY(sorted, y + 1);
    }

    private static int LowerBoundX(ReadOnlySpan<GridPoint> sorted, int x)
    {
        int lo = 0;
        int hi = sorted.Length;
        while (lo < hi)
        {
            int mid = (int)((uint)(lo + hi) >> 1);
            if (sorted[mid].X < x)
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

    private static int LowerBoundY(ReadOnlySpan<GridPoint> sorted, int y)
    {
        int lo = 0;
        int hi = sorted.Length;
        while (lo < hi)
        {
            int mid = (int)((uint)(lo + hi) >> 1);
            if (sorted[mid].Y < y)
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

    // ---- Winding numbers ----------------------------------------------------------------------------------------------

    // For each edge, sums the weights of the non-vertical edges below a sample point next to it: just below the midpoint of a
    // non-vertical edge (its right side), just left of the midpoint of a vertical one (its left side). The sample positions are
    // keyed in quarter grid units: 2·(x0 + x1) for a non-vertical edge, 4·x − 1 for a vertical one; an edge f crosses the
    // vertical line of a sample at key K when 4·f.x0 <= K < 4·f.x1.
    private static void WriteWindings(ReadOnlySpan<Segment> segments, IBufferWriter<SweepEdge> edges)
    {
        int n = segments.Length;
        long[] queries = new long[n];
        int[] order = new int[n];
        for (int i = 0; i < n; i++)
        {
            Segment s = segments[i];
            queries[i] = s.X0 == s.X1 ? (4L * s.X0) - 1 : 2L * ((long)s.X0 + s.X1);
            order[i] = i;
        }

        // By key, then by index: the sort of the runtime is not stable.
        long[] keys = ArrayPool<long>.Shared.Rent(n);
        queries.CopyTo(keys, 0);
        keys.AsSpan(0, n).Sort(order.AsSpan());
        for (int i = 0; i < n;)
        {
            int end = i + 1;
            while (end < n && keys[end] == keys[i])
            {
                end++;
            }

            if (end - i > 1)
            {
                order.AsSpan(i, end - i).Sort();
            }

            i = end;
        }

        ArrayPool<long>.Shared.Return(keys);

        int[] below = new int[n];
        var active = new List<int>();
        int entering = 0;
        foreach (int q in order)
        {
            long key = queries[q];

            // The segments are sorted by x0, so they enter in order.
            while (entering < n && 4L * segments[entering].X0 <= key)
            {
                if (segments[entering].X0 != segments[entering].X1)
                {
                    active.Add(entering);
                }

                entering++;
            }

            int keep = 0;
            for (int k = 0; k < active.Count; k++)
            {
                if (4L * segments[active[k]].X1 > key)
                {
                    active[keep++] = active[k];
                }
            }

            active.RemoveRange(keep, active.Count - keep);

            // The sample point, doubled: the midpoint of the edge (on the vertical line itself for a vertical edge, whose sample
            // lies an infinitesimal step to the left, where the same edges are below it).
            Segment e = segments[q];
            long px = (long)e.X0 + e.X1;
            long py = (long)e.Y0 + e.Y1;
            int sum = 0;
            foreach (int k in active)
            {
                if (k == q)
                {
                    continue;
                }

                // f lies below the sample when the sample is left of f (f runs toward +x); this is twice that orientation, at most
                // 2^62 in magnitude. After snap rounding no other edge passes through the midpoint of e, so it is never zero.
                Segment f = segments[k];
                long side = (((long)f.X1 - f.X0) * (py - (2L * f.Y0))) - (((long)f.Y1 - f.Y0) * (px - (2L * f.X0)));
                if (side > 0)
                {
                    sum += f.Weight;
                }
            }

            below[q] = sum;
        }

        Span<SweepEdge> output = edges.GetSpan(n);
        for (int i = 0; i < n; i++)
        {
            Segment s = segments[i];
            var from = new GridPoint(s.X0, s.Y0);
            var to = new GridPoint(s.X1, s.Y1);

            // Left of a non-vertical edge is above it; left of a vertical edge (running toward +y) is toward −x. Crossing an edge from
            // right to left adds its weight.
            output[i] = s.X0 == s.X1
                ? new SweepEdge(from, to, below[i], below[i] - s.Weight)
                : new SweepEdge(from, to, below[i] + s.Weight, below[i]);
        }

        edges.Advance(n);
    }

    // A segment in canonical form: (X0, Y0) before (X1, Y1) in x, then y. Weight counts input edges running from start to end
    // minus those running the other way.
    // The working lists of a call. A page splits hundreds of small outlines, and the lists of one serve the next.
    private sealed class Workspace
    {
        private const int MaxKept = 16 * 1024;

        public List<Segment> Segments { get; } = [];

        public List<Segment> Spare { get; } = [];

        public List<GridPoint> Hot { get; } = [];

        public List<GridPoint> HotByY { get; } = [];

        public List<Touch> Touched { get; } = [];

        // False for lists that one large outline made too large to keep.
        public bool TryClear()
        {
            Segments.Clear();
            Spare.Clear();
            Hot.Clear();
            HotByY.Clear();
            Touched.Clear();
            return Math.Max(Math.Max(Segments.Capacity, Spare.Capacity), Math.Max(Math.Max(Hot.Capacity, HotByY.Capacity), Touched.Capacity)) <= MaxKept;
        }
    }

    private readonly record struct Segment(int X0, int Y0, int X1, int Y1, int Weight)
    {
        public static int CompareEnds(Segment a, Segment b)
        {
            if (a.X0 != b.X0)
            {
                return a.X0.CompareTo(b.X0);
            }

            if (a.Y0 != b.Y0)
            {
                return a.Y0.CompareTo(b.Y0);
            }

            return a.X1 != b.X1 ? a.X1.CompareTo(b.X1) : a.Y1.CompareTo(b.Y1);
        }
    }

    // A hot pixel center touched by a segment, with its projection on the segment's direction.
    private readonly record struct Touch(long Along, GridPoint Center)
    {
        public static int Compare(Touch a, Touch b)
        {
            if (a.Along != b.Along)
            {
                return a.Along.CompareTo(b.Along);
            }

            return SweepLine.Compare(a.Center, b.Center);
        }
    }
}
