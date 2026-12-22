// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using PowerSharp.Graphics.Paths;

namespace PowerSharp.Rendering.Scene;

/// <summary>Where an arrowhead sits.</summary>
/// <param name="Tip">The end of the path.</param>
/// <param name="Axis">The direction of length 1 from the tip into the path.</param>
internal readonly record struct ArrowheadPlacement(Vector2 Tip, Vector2 Axis);

/// <summary>
/// Shortens an open subpath under its arrowheads (FR-SCN-104, spec 24 section 6.5.3) as PowerPoint 16.0 build 20625 does. The axis of a head is
/// not the tangent of the path: it runs from the tip to where the path leaves the circle around the tip with the head's reach as its radius.
/// The line then starts on the axis, behind the head, and joins the path where it left the circle.
/// </summary>
internal static class LineEndShortening
{
    private const float Epsilon = 1e-4f;
    private const int CurveSteps = 64;
    private const int Halvings = 24;

    /// <summary>Tells whether the path has a closed subpath; no subpath of such a path gets arrowheads.</summary>
    internal static bool HasClosedSubpath(Path path)
    {
        return path.Verbs.Contains(PathVerb.Close);
    }

    /// <summary>Shortens every subpath of an open path.</summary>
    /// <param name="path">The path.</param>
    /// <param name="head">The head at the start of every subpath, or <see langword="null"/>.</param>
    /// <param name="tail">The head at the end, or <see langword="null"/>.</param>
    /// <param name="heads">Receives the places of the heads at the starts.</param>
    /// <param name="tails">Receives the places of the heads at the ends.</param>
    /// <param name="shorten">Whether the line stops short of the tips; otherwise it runs to its ends under the heads.</param>
    /// <returns>What is left of the line; subpaths that are shorter than the heads are missing.</returns>
    internal static Path Shorten(Path path, ArrowheadShape? head, ArrowheadShape? tail, List<ArrowheadPlacement> heads, List<ArrowheadPlacement> tails, bool shorten = true)
    {
        var result = new PathBuilder();
        foreach (Subpath subpath in path.EnumerateSubpaths())
        {
            List<Segment> segments = Read(subpath);
            if (segments.Count == 0)
            {
                continue;
            }

            // Both axes come from the whole path: on a short line the heads overlap and keep their places.
            List<Segment> reversed = Reverse(segments);
            Vector2? headAxis = head is null ? null : GetAxis(segments, head.Value.Reach);
            Vector2? tailAxis = tail is null ? null : GetAxis(reversed, tail.Value.Reach);
            if (head is { } h && headAxis is { } a)
            {
                heads.Add(new ArrowheadPlacement(segments[0].P0, a));
                segments = shorten ? Cut(segments, h, a) : segments;
            }

            if (tail is { } t && tailAxis is { } b)
            {
                tails.Add(new ArrowheadPlacement(reversed[0].P0, b));
                segments = shorten ? Reverse(Cut(Reverse(segments), t, b, reversed[0].P0)) : segments;
            }

            Append(result, segments);
        }

        return result.ToPath();
    }

    private static List<Segment> Cut(List<Segment> segments, ArrowheadShape shape, Vector2 axis, Vector2? end = null)
    {
        if (segments.Count == 0)
        {
            return segments;
        }

        Vector2 tip = end ?? segments[0].P0;
        Vector2 start = tip + (axis * shape.Shortening);
        if (FindExit(segments, tip, shape.Reach) is not { } exit)
        {
            // The path ends inside the head: what is left, if anything, is straight.
            Vector2 other = segments[^1].P3;
            return shape.Shortening == 0 ? segments : Vector2.Dot(other - start, axis) > Epsilon ? [Segment.Line(start, other)] : [];
        }

        Segment segment = segments[exit.Index];
        var result = new List<Segment>();
        if (segment.IsLine)
        {
            Add(result, Segment.Line(start, segment.P3));
        }
        else
        {
            Segment rest = segment.After(exit.Parameter);
            Add(result, Segment.Line(start, rest.P0));
            Add(result, rest);
        }

        result.AddRange(segments.GetRange(exit.Index + 1, segments.Count - exit.Index - 1));
        return result;
    }

    private static void Add(List<Segment> segments, Segment segment)
    {
        if (!segment.IsPoint)
        {
            segments.Add(segment);
        }
    }

    private static Vector2? GetAxis(List<Segment> segments, float reach)
    {
        Vector2 tip = segments[0].P0;
        Vector2 target = FindExit(segments, tip, reach) is { } exit && reach > Epsilon ? segments[exit.Index].At(exit.Parameter) : segments[^1].P3;
        if (reach <= Epsilon)
        {
            // A hairline's open arrow has no reach; the tangent is the limit.
            target = segments[0].IsLine ? segments[0].P3 : segments[0].At(1f / CurveSteps);
        }

        Vector2 direction = target - tip;
        float length = direction.Length();
        return length > Epsilon ? direction / length : null;
    }

    // Where the path first is as far from the tip as the reach.
    private static (int Index, float Parameter)? FindExit(List<Segment> segments, Vector2 tip, float reach)
    {
        for (int i = 0; i < segments.Count; i++)
        {
            Segment segment = segments[i];
            float inside = 0;
            for (int step = 1; step <= CurveSteps; step++)
            {
                float outside = (float)step / CurveSteps;
                if (Vector2.Distance(segment.At(outside), tip) < reach)
                {
                    inside = outside;
                    continue;
                }

                for (int j = 0; j < Halvings; j++)
                {
                    float middle = (inside + outside) / 2;
                    if (Vector2.Distance(segment.At(middle), tip) < reach)
                    {
                        inside = middle;
                    }
                    else
                    {
                        outside = middle;
                    }
                }

                return (i, outside);
            }
        }

        return null;
    }

    private static List<Segment> Read(Subpath subpath)
    {
        var segments = new List<Segment>();
        ReadOnlySpan<Vector2> points = subpath.Points;
        Vector2 current = default;
        int next = 0;
        foreach (PathVerb verb in subpath.Verbs)
        {
            switch (verb)
            {
                case PathVerb.MoveTo:
                    current = points[next++];
                    continue;
                case PathVerb.LineTo:
                    Add(segments, Segment.Line(current, points[next]));
                    current = points[next++];
                    continue;
                case PathVerb.QuadTo:
                    Vector2 control = points[next];
                    Vector2 end = points[next + 1];
                    Add(segments, new Segment(current, Vector2.Lerp(current, control, 2 / 3f), Vector2.Lerp(end, control, 2 / 3f), end, false));
                    current = end;
                    next += 2;
                    continue;
                case PathVerb.CubicTo:
                    Add(segments, new Segment(current, points[next], points[next + 1], points[next + 2], false));
                    current = points[next + 2];
                    next += 3;
                    continue;
                default:
                    continue;
            }
        }

        return segments;
    }

    private static List<Segment> Reverse(List<Segment> segments)
    {
        var result = new List<Segment>(segments.Count);
        for (int i = segments.Count - 1; i >= 0; i--)
        {
            Segment segment = segments[i];
            result.Add(new Segment(segment.P3, segment.P2, segment.P1, segment.P0, segment.IsLine));
        }

        return result;
    }

    private static void Append(PathBuilder builder, List<Segment> segments)
    {
        if (segments.Count == 0)
        {
            return;
        }

        _ = builder.MoveTo(segments[0].P0);
        foreach (Segment segment in segments)
        {
            _ = segment.IsLine ? builder.LineTo(segment.P3) : builder.CubicTo(segment.P1, segment.P2, segment.P3);
        }
    }

    // A line keeps its ends as its control points, so that both kinds are cubic curves.
    private readonly record struct Segment(Vector2 P0, Vector2 P1, Vector2 P2, Vector2 P3, bool IsLine)
    {
        internal bool IsPoint => IsNear(P0, P1) && IsNear(P0, P2) && IsNear(P0, P3);

        internal static Segment Line(Vector2 from, Vector2 to)
        {
            return new Segment(from, from, to, to, true);
        }

        internal Vector2 At(float t)
        {
            return IsLine ? Vector2.Lerp(P0, P3, t) : After(t).P0;
        }

        internal Segment After(float t)
        {
            var a = Vector2.Lerp(P0, P1, t);
            var b = Vector2.Lerp(P1, P2, t);
            var c = Vector2.Lerp(P2, P3, t);
            var d = Vector2.Lerp(a, b, t);
            var e = Vector2.Lerp(b, c, t);
            return new Segment(Vector2.Lerp(d, e, t), e, c, P3, IsLine);
        }

        private static bool IsNear(Vector2 a, Vector2 b)
        {
            return Vector2.DistanceSquared(a, b) < Epsilon * Epsilon;
        }
    }
}
