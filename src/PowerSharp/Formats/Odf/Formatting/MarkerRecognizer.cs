// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Formats.Odf.Geometry;
using PowerSharp.Formats.Odf.Styles;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Formats.Odf.Formatting;

/// <summary>What a <c>draw:marker</c> looks like.</summary>
/// <param name="Type">The nearest arrowhead of the model.</param>
/// <param name="IsExact">Whether the outline is that arrowhead; otherwise it is an approximation (PS2316).</param>
/// <param name="Aspect">The height of the marker divided by its width.</param>
internal readonly record struct OdfMarkerShape(LineEndType Type, bool IsExact, double Aspect);

/// <summary>Finds the arrowhead that the outline of a line marker is (FR-ODP-170, table 5.5 of spec 23).</summary>
/// <remarks>
/// The outline is stretched to a unit square, so that long and wide heads of one kind are the same, and compared with reference outlines: a triangle, a
/// triangle with a notch, a diamond, a circle and a square. It is a reference when no point of either is further than 5 % of the marker from the other (the
/// Hausdorff distance). The proportions of an open arrow change with the width of the line, so it has no single reference; it is found by its limbs: a line
/// across it meets three of them (two barbs and the shaft), or it is a triangle with a notch that goes deeper than half of it. The outlines that the rules
/// were made from are those that LibreOffice 26.8 wrote for the fifteen heads of a presentation of the team.
/// </remarks>
internal static class MarkerRecognizer
{
    private const double Tolerance = 0.05;

    // An outline with more points than this is no arrowhead; comparing it would only cost time.
    private const int MaxPoints = 2_048;

    // The outline is mapped to a square of this side before it is compared.
    private const long Side = 1_000_000;

    private const int CurveSteps = 8;
    private const int SamplesPerSide = 16;

    private static readonly (double X, double Y)[] s_triangle = [(0.5, 0), (1, 1), (0, 1)];
    private static readonly (double X, double Y)[] s_diamond = [(0.5, 0), (1, 0.5), (0.5, 1), (0, 0.5)];
    private static readonly (double X, double Y)[] s_square = [(0, 0), (1, 0), (1, 1), (0, 1)];
    private static readonly (double X, double Y)[] s_circle = Circle(32);

    // The small open arrow of a thick line: the barbs have grown together, and of the shaft only the two edges are left, which enclose nothing.
    private static readonly (double X, double Y)[] s_shortArrow =
        [(0.5, 0), (1, 0.636), (0.7, 0.909), (0.7, 1), (0.7, 0.909), (0.3, 0.909), (0.3, 1), (0.3, 0.909), (0, 0.636)];

    /// <summary>Recognizes a marker.</summary>
    /// <param name="marker">The <c>draw:marker</c>.</param>
    /// <param name="document">The document.</param>
    /// <returns>The arrowhead; an outline that is none of the references is a triangle that is not exact.</returns>
    public static OdfMarkerShape Recognize(OdfStyleResource marker, OdfReadContext document)
    {
        ArgumentNullException.ThrowIfNull(marker);
        ArgumentNullException.ThrowIfNull(document);
        double aspect = 1;
        if (OdfPathGeometry.TryReadViewBox(marker.Element.GetAttribute(OdfNamespace.Svg, "viewBox"), out OdfViewBox box) && box.Width > 0 && box.Height > 0)
        {
            aspect = box.Height / box.Width;
        }

        // Without a view box the outline fills the square.
        CustomGeometry? geometry = OdfPathGeometry.FromPath(marker.Element.GetAttribute(OdfNamespace.Svg, "d"), null, new Length(Side), new Length(Side), document, marker.Location);
        if (geometry is null || Outline(geometry) is not { Count: >= 3 } outline)
        {
            return new OdfMarkerShape(LineEndType.Triangle, false, aspect);
        }

        (LineEndType type, bool isExact) = Classify(outline);
        return new OdfMarkerShape(type, isExact, aspect);
    }

    private static (LineEndType Type, bool IsExact) Classify(List<(double X, double Y)> outline)
    {
        if (Matches(outline, s_triangle))
        {
            return (LineEndType.Triangle, true);
        }

        if (Matches(outline, s_diamond))
        {
            return (LineEndType.Diamond, true);
        }

        if (Matches(outline, s_circle))
        {
            return (LineEndType.Oval, true);
        }

        if (Matches(outline, s_square))
        {
            // The model has no square; the diamond has its size.
            return (LineEndType.Diamond, false);
        }

        // The other shapes have their tip in the middle of the top and nothing else up there.
        double[] top = Cross(outline, 0.02);
        if (top.Length != 2 || Math.Abs(((top[0] + top[1]) / 2) - 0.5) > Tolerance || top[1] - top[0] > 0.2)
        {
            return (LineEndType.Triangle, false);
        }

        if (Matches(outline, s_shortArrow) || HasThreeLimbs(outline))
        {
            return (LineEndType.Arrow, true);
        }

        double notch = Notch(outline);
        if (notch < 1 && Matches(outline, [(0.5, 0), (1, 1), (0.5, notch), (0, 1)]))
        {
            return (notch < 0.5 ? LineEndType.Arrow : LineEndType.Stealth, true);
        }

        return (LineEndType.Triangle, false);
    }

    // Whether a level line meets a barb, the shaft in the middle and the other barb, and the outline is the same on both sides.
    private static bool HasThreeLimbs(List<(double X, double Y)> outline)
    {
        for (int i = 1; i < 20; i++)
        {
            double[] x = Cross(outline, (i + 0.03) / 20);
            if (x.Length == 6 && x[2] < 0.5 && x[3] > 0.5 && Math.Abs(x[0] + x[5] - 1) < 2 * Tolerance && Math.Abs(x[1] + x[4] - 1) < 2 * Tolerance && Math.Abs(x[2] + x[3] - 1) < 2 * Tolerance)
            {
                return true;
            }
        }

        return false;
    }

    // Where the outline ends in the middle: 1 for a triangle, less for one with a notch.
    private static double Notch(List<(double X, double Y)> outline)
    {
        double deepest = 0;
        for (int i = 0; i < outline.Count; i++)
        {
            (double x1, double y1) = outline[i];
            (double x2, double y2) = outline[(i + 1) % outline.Count];
            if (Math.Min(x1, x2) <= 0.5 && Math.Max(x1, x2) >= 0.5)
            {
                deepest = Math.Max(deepest, x1 == x2 ? Math.Max(y1, y2) : y1 + ((y2 - y1) * (0.5 - x1) / (x2 - x1)));
            }
        }

        return deepest;
    }

    // Where a level line enters and leaves the outline, from left to right.
    private static double[] Cross(List<(double X, double Y)> outline, double y)
    {
        var crossings = new List<double>();
        for (int i = 0; i < outline.Count; i++)
        {
            (double x1, double y1) = outline[i];
            (double x2, double y2) = outline[(i + 1) % outline.Count];
            if (y1 <= y != y2 <= y)
            {
                crossings.Add(x1 + ((x2 - x1) * (y - y1) / (y2 - y1)));
            }
        }

        crossings.Sort();
        return [.. crossings];
    }

    private static bool Matches(List<(double X, double Y)> outline, (double X, double Y)[] reference)
    {
        return IsNear(outline, reference) && IsNear(reference, outline);
    }

    // Whether every point of an outline is near another one. A side is sampled by its length, so that long sides are checked between their ends.
    private static bool IsNear(IReadOnlyList<(double X, double Y)> points, IReadOnlyList<(double X, double Y)> other)
    {
        for (int i = 0; i < points.Count; i++)
        {
            (double x1, double y1) = points[i];
            (double x2, double y2) = points[(i + 1) % points.Count];
            int samples = Math.Clamp((int)Math.Ceiling(Math.Max(Math.Abs(x2 - x1), Math.Abs(y2 - y1)) * SamplesPerSide), 1, SamplesPerSide);
            for (int s = 0; s < samples; s++)
            {
                double t = (double)s / samples;
                if (Distance(x1 + ((x2 - x1) * t), y1 + ((y2 - y1) * t), other) > Tolerance)
                {
                    return false;
                }
            }
        }

        return true;
    }

    private static double Distance(double x, double y, IReadOnlyList<(double X, double Y)> outline)
    {
        double nearest = double.MaxValue;
        for (int i = 0; i < outline.Count; i++)
        {
            (double x1, double y1) = outline[i];
            (double x2, double y2) = outline[(i + 1) % outline.Count];
            double dx = x2 - x1;
            double dy = y2 - y1;
            double length = (dx * dx) + (dy * dy);
            double t = length == 0 ? 0 : Math.Clamp((((x - x1) * dx) + ((y - y1) * dy)) / length, 0, 1);
            double ox = x - x1 - (t * dx);
            double oy = y - y1 - (t * dy);
            nearest = Math.Min(nearest, (ox * ox) + (oy * oy));
        }

        return Math.Sqrt(nearest);
    }

    private static (double X, double Y)[] Circle(int count)
    {
        var points = new (double, double)[count];
        for (int i = 0; i < count; i++)
        {
            (double sin, double cos) = DeterministicMath.SinCos(2 * Math.PI * i / count);
            points[i] = (0.5 + (cos / 2), 0.5 + (sin / 2));
        }

        return points;
    }

    // The points of the one closed line of the outline in the unit square, with curves cut into short sides; null when there is more than one line.
    private static List<(double X, double Y)>? Outline(CustomGeometry geometry)
    {
        var points = new List<(double X, double Y)>();
        if (geometry.Paths.Count != 1)
        {
            return null;
        }

        foreach (PathCommand command in geometry.Paths[0].Commands)
        {
            (double X, double Y) from = points.Count == 0 ? default : points[^1];
            switch (command)
            {
                case MoveToCommand move:
                    if (points.Count > 0)
                    {
                        return null;
                    }

                    points.Add(Point(move.Point));
                    break;
                case LineToCommand line:
                    points.Add(Point(line.Point));
                    break;
                case QuadraticBezierToCommand quadratic:
                    AddCurve(points, from, Mix(from, Point(quadratic.Control)), Mix(Point(quadratic.End), Point(quadratic.Control)), Point(quadratic.End));
                    break;
                case CubicBezierToCommand cubic:
                    AddCurve(points, from, Point(cubic.Control1), Point(cubic.Control2), Point(cubic.End));
                    break;
                case ArcToCommand arc:
                    AddArc(points, from, arc);
                    break;
                default:
                    break;
            }

            if (points.Count > MaxPoints)
            {
                return null;
            }
        }

        return points;
    }

    private static (double X, double Y) Point(GeometryPoint point)
    {
        return ((double)point.X.Literal / Side, (double)point.Y.Literal / Side);
    }

    // A control point of the cubic curve that a quadratic one is.
    private static (double X, double Y) Mix((double X, double Y) end, (double X, double Y) control)
    {
        return (end.X + ((control.X - end.X) * 2 / 3), end.Y + ((control.Y - end.Y) * 2 / 3));
    }

    private static void AddCurve(List<(double X, double Y)> points, (double X, double Y) p0, (double X, double Y) p1, (double X, double Y) p2, (double X, double Y) p3)
    {
        for (int i = 1; i <= CurveSteps; i++)
        {
            double t = (double)i / CurveSteps;
            double u = 1 - t;
            double a = u * u * u;
            double b = 3 * u * u * t;
            double c = 3 * u * t * t;
            double d = t * t * t;
            points.Add(((a * p0.X) + (b * p1.X) + (c * p2.X) + (d * p3.X), (a * p0.Y) + (b * p1.Y) + (c * p2.Y) + (d * p3.Y)));
        }
    }

    private static void AddArc(List<(double X, double Y)> points, (double X, double Y) from, ArcToCommand arc)
    {
        const double UnitsPerRadian = Angle.FullCircleUnits / (2 * Math.PI);
        double rx = (double)arc.WidthRadius.Literal / Side;
        double ry = (double)arc.HeightRadius.Literal / Side;
        double start = arc.StartAngle.Literal / UnitsPerRadian;
        double swing = arc.SwingAngle.Literal / UnitsPerRadian;
        (double X, double Y) first = OnEllipse(start);
        for (int i = 1; i <= 2 * CurveSteps; i++)
        {
            (double x, double y) = OnEllipse(start + (swing * i / (2 * CurveSteps)));
            points.Add((from.X + x - first.X, from.Y + y - first.Y));
        }

        // The angles of the model are directions; the point there has another parameter when the radii differ.
        (double X, double Y) OnEllipse(double direction)
        {
            (double sin, double cos) = DeterministicMath.SinCos(direction);
            double length = Math.Sqrt((ry * ry * cos * cos) + (rx * rx * sin * sin));
            return length == 0 ? default : (rx * ry * cos / length, rx * ry * sin / length);
        }
    }
}
