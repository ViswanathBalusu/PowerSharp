// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Tests.Formats.Odf.Geometry;

/// <summary>Custom shapes written by hand, and their outlines as points.</summary>
internal static class EnhancedGeometryRun
{
    /// <summary>A custom shape at (1 cm, 2 cm).</summary>
    public static string Shape(string attributes, string children = "", string size = "svg:width=\"4cm\" svg:height=\"2cm\"", string text = "", string viewBox = "0 0 21600 21600")
    {
        return "<draw:custom-shape svg:x=\"1cm\" svg:y=\"2cm\" " + size + ">" + text + "<draw:enhanced-geometry svg:viewBox=\"" + viewBox + "\" " + attributes + ">" + children
            + "</draw:enhanced-geometry></draw:custom-shape>";
    }

    public static string Path(string path, string attributes = "")
    {
        return "draw:type=\"non-primitive\" draw:enhanced-path=\"" + path + "\" " + attributes;
    }

    public static string Equation(string name, string formula)
    {
        return "<draw:equation draw:name=\"" + name + "\" draw:formula=\"" + formula + "\"/>";
    }

    public static AutoShape Read(OdfReadRun run, string xml, string automatic = "")
    {
        PowerSharp.Shapes.Shape shape = run.ReadShapes(xml, automatic).Shapes.Shapes[0];
        Assert.IsInstanceOfType<AutoShape>(shape);
        return (AutoShape)shape;
    }

    public static EvaluatedGeometry Evaluate(AutoShape shape)
    {
        Size2D size = shape.DeclaredTransform!.Extent!.Value;
        return GeometryEvaluator.Evaluate(shape.Geometry!, size.Width, size.Height);
    }

    /// <summary>The outline of the first path, curves in 64 steps, in parts of the size of the shape.</summary>
    public static List<(double X, double Y)> Flatten(AutoShape shape, int path = 0)
    {
        Size2D size = shape.DeclaredTransform!.Extent!.Value;
        double w = size.Width.Emu;
        double h = size.Height.Emu;
        var points = new List<(double X, double Y)>();
        (double X, double Y) last = default;
        (double X, double Y) start = default;
        foreach (EvaluatedSegment s in Evaluate(shape).Paths[path].Segments)
        {
            switch (s.Kind)
            {
                case SegmentKind.MoveTo:
                    last = start = (s.X1, s.Y1);
                    points.Add(last);
                    break;
                case SegmentKind.LineTo:
                    last = (s.X1, s.Y1);
                    points.Add(last);
                    break;
                case SegmentKind.Close:
                    last = start;
                    points.Add(last);
                    break;
                case SegmentKind.QuadTo:
                    for (int i = 1; i <= 64; i++)
                    {
                        double t = i / 64.0;
                        double u = 1 - t;
                        points.Add(((u * u * last.X) + (2 * u * t * s.X1) + (t * t * s.X2), (u * u * last.Y) + (2 * u * t * s.Y1) + (t * t * s.Y2)));
                    }

                    last = (s.X2, s.Y2);
                    break;
                default:
                    for (int i = 1; i <= 64; i++)
                    {
                        double t = i / 64.0;
                        double u = 1 - t;
                        points.Add((
                            (u * u * u * last.X) + (3 * u * u * t * s.X1) + (3 * u * t * t * s.X2) + (t * t * t * s.X3),
                            (u * u * u * last.Y) + (3 * u * u * t * s.Y1) + (3 * u * t * t * s.Y2) + (t * t * t * s.Y3)));
                    }

                    last = (s.X3, s.Y3);
                    break;
            }
        }

        return [.. points.Select(p => (p.X / w, p.Y / h))];
    }

    /// <summary>The points of an ellipse around a center, angles in degrees clockwise.</summary>
    public static IEnumerable<(double X, double Y)> Ellipse(double centerX, double centerY, double radiusX, double radiusY, double from, double swing)
    {
        for (int i = 0; i <= 90; i++)
        {
            double angle = (from + (swing * i / 90)) * Math.PI / 180;
            yield return (centerX + (radiusX * Math.Cos(angle)), centerY + (radiusY * Math.Sin(angle)));
        }
    }

    /// <summary>Checks that two polylines are the same line: every point of one lies near the other, and they start and end alike.</summary>
    public static void AreSame(IReadOnlyList<(double X, double Y)> expected, IReadOnlyList<(double X, double Y)> actual, double tolerance = 0.002)
    {
        Assert.IsLessThan(tolerance, Distance(expected[0], actual[0]), "start " + actual[0]);
        Assert.IsLessThan(tolerance, Distance(expected[^1], actual[^1]), "end " + actual[^1]);
        Assert.IsLessThan(tolerance, expected.Max(p => Nearest(p, actual)), "the expected line is not covered");
        Assert.IsLessThan(tolerance, actual.Max(p => Nearest(p, expected)), "the line leaves the expected one");
    }

    /// <summary>The text of the enhanced geometry that the shape kept.</summary>
    public static string Preserved(AutoShape shape)
    {
        return shape.Preserved.Single(static p => p.LocalName == "enhanced-geometry").Text ?? "";
    }

    public static string Number(double value)
    {
        return value.ToString("R", CultureInfo.InvariantCulture);
    }

    private static double Nearest((double X, double Y) p, IReadOnlyList<(double X, double Y)> line)
    {
        double nearest = double.MaxValue;
        for (int i = 0; i + 1 < line.Count; i++)
        {
            (double ax, double ay) = line[i];
            double dx = line[i + 1].X - ax;
            double dy = line[i + 1].Y - ay;
            double length = (dx * dx) + (dy * dy);
            double t = length == 0 ? 0 : Math.Clamp((((p.X - ax) * dx) + ((p.Y - ay) * dy)) / length, 0, 1);
            nearest = Math.Min(nearest, Distance(p, (ax + (t * dx), ay + (t * dy))));
        }

        return nearest;
    }

    private static double Distance((double X, double Y) a, (double X, double Y) b)
    {
        return Math.Sqrt(((a.X - b.X) * (a.X - b.X)) + ((a.Y - b.Y) * (a.Y - b.Y)));
    }
}
