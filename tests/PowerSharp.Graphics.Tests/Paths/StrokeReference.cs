// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Numerics;
using PowerSharp.Graphics.Paths;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Graphics.Tests.Paths;

/// <summary>
/// An independent reference for stroke outlines: the centerline as dense double-precision polylines, the path's corners and
/// end points, and brute-force distance and winding computations. It decides which sample points must lie inside the
/// outline and which outside, from the distance to the centerline and the allowances of joins and caps, and never uses the
/// stroker's own geometry.
/// </summary>
internal sealed class StrokeReference
{
    private readonly List<Line> _polylines = [];
    private readonly List<(double X, double Y)> _corners = [];
    private readonly List<(double X, double Y)> _cappedEnds = [];
    private readonly List<(double X, double Y)> _flatEnds = [];
    private readonly List<(double X, double Y)> _dots = [];

    private StrokeReference(StrokeStyle style)
    {
        Style = style;
    }

    public StrokeStyle Style { get; }

    public double HalfWidth => Style.Width / 2.0;

    public IReadOnlyList<Line> Polylines => _polylines;

    /// <summary>Builds the reference of a solid stroke from the true curves, sampled <paramref name="samplesPerCurve"/> times per curve.</summary>
    public static StrokeReference FromPath(Path path, StrokeStyle style, int samplesPerCurve)
    {
        var reference = new StrokeReference(style);
        List<List<(double X, double Y)>> subpaths = SubpathsOf(path, samplesPerCurve, out List<bool> closedFlags, reference._corners);
        for (int i = 0; i < subpaths.Count; i++)
        {
            reference.AddRun(subpaths[i], closedFlags[i], startCapped: true, endCapped: true);
        }

        return reference;
    }

    /// <summary>
    /// Builds the reference of a dashed stroke from the dashes of <see cref="Dasher"/> over the centerline flattened as the
    /// stroker flattens it (half the user-space tolerance), with the path's on-curve points as corners.
    /// </summary>
    public static StrokeReference FromDashes(Path path, StrokeStyle style, float userTolerance)
    {
        var reference = new StrokeReference(style);
        _ = SubpathsOf(path, 2, out _, reference._corners);

        var flat = new ArrayBufferWriter<Vector2>();
        var subpaths = new ArrayBufferWriter<FlatSubpath>();
        Flattener.Flatten(path, userTolerance * 0.5f, flat, subpaths);
        var points = new ArrayBufferWriter<Vector2>();
        var dashes = new ArrayBufferWriter<DashRun>();
        Dasher.Dash(flat.WrittenSpan, subpaths.WrittenSpan, style.DashArray, style.DashOffset, points, dashes);
        foreach (DashRun dash in dashes.WrittenSpan)
        {
            var polyline = new List<(double X, double Y)>();
            foreach (Vector2 p in points.WrittenSpan.Slice(dash.Start, dash.Count))
            {
                polyline.Add((p.X, p.Y));
            }

            reference.AddRun(polyline, dash.IsClosed, dash.HasStartCap(style.CapsOnDashes), dash.HasEndCap(style.CapsOnDashes));
        }

        return reference;
    }

    /// <summary>Reads the contours of an outline, asserting that it is made of closed polygons only.</summary>
    public static List<(double X, double Y)[]> Contours(Path outline)
    {
        var contours = new List<(double X, double Y)[]>();
        List<(double X, double Y)>? current = null;
        ReadOnlySpan<Vector2> points = outline.Points;
        int next = 0;
        foreach (PathVerb verb in outline.Verbs)
        {
            switch (verb)
            {
                case PathVerb.MoveTo:
                    Assert.IsNull(current, "every contour must be closed before the next starts");
                    current = [(points[next].X, points[next].Y)];
                    next++;
                    break;
                case PathVerb.LineTo:
                    Assert.IsNotNull(current);
                    current.Add((points[next].X, points[next].Y));
                    next++;
                    break;
                case PathVerb.Close:
                    Assert.IsNotNull(current);
                    contours.Add([.. current]);
                    current = null;
                    break;
                default:
                    Assert.Fail($"the outline must be polygonal, found {verb}");
                    break;
            }
        }

        Assert.IsNull(current, "the last contour must be closed");
        return contours;
    }

    /// <summary>Gets the winding number of the contours around a point (brute force over every edge).</summary>
    public static int Winding(List<(double X, double Y)[]> contours, double px, double py)
    {
        int winding = 0;
        foreach ((double X, double Y)[] contour in contours)
        {
            (double X, double Y) a = contour[^1];
            foreach ((double X, double Y) b in contour)
            {
                if (a.Y <= py)
                {
                    if (b.Y > py && Cross(a, b, px, py) > 0)
                    {
                        winding++;
                    }
                }
                else if (b.Y <= py && Cross(a, b, px, py) < 0)
                {
                    winding--;
                }

                a = b;
            }
        }

        return winding;
    }

    /// <summary>Gets the distance from a point to the centerline (segments and dots).</summary>
    public double Distance(double px, double py)
    {
        double best = double.PositiveInfinity;
        foreach (Line line in _polylines)
        {
            int segments = line.Closed ? line.Points.Length : line.Points.Length - 1;
            for (int i = 0; i < segments; i++)
            {
                best = Math.Min(best, SegmentDistance(px, py, line.Points[i], line.Points[(i + 1) % line.Points.Length]));
            }
        }

        if (Style.Cap != StrokeCap.Flat)
        {
            best = Math.Min(best, NearestDistance(_dots, px, py));
        }

        return best;
    }

    /// <summary>Tells whether a point must be inside the stroke: deeper than the tolerance inside the round-everything stroke and away from joins and caps that may cut it.</summary>
    public bool MustBeInside(double px, double py, double tolerance)
    {
        double h = HalfWidth;
        if (!(Distance(px, py) < h - tolerance))
        {
            return false;
        }

        if (Style.Join != StrokeJoin.Round && NearestDistance(_corners, px, py) <= h + tolerance)
        {
            return false;
        }

        if (NearestDistance(_flatEnds, px, py) <= h + tolerance)
        {
            return false;
        }

        return Style.Cap == StrokeCap.Round || NearestDistance(_cappedEnds, px, py) > h + tolerance;
    }

    /// <summary>Tells whether a point must be outside the stroke: farther than the tolerance from the round-everything stroke and beyond the reach of miter tips and square caps.</summary>
    public bool MustBeOutside(double px, double py, double tolerance)
    {
        double h = HalfWidth;
        if (!(Distance(px, py) > h + tolerance))
        {
            return false;
        }

        if (Style.Join == StrokeJoin.Miter && NearestDistance(_corners, px, py) <= (Style.MiterLimit * h) + tolerance)
        {
            return false;
        }

        return Style.Cap != StrokeCap.Square
            || (NearestDistance(_cappedEnds, px, py) > (Math.Sqrt(2.0) * h) + tolerance && NearestDistance(_dots, px, py) > (Math.Sqrt(2.0) * h) + tolerance);
    }

    /// <summary>
    /// Checks one outline vertex: it lies within w/2 ± tolerance of the centerline (on the boundary of some segment's stroke),
    /// or on the centerline (an inner-join pivot), or within the reach of a miter tip or a square cap.
    /// </summary>
    public string? CheckVertex(double vx, double vy, double tolerance)
    {
        double h = HalfWidth;
        double d = Distance(vx, vy);
        bool allowance = (Style.Join == StrokeJoin.Miter && NearestDistance(_corners, vx, vy) <= (Style.MiterLimit * h) + tolerance)
            || (Style.Cap == StrokeCap.Square
                && (NearestDistance(_cappedEnds, vx, vy) <= (Math.Sqrt(2.0) * h) + tolerance || NearestDistance(_dots, vx, vy) <= (Math.Sqrt(2.0) * h) + tolerance));
        if (d > h + tolerance && !allowance)
        {
            return $"vertex ({vx}, {vy}) is {d} from the centerline, more than {h} + {tolerance}";
        }

        if (d < h - tolerance && d > tolerance && !allowance && !OnSomeBoundary(vx, vy, tolerance))
        {
            return $"vertex ({vx}, {vy}) is {d} from the centerline, inside the stroke but neither on a boundary nor a pivot";
        }

        return null;
    }

    /// <summary>Returns the end points and corners, around which sample points are concentrated.</summary>
    public IEnumerable<(double X, double Y)> Features()
    {
        foreach ((double X, double Y) p in _corners)
        {
            yield return p;
        }

        foreach ((double X, double Y) p in _cappedEnds)
        {
            yield return p;
        }

        foreach ((double X, double Y) p in _flatEnds)
        {
            yield return p;
        }

        foreach ((double X, double Y) p in _dots)
        {
            yield return p;
        }
    }

    /// <summary>Returns the extent of the centerline.</summary>
    public (double MinX, double MinY, double MaxX, double MaxY) Extent()
    {
        double minX = double.PositiveInfinity;
        double minY = double.PositiveInfinity;
        double maxX = double.NegativeInfinity;
        double maxY = double.NegativeInfinity;
        foreach (Line line in _polylines)
        {
            foreach ((double x, double y) in line.Points)
            {
                minX = Math.Min(minX, x);
                minY = Math.Min(minY, y);
                maxX = Math.Max(maxX, x);
                maxY = Math.Max(maxY, y);
            }
        }

        foreach ((double x, double y) in _dots)
        {
            minX = Math.Min(minX, x);
            minY = Math.Min(minY, y);
            maxX = Math.Max(maxX, x);
            maxY = Math.Max(maxY, y);
        }

        return (minX, minY, maxX, maxY);
    }

    private static double Cross((double X, double Y) a, (double X, double Y) b, double px, double py)
    {
        return ((b.X - a.X) * (py - a.Y)) - ((px - a.X) * (b.Y - a.Y));
    }

    private static double SegmentDistance(double px, double py, (double X, double Y) a, (double X, double Y) b)
    {
        double dx = b.X - a.X;
        double dy = b.Y - a.Y;
        double lengthSquared = (dx * dx) + (dy * dy);
        double t = lengthSquared > 0 ? (((px - a.X) * dx) + ((py - a.Y) * dy)) / lengthSquared : 0;
        t = Math.Clamp(t, 0, 1);
        double fx = a.X + (dx * t) - px;
        double fy = a.Y + (dy * t) - py;
        return Math.Sqrt((fx * fx) + (fy * fy));
    }

    private static double NearestDistance(List<(double X, double Y)> points, double px, double py)
    {
        double best = double.PositiveInfinity;
        foreach ((double x, double y) in points)
        {
            best = Math.Min(best, Math.Sqrt(((x - px) * (x - px)) + ((y - py) * (y - py))));
        }

        return best;
    }

    // Samples every subpath of the path in double precision: lines exactly, curves at uniform parameters. Collects the
    // on-curve points between segments (and the start of closed subpaths) as corners.
    private static List<List<(double X, double Y)>> SubpathsOf(Path path, int samplesPerCurve, out List<bool> closed, List<(double X, double Y)> corners)
    {
        var result = new List<List<(double X, double Y)>>();
        closed = [];
        Vector2[] points = path.Points.ToArray();
        int next = 0;
        List<(double X, double Y)>? current = null;
        (double X, double Y) position = default;
        (double X, double Y) start = default;
        foreach (PathVerb verb in path.Verbs.ToArray())
        {
            switch (verb)
            {
                case PathVerb.MoveTo:
                    position = (points[next].X, points[next].Y);
                    start = position;
                    next++;
                    current = [position];
                    result.Add(current);
                    closed.Add(false);
                    break;
                case PathVerb.LineTo:
                    AddCorner(corners, current!, position);
                    position = (points[next].X, points[next].Y);
                    next++;
                    current!.Add(position);
                    break;
                case PathVerb.QuadTo:
                    {
                        AddCorner(corners, current!, position);
                        (double X, double Y) c = (points[next].X, points[next].Y);
                        (double X, double Y) end = (points[next + 1].X, points[next + 1].Y);
                        next += 2;
                        for (int i = 1; i <= samplesPerCurve; i++)
                        {
                            double t = i / (double)samplesPerCurve;
                            double u = 1 - t;
                            current!.Add(i == samplesPerCurve ? end : ((u * u * position.X) + (2 * u * t * c.X) + (t * t * end.X), (u * u * position.Y) + (2 * u * t * c.Y) + (t * t * end.Y)));
                        }

                        position = end;
                        break;
                    }

                case PathVerb.CubicTo:
                    {
                        AddCorner(corners, current!, position);
                        (double X, double Y) c1 = (points[next].X, points[next].Y);
                        (double X, double Y) c2 = (points[next + 1].X, points[next + 1].Y);
                        (double X, double Y) end = (points[next + 2].X, points[next + 2].Y);
                        next += 3;
                        for (int i = 1; i <= samplesPerCurve; i++)
                        {
                            double t = i / (double)samplesPerCurve;
                            double u = 1 - t;
                            current!.Add(i == samplesPerCurve
                                ? end
                                : (
                                    (u * u * u * position.X) + (3 * u * u * t * c1.X) + (3 * u * t * t * c2.X) + (t * t * t * end.X),
                                    (u * u * u * position.Y) + (3 * u * u * t * c1.Y) + (3 * u * t * t * c2.Y) + (t * t * t * end.Y)));
                        }

                        position = end;
                        break;
                    }

                default:
                    AddCorner(corners, current!, position);
                    corners.Add(start);
                    closed[^1] = true;
                    position = start;
                    break;
            }
        }

        return result;
    }

    // A segment boundary is a corner once the subpath has a segment; the start of an open subpath is an end.
    private static void AddCorner(List<(double X, double Y)> corners, List<(double X, double Y)> subpath, (double X, double Y) position)
    {
        if (subpath.Count > 1)
        {
            corners.Add(position);
        }
    }

    private bool OnSomeBoundary(double px, double py, double tolerance)
    {
        double h = HalfWidth;
        foreach (Line line in _polylines)
        {
            int segments = line.Closed ? line.Points.Length : line.Points.Length - 1;
            for (int i = 0; i < segments; i++)
            {
                if (Math.Abs(SegmentDistance(px, py, line.Points[i], line.Points[(i + 1) % line.Points.Length]) - h) <= tolerance)
                {
                    return true;
                }
            }
        }

        return false;
    }

    private void AddRun(List<(double X, double Y)> polyline, bool closed, bool startCapped, bool endCapped)
    {
        // Drop repeated points; a run that does not move is a dot.
        var points = new List<(double X, double Y)>();
        foreach ((double X, double Y) p in polyline)
        {
            if (points.Count == 0 || points[^1] != p)
            {
                points.Add(p);
            }
        }

        while (closed && points.Count > 1 && points[^1] == points[0])
        {
            points.RemoveAt(points.Count - 1);
        }

        if (points.Count == 1)
        {
            if (closed || startCapped || endCapped)
            {
                _dots.Add(points[0]);
            }

            return;
        }

        _polylines.Add(new Line([.. points], closed));
        if (!closed)
        {
            (startCapped ? _cappedEnds : _flatEnds).Add(points[0]);
            (endCapped ? _cappedEnds : _flatEnds).Add(points[^1]);
        }
    }

    /// <summary>A reference polyline.</summary>
    public sealed record Line((double X, double Y)[] Points, bool Closed);
}
