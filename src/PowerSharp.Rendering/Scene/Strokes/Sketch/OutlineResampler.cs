// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Numerics;
using PowerSharp.Graphics.Paths;

namespace PowerSharp.Rendering.Scene;

/// <summary>Flattens an outline and samples it every few points between its corners, which stay corners (FR-SCN-107, spec 24 section 6.5.6).</summary>
internal static class OutlineResampler
{
    /// <summary>How far a flattened curve is from the curve at most, in points.</summary>
    internal const float FlatteningTolerance = 0.25f;

    /// <summary>The distance between two samples in points.</summary>
    internal const float SampleDistance = 4;

    // Longer outlines are sampled in wider steps.
    private const int MaxSamples = 20_000;

    // The cosine of the turn from which on two segments make a corner: 25 degrees.
    private const float CornerCosine = 0.9063f;

    /// <summary>Flattens an outline.</summary>
    internal static (ReadOnlyMemory<Vector2> Points, ReadOnlyMemory<FlatSubpath> Subpaths) Flatten(Path path)
    {
        var points = new ArrayBufferWriter<Vector2>();
        var subpaths = new ArrayBufferWriter<FlatSubpath>();
        Flattener.Flatten(path, FlatteningTolerance, points, subpaths);
        return (points.WrittenMemory, subpaths.WrittenMemory);
    }

    /// <summary>Gets the normal of the line at a sample: to the right of its direction, which is out of a figure that runs counterclockwise on the page.</summary>
    /// <param name="samples">The samples.</param>
    /// <param name="index">The sample.</param>
    /// <param name="isClosed">Whether the last sample is joined to the first.</param>
    /// <returns>A vector of length 1, or 0 where the line turns back.</returns>
    internal static Vector2 GetNormal(List<Vector2> samples, int index, bool isClosed)
    {
        int last = samples.Count - 1;
        Vector2 before = index > 0 ? samples[index - 1] : isClosed ? samples[last] : samples[0];
        Vector2 after = index < last ? samples[index + 1] : isClosed ? samples[0] : samples[last];
        Vector2 direction = Direction(before, samples[index]) + Direction(samples[index], after);
        return direction.LengthSquared() > 1e-6f ? Vector2.Normalize(new Vector2(-direction.Y, direction.X)) : Vector2.Zero;
    }

    /// <summary>Gets the direction from a point to another, or no direction when they are the same.</summary>
    private static Vector2 Direction(Vector2 from, Vector2 to)
    {
        Vector2 step = to - from;
        return step.LengthSquared() > 0 ? Vector2.Normalize(step) : Vector2.Zero;
    }

    /// <summary>Leaves out points that lie on the one before them.</summary>
    internal static List<Vector2> Distinct(ReadOnlySpan<Vector2> source, bool isClosed)
    {
        var kept = new List<Vector2>(source.Length);
        foreach (Vector2 point in source)
        {
            if (kept.Count == 0 || Vector2.DistanceSquared(kept[^1], point) > 1e-6f)
            {
                kept.Add(point);
            }
        }

        while (isClosed && kept.Count > 1 && Vector2.DistanceSquared(kept[^1], kept[0]) <= 1e-6f)
        {
            kept.RemoveAt(kept.Count - 1);
        }

        return kept;
    }

    /// <summary>Samples every stretch between two corners in equal steps of about <see cref="SampleDistance"/>.</summary>
    /// <param name="points">Points that are apart from each other, from <see cref="Distinct"/>.</param>
    /// <param name="isClosed">Whether the last point is joined to the first.</param>
    /// <returns>The samples, which of them are corners or ends, and the length of the line.</returns>
    internal static (List<Vector2> Samples, List<bool> IsCorner, float Length) Sample(List<Vector2> points, bool isClosed)
    {
        int count = points.Count;
        int segments = isClosed ? count : count - 1;
        float length = 0;
        for (int i = 0; i < segments; i++)
        {
            length += Vector2.Distance(points[i], points[(i + 1) % count]);
        }

        float step = Math.Max(SampleDistance, length / MaxSamples);
        var samples = new List<Vector2>();
        var isCorner = new List<bool>();
        int first = 0;
        while (first < segments)
        {
            int last = first + 1;
            float stretch = Vector2.Distance(points[first], points[last % count]);
            while (last < segments && !IsCornerAt(points, last))
            {
                stretch += Vector2.Distance(points[last], points[(last + 1) % count]);
                last++;
            }

            int steps = Math.Max(1, (int)MathF.Round(stretch / step));
            samples.Add(points[first]);
            isCorner.Add(first > 0 || !isClosed || IsCornerAt(points, 0));
            float passed = 0;
            int segment = first;
            for (int i = 1; i < steps; i++)
            {
                float target = stretch * i / steps;
                float size = Vector2.Distance(points[segment], points[(segment + 1) % count]);
                while (segment < last - 1 && passed + size < target)
                {
                    passed += size;
                    segment++;
                    size = Vector2.Distance(points[segment], points[(segment + 1) % count]);
                }

                samples.Add(Vector2.Lerp(points[segment], points[(segment + 1) % count], Math.Clamp((target - passed) / size, 0, 1)));
                isCorner.Add(false);
            }

            first = last;
        }

        if (!isClosed)
        {
            samples.Add(points[^1]);
            isCorner.Add(true);
        }

        return (samples, isCorner, length);
    }

    private static bool IsCornerAt(List<Vector2> points, int index)
    {
        Vector2 before = points[(index + points.Count - 1) % points.Count];
        Vector2 after = points[(index + 1) % points.Count];
        return Vector2.Dot(Direction(before, points[index]), Direction(points[index], after)) < CornerCosine;
    }
}
