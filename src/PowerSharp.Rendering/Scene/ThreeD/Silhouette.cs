// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading;
using PowerSharp.Graphics.Paths;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Rendering.Scene;

/// <summary>
/// The outer and inner edges of what a shape with 3D formatting draws, as polygons with the shape on the right of every side (y points down). Bevels
/// lie along them and contours around them.
/// </summary>
internal sealed class Silhouette
{
    /// <summary>The largest number of sides that get a bevel; the work grows with the square of it.</summary>
    internal const int MaxSides = 2048;

    /// <summary>The distance of the polygons from the curves, in points. Neighboring sides of a circle of 1 inch then differ by about 3 degrees.</summary>
    internal const float Tolerance = 0.02f;

    private const float MinSide = 0.002f;

    private readonly List<Vector2[]> _loops;

    private Silhouette(List<Vector2[]> loops)
    {
        _loops = loops;
    }

    internal bool IsEmpty => _loops.Count == 0;

    internal IReadOnlyList<Vector2[]> Loops => _loops;

    internal int SideCount
    {
        get
        {
            int count = 0;
            _loops.ForEach(loop => count += loop.Length);
            return count;
        }
    }

    /// <summary>Gets the silhouette of a filled path, moved outward by a distance with pointed corners.</summary>
    internal static Silhouette Of(Path path, float outset)
    {
        var points = new ArrayBufferWriter<Vector2>();
        var subpaths = new ArrayBufferWriter<FlatSubpath>();
        Flattener.Flatten(path, Tolerance, points, subpaths);
        var loops = new List<Vector2[]>();
        foreach (FlatSubpath subpath in subpaths.WrittenSpan)
        {
            if (Clean(points.WrittenSpan.Slice(subpath.Start, subpath.Count)) is { } loop)
            {
                loops.Add(loop);
            }
        }

        foreach (Vector2[] loop in loops)
        {
            if (!IsShapeOnTheRight(loop, loops))
            {
                Array.Reverse(loop);
            }
        }

        if (outset > 0)
        {
            for (int i = 0; i < loops.Count; i++)
            {
                loops[i] = Outset(loops[i], outset);
            }
        }

        return new Silhouette(loops);
    }

    /// <summary>Gets the silhouette of a line without a filled shape: both of its edges, with pointed corners.</summary>
    internal static Silhouette OfLine(IReadOnlyList<Path> paths, StrokeStyle style, CancellationToken cancellationToken)
    {
        var pointed = new StrokeStyle(style.Width, style.Cap, StrokeJoin.Miter, StrokeStyle.DefaultMiterLimit);
        var outlines = new Path[paths.Count];
        for (int i = 0; i < outlines.Length; i++)
        {
            outlines[i] = Stroker.Stroke(paths[i], pointed, Tolerance);
        }

        return Of(PathGeometry.Union(outlines, Tolerance, cancellationToken), 0);
    }

    /// <summary>Gets the parts that do not touch each other, each with its holes: the letters of a text and their dots.</summary>
    internal IReadOnlyList<Silhouette> Split()
    {
        // The shape is on the right of all sides, so holes run the other way round than outer edges.
        float[] areas = [.. _loops.Select(GetArea)];
        List<int> outer = [.. Enumerable.Range(0, areas.Length).Where(index => areas[index] > 0)];
        if (outer.Count < 2)
        {
            return [this];
        }

        var parts = outer.ToDictionary(static index => index, index => new List<Vector2[]> { _loops[index] });
        for (int i = 0; i < areas.Length; i++)
        {
            if (areas[i] > 0)
            {
                continue;
            }

            int owner = -1;
            foreach (int candidate in outer)
            {
                if (areas[candidate] > -areas[i] && (owner < 0 || areas[candidate] < areas[owner]) && IsInside(_loops[i][0], [_loops[candidate]]))
                {
                    owner = candidate;
                }
            }

            if (owner >= 0)
            {
                parts[owner].Add(_loops[i]);
            }
        }

        return [.. outer.Select(index => new Silhouette(parts[index]))];
    }

    internal Path ToPath()
    {
        var builder = new PathBuilder();
        foreach (Vector2[] loop in _loops)
        {
            builder.MoveTo(loop[0]);
            for (int i = 1; i < loop.Length; i++)
            {
                builder.LineTo(loop[i]);
            }

            builder.Close();
        }

        return builder.ToPath();
    }

    /// <summary>
    /// Gets the radius of the largest circle inside. Every sampled point of the sides has one circle that touches it and no side
    /// crosses; the largest of them is taken.
    /// </summary>
    internal float GetInradius(CancellationToken cancellationToken)
    {
        const int Samples = 128;
        float total = 0;
        foreach (Vector2[] loop in _loops)
        {
            for (int i = 0; i < loop.Length; i++)
            {
                total += Vector2.Distance(loop[i], loop[(i + 1) % loop.Length]);
            }
        }

        float step = total / Samples;
        float next = step / 2;
        float best = 0;
        foreach (Vector2[] loop in _loops)
        {
            for (int i = 0; i < loop.Length; i++)
            {
                Vector2 start = loop[i];
                Vector2 end = loop[(i + 1) % loop.Length];
                float length = Vector2.Distance(start, end);
                Vector2 along = (end - start) / length;
                for (; next < length; next += step)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    best = Math.Max(best, GetRadiusAt(start + (along * next), new Vector2(-along.Y, along.X)));
                }

                next -= length;
            }
        }

        return best;
    }

    /// <summary>Gets the radius of the circle inside that touches a point of a side with the given normal to the inside.</summary>
    private float GetRadiusAt(Vector2 point, Vector2 inside)
    {
        const float Flat = 1e-4f;
        float radius = float.MaxValue;
        foreach (Vector2[] loop in _loops)
        {
            for (int i = 0; i < loop.Length; i++)
            {
                Vector2 start = loop[i];
                Vector2 end = loop[(i + 1) % loop.Length];
                Vector2 offset = point - start;
                float reach = Vector2.Dot(-offset, inside);
                if (reach > Flat)
                {
                    // The circle through the corner.
                    radius = Math.Min(radius, offset.LengthSquared() / (2 * reach));
                }

                Vector2 side = end - start;
                float length = side.Length();
                Vector2 along = side / length;
                var normal = new Vector2(-along.Y, along.X);
                float slope = 1 - Vector2.Dot(normal, inside);
                float distance = Vector2.Dot(offset, normal);
                if (slope > Flat && distance > Flat && distance / slope < radius)
                {
                    float touched = Vector2.Dot(offset + (inside * (distance / slope)), along);
                    if (touched >= 0 && touched <= length)
                    {
                        radius = distance / slope;
                    }
                }
            }
        }

        return radius == float.MaxValue ? 0 : radius;
    }

    /// <summary>Gets how a corner moves for each point of distance that its two sides, given by their directions, move to the inside.</summary>
    internal static Vector2 GetMiter(Vector2 before, Vector2 after)
    {
        // The largest length, which only needles with an angle below about 2 degrees reach.
        const float Limit = 50;
        Vector2 sum = new Vector2(-before.Y, before.X) + new Vector2(-after.Y, after.X);
        float share = 1 + Vector2.Dot(before, after);
        return share <= 2 / (Limit * Limit) ? before * Limit : sum / share;
    }

    /// <summary>Tells whether the outline turns so little at a point that it is part of a curve and no corner: by 20 degrees at most.</summary>
    /// <param name="miter">The miter at the point, which is as long as one by the cosine of half the turn.</param>
    internal static bool IsSmooth(Vector2 miter)
    {
        const float MostLengthSquared = 1.0311f;
        return miter.LengthSquared() <= MostLengthSquared;
    }

    // Positive for a loop that runs clockwise as seen, where y points down.
    private static float GetArea(Vector2[] loop)
    {
        float sum = 0;
        for (int i = 0; i < loop.Length; i++)
        {
            Vector2 a = loop[i] - loop[0];
            Vector2 b = loop[(i + 1) % loop.Length] - loop[0];
            sum += (a.X * b.Y) - (a.Y * b.X);
        }

        return sum / 2;
    }

    private static Vector2[] Outset(Vector2[] loop, float distance)
    {
        var moved = new Vector2[loop.Length];
        for (int i = 0; i < loop.Length; i++)
        {
            Vector2 previous = loop[(i + loop.Length - 1) % loop.Length];
            Vector2 next = loop[(i + 1) % loop.Length];
            moved[i] = loop[i] - (GetMiter(Vector2.Normalize(loop[i] - previous), Vector2.Normalize(next - loop[i])) * distance);
        }

        return moved;
    }

    /// <summary>Removes points that repeat the one before; fewer than three points enclose nothing.</summary>
    private static Vector2[]? Clean(ReadOnlySpan<Vector2> points)
    {
        var loop = new List<Vector2>(points.Length);
        foreach (Vector2 point in points)
        {
            if (loop.Count == 0 || Vector2.Distance(loop[^1], point) > MinSide)
            {
                loop.Add(point);
            }
        }

        while (loop.Count > 1 && Vector2.Distance(loop[^1], loop[0]) <= MinSide)
        {
            loop.RemoveAt(loop.Count - 1);
        }

        return loop.Count < 3 ? null : [.. loop];
    }

    private static bool IsShapeOnTheRight(Vector2[] loop, List<Vector2[]> loops)
    {
        const float Step = 0.01f;
        int longest = 0;
        float length = 0;
        for (int i = 0; i < loop.Length; i++)
        {
            float current = Vector2.DistanceSquared(loop[i], loop[(i + 1) % loop.Length]);
            (longest, length) = current > length ? (i, current) : (longest, length);
        }

        Vector2 start = loop[longest];
        Vector2 end = loop[(longest + 1) % loop.Length];
        var along = Vector2.Normalize(end - start);
        var right = new Vector2(-along.Y, along.X);
        Vector2 middle = (start + end) / 2;
        return IsInside(middle + (right * Step), loops) || !IsInside(middle - (right * Step), loops);
    }

    private static bool IsInside(Vector2 point, List<Vector2[]> loops)
    {
        bool isInside = false;
        foreach (Vector2[] loop in loops)
        {
            for (int i = 0; i < loop.Length; i++)
            {
                Vector2 a = loop[i];
                Vector2 b = loop[(i + 1) % loop.Length];
                if (a.Y > point.Y != b.Y > point.Y && point.X < a.X + ((point.Y - a.Y) * (b.X - a.X) / (b.Y - a.Y)))
                {
                    isInside = !isInside;
                }
            }
        }

        return isInside;
    }
}
