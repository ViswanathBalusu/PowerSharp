// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Rendering.Scene;

// The geometry of one trace (spec 15 section 6.11): a line through its points, smoothed when the brush fits curves, or the outline that its tip sweeps
// when the width changes with pressure or the tip is not round.
internal static class InkStrokeBuilder
{
    private const int CurveSteps = 8;
    private const float CircleControl = 0.5522848f;
    private const float TurnForJoint = 0.985f;

    // The points of the centripetal Catmull-Rom spline through the points, as cubic Beziers.
    internal static Path Curve(ReadOnlySpan<Vector2> points)
    {
        var path = new PathBuilder();
        _ = path.MoveTo(points[0]);
        for (int i = 0; i + 1 < points.Length; i++)
        {
            (Vector2 first, Vector2 second) = Controls(points, i);
            _ = path.CubicTo(first, second, points[i + 1]);
        }

        if (points.Length == 1)
        {
            _ = path.LineTo(points[0]);
        }

        return path.ToPath();
    }

    internal static Path Polyline(ReadOnlySpan<Vector2> points)
    {
        var path = new PathBuilder();
        _ = path.MoveTo(points[0]);
        for (int i = 1; i < points.Length; i++)
        {
            _ = path.LineTo(points[i]);
        }

        if (points.Length == 1)
        {
            _ = path.LineTo(points[0]);
        }

        return path.ToPath();
    }

    // The points of the smoothed trace, with a value of their own for each, for outlines of a changing width.
    internal static (Vector2[] Points, float[] Widths) Smooth(ReadOnlySpan<Vector2> points, ReadOnlySpan<float> widths)
    {
        var smooth = new List<Vector2>(points.Length * CurveSteps) { points[0] };
        var values = new List<float>(points.Length * CurveSteps) { widths[0] };
        for (int i = 0; i + 1 < points.Length; i++)
        {
            (Vector2 first, Vector2 second) = Controls(points, i);
            int steps = Vector2.Distance(points[i], points[i + 1]) < 1f ? 1 : CurveSteps;
            for (int step = 1; step <= steps; step++)
            {
                float t = step / (float)steps;
                float u = 1 - t;
                smooth.Add((points[i] * (u * u * u)) + (first * (3 * u * u * t)) + (second * (3 * u * t * t)) + (points[i + 1] * (t * t * t)));
                values.Add(widths[i] + ((widths[i + 1] - widths[i]) * t));
            }
        }

        return ([.. smooth], [.. values]);
    }

    // The area that a round tip sweeps: the two ends, a band along each segment, and a disc where the line turns. Every contour turns the same way, so
    // the nonzero rule fills their union.
    internal static Path RoundOutline(ReadOnlySpan<Vector2> points, ReadOnlySpan<float> widths)
    {
        var path = new PathBuilder();
        Circle(path, points[0], widths[0] / 2f);
        for (int i = 1; i < points.Length; i++)
        {
            Vector2 delta = points[i] - points[i - 1];
            float length = delta.Length();
            if (length > 0)
            {
                Vector2 normal = new Vector2(-delta.Y, delta.X) / length;
                Vector2 from = normal * (widths[i - 1] / 2f);
                Vector2 to = normal * (widths[i] / 2f);
                _ = path.MoveTo(points[i - 1] - from).LineTo(points[i] - to).LineTo(points[i] + to).LineTo(points[i - 1] + from).Close();
            }

            bool isEnd = i == points.Length - 1;
            if (isEnd || Turns(delta, points[i + 1] - points[i]))
            {
                Circle(path, points[i], widths[i] / 2f);
            }
        }

        return path.ToPath();
    }

    // The area that an upright rectangular tip sweeps: for each segment the hull of the tip at its two ends.
    internal static Path RectangleOutline(ReadOnlySpan<Vector2> points, ReadOnlySpan<float> widths, float aspect)
    {
        var path = new PathBuilder();
        var corners = new List<Vector2>(8);
        for (int i = 0; i < Math.Max(1, points.Length - 1); i++)
        {
            corners.Clear();
            int next = Math.Min(i + 1, points.Length - 1);
            AddCorners(corners, points[i], widths[i], widths[i] * aspect);
            AddCorners(corners, points[next], widths[next], widths[next] * aspect);
            List<Vector2> hull = Hull(corners);
            _ = path.MoveTo(hull[0]);
            for (int k = 1; k < hull.Count; k++)
            {
                _ = path.LineTo(hull[k]);
            }

            _ = path.Close();
        }

        return path.ToPath();
    }

    private static void AddCorners(List<Vector2> corners, Vector2 center, float width, float height)
    {
        var half = new Vector2(width / 2f, height / 2f);
        corners.Add(center - half);
        corners.Add(center + new Vector2(half.X, -half.Y));
        corners.Add(center + half);
        corners.Add(center + new Vector2(-half.X, half.Y));
    }

    // Andrew's monotone chain; all hulls turn the same way.
    private static List<Vector2> Hull(List<Vector2> points)
    {
        points.Sort(static (a, b) => a.X != b.X ? a.X.CompareTo(b.X) : a.Y.CompareTo(b.Y));
        var hull = new List<Vector2>(points.Count + 1);
        for (int pass = 0; pass < 2; pass++)
        {
            int start = hull.Count;
            for (int i = 0; i < points.Count; i++)
            {
                Vector2 point = points[pass == 0 ? i : points.Count - 1 - i];
                while (hull.Count - start >= 2 && Cross(hull[^1] - hull[^2], point - hull[^2]) <= 0)
                {
                    hull.RemoveAt(hull.Count - 1);
                }

                hull.Add(point);
            }

            hull.RemoveAt(hull.Count - 1);
        }

        return hull.Count > 0 ? hull : [points[0]];
    }

    private static float Cross(Vector2 a, Vector2 b)
    {
        return (a.X * b.Y) - (a.Y * b.X);
    }

    private static bool Turns(Vector2 a, Vector2 b)
    {
        float lengths = a.Length() * b.Length();
        return !(lengths > 0) || Vector2.Dot(a, b) / lengths < TurnForJoint;
    }

    // Turns the same way as the bands: from the left over the top to the right in page coordinates.
    private static void Circle(PathBuilder path, Vector2 center, float radius)
    {
        float control = radius * CircleControl;
        var x = new Vector2(radius, 0);
        var y = new Vector2(0, radius);
        var cx = new Vector2(control, 0);
        var cy = new Vector2(0, control);
        _ = path.MoveTo(center + x)
            .CubicTo(center + x + cy, center + y + cx, center + y)
            .CubicTo(center + y - cx, center - x + cy, center - x)
            .CubicTo(center - x - cy, center - y - cx, center - y)
            .CubicTo(center - y + cx, center + x - cy, center + x)
            .Close();
    }

    private static (Vector2 First, Vector2 Second) Controls(ReadOnlySpan<Vector2> points, int i)
    {
        Vector2 p1 = points[i];
        Vector2 p2 = points[i + 1];
        Vector2 p0 = i > 0 ? points[i - 1] : p1 + (p1 - p2);
        Vector2 p3 = i + 2 < points.Length ? points[i + 2] : p2 + (p2 - p1);
        float d1 = MathF.Sqrt(Vector2.Distance(p0, p1));
        float d2 = MathF.Sqrt(Vector2.Distance(p1, p2));
        float d3 = MathF.Sqrt(Vector2.Distance(p2, p3));
        if (!(d2 > 0))
        {
            return (p1, p2);
        }

        Vector2 first = d1 > 0 ? ((p2 * (d1 * d1)) - (p0 * (d2 * d2)) + (p1 * ((2 * d1 * d1) + (3 * d1 * d2) + (d2 * d2)))) / (3 * d1 * (d1 + d2)) : p1;
        Vector2 second = d3 > 0 ? ((p1 * (d3 * d3)) - (p3 * (d2 * d2)) + (p2 * ((2 * d3 * d3) + (3 * d3 * d2) + (d2 * d2)))) / (3 * d3 * (d3 + d2)) : p2;
        return (first, second);
    }
}
