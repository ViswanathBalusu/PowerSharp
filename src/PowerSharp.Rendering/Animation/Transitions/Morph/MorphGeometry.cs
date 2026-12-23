// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Effective;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Rendering.Animation;

/// <summary>The way from the outline of a shape to that of the shape it is matched with (FR-ANI-572). Each line and curve has an equal share of the way around its figure, and points at equal parts of the way run to each other in straight lines, as measured in PowerPoint.</summary>
internal sealed class MorphGeometry
{
    private readonly ShapeGeometry? _same;
    private readonly List<PathPair> _paths = [];

    private MorphGeometry(ShapeGeometry? same)
    {
        _same = same;
    }

    /// <summary>Gets whether a figure of one outline, a hole for example, has no partner in the other one. The two looks are cross-faded then.</summary>
    internal bool HasSingles { get; private set; }

    /// <summary>Gets the geometry of a shape as it is drawn, also of a placeholder or picture that declares none.</summary>
    internal static ShapeGeometry Of(Shape shape)
    {
        return EffectiveGeometryResolver.Default.Get(shape).Value;
    }
    /// <summary>Finds the way between two geometries.</summary>
    /// <param name="from">The geometry of the shape that leaves.</param>
    /// <param name="fromSize">The size of its box, in points.</param>
    /// <param name="to">The geometry of the shape that comes.</param>
    /// <param name="toSize">The size of its box, in points.</param>
    /// <param name="ct">Stops the work.</param>
    /// <returns>The way, or <see langword="null"/> when the paths of the two do not correspond, so that the looks are cross-faded.</returns>
    internal static MorphGeometry? Between(ShapeGeometry from, SizeF fromSize, ShapeGeometry to, SizeF toSize, CancellationToken ct = default)
    {
        if (from.Equals(to))
        {
            return new MorphGeometry(to);
        }

        IReadOnlyList<EvaluatedPath> first = Evaluate(from, fromSize, ct);
        IReadOnlyList<EvaluatedPath> second = Evaluate(to, toSize, ct);
        if (first.Count != second.Count)
        {
            return null;
        }

        var way = new MorphGeometry(same: null);
        for (int i = 0; i < first.Count; i++)
        {
            List<MorphContour> own = MorphContour.Read(first[i]);
            List<MorphContour> other = MorphContour.Read(second[i]);
            int common = Math.Min(own.Count, other.Count);
            if (first[i].Fill != second[i].Fill || first[i].Stroke != second[i].Stroke || common == 0)
            {
                return null;
            }

            var pairs = new List<(List<MorphContour.Curve> From, List<MorphContour.Curve> To, bool IsClosed)>(common);
            for (int j = 0; j < common; j++)
            {
                if (own[j].IsClosed != other[j].IsClosed)
                {
                    return null;
                }

                (List<MorphContour.Curve> start, List<MorphContour.Curve> end) = MorphContour.Align(own[j], other[j]);
                pairs.Add((start, end, own[j].IsClosed));
            }

            way.HasSingles |= own.Count != other.Count;
            way._paths.Add(new PathPair(first[i].Fill, first[i].Stroke, pairs, own[common..], other[common..]));
        }

        return way;
    }

    /// <summary>Gets the geometry at a part of the way for the looks of both shapes. They differ only by the figures without a partner, which grow from their middle or shrink to it.</summary>
    internal (ShapeGeometry Outgoing, ShapeGeometry Incoming) Mix(double s)
    {
        if (_same is not null)
        {
            return (_same, _same);
        }

        ShapeGeometry outgoing = Build(s, static path => path.Leaving, 1 - s);
        return (outgoing, HasSingles ? Build(s, static path => path.Coming, s) : outgoing);
    }

    private static IReadOnlyList<EvaluatedPath> Evaluate(ShapeGeometry geometry, SizeF size, CancellationToken ct)
    {
        return GeometryEvaluator.Evaluate(geometry, Length.FromPoints(size.Width), Length.FromPoints(size.Height), cancellationToken: ct).Paths;
    }

    private CustomGeometry Build(double s, Func<PathPair, List<MorphContour>> singles, double size)
    {
        CustomGeometryBuilder builder = CustomGeometry.CreateBuilder();
        foreach (PathPair path in _paths)
        {
            _ = builder.BeginPath(fill: path.Fill, stroke: path.Stroke);
            foreach ((List<MorphContour.Curve> from, List<MorphContour.Curve> to, bool isClosed) in path.Pairs)
            {
                Append(builder, from.Count, i => MorphContour.Curve.Lerp(from[i], to[i], (float)s), isClosed);
            }

            if (size > 0)
            {
                foreach (MorphContour single in singles(path))
                {
                    List<MorphContour.Curve> curves = single.Scale(size);
                    Append(builder, curves.Count, i => curves[i], single.IsClosed);
                }
            }

            _ = builder.EndPath();
        }

        return builder.Build();
    }

    private static void Append(CustomGeometryBuilder builder, int count, Func<int, MorphContour.Curve> curves, bool isClosed)
    {
        Vector2 start = curves(0).Start;
        _ = builder.MoveTo(Length.FromPoints(start.X), Length.FromPoints(start.Y));
        for (int i = 0; i < count; i++)
        {
            MorphContour.Curve curve = curves(i);
            if (!curve.IsLine)
            {
                _ = builder.CubicBezierTo(Length.FromPoints(curve.Control1.X), Length.FromPoints(curve.Control1.Y), Length.FromPoints(curve.Control2.X), Length.FromPoints(curve.Control2.Y), Length.FromPoints(curve.End.X), Length.FromPoints(curve.End.Y));
            }
            else if (!isClosed || i < count - 1)
            {
                _ = builder.LineTo(Length.FromPoints(curve.End.X), Length.FromPoints(curve.End.Y));
            }
        }

        if (isClosed)
        {
            _ = builder.Close();
        }
    }

    private sealed record PathPair(PathFillMode Fill, bool Stroke, List<(List<MorphContour.Curve> From, List<MorphContour.Curve> To, bool IsClosed)> Pairs, List<MorphContour> Leaving, List<MorphContour> Coming);
}
