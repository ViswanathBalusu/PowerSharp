// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes.Effective;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Shapes;

/// <summary>Tells whether a point of the slide is on a shape (FR-SHP-057, T09.19.08), from its geometry in its local space.</summary>
/// <remarks>
/// The fill area is that of the even-odd rule for each path, as a shape is drawn (RR-SHP-004). The line is the set of points within half of its width from a
/// stroked path: joins and ends count as round, dashes as solid, and arrowheads do not count.
/// </remarks>
internal static class ShapeHitTester
{
    // A quarter of a circle in 64 chords departs from it by 1/13,000 of the radius.
    private const int CurveSteps = 64;

    /// <summary>Tests a shape; a group is hit where one of its shapes is that is not hidden.</summary>
    public static bool HitTest(Shape shape, Point2D slidePoint, HitTestOptions options)
    {
        var pending = new Stack<Shape>();
        pending.Push(shape);
        while (pending.TryPop(out Shape? next))
        {
            if (next is GroupShape group)
            {
                foreach (Shape child in group.Shapes)
                {
                    if (!child.IsHidden)
                    {
                        pending.Push(child);
                    }
                }
            }
            else if (HitTestOne(next, slidePoint, options))
            {
                return true;
            }
        }

        return false;
    }

    private static bool HitTestOne(Shape shape, Point2D slidePoint, HitTestOptions options)
    {
        ShapeTransform transform = shape.GetLocalToSlideTransform();
        (double x, double y) = ToLocal(transform, slidePoint);
        ShapeGeometry geometry = EffectiveGeometryResolver.Default.Get(shape).Value;
        EvaluatedGeometry evaluated = GeometryEvaluator.Evaluate(geometry, new Length((long)Math.Round(transform.LocalWidth)), new Length((long)Math.Round(transform.LocalHeight)));

        // Frames and ink have no format of their own: their box is hit.
        EffectiveShapeFormat? format = shape is AutoShape or Connector or PictureFrame ? shape.GetEffectiveFormat() : null;
        bool isFilled = shape is not Connector && (!options.RequiresVisibleFill || shape is not AutoShape || format!.Fill.Value is not NoFill);
        double reach = format is { Line.IsVisible: true } ? Math.Max(format.Line.Width.Value.Emu, options.MinimumLineWidth.Emu) / 2.0 : -1;
        foreach (EvaluatedPath path in evaluated.Paths)
        {
            var test = new PointTest(x, y);
            foreach (EvaluatedSegment segment in path.Segments)
            {
                test.Add(segment);
            }

            test.End();
            if ((isFilled && path.Fill != PathFillMode.None && test.IsInside) || (path.Stroke && test.Distance <= reach))
            {
                return true;
            }
        }

        return false;
    }

    // The matrix only turns, mirrors and moves, so its inverse is its transpose.
    private static (double X, double Y) ToLocal(in ShapeTransform transform, Point2D point)
    {
        double x = point.X.Emu - transform.M31;
        double y = point.Y.Emu - transform.M32;
        return ((x * transform.M11) + (y * transform.M12), (x * transform.M21) + (y * transform.M22));
    }

    /// <summary>Follows a path and collects how a point lies to it.</summary>
    private struct PointTest(double x, double y)
    {
        private readonly double _x = x;
        private readonly double _y = y;
        private double _startX;
        private double _startY;
        private double _currentX;
        private double _currentY;
        private double _distanceSquared = double.PositiveInfinity;

        /// <summary>Gets a value indicating whether the point is inside by the even-odd rule; open figures count as closed.</summary>
        public bool IsInside { get; private set; }

        /// <summary>Gets the distance from the point to the path.</summary>
        public readonly double Distance => Math.Sqrt(_distanceSquared);

        public void Add(in EvaluatedSegment segment)
        {
            switch (segment.Kind)
            {
                case SegmentKind.MoveTo:
                    End();
                    (_startX, _startY) = (_currentX, _currentY) = (segment.X1, segment.Y1);
                    break;
                case SegmentKind.LineTo:
                    LineTo(segment.X1, segment.Y1, isDrawn: true);
                    break;
                case SegmentKind.QuadTo:
                    // The same curve as a cubic one.
                    CurveTo(
                        _currentX + ((segment.X1 - _currentX) * 2 / 3),
                        _currentY + ((segment.Y1 - _currentY) * 2 / 3),
                        segment.X2 + ((segment.X1 - segment.X2) * 2 / 3),
                        segment.Y2 + ((segment.Y1 - segment.Y2) * 2 / 3),
                        segment.X2,
                        segment.Y2);
                    break;
                case SegmentKind.CubicTo:
                    CurveTo(segment.X1, segment.Y1, segment.X2, segment.Y2, segment.X3, segment.Y3);
                    break;
                default:
                    LineTo(_startX, _startY, isDrawn: true);
                    break;
            }
        }

        /// <summary>Closes the figure for the fill, but draws no line there.</summary>
        public void End()
        {
            LineTo(_startX, _startY, isDrawn: false);
        }

        private void CurveTo(double x1, double y1, double x2, double y2, double x3, double y3)
        {
            double x0 = _currentX;
            double y0 = _currentY;
            for (int i = 1; i < CurveSteps; i++)
            {
                double t = (double)i / CurveSteps;
                double s = 1 - t;
                double a = s * s * s;
                double b = 3 * s * s * t;
                double c = 3 * s * t * t;
                double d = t * t * t;
                LineTo((a * x0) + (b * x1) + (c * x2) + (d * x3), (a * y0) + (b * y1) + (c * y2) + (d * y3), isDrawn: true);
            }

            LineTo(x3, y3, isDrawn: true);
        }

        private void LineTo(double x, double y, bool isDrawn)
        {
            if ((_currentY > _y) != (y > _y) && _x < _currentX + ((_y - _currentY) * (x - _currentX) / (y - _currentY)))
            {
                IsInside = !IsInside;
            }

            if (isDrawn)
            {
                double dx = x - _currentX;
                double dy = y - _currentY;
                double length = (dx * dx) + (dy * dy);
                double t = length > 0 ? Math.Clamp((((_x - _currentX) * dx) + ((_y - _currentY) * dy)) / length, 0, 1) : 0;
                double ex = _x - _currentX - (t * dx);
                double ey = _y - _currentY - (t * dy);
                _distanceSquared = Math.Min(_distanceSquared, (ex * ex) + (ey * ey));
            }

            (_currentX, _currentY) = (x, y);
        }
    }
}
