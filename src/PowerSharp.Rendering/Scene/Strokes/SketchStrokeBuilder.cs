// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Numerics;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Paths;

namespace PowerSharp.Rendering.Scene;

/// <summary>Makes the middle of a sketched line from an outline (FR-SCN-107, RR-FMT-025, spec 24 section 6.5.6).</summary>
/// <remarks>
/// The outline is flattened and sampled every few points, between its corners, which stay corners. Each sample moves along the normal by smooth noise. The same seed gives the
/// same line everywhere. The ends of an open line do not move, so that connectors stay connected; the noise of a closed line meets itself.
/// </remarks>
internal static class SketchStrokeBuilder
{
    private const float FlatteningTolerance = 0.25f;

    private const float SampleDistance = 4;

    // Longer outlines are sampled in wider steps.
    private const int MaxSamples = 20_000;

    // The cosine of the turn from which on two segments make a corner: 25 degrees.
    private const float CornerCosine = 0.9063f;

    /// <summary>Gets the middle of the line; a style with more than one pass gives all of them as figures of one path, so that a translucent line does not darken where they cross.</summary>
    /// <param name="path">The outline in points.</param>
    /// <param name="sketch">The style; its seed counts before <paramref name="shapeId"/>.</param>
    /// <param name="width">The width of the line in points.</param>
    /// <param name="shapeId">The ID of the shape, the seed of a style without one.</param>
    /// <returns><paramref name="path"/> itself when the line is not sketched.</returns>
    internal static Path Build(Path path, LineSketch? sketch, float width, uint shapeId)
    {
        if (SketchProfiles.Get(sketch) is not { } profile || path.IsEmpty)
        {
            return path;
        }

        var points = new ArrayBufferWriter<Vector2>();
        var subpaths = new ArrayBufferWriter<FlatSubpath>();
        Flattener.Flatten(path, FlatteningTolerance, points, subpaths);
        var noise = new Noise(sketch!.Seed ?? shapeId);
        float amplitude = profile.GetAmplitude(width);
        var builder = new PathBuilder();
        for (int pass = 0; pass < profile.Passes; pass++)
        {
            foreach (FlatSubpath subpath in subpaths.WrittenSpan)
            {
                Append(builder, points.WrittenSpan.Slice(subpath.Start, subpath.Count), subpath.IsClosed, amplitude, profile.WaveLength, noise);
            }
        }

        return builder.ToPath();
    }

    private static void Append(PathBuilder builder, ReadOnlySpan<Vector2> source, bool isClosed, float amplitude, float waveLength, Noise noise)
    {
        List<Vector2> corners = Distinct(source, isClosed);
        if (corners.Count < 2)
        {
            // A dot has no direction to move in.
            _ = builder.MoveTo(source[0]).LineTo(source[0]);
            return;
        }

        (List<Vector2> samples, List<bool> isCorner, float length) = Sample(corners, isClosed);
        int count = samples.Count;
        float[] values = noise.Next(Math.Max(isClosed ? 3 : 2, (int)MathF.Round(length / waveLength) + (isClosed ? 0 : 1)), isClosed);
        var moved = new Vector2[count];
        float at = 0;
        for (int i = 0; i < count; i++)
        {
            Vector2 before = i > 0 ? samples[i - 1] : isClosed ? samples[^1] : samples[0];
            Vector2 after = i < count - 1 ? samples[i + 1] : isClosed ? samples[0] : samples[^1];
            Vector2 direction = Direction(before, samples[i]) + Direction(samples[i], after);
            Vector2 normal = direction.LengthSquared() > 1e-6f ? Vector2.Normalize(new Vector2(-direction.Y, direction.X)) : Vector2.Zero;
            moved[i] = samples[i] + (normal * (amplitude * Noise.At(values, at / length, isClosed)));
            at += Vector2.Distance(samples[i], after);
        }

        _ = builder.MoveTo(moved[0]);
        for (int i = 0; i < (isClosed ? count : count - 1); i++)
        {
            int next = (i + 1) % count;
            Vector2 leaving = Tangent(moved, isCorner, i, isClosed, isLeaving: true);
            Vector2 arriving = Tangent(moved, isCorner, next, isClosed, isLeaving: false);
            _ = builder.CubicTo(moved[i] + (leaving / 3), moved[next] - (arriving / 3), moved[next]);
        }

        if (isClosed)
        {
            _ = builder.Close();
        }
    }

    // The direction of the smooth line through the samples; a corner and an end have one on each side.
    private static Vector2 Tangent(Vector2[] points, List<bool> isCorner, int index, bool isClosed, bool isLeaving)
    {
        int count = points.Length;
        Vector2 before = points[isClosed ? (index + count - 1) % count : Math.Max(index - 1, 0)];
        Vector2 after = points[isClosed ? (index + 1) % count : Math.Min(index + 1, count - 1)];
        return !isCorner[index] ? (after - before) / 2 : isLeaving ? after - points[index] : points[index] - before;
    }

    private static Vector2 Direction(Vector2 from, Vector2 to)
    {
        Vector2 step = to - from;
        return step.LengthSquared() > 0 ? Vector2.Normalize(step) : Vector2.Zero;
    }

    private static List<Vector2> Distinct(ReadOnlySpan<Vector2> source, bool isClosed)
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

    // Samples every stretch between two corners in equal steps.
    private static (List<Vector2> Samples, List<bool> IsCorner, float Length) Sample(List<Vector2> points, bool isClosed)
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

    // Smooth noise from the xorshift32 generator of G. Marsaglia, "Xorshift RNGs", Journal of Statistical Software 8 (2003).
    private sealed class Noise
    {
        private const int WarmUp = 8;

        private uint _state;

        internal Noise(uint seed)
        {
            // The generator has no state 0, and small seeds give small first values.
            _state = seed == 0 ? 0x9E3779B9 : seed;
            for (int i = 0; i < WarmUp; i++)
            {
                _ = Next();
            }
        }

        /// <summary>Gets values from -1 to 1; those at the ends of an open line are 0.</summary>
        internal float[] Next(int count, bool isClosed)
        {
            float[] values = new float[count];
            for (int i = 0; i < count; i++)
            {
                values[i] = !isClosed && (i == 0 || i == count - 1) ? 0 : (float)((Next() / (double)uint.MaxValue * 2) - 1);
            }

            // A short open line has no value between its ends and would stay straight.
            return !isClosed && count == 2 ? [0, (float)((Next() / (double)uint.MaxValue * 2) - 1), 0] : values;
        }

        /// <summary>Gets the noise at a share of the length of the line.</summary>
        internal static float At(float[] values, float share, bool isClosed)
        {
            int spans = isClosed ? values.Length : values.Length - 1;
            float place = Math.Clamp(share, 0, 1) * spans;
            int index = Math.Min((int)place, spans - 1);
            float part = place - index;
            float from = values[index];
            float to = values[(index + 1) % values.Length];
            return from + ((to - from) * part * part * (3 - (2 * part)));
        }

        private uint Next()
        {
            uint x = _state;
            x ^= x << 13;
            x ^= x >> 17;
            x ^= x << 5;
            _state = x;
            return x;
        }
    }
}
