// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using PowerSharp.Graphics.Paths;

namespace PowerSharp.Rendering.Scene.Warp;

/// <summary>A guide path of a warp, measured by its length. The distance on it stands for the position in a line of text.</summary>
internal sealed class WarpGuide
{
    // A quarter of an ellipse over 1000 pt in 64 chords is within 0.08 pt of the curve; positions between them lie on the curve itself.
    private const int StepsPerCurve = 64;

    private readonly Vector2[] _points;
    private readonly Vector2[] _tangents;
    private readonly double[] _distances;

    private WarpGuide(Vector2[] points, Vector2[] tangents)
    {
        _points = points;
        _tangents = tangents;
        _distances = new double[points.Length];
        for (int i = 1; i < points.Length; i++)
        {
            _distances[i] = _distances[i - 1] + Vector2.Distance(points[i - 1], points[i]);
        }
    }

    /// <summary>Gets the length in points.</summary>
    internal double Length => _distances[^1];

    /// <summary>Measures a path. The presets have one open figure per path.</summary>
    internal static WarpGuide Create(Path path)
    {
        var points = new List<Vector2>();
        var tangents = new List<Vector2>();
        Vector2 last = default;
        int next = 0;
        ReadOnlySpan<Vector2> source = path.Points;
        foreach (PathVerb verb in path.Verbs)
        {
            switch (verb)
            {
                case PathVerb.MoveTo:
                    last = source[next++];
                    break;
                case PathVerb.LineTo:
                    AddLine(source[next]);
                    last = source[next++];
                    break;
                case PathVerb.QuadTo:
                    AddCurve(last + ((source[next] - last) * (2f / 3)), source[next + 1] + ((source[next] - source[next + 1]) * (2f / 3)), source[next + 1]);
                    last = source[next + 1];
                    next += 2;
                    break;
                case PathVerb.CubicTo:
                    AddCurve(source[next], source[next + 1], source[next + 2]);
                    last = source[next + 2];
                    next += 3;
                    break;
                default:
                    break;
            }
        }

        if (points.Count == 0)
        {
            points.Add(last);
            tangents.Add(Vector2.UnitX);
        }

        return new WarpGuide([.. points], [.. tangents]);

        void AddLine(Vector2 end)
        {
            Vector2 tangent = Normalize(end - last, Vector2.UnitX);
            Add(last, tangent);
            Add(end, tangent);
        }

        void AddCurve(Vector2 control1, Vector2 control2, Vector2 end)
        {
            Vector2 chord = Normalize(end - last, Vector2.UnitX);
            for (int i = 0; i <= StepsPerCurve; i++)
            {
                float t = (float)i / StepsPerCurve;
                float s = 1 - t;
                Vector2 point = (s * s * s * last) + (3 * s * s * t * control1) + (3 * s * t * t * control2) + (t * t * t * end);
                Vector2 slope = (s * s * (control1 - last)) + (2 * s * t * (control2 - control1)) + (t * t * (end - control2));
                Add(point, Normalize(slope, chord));
            }
        }

        // A corner stays as two entries with one position and two directions.
        void Add(Vector2 point, Vector2 tangent)
        {
            if (points.Count == 0 || points[^1] != point || tangents[^1] != tangent)
            {
                points.Add(point);
                tangents.Add(tangent);
            }
        }
    }

    /// <summary>Gets the guide that runs beside this one, for the other lines of text that one path bends.</summary>
    /// <param name="distance">The distance to the side on which the text stands: to the left, seen along the path.</param>
    internal WarpGuide Offset(float distance)
    {
        if (distance == 0)
        {
            return this;
        }

        var points = new Vector2[_points.Length];
        for (int i = 0; i < points.Length; i++)
        {
            points[i] = _points[i] + (distance * GetUp(_tangents[i]));
        }

        return new WarpGuide(points, _tangents);
    }

    /// <summary>Gets the point at a distance from the start. Before the start and behind the end the path goes on straight.</summary>
    internal (Vector2 Point, Vector2 Tangent) GetAt(double distance)
    {
        if (_points.Length == 1 || distance <= 0)
        {
            return (_points[0] + ((float)distance * _tangents[0]), _tangents[0]);
        }

        if (distance >= Length)
        {
            return (_points[^1] + ((float)(distance - Length) * _tangents[^1]), _tangents[^1]);
        }

        int found = Array.BinarySearch(_distances, distance);
        int from = found >= 0 ? found : ~found - 1;
        from = Math.Min(from, _points.Length - 2);
        double span = _distances[from + 1] - _distances[from];
        if (!(span > 0))
        {
            return (_points[from], _tangents[from]);
        }

        // The curve with these ends and directions.
        float t = (float)((distance - _distances[from]) / span);
        Vector2 start = _points[from];
        Vector2 end = _points[from + 1];
        Vector2 startSlope = (float)span * _tangents[from];
        Vector2 endSlope = (float)span * _tangents[from + 1];
        Vector2 point = start + (t * startSlope) + (t * t * ((3 * (end - start)) - (2 * startSlope) - endSlope)) + (t * t * t * ((2 * (start - end)) + startSlope + endSlope));
        return (point, Normalize(Vector2.Lerp(_tangents[from], _tangents[from + 1], t), _tangents[from]));
    }

    /// <summary>Gets the direction in which text stands on a path.</summary>
    internal static Vector2 GetUp(Vector2 tangent)
    {
        return new Vector2(tangent.Y, -tangent.X);
    }

    private static Vector2 Normalize(Vector2 value, Vector2 otherwise)
    {
        float length = value.Length();
        return length > 1e-6f ? value / length : otherwise;
    }
}

/// <summary>Bends outlines (spec 24 section 6.6.5).</summary>
internal static class WarpMapping
{
    /// <summary>How far a bent outline may be from the exact one, in points.</summary>
    internal const float Tolerance = 0.03f;

    private const int MaxDepth = 7;

    /// <summary>
    /// Maps an outline. Each segment becomes the cubic segments that pass through its mapped points; they are split until the points between are
    /// within <see cref="Tolerance"/>. Straight lines stay lines where the mapping leaves them straight.
    /// </summary>
    internal static void Append(PathBuilder target, Path outline, Func<Vector2, Vector2> map)
    {
        ReadOnlySpan<Vector2> points = outline.Points;
        int next = 0;
        Vector2 last = default;
        Vector2 start = default;
        foreach (PathVerb verb in outline.Verbs)
        {
            switch (verb)
            {
                case PathVerb.MoveTo:
                    start = last = points[next++];
                    _ = target.MoveTo(map(last));
                    break;
                case PathVerb.LineTo:
                    Add(new Segment(last, Vector2.Lerp(last, points[next], 1f / 3), Vector2.Lerp(last, points[next], 2f / 3), points[next]));
                    next++;
                    break;
                case PathVerb.QuadTo:
                    Add(new Segment(last, last + ((points[next] - last) * (2f / 3)), points[next + 1] + ((points[next] - points[next + 1]) * (2f / 3)), points[next + 1]));
                    next += 2;
                    break;
                case PathVerb.CubicTo:
                    Add(new Segment(last, points[next], points[next + 1], points[next + 2]));
                    next += 3;
                    break;
                case PathVerb.Close:
                    if (last != start)
                    {
                        Add(new Segment(last, Vector2.Lerp(last, start, 1f / 3), Vector2.Lerp(last, start, 2f / 3), start));
                    }

                    _ = target.Close();
                    last = start;
                    break;
                default:
                    break;
            }
        }

        void Add(in Segment segment)
        {
            Fit(target, segment, map, 0, 1, map(segment.Start), map(segment.End), MaxDepth);
            last = segment.End;
        }
    }

    private static void Fit(PathBuilder target, in Segment segment, Func<Vector2, Vector2> map, float from, float to, Vector2 start, Vector2 end, int depth)
    {
        float step = (to - from) / 6;
        Vector2 p1 = map(segment.At(from + step));
        Vector2 p2 = map(segment.At(from + (2 * step)));
        Vector2 p3 = map(segment.At(from + (3 * step)));
        Vector2 p4 = map(segment.At(from + (4 * step)));
        Vector2 p5 = map(segment.At(from + (5 * step)));
        if (IsOn(p1, 1) && IsOn(p2, 2) && IsOn(p3, 3) && IsOn(p4, 4) && IsOn(p5, 5))
        {
            _ = target.LineTo(end);
            return;
        }

        // The cubic through the points at 0, 1/3, 2/3 and 1.
        Vector2 control1 = ((-5 * start) + (18 * p2) - (9 * p4) + (2 * end)) / 6;
        Vector2 control2 = ((2 * start) - (9 * p2) + (18 * p4) - (5 * end)) / 6;
        var fitted = new Segment(start, control1, control2, end);
        if (depth == 0 || (IsNear(fitted.At(1f / 6), p1) && IsNear(fitted.At(0.5f), p3) && IsNear(fitted.At(5f / 6), p5)))
        {
            _ = target.CubicTo(control1, control2, end);
            return;
        }

        float middle = (from + to) / 2;
        Fit(target, segment, map, from, middle, start, p3, depth - 1);
        Fit(target, segment, map, middle, to, p3, end, depth - 1);

        bool IsOn(Vector2 point, int sixths)
        {
            return IsNear(Vector2.Lerp(start, end, sixths / 6f), point);
        }
    }

    private static bool IsNear(Vector2 first, Vector2 second)
    {
        return Vector2.DistanceSquared(first, second) <= Tolerance * Tolerance;
    }

    private readonly record struct Segment(Vector2 Start, Vector2 Control1, Vector2 Control2, Vector2 End)
    {
        internal Vector2 At(float t)
        {
            float s = 1 - t;
            return (s * s * s * Start) + (3 * s * s * t * Control1) + (3 * s * t * t * Control2) + (t * t * t * End);
        }
    }
}
