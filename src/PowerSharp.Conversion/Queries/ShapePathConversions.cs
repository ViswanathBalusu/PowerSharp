// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Conversion;

/// <summary>
/// Converts custom geometry paths (spec 09) to page paths in points (spec 03) and back, within a frame on the page (spec 34,
/// FR-LOW-107). Lines, quadratic and cubic curves, figures and closing are preserved; a page path has no arcs, so an arc becomes
/// the cubic curves the geometry evaluator draws it with.
/// </summary>
public static class ShapePathConversions
{
    private const double EmuPerPoint = 12700.0;

    /// <summary>Converts one geometry path that uses no guides of its own (literals and built-in guides) to a page path.</summary>
    /// <param name="path">The geometry path.</param>
    /// <param name="frame">The frame the path fills; a path with a width or height of its own is scaled to it.</param>
    /// <returns>The path in page points.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    public static Path ToPathGeometry(GeometryPath path, Rect2D frame)
    {
        ArgumentNullException.ThrowIfNull(path);
        return ToPathGeometry(new CustomGeometry([], [], [], [], null, [path]), 0, frame);
    }

    /// <summary>Converts one path of a custom geometry, with the geometry's guides and adjust values, to a page path.</summary>
    /// <param name="geometry">The geometry.</param>
    /// <param name="pathIndex">The index of the path in <see cref="CustomGeometry.Paths"/>.</param>
    /// <param name="frame">The frame of the shape.</param>
    /// <returns>The path in page points; empty when the geometry evaluator gives no path (limits, or a coordinate that is not finite).</returns>
    /// <exception cref="ArgumentNullException"><paramref name="geometry"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="pathIndex"/> is out of range.</exception>
    public static Path ToPathGeometry(CustomGeometry geometry, int pathIndex, Rect2D frame)
    {
        ArgumentNullException.ThrowIfNull(geometry);
        ArgumentOutOfRangeException.ThrowIfNegative(pathIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(pathIndex, geometry.Paths.Count);

        // Only the wanted path is evaluated, so that a dropped neighbour cannot shift the index.
        var single = new CustomGeometry(geometry.AdjustValues, geometry.Guides, [], [], null, [geometry.Paths[pathIndex]]);
        IReadOnlyList<EvaluatedPath> paths = GeometryEvaluator.Evaluate(single, frame.Width, frame.Height).Paths;
        if (paths.Count == 0)
        {
            return Path.Empty;
        }

        var builder = new PathBuilder();
        foreach (EvaluatedSegment s in paths[0].Segments)
        {
            switch (s.Kind)
            {
                case SegmentKind.MoveTo:
                    _ = builder.MoveTo(ToPage(frame, s.X1, s.Y1));
                    break;
                case SegmentKind.LineTo:
                    _ = builder.LineTo(ToPage(frame, s.X1, s.Y1));
                    break;
                case SegmentKind.QuadTo:
                    _ = builder.QuadTo(ToPage(frame, s.X1, s.Y1), ToPage(frame, s.X2, s.Y2));
                    break;
                case SegmentKind.CubicTo:
                    _ = builder.CubicTo(ToPage(frame, s.X1, s.Y1), ToPage(frame, s.X2, s.Y2), ToPage(frame, s.X3, s.Y3));
                    break;
                default:
                    _ = builder.Close();
                    break;
            }
        }

        return builder.ToPath();
    }

    /// <summary>
    /// Converts a page path to one geometry path whose coordinate space is the frame in EMU, with coordinates relative to the frame's
    /// top left corner, normal fill and a stroke. Figures outside the frame keep their place.
    /// </summary>
    /// <param name="geometry">The path in page points.</param>
    /// <param name="frame">The frame of the shape that will hold the path.</param>
    /// <returns>The geometry path.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="geometry"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">A point of the path is too far from the frame for a geometry literal.</exception>
    public static GeometryPath FromPathGeometry(Path geometry, Rect2D frame)
    {
        ArgumentNullException.ThrowIfNull(geometry);
        ReadOnlySpan<PathVerb> verbs = geometry.Verbs;
        ReadOnlySpan<Vector2> points = geometry.Points;
        var commands = new List<PathCommand>(verbs.Length);
        int next = 0;
        foreach (PathVerb verb in verbs)
        {
            switch (verb)
            {
                case PathVerb.MoveTo:
                    commands.Add(new MoveToCommand(ToLocal(frame, points[next++])));
                    break;
                case PathVerb.LineTo:
                    commands.Add(new LineToCommand(ToLocal(frame, points[next++])));
                    break;
                case PathVerb.QuadTo:
                    commands.Add(new QuadraticBezierToCommand(ToLocal(frame, points[next]), ToLocal(frame, points[next + 1])));
                    next += 2;
                    break;
                case PathVerb.CubicTo:
                    commands.Add(new CubicBezierToCommand(ToLocal(frame, points[next]), ToLocal(frame, points[next + 1]), ToLocal(frame, points[next + 2])));
                    next += 3;
                    break;
                default:
                    commands.Add(new CloseCommand());
                    break;
            }
        }

        return new GeometryPath(frame.Width.Emu, frame.Height.Emu, PathFillMode.Normal, stroke: true, extrusionOk: true, commands);
    }

    // IR-DLS-007: points are computed in double and rounded to float once.
    private static Vector2 ToPage(Rect2D frame, double x, double y)
    {
        return new Vector2((float)((frame.X.Emu + x) / EmuPerPoint), (float)((frame.Y.Emu + y) / EmuPerPoint));
    }

    private static GeometryPoint ToLocal(Rect2D frame, Vector2 point)
    {
        return new GeometryPoint(ToLiteral(point.X, frame.X.Emu), ToLiteral(point.Y, frame.Y.Emu));
    }

    private static GeometryValue ToLiteral(float points, long origin)
    {
        double emu = Math.Round((points * EmuPerPoint) - origin, MidpointRounding.AwayFromZero);
        if (!(Math.Abs(emu) <= GeometryValue.MaxLiteralMagnitude))
        {
            throw new ArgumentException("A point of the path is too far from the frame.", nameof(points));
        }

        return GeometryValue.Of((long)emu);
    }
}
