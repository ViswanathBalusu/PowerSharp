// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Rendering;

/// <summary>
/// Turns a display-list path into custom geometry (spec 09 FR-SHP-168), so that outlines from imports and boolean operations become editable shapes. It is
/// here and not on <see cref="CustomGeometry"/> because the core assembly does not know display lists.
/// </summary>
public static class PathGeometryConverter
{
    /// <summary>
    /// Converts a path in points into custom geometry with literal coordinates: one geometry path in a coordinate space of the size of the path's bounds,
    /// whose units are EMU, with the top-left corner of the bounds at the origin. A shape of that size shows the path as it is.
    /// </summary>
    /// <param name="path">The path.</param>
    /// <returns>The geometry.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="path"/> is empty.</exception>
    public static CustomGeometry FromPath(Path path)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (path.IsEmpty)
        {
            throw new ArgumentException("An empty path has no geometry.", nameof(path));
        }

        RectangleF bounds = path.Bounds;
        CustomGeometryBuilder builder = CustomGeometry.CreateBuilder().BeginPath(Extent(bounds.Width), Extent(bounds.Height));
        ReadOnlySpan<Vector2> points = path.Points;
        int next = 0;
        foreach (PathVerb verb in path.Verbs)
        {
            switch (verb)
            {
                case PathVerb.MoveTo:
                    _ = builder.MoveTo(X(points[next]), Y(points[next]));
                    next++;
                    break;
                case PathVerb.LineTo:
                    _ = builder.LineTo(X(points[next]), Y(points[next]));
                    next++;
                    break;
                case PathVerb.QuadTo:
                    _ = builder.QuadraticBezierTo(X(points[next]), Y(points[next]), X(points[next + 1]), Y(points[next + 1]));
                    next += 2;
                    break;
                case PathVerb.CubicTo:
                    _ = builder.CubicBezierTo(X(points[next]), Y(points[next]), X(points[next + 1]), Y(points[next + 1]), X(points[next + 2]), Y(points[next + 2]));
                    next += 3;
                    break;
                default:
                    _ = builder.Close();
                    break;
            }
        }

        return builder.Build();

        Length X(Vector2 point)
        {
            return Emu(point.X - bounds.X);
        }

        Length Y(Vector2 point)
        {
            return Emu(point.Y - bounds.Y);
        }
    }

    private static Length Emu(float points)
    {
        return new Length((long)Math.Round((double)points * Length.EmuPerPoint, MidpointRounding.ToEven));
    }

    // A line has no height or no width; its space is one EMU that way, because a space of size 0 means the units of the shape.
    private static Length Extent(float points)
    {
        Length length = Emu(points);
        return length.Emu > 0 ? length : new Length(1);
    }
}
