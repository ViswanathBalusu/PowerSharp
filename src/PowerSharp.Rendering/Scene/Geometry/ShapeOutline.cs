// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Effective;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Rendering.Scene;

/// <summary>One path of a shape, in points of the local box.</summary>
/// <param name="Path">The path; it is filled with <see cref="ShapeOutline.FillRule"/>.</param>
/// <param name="Fill">How the fill of the shape is changed for this path; <see cref="PathFillMode.None"/> leaves the path empty.</param>
/// <param name="IsStroked">Whether the line of the shape is drawn along the path.</param>
internal sealed record ShapePath(Path Path, PathFillMode Fill, bool IsStroked);

/// <summary>The evaluated geometry of a shape in points of its local box (FR-SCN-091).</summary>
internal sealed class ShapeOutline
{
    private const double EmuPerPoint = Length.EmuPerPoint;

    private Path? _boundary;
    private Path? _whole;

    private ShapeOutline(SizeF size, IReadOnlyList<ShapePath> paths, RectangleF textRectangle)
    {
        Size = size;
        Paths = paths;
        TextRectangle = textRectangle;
    }

    /// <summary>Gets the rule of every path of a geometry: where figures overlap there is a hole, as in PowerPoint (RR-SHP-004).</summary>
    internal static FillRule FillRule => FillRule.EvenOdd;

    /// <summary>Gets the size of the local box; its corner is the origin.</summary>
    internal SizeF Size { get; }

    /// <summary>Gets the paths in drawing order.</summary>
    internal IReadOnlyList<ShapePath> Paths { get; }

    /// <summary>Gets the text rectangle of the geometry, before the insets.</summary>
    internal RectangleF TextRectangle { get; }

    /// <summary>Gets all filled paths as one, which bounds a gradient that follows the shape.</summary>
    internal Path Boundary => _boundary ??= Join(Paths.Where(static path => path.Fill != PathFillMode.None));

    /// <summary>Gets what a gradient of the kind "shape" looks like in this geometry.</summary>
    internal ShapeGradientForm GradientForm { get; private init; }

    /// <summary>Gets all paths as one, also those that are only stroked.</summary>
    internal Path Whole => _whole ??= Join(Paths);

    /// <summary>Evaluates the geometry of a shape; one without geometry, a graphic frame for example, is its box.</summary>
    /// <param name="shape">The shape.</param>
    /// <param name="size">The size of its local box in points, after the scale of the groups around it.</param>
    /// <param name="cancellationToken">Stops the evaluation.</param>
    internal static ShapeOutline Of(Shape shape, SizeF size, CancellationToken cancellationToken = default)
    {
        ShapeGeometry geometry = EffectiveGeometryResolver.Default.Get(shape).Value;
        return Of(geometry, size, cancellationToken);
    }

    /// <summary>Gets the geometry of a shape from the cache of a session, or evaluates it.</summary>
    internal static ShapeOutline Of(Shape shape, SizeF size, BoundedCache<(ShapeGeometry Geometry, SizeF Size), ShapeOutline> cache, CancellationToken cancellationToken)
    {
        ShapeGeometry geometry = EffectiveGeometryResolver.Default.Get(shape).Value;
        return cache.GetOrAdd((geometry, size), () => Of(geometry, size, cancellationToken));
    }

    /// <summary>Evaluates a geometry.</summary>
    internal static ShapeOutline Of(ShapeGeometry geometry, SizeF size, CancellationToken cancellationToken = default)
    {
        // The diagnostics of a geometry (PS0907, PS0910) belong to reading and editing the shape and are reported there.
        EvaluatedGeometry evaluated = GeometryEvaluator.Evaluate(geometry, Length.FromPoints(size.Width), Length.FromPoints(size.Height), cancellationToken: cancellationToken);
        var paths = new List<ShapePath>(evaluated.Paths.Count);
        foreach (EvaluatedPath path in evaluated.Paths)
        {
            var builder = new PathBuilder();
            foreach (EvaluatedSegment segment in path.Segments)
            {
                _ = Append(builder, segment);
            }

            paths.Add(new ShapePath(builder.ToPath(), path.Fill, path.Stroke));
        }

        EvaluatedRect text = evaluated.TextRect;
        return new ShapeOutline(size, paths, RectangleF.FromEdges(Points(text.Left), Points(text.Top), Points(text.Right), Points(text.Bottom)))
        {
            GradientForm = ShapeGradientForms.Of(geometry),
        };
    }

    /// <summary>Gets the outline of a box that belongs to no shape, for example of a page.</summary>
    internal static ShapeOutline OfBox(SizeF size)
    {
        var path = new PathBuilder().MoveTo(Vector2.Zero).LineTo(new(size.Width, 0)).LineTo(new(size.Width, size.Height)).LineTo(new(0, size.Height)).Close().ToPath();
        return new ShapeOutline(size, [new ShapePath(path, PathFillMode.Normal, true)], new RectangleF(0, 0, size.Width, size.Height));
    }

    private static PathBuilder Append(PathBuilder builder, in EvaluatedSegment segment)
    {
        return segment.Kind switch
        {
            SegmentKind.MoveTo => builder.MoveTo(Point(segment.X1, segment.Y1)),
            SegmentKind.LineTo => builder.LineTo(Point(segment.X1, segment.Y1)),
            SegmentKind.QuadTo => builder.QuadTo(Point(segment.X1, segment.Y1), Point(segment.X2, segment.Y2)),
            SegmentKind.CubicTo => builder.CubicTo(Point(segment.X1, segment.Y1), Point(segment.X2, segment.Y2), Point(segment.X3, segment.Y3)),
            _ => builder.Close(),
        };
    }

    private static Path Join(IEnumerable<ShapePath> paths)
    {
        List<Path> filled = [.. paths.Select(static path => path.Path)];
        if (filled.Count == 1)
        {
            return filled[0];
        }

        var builder = new PathBuilder();
        foreach (Path path in filled)
        {
            AppendPath(builder, path);
        }

        return builder.ToPath();
    }

    private static void AppendPath(PathBuilder builder, Path path)
    {
        ReadOnlySpan<Vector2> points = path.Points;
        foreach (PathVerb verb in path.Verbs)
        {
            _ = verb switch
            {
                PathVerb.MoveTo => builder.MoveTo(points[0]),
                PathVerb.LineTo => builder.LineTo(points[0]),
                PathVerb.QuadTo => builder.QuadTo(points[0], points[1]),
                PathVerb.CubicTo => builder.CubicTo(points[0], points[1], points[2]),
                _ => builder.Close(),
            };
            points = points[verb.PointCount()..];
        }
    }

    private static Vector2 Point(double x, double y)
    {
        return new Vector2(Points(x), Points(y));
    }

    private static float Points(double emu)
    {
        return (float)(emu / EmuPerPoint);
    }
}
