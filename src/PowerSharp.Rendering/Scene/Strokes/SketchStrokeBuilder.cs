// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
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

        (ReadOnlyMemory<Vector2> points, ReadOnlyMemory<FlatSubpath> subpaths) = OutlineResampler.Flatten(path);
        var noise = new SketchNoise(sketch!.Seed ?? shapeId);
        float amplitude = profile.GetAmplitude(width);
        var builder = new PathBuilder();
        for (int pass = 0; pass < profile.Passes; pass++)
        {
            foreach (FlatSubpath subpath in subpaths.Span)
            {
                Append(builder, points.Span.Slice(subpath.Start, subpath.Count), subpath.IsClosed, amplitude, profile.WaveLength, noise);
            }
        }

        return builder.ToPath();
    }

    private static void Append(PathBuilder builder, ReadOnlySpan<Vector2> source, bool isClosed, float amplitude, float waveLength, SketchNoise noise)
    {
        List<Vector2> corners = OutlineResampler.Distinct(source, isClosed);
        if (corners.Count < 2)
        {
            // A dot has no direction to move in.
            _ = builder.MoveTo(source[0]).LineTo(source[0]);
            return;
        }

        (List<Vector2> samples, List<bool> isCorner, float length) = OutlineResampler.Sample(corners, isClosed);
        int count = samples.Count;
        float[] values = noise.Next(Math.Max(isClosed ? 3 : 2, (int)MathF.Round(length / waveLength) + (isClosed ? 0 : 1)), isClosed);
        var moved = new Vector2[count];
        float at = 0;
        for (int i = 0; i < count; i++)
        {
            moved[i] = samples[i] + (OutlineResampler.GetNormal(samples, i, isClosed) * (amplitude * SketchNoise.At(values, at / length, isClosed)));
            at += Vector2.Distance(samples[i], samples[i < count - 1 ? i + 1 : isClosed ? 0 : i]);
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
}
