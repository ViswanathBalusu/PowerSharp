// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Numerics;
using PowerSharp.Graphics.Paths;

namespace PowerSharp.Graphics.Paints.Evaluation;

/// <summary>
/// The flattened boundary of a shape with an exact nearest-distance query (spec 03 section 6.5, FR-DLS-035): the segments of
/// every subpath, each treated as closed, in a bounding-box tree.
/// </summary>
/// <remarks>
/// <para>
/// The distance is the exact Euclidean distance from the point to the nearest segment, each segment taken as a closed
/// point set, in double precision. The tree only skips segments that provably cannot be nearer, so the result equals the
/// minimum over all segments computed with the same per-segment formula; it does not depend on the traversal order.
/// </para>
/// <para>
/// A subpath contributes its consecutive point pairs and, whether it is closed or not, the segment from its last point back to
/// its first, because a fill closes every subpath. A subpath with a single point has no extent and contributes nothing.
/// Segments with a point that is not finite are dropped. The tree is built by median splits on the longer axis of the segment
/// midpoints with ties broken by segment index, so it is the same on every platform.
/// </para>
/// </remarks>
internal sealed class BoundaryIndex
{
    private const int LeafSize = 4;
    private const int StackSize = 128;

    // Four doubles per segment, in tree order: ax, ay, bx, by.
    private readonly double[] _segments;
    private readonly Node[] _nodes;

    private BoundaryIndex(double[] segments, Node[] nodes, double minX, double minY, double maxX, double maxY)
    {
        _segments = segments;
        _nodes = nodes;
        MinX = minX;
        MinY = minY;
        MaxX = maxX;
        MaxY = maxY;
    }

    /// <summary>Gets a value that tells whether the boundary has no segment.</summary>
    internal bool IsEmpty => _nodes.Length == 0;

    /// <summary>Gets the number of segments.</summary>
    internal int SegmentCount => _segments.Length / 4;

    /// <summary>Gets the smallest x of any segment end point; 0 when the index is empty.</summary>
    internal double MinX { get; }

    /// <summary>Gets the smallest y of any segment end point; 0 when the index is empty.</summary>
    internal double MinY { get; }

    /// <summary>Gets the largest x of any segment end point; 0 when the index is empty.</summary>
    internal double MaxX { get; }

    /// <summary>Gets the largest y of any segment end point; 0 when the index is empty.</summary>
    internal double MaxY { get; }

    /// <summary>Gets the tolerance that flattens a path to within 1e-4 of the larger extent of its control points.</summary>
    /// <param name="path">The path.</param>
    /// <returns>A positive finite tolerance.</returns>
    internal static float FlatteningTolerance(Path path)
    {
        ArgumentNullException.ThrowIfNull(path);
        ReadOnlySpan<Vector2> points = path.Points;
        float minX = float.PositiveInfinity;
        float minY = float.PositiveInfinity;
        float maxX = float.NegativeInfinity;
        float maxY = float.NegativeInfinity;
        for (int i = 0; i < points.Length; i++)
        {
            Vector2 p = points[i];
            if (float.IsFinite(p.X) && float.IsFinite(p.Y))
            {
                minX = Math.Min(minX, p.X);
                minY = Math.Min(minY, p.Y);
                maxX = Math.Max(maxX, p.X);
                maxY = Math.Max(maxY, p.Y);
            }
        }

        double extent = Math.Max((double)maxX - minX, (double)maxY - minY);
        float tolerance = (float)(extent * 1e-4);
        return tolerance > 0f && float.IsFinite(tolerance) ? tolerance : 1e-4f;
    }

    /// <summary>Flattens a path and builds the index.</summary>
    /// <param name="path">The path; its curves are flattened within <paramref name="tolerance"/>.</param>
    /// <param name="tolerance">The flattening tolerance, positive and finite, in the space of the path.</param>
    /// <returns>The index.</returns>
    internal static BoundaryIndex Create(Path path, float tolerance)
    {
        ArgumentNullException.ThrowIfNull(path);
        var points = new ArrayBufferWriter<Vector2>();
        var subpaths = new ArrayBufferWriter<FlatSubpath>();
        Flattener.Flatten(path, tolerance, points, subpaths);
        ReadOnlySpan<Vector2> flat = points.WrittenSpan;
        ReadOnlySpan<FlatSubpath> runs = subpaths.WrittenSpan;

        var raw = new List<double>();
        for (int s = 0; s < runs.Length; s++)
        {
            FlatSubpath run = runs[s];
            if (run.Count < 2)
            {
                continue;
            }

            for (int i = 0; i < run.Count; i++)
            {
                Vector2 a = flat[run.Start + i];
                Vector2 b = flat[run.Start + ((i + 1) % run.Count)];
                if (float.IsFinite(a.X) && float.IsFinite(a.Y) && float.IsFinite(b.X) && float.IsFinite(b.Y))
                {
                    raw.Add(a.X);
                    raw.Add(a.Y);
                    raw.Add(b.X);
                    raw.Add(b.Y);
                }
            }
        }

        int count = raw.Count / 4;
        if (count == 0)
        {
            return new BoundaryIndex([], [], 0.0, 0.0, 0.0, 0.0);
        }

        double[] source = raw.ToArray();
        int[] order = new int[count];
        double[] centerX = new double[count];
        double[] centerY = new double[count];
        double minX = double.PositiveInfinity;
        double minY = double.PositiveInfinity;
        double maxX = double.NegativeInfinity;
        double maxY = double.NegativeInfinity;
        for (int i = 0; i < count; i++)
        {
            order[i] = i;
            double ax = source[i * 4];
            double ay = source[(i * 4) + 1];
            double bx = source[(i * 4) + 2];
            double by = source[(i * 4) + 3];
            centerX[i] = (ax + bx) * 0.5;
            centerY[i] = (ay + by) * 0.5;
            minX = Math.Min(minX, Math.Min(ax, bx));
            minY = Math.Min(minY, Math.Min(ay, by));
            maxX = Math.Max(maxX, Math.Max(ax, bx));
            maxY = Math.Max(maxY, Math.Max(ay, by));
        }

        var nodes = new List<Node>();
        Build(source, order, centerX, centerY, 0, count, nodes);

        double[] ordered = new double[count * 4];
        for (int i = 0; i < count; i++)
        {
            Array.Copy(source, order[i] * 4, ordered, i * 4, 4);
        }

        return new BoundaryIndex(ordered, nodes.ToArray(), minX, minY, maxX, maxY);
    }

    /// <summary>Gets the exact distance from a point to the nearest segment.</summary>
    /// <param name="x">The x coordinate.</param>
    /// <param name="y">The y coordinate.</param>
    /// <returns>The distance; positive infinity when the index is empty.</returns>
    internal double Distance(double x, double y)
    {
        double squared = DistanceSquared(x, y);
        return double.IsPositiveInfinity(squared) ? squared : Math.Sqrt(squared);
    }

    /// <summary>Gets the squared distance from a point to the segment with the given end points.</summary>
    /// <param name="px">The x coordinate of the point.</param>
    /// <param name="py">The y coordinate of the point.</param>
    /// <param name="ax">The x coordinate of the first end point.</param>
    /// <param name="ay">The y coordinate of the first end point.</param>
    /// <param name="bx">The x coordinate of the second end point.</param>
    /// <param name="by">The y coordinate of the second end point.</param>
    /// <returns>The squared Euclidean distance from the point to the closed segment.</returns>
    internal static double SegmentDistanceSquared(double px, double py, double ax, double ay, double bx, double by)
    {
        double vx = bx - ax;
        double vy = by - ay;
        double wx = px - ax;
        double wy = py - ay;
        double lengthSquared = (vx * vx) + (vy * vy);
        double t = 0.0;
        if (lengthSquared > 0.0)
        {
            t = ((wx * vx) + (wy * vy)) / lengthSquared;
            t = t < 0.0 ? 0.0 : (t > 1.0 ? 1.0 : t);
        }

        double dx = wx - (t * vx);
        double dy = wy - (t * vy);
        return (dx * dx) + (dy * dy);
    }

    private static int Build(double[] source, int[] order, double[] centerX, double[] centerY, int start, int end, List<Node> nodes)
    {
        double minX = double.PositiveInfinity;
        double minY = double.PositiveInfinity;
        double maxX = double.NegativeInfinity;
        double maxY = double.NegativeInfinity;
        double cMinX = double.PositiveInfinity;
        double cMinY = double.PositiveInfinity;
        double cMaxX = double.NegativeInfinity;
        double cMaxY = double.NegativeInfinity;
        for (int i = start; i < end; i++)
        {
            int k = order[i] * 4;
            minX = Math.Min(minX, Math.Min(source[k], source[k + 2]));
            minY = Math.Min(minY, Math.Min(source[k + 1], source[k + 3]));
            maxX = Math.Max(maxX, Math.Max(source[k], source[k + 2]));
            maxY = Math.Max(maxY, Math.Max(source[k + 1], source[k + 3]));
            cMinX = Math.Min(cMinX, centerX[order[i]]);
            cMinY = Math.Min(cMinY, centerY[order[i]]);
            cMaxX = Math.Max(cMaxX, centerX[order[i]]);
            cMaxY = Math.Max(cMaxY, centerY[order[i]]);
        }

        int index = nodes.Count;
        nodes.Add(new Node { MinX = minX, MinY = minY, MaxX = maxX, MaxY = maxY });
        if (end - start <= LeafSize)
        {
            nodes[index] = new Node { MinX = minX, MinY = minY, MaxX = maxX, MaxY = maxY, Left = -1, Right = -1, Start = start, Count = end - start };
            return index;
        }

        double[] keys = (cMaxX - cMinX) >= (cMaxY - cMinY) ? centerX : centerY;
        Array.Sort(order, start, end - start, new KeyComparer(keys));
        int middle = start + ((end - start) / 2);
        int left = Build(source, order, centerX, centerY, start, middle, nodes);
        int right = Build(source, order, centerX, centerY, middle, end, nodes);
        nodes[index] = new Node { MinX = minX, MinY = minY, MaxX = maxX, MaxY = maxY, Left = left, Right = right, Start = 0, Count = 0 };
        return index;
    }

    private double DistanceSquared(double x, double y)
    {
        if (_nodes.Length == 0)
        {
            return double.PositiveInfinity;
        }

        double best = double.PositiveInfinity;
        Span<int> stack = stackalloc int[StackSize];
        int top = 0;
        stack[top++] = 0;
        while (top > 0)
        {
            Node node = _nodes[stack[--top]];
            if (BoxDistanceSquared(node, x, y) >= best)
            {
                continue;
            }

            if (node.Left < 0)
            {
                int end = node.Start + node.Count;
                for (int i = node.Start; i < end; i++)
                {
                    int k = i * 4;
                    double d = SegmentDistanceSquared(x, y, _segments[k], _segments[k + 1], _segments[k + 2], _segments[k + 3]);
                    if (d < best)
                    {
                        best = d;
                    }
                }

                continue;
            }

            double dl = BoxDistanceSquared(_nodes[node.Left], x, y);
            double dr = BoxDistanceSquared(_nodes[node.Right], x, y);

            // Push the farther child first so that the nearer one is visited first and tightens the bound early.
            if (dl <= dr)
            {
                stack[top++] = node.Right;
                stack[top++] = node.Left;
            }
            else
            {
                stack[top++] = node.Left;
                stack[top++] = node.Right;
            }
        }

        return best;
    }

    private static double BoxDistanceSquared(Node node, double x, double y)
    {
        double dx = x < node.MinX ? node.MinX - x : (x > node.MaxX ? x - node.MaxX : 0.0);
        double dy = y < node.MinY ? node.MinY - y : (y > node.MaxY ? y - node.MaxY : 0.0);
        return (dx * dx) + (dy * dy);
    }

    private struct Node
    {
        public double MinX;
        public double MinY;
        public double MaxX;
        public double MaxY;
        public int Left;
        public int Right;
        public int Start;
        public int Count;
    }

    // Orders segment indices by a midpoint coordinate and then by index, a total order that does not depend on the sort algorithm.
    private sealed class KeyComparer(double[] keys) : IComparer<int>
    {
        public int Compare(int x, int y)
        {
            int byKey = keys[x].CompareTo(keys[y]);
            return byKey != 0 ? byKey : x.CompareTo(y);
        }
    }
}
