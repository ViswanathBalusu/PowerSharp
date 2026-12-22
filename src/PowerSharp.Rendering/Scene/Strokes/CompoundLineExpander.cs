// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Numerics;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Paths;

namespace PowerSharp.Rendering.Scene;

/// <summary>
/// Turns a line made of several lines into the outlines of its bands (FR-SCN-102, spec 24 section 6.5.2), to be filled with
/// <see cref="FillRule.NonZero"/>.
/// </summary>
/// <remarks>
/// Distances across the line count from the path, positive to the left of its direction, which is outside of a path that runs clockwise. Each
/// band is the path at its outer distance joined with the reversed path at its inner distance; both come from <see cref="Stroker"/>, so joins
/// are the ones of a simple line. The ratios were measured on slides that PowerPoint exported.
/// </remarks>
internal static class CompoundLineExpander
{
    /// <summary>The largest distance in points between the outline and the exact band.</summary>
    internal const float Tolerance = 0.025f;

    /// <summary>The miter limit of the path around a picture; corners sharper than those of a triangle are rare there.</summary>
    private const float OutsetMiterLimit = 8;

    /// <summary>Gets the edges of the bands from left to right as shares of the width around the path: outer, inner, outer, …</summary>
    internal static ReadOnlySpan<float> GetEdges(CompoundLine compound)
    {
        return compound switch
        {
            CompoundLine.Double => [1 / 2f, 1 / 6f, -1 / 6f, -1 / 2f],
            CompoundLine.ThickThin => [0.5f, -0.1f, -0.3f, -0.5f],
            CompoundLine.ThinThick => [0.5f, 0.3f, 0.1f, -0.5f],
            CompoundLine.Triple => [1 / 2f, 1 / 3f, 1 / 6f, -1 / 6f, -1 / 3f, -1 / 2f],
            _ => [0.5f, -0.5f],
        };
    }

    /// <summary>Gets one outline for each band, from left to right.</summary>
    /// <param name="path">The path.</param>
    /// <param name="style">The style of the whole line; its width must be positive.</param>
    /// <param name="compound">The bands.</param>
    /// <param name="shift">The distance in points by which the line lies to the left of the path; half the width to the right is inset alignment.</param>
    internal static Path[] Expand(Path path, StrokeStyle style, CompoundLine compound, float shift = 0)
    {
        var points = new ArrayBufferWriter<Vector2>();
        List<Polyline> lines = GetLines(path, style, points);
        ReadOnlySpan<float> edges = GetEdges(compound);
        var bands = new Path[edges.Length / 2];
        for (int band = 0; band < bands.Length; band++)
        {
            var builder = new PathBuilder();
            float outer = (edges[2 * band] * style.Width) + shift;
            float inner = (edges[(2 * band) + 1] * style.Width) + shift;
            foreach (Polyline line in lines)
            {
                AddBand(builder, line, outer, inner, style);
                if (band == 0 && style.Cap == StrokeCap.Round)
                {
                    AddRoundCaps(builder, line, style.Width / 2, shift);
                }
            }

            bands[band] = builder.ToPath();
        }

        return bands;
    }

    /// <summary>Gets the closed path that runs at a distance outside of another one, with pointed corners.</summary>
    /// <remarks>It starts beside the last point of the path: PowerPoint counts the dashes around a picture from there.</remarks>
    internal static Path Outset(Path path, float distance)
    {
        var style = new StrokeStyle(2 * distance, StrokeCap.Flat, StrokeJoin.Miter, OutsetMiterLimit);
        List<Polyline> lines = GetLines(path, style, new ArrayBufferWriter<Vector2>());
        double area = 0;
        foreach (Polyline line in lines)
        {
            area += GetArea(line.Points);
        }

        // A hole runs the other way around than what is outside of it, so the same side of both is outside.
        float side = area < 0 ? -distance : distance;
        var builder = new PathBuilder();
        foreach (Polyline line in lines)
        {
            Vector2[] points = Offset(line, side, style);
            AddContour(builder, StartNear(points, line.Points[^1]));
        }

        return builder.ToPath();
    }

    private static Vector2[] StartNear(Vector2[] points, Vector2 start)
    {
        int nearest = 0;
        for (int i = 1; i < points.Length; i++)
        {
            if (Vector2.DistanceSquared(points[i], start) < Vector2.DistanceSquared(points[nearest], start))
            {
                nearest = i;
            }
        }

        return [.. points[nearest..], .. points[..nearest]];
    }

    /// <summary>Flattens the path, cuts it into dashes and lengthens the ends that have a square cap.</summary>
    private static List<Polyline> GetLines(Path path, StrokeStyle style, ArrayBufferWriter<Vector2> points)
    {
        var lines = new List<Polyline>();
        var subpaths = new ArrayBufferWriter<FlatSubpath>();
        Flattener.Flatten(path, Tolerance / 2, points, subpaths);
        if (style.DashArray.IsEmpty)
        {
            foreach (FlatSubpath subpath in subpaths.WrittenSpan)
            {
                Add(points.WrittenSpan.Slice(subpath.Start, subpath.Count), subpath.IsClosed, true, true);
            }
        }
        else
        {
            var dashPoints = new ArrayBufferWriter<Vector2>();
            var dashes = new ArrayBufferWriter<DashRun>();
            Dasher.Dash(points.WrittenSpan, subpaths.WrittenSpan, style.DashArray, style.DashOffset, dashPoints, dashes);
            foreach (DashRun dash in dashes.WrittenSpan)
            {
                Add(
                    dashPoints.WrittenSpan.Slice(dash.Start, dash.Count),
                    dash.IsClosed,
                    dash.HasStartCap(style.CapsOnDashes),
                    dash.HasEndCap(style.CapsOnDashes));
            }
        }

        return lines;

        void Add(ReadOnlySpan<Vector2> source, bool isClosed, bool hasStartCap, bool hasEndCap)
        {
            var kept = new List<Vector2>(source.Length);
            foreach (Vector2 point in source)
            {
                if (kept.Count == 0 || kept[^1] != point)
                {
                    kept.Add(point);
                }
            }

            while (isClosed && kept.Count > 1 && kept[^1] == kept[0])
            {
                kept.RemoveAt(kept.Count - 1);
            }

            if (kept.Count < 2)
            {
                return;
            }

            if (!isClosed && style.Cap == StrokeCap.Square)
            {
                float extension = style.Width / 2;
                Vector2 start = hasStartCap ? kept[0] - (extension * Direction(kept[0], kept[1])) : kept[0];
                Vector2 end = hasEndCap ? kept[^1] + (extension * Direction(kept[^2], kept[^1])) : kept[^1];
                kept[0] = start;
                kept[^1] = end;
            }

            lines.Add(new Polyline([.. kept], isClosed, hasStartCap, hasEndCap));
        }
    }

    private static void AddBand(PathBuilder builder, Polyline line, float outer, float inner, StrokeStyle style)
    {
        Vector2[] left = Offset(line, outer, style);
        Vector2[] right = Offset(line, inner, style);
        Array.Reverse(right);
        if (line.IsClosed)
        {
            AddContour(builder, left);
            AddContour(builder, right);
        }
        else
        {
            AddContour(builder, [.. left, .. right]);
        }
    }

    /// <summary>Gets the line at a distance to its left, in its own direction.</summary>
    private static Vector2[] Offset(Polyline line, float distance, StrokeStyle style)
    {
        if (distance == 0)
        {
            return [.. line.Points];
        }

        float half = Math.Abs(distance);
        var points = new ArrayBufferWriter<Vector2>();
        var contours = new ArrayBufferWriter<FlatSubpath>();
        Stroker.StrokePolylines(
            line.Points,
            [new FlatSubpath(0, line.Points.Length, line.IsClosed)],
            new StrokeStyle(2 * half, StrokeCap.Flat, style.Join, style.MiterLimit),
            Matrix3x2.Identity,
            Tolerance,
            points,
            contours);
        ReadOnlySpan<Vector2> written = points.WrittenSpan;
        ReadOnlySpan<FlatSubpath> found = contours.WrittenSpan;

        // The stroker writes the right side in the direction of the line and then the left side backwards.
        ReadOnlySpan<Vector2> side;
        if (!line.IsClosed)
        {
            int split = FindEnd(written, line.Points, half);
            side = distance < 0 ? written[..split] : written[split..];
        }
        else if (found.Length == 2)
        {
            FlatSubpath contour = found[distance < 0 ? 0 : 1];
            side = written.Slice(contour.Start, contour.Count);
        }
        else
        {
            // The inner side of a small shape has vanished.
            bool isInner = GetArea(line.Points) > 0 == distance < 0;
            side = isInner ? [] : written;
        }

        Vector2[] result = side.ToArray();
        if (distance > 0)
        {
            Array.Reverse(result);
        }

        return result;
    }

    /// <summary>Finds where the outline of an open line crosses its end, from the right to the left side.</summary>
    private static int FindEnd(ReadOnlySpan<Vector2> outline, Vector2[] line, float half)
    {
        Vector2 direction = Direction(line[^2], line[^1]);
        var normal = new Vector2(-direction.Y * half, direction.X * half);
        int split = outline.Length;
        float best = float.PositiveInfinity;
        for (int i = 1; i < outline.Length; i++)
        {
            float error = Vector2.DistanceSquared(outline[i - 1], line[^1] + normal) + Vector2.DistanceSquared(outline[i], line[^1] - normal);
            if (error < best)
            {
                best = error;
                split = i;
            }
        }

        return split;
    }

    /// <summary>Adds the half disks at the ends, which PowerPoint fills across all bands.</summary>
    private static void AddRoundCaps(PathBuilder builder, Polyline line, float radius, float shift)
    {
        if (line.IsClosed)
        {
            return;
        }

        Vector2[] points = line.Points;
        if (line.HasStartCap)
        {
            AddHalfDisk(builder, points[0], -Direction(points[0], points[1]), radius, -shift);
        }

        if (line.HasEndCap)
        {
            AddHalfDisk(builder, points[^1], Direction(points[^2], points[^1]), radius, shift);
        }
    }

    /// <summary>Adds the half disk beyond an end; it runs from its left to its right, clockwise as the bands do.</summary>
    private static void AddHalfDisk(PathBuilder builder, Vector2 end, Vector2 direction, float radius, float shift)
    {
        var left = new Vector2(direction.Y, -direction.X);
        Vector2 center = end + (left * shift);
        _ = builder
            .MoveTo(center + (left * radius))
            .ArcTo(new Vector2(radius, radius), 0, false, true, center + (direction * radius))
            .ArcTo(new Vector2(radius, radius), 0, false, true, center - (left * radius))
            .Close();
    }

    private static void AddContour(PathBuilder builder, Vector2[] points)
    {
        if (points.Length < 3)
        {
            return;
        }

        _ = builder.MoveTo(points[0]);
        foreach (Vector2 point in points.AsSpan(1))
        {
            _ = builder.LineTo(point);
        }

        _ = builder.Close();
    }

    private static Vector2 Direction(Vector2 from, Vector2 to)
    {
        return Vector2.Normalize(to - from);
    }

    /// <summary>Gets twice the area, positive for a path that runs clockwise on the page.</summary>
    private static double GetArea(Vector2[] points)
    {
        double area = 0;
        Vector2 previous = points[^1];
        foreach (Vector2 point in points)
        {
            area += ((double)previous.X * point.Y) - ((double)point.X * previous.Y);
            previous = point;
        }

        return area;
    }

    private sealed record Polyline(Vector2[] Points, bool IsClosed, bool HasStartCap, bool HasEndCap);
}
