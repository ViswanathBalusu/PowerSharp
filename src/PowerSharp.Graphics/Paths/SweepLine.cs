// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Threading;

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
/// which leaves every edge outside the cells of the vertices it does not end at. It comes to an end for every input, because a route goes on
/// in x and y and its pieces get shorter with each vertex. The repeated passes can add to the drift where many vertices lie close along
/// an edge, so choose the grid step well below the flattening tolerance.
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
/// <b>Sweep.</b> Crossings are found by a plane sweep over x that keeps the edges at the sweep line in their order from below, in
/// O((n + k) log n) for n edges with k crossings (<see cref="CrossingSweep"/>); a second sweep sums the weights below each edge for
/// the winding numbers. Hot pixels are looked up in a tree of boxes (<see cref="HotPixelIndex"/>), and a repeated pass looks only at
/// the pieces that the one before it made.
/// </para>
/// <para>
/// <b>Determinism.</b> Snapping divides in <see cref="double"/> and rounds half to even, both correctly rounded; the rest uses 64-bit
/// and 128-bit integers with no rounding until a crossing is rounded to the grid. The output is therefore bit-identical on every
/// platform and independent of the order of the subpaths (FR-DLS-103).
/// </para>
/// <para>
/// <b>Range and cost.</b> Snapped coordinates must lie within ±<see cref="MaxGridCoordinate"/>, which keeps every orientation test
/// in 64 bits. A call allocates its working memory, proportional to the number of edges and vertices of the input and the output.
/// </para>
/// </remarks>
public static class SweepLine
{
    /// <summary>The largest absolute value of a snapped coordinate, in grid units: 2²⁹.</summary>
    public const int MaxGridCoordinate = 1 << 29;

    // The number of steps between two looks at the cancellation token.
    private const int CancellationInterval = 1024;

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
        Split(points, subpaths, gridStep, edges, CancellationToken.None);
    }

    /// <summary>Splits the edges of flattened outlines at every intersection and labels each piece with the winding numbers on its sides, until it is told to stop.</summary>
    /// <param name="points">The flattened points, as <see cref="Flattener"/> writes them.</param>
    /// <param name="subpaths">The subpaths; each one indexes a run of <paramref name="points"/> and is filled as a closed polygon.</param>
    /// <param name="gridStep">The grid spacing that points and crossings are snapped to, in the space of the points; it must be positive and finite. Choose it well below the flattening tolerance.</param>
    /// <param name="edges">Receives the edges of the planar subdivision, in the order of their end points; nothing when the work is stopped.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <exception cref="ArgumentNullException"><paramref name="edges"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="gridStep"/> is not positive and finite, a subpath's run lies outside <paramref name="points"/>, or a point is not
    /// finite or snaps outside ±<see cref="MaxGridCoordinate"/>.
    /// </exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    public static void Split(ReadOnlySpan<Vector2> points, ReadOnlySpan<FlatSubpath> subpaths, float gridStep, IBufferWriter<SweepEdge> edges, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(edges);
        ValidateGridStep(gridStep);
        cancellationToken.ThrowIfCancellationRequested();

        // Taken from the thread and put back after success, so that a call inside another one or an exception never meets lists in use.
        Workspace space = t_workspace ?? new Workspace();
        t_workspace = null;
        List<SweepSegment> segments = space.Segments;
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
                AddSegment(segments, previous, current);
                previous = current;
            }

            AddSegment(segments, previous, first);
        }

        Normalize(segments);
        if (segments.Count > 0)
        {
            Round(space, cancellationToken);
            WriteWindings(CollectionsMarshal.AsSpan(segments), space.Order, edges, cancellationToken);
        }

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

    // Adds the edge from p to q in canonical form, unless it has no length.
    private static void AddSegment(List<SweepSegment> segments, GridPoint p, GridPoint q)
    {
        int order = p.X != q.X ? p.X.CompareTo(q.X) : p.Y.CompareTo(q.Y);
        if (order < 0)
        {
            segments.Add(new SweepSegment(p.X, p.Y, q.X, q.Y, 1));
        }
        else if (order > 0)
        {
            segments.Add(new SweepSegment(q.X, q.Y, p.X, p.Y, -1));
        }
    }

    // Sorts the segments by their end points, merges coincident ones by summing their weights and drops those that cancel out.
    private static void Normalize(List<SweepSegment> segments)
    {
        Span<SweepSegment> span = CollectionsMarshal.AsSpan(segments);
        SortByEnds(span);
        int write = 0;
        int i = 0;
        while (i < span.Length)
        {
            SweepSegment merged = span[i];
            int weight = 0;
            int j = i;
            while (j < span.Length && CompareEnds(span[j], merged) == 0)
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

    private static int CompareEnds(SweepSegment a, SweepSegment b)
    {
        int order = SweepSegment.CompareStarts(a, b);
        if (order != 0)
        {
            return order;
        }

        return a.X1 != b.X1 ? a.X1.CompareTo(b.X1) : a.Y1.CompareTo(b.Y1);
    }

    /// <summary>Sorts points by x, then y, and keeps one of each.</summary>
    internal static void SortAndMerge(List<GridPoint> points)
    {
        Span<GridPoint> span = CollectionsMarshal.AsSpan(points);
        SortPoints(span);
        int write = 0;
        for (int i = 0; i < span.Length; i++)
        {
            if (write == 0 || span[i] != span[write - 1])
            {
                span[write++] = span[i];
            }
        }

        points.RemoveRange(write, points.Count - write);
    }

    // The sorts below work on whole numbers that order as the points do: the runtime sorts those without calling a comparison, and the sorts are most of the work of a sweep.
    private static ulong Key(int high, int low)
    {
        return ((ulong)((uint)high ^ 0x8000_0000u) << 32) | ((uint)low ^ 0x8000_0000u);
    }

    private static void SortPoints(Span<GridPoint> points)
    {
        ulong[] rented = ArrayPool<ulong>.Shared.Rent(points.Length);
        Span<ulong> keys = rented.AsSpan(0, points.Length);
        for (int i = 0; i < keys.Length; i++)
        {
            keys[i] = Key(points[i].X, points[i].Y);
        }

        keys.Sort();
        for (int i = 0; i < keys.Length; i++)
        {
            int high = (int)((uint)(keys[i] >> 32) ^ 0x8000_0000u);
            int low = (int)((uint)keys[i] ^ 0x8000_0000u);
            points[i] = new GridPoint(high, low);
        }

        ArrayPool<ulong>.Shared.Return(rented);
    }

    private static void SortByEnds(Span<SweepSegment> segments)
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
                segments[i..end].Sort(static (a, b) => CompareEnds(a, b));
            }

            i = end;
        }

        ArrayPool<ulong>.Shared.Return(rented);
    }

    // ---- Snap rounding ------------------------------------------------------------------------------------------------

    // Iterated snap rounding. The hot pixels are the end points and the crossings of the segments. The first pass routes every segment through the hot pixels it
    // meets, and leaves no crossings between the pieces (Hobby). So the hot pixels of a later pass are those where a piece still ends, a part of those before,
    // and only the pieces that the pass before made can meet one: a pass looks at these alone. A route goes on in x and in y, so the lengths of the pieces along
    // the axes add up to that of the segment, and the passes come to an end for every input.
    private static void Round(Workspace space, CancellationToken cancellationToken)
    {
        List<SweepSegment> segments = space.Segments;
        List<GridPoint> hot = space.Hot;
        _ = hot.EnsureCapacity(2 * segments.Count);
        foreach (SweepSegment segment in segments)
        {
            hot.Add(new GridPoint(segment.X0, segment.Y0));
            hot.Add(new GridPoint(segment.X1, segment.Y1));
        }

        space.Crossings.Collect(CollectionsMarshal.AsSpan(segments), hot, cancellationToken);
        SortAndMerge(hot);
        HotPixelIndex pixels = space.Pixels;
        pixels.Build(CollectionsMarshal.AsSpan(hot));

        // From here on a piece is known by the numbers of its ends, whose order is the canonical one.
        List<ulong> work = space.Work;
        foreach (SweepSegment segment in segments)
        {
            int from = pixels.IndexOf(new GridPoint(segment.X0, segment.Y0));
            int to = pixels.IndexOf(new GridPoint(segment.X1, segment.Y1));
            work.Add(PieceKey(from, to));
        }

        Dictionary<ulong, int> pieces = space.Pieces;
        PieceChanges changes = space.Changes;
        for (int pass = 0; work.Count > 0; pass++)
        {
            changes.Clear();
            for (int i = 0; i < work.Count; i++)
            {
                if (i % CancellationInterval == 0)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                }

                int from = (int)(work[i] >> 32);
                int to = (int)(uint)work[i];
                pixels.Find(from, to, space.Touched);
                if (space.Touched.Count == 0)
                {
                    continue;
                }

                int weight = pass == 0 ? segments[i].Weight : pieces[work[i]];
                changes.Add(work[i], -weight);
                foreach (HotPixelIndex.Touch touch in space.Touched)
                {
                    // The pixels come in the order of the segment, which is that of their numbers but for a segment that goes down in one column of pixels.
                    AddPiece(changes, from, touch.Point, weight);
                    from = touch.Point;
                }

                AddPiece(changes, from, to, weight);
            }

            if (pass == 0)
            {
                if (changes.Count == 0)
                {
                    return;
                }

                pixels.Degrees.Clear();
                for (int i = 0; i < work.Count; i++)
                {
                    pieces.Add(work[i], segments[i].Weight);
                    Count(pixels, work[i], 1);
                }
            }

            // All pieces of a pass are routed through the same pixels, so the changes wait until its end. A piece that changed is looked at again in the next pass.
            changes.Merge();
            work.Clear();
            for (int i = 0; i < changes.Count; i++)
            {
                (ulong piece, int change) = changes[i];
                int before = pieces.GetValueOrDefault(piece);
                int after = before + change;
                if (after != 0)
                {
                    pieces[piece] = after;
                    work.Add(piece);
                }
                else
                {
                    _ = pieces.Remove(piece);
                }

                if ((before != 0) != (after != 0))
                {
                    Count(pixels, piece, after != 0 ? 1 : -1);
                }
            }
        }

        foreach (ulong piece in pieces.Keys)
        {
            work.Add(piece);
        }

        work.Sort();
        segments.Clear();
        ReadOnlySpan<GridPoint> points = pixels.Points;
        foreach (ulong piece in work)
        {
            GridPoint from = points[(int)(piece >> 32)];
            GridPoint to = points[(int)(uint)piece];
            segments.Add(new SweepSegment(from.X, from.Y, to.X, to.Y, pieces[piece]));
        }
    }

    private static ulong PieceKey(int from, int to)
    {
        return ((ulong)(uint)from << 32) | (uint)to;
    }

    private static void AddPiece(PieceChanges changes, int from, int to, int weight)
    {
        if (from < to)
        {
            changes.Add(PieceKey(from, to), weight);
        }
        else
        {
            changes.Add(PieceKey(to, from), -weight);
        }
    }

    private static void Count(HotPixelIndex pixels, ulong piece, int change)
    {
        pixels.Degrees[(int)(piece >> 32)] += change;
        pixels.Degrees[(int)(uint)piece] += change;
    }

    // ---- Winding numbers ----------------------------------------------------------------------------------------------

    // For each segment, sums the weights of the segments that are not vertical and pass below it. The pieces meet only at their ends, so their order along the
    // sweep line never changes and the sum is the same everywhere along a piece: it is taken where the piece enters. A vertical piece takes the sum below its
    // middle just before the sweep line reaches it, which is the winding number on its left.
    private static void WriteWindings(ReadOnlySpan<SweepSegment> segments, SweepOrder order, IBufferWriter<SweepEdge> edges, CancellationToken cancellationToken)
    {
        int n = segments.Length;
        long[] rentedEnds = ArrayPool<long>.Shared.Rent(n);
        int[] rentedSums = ArrayPool<int>.Shared.Rent(n);
        Span<long> ends = rentedEnds.AsSpan(0, n);
        Span<int> below = rentedSums.AsSpan(0, n);
        for (int i = 0; i < n; i++)
        {
            ends[i] = ((long)segments[i].X1 << 32) | (uint)i;
        }

        ends.Sort();
        order.Reset(n);
        int end = 0;
        for (int start = 0; start < n;)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int x = segments[start].X0;
            for (; end < n && (int)(ends[end] >> 32) < x; end++)
            {
                Leave(segments, (int)(uint)ends[end], order);
            }

            int next = start;
            for (; next < n && segments[next].X0 == x; next++)
            {
                if (segments[next].IsVertical)
                {
                    below[next] = order.WeightBelow(segments, x, (long)segments[next].Y0 + segments[next].Y1);
                }
            }

            for (; end < n && (int)(ends[end] >> 32) == x; end++)
            {
                Leave(segments, (int)(uint)ends[end], order);
            }

            for (int i = start; i < next; i++)
            {
                if (!segments[i].IsVertical)
                {
                    order.Insert(segments, i);
                }
            }

            for (int i = start; i < next; i++)
            {
                if (!segments[i].IsVertical)
                {
                    below[i] = order.WeightBelow(i);
                }
            }

            start = next;
        }

        Span<SweepEdge> output = edges.GetSpan(n);
        for (int i = 0; i < n; i++)
        {
            SweepSegment s = segments[i];
            var from = new GridPoint(s.X0, s.Y0);
            var to = new GridPoint(s.X1, s.Y1);

            // Left of a non-vertical edge is above it; left of a vertical edge (running toward +y) is toward −x. Crossing an edge from
            // right to left adds its weight.
            output[i] = s.IsVertical
                ? new SweepEdge(from, to, below[i], below[i] - s.Weight)
                : new SweepEdge(from, to, below[i] + s.Weight, below[i]);
        }

        edges.Advance(n);
        ArrayPool<long>.Shared.Return(rentedEnds);
        ArrayPool<int>.Shared.Return(rentedSums);
    }

    private static void Leave(ReadOnlySpan<SweepSegment> segments, int segment, SweepOrder order)
    {
        if (!segments[segment].IsVertical)
        {
            order.Remove(segment);
        }
    }

    // The pieces that a pass takes away and adds, each with the change of its weight.
    private sealed class PieceChanges
    {
        private readonly List<ulong> _pieces = [];
        private readonly List<int> _weights = [];
        private int _merge = MinMerge;

        private const int MinMerge = 64 * 1024;

        public int Count => _pieces.Count;

        public int Capacity => _pieces.Capacity;

        public (ulong Piece, int Change) this[int index] => (_pieces[index], _weights[index]);

        public void Clear()
        {
            _pieces.Clear();
            _weights.Clear();
            _merge = MinMerge;
        }

        public void Add(ulong piece, int change)
        {
            // Many segments can end up on few pieces; their number must not set the memory.
            if (_pieces.Count >= _merge)
            {
                Merge();
                _merge = Math.Max(_merge, 2 * _pieces.Count);
            }

            _pieces.Add(piece);
            _weights.Add(change);
        }

        // Sorts the pieces and keeps one of each, also when its changes cancel out: it was routed anew and has to be looked at again.
        public void Merge()
        {
            Span<ulong> pieces = CollectionsMarshal.AsSpan(_pieces);
            Span<int> weights = CollectionsMarshal.AsSpan(_weights);
            pieces.Sort(weights);
            int write = 0;
            for (int i = 0; i < pieces.Length; i++)
            {
                if (write > 0 && pieces[write - 1] == pieces[i])
                {
                    weights[write - 1] += weights[i];
                }
                else
                {
                    pieces[write] = pieces[i];
                    weights[write++] = weights[i];
                }
            }

            _pieces.RemoveRange(write, _pieces.Count - write);
            _weights.RemoveRange(write, _weights.Count - write);
        }
    }

    // The working memory of a call. A page splits hundreds of small outlines, and the lists of one serve the next.
    private sealed class Workspace
    {
        private const int MaxKept = 16 * 1024;

        public Workspace()
        {
            Order = new SweepOrder();
            Crossings = new CrossingSweep(Order);
        }

        public List<SweepSegment> Segments { get; } = [];

        public List<GridPoint> Hot { get; } = [];

        public List<HotPixelIndex.Touch> Touched { get; } = [];

        public List<ulong> Work { get; } = [];

        public Dictionary<ulong, int> Pieces { get; } = [];

        public PieceChanges Changes { get; } = new();

        public HotPixelIndex Pixels { get; } = new();

        public SweepOrder Order { get; }

        public CrossingSweep Crossings { get; }

        // False for lists that one large outline made too large to keep.
        public bool TryClear()
        {
            Segments.Clear();
            Hot.Clear();
            Touched.Clear();
            Work.Clear();
            Pieces.Clear();
            Changes.Clear();
            int lists = Math.Max(Math.Max(Segments.Capacity, Hot.Capacity), Math.Max(Touched.Capacity, Work.Capacity));
            int tables = Math.Max(Math.Max(Pieces.Capacity, Changes.Capacity), Math.Max(Pixels.Capacity, Math.Max(Order.Capacity, Crossings.Capacity)));
            return Math.Max(lists, tables) <= MaxKept;
        }
    }
}
