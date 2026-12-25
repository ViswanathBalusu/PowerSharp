// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Formats.Ppt.Geometry;

/// <summary>
/// Draws the shape types of the binary format whose outline differs from every preset of the model. PowerPoint converts them to custom geometry
/// without formulas too; the outlines here follow the ones that it writes, computed from the adjust values (table 5.4 of spec chapter 22).
/// </summary>
internal static class LegacyPresetGeometry
{
    private const double Full = 21600;
    private const double Center = 10800;

    // The path counts in hundredths of a shape unit, so that the points of circles lie close enough.
    private const int Fine = 100;

    /// <summary>Draws a shape type.</summary>
    /// <param name="shapeType">The value of <c>MSOSPT</c>.</param>
    /// <param name="adjust">Gives the stored adjust value with a number from 1, or <see langword="null"/>.</param>
    /// <returns>The geometry, or <see langword="null"/> for a shape type that has a preset.</returns>
    internal static CustomGeometry? Create(ushort shapeType, Func<int, int?> adjust)
    {
        ArgumentNullException.ThrowIfNull(adjust);
        var drawing = new Outline();
        switch (shapeType)
        {
            case 8:
                Trapezoid(drawing, Clamp(adjust(1) ?? 5400, Center));
                break;
            case 19:
                Arc(drawing);
                break;
            case 23:
                Donut(drawing, Clamp(adjust(1) ?? 5400, Center));
                break;
            case 57:
                NoSmoking(drawing, Clamp(adjust(1) ?? 2700, Center));
                break;
            case 74:
                Heart(drawing);
                break;
            case 76:
                QuadArrow(drawing, Clamp(adjust(1) ?? 6480, Center), Clamp(adjust(2) ?? 8640, Center), Clamp(adjust(3) ?? 4320, Center));
                break;
            case 83:
                QuadArrowCallout(drawing, Clamp(adjust(1) ?? 5400, Center), Clamp(adjust(2) ?? 8100, Center), Clamp(adjust(3) ?? 2700, Center), Clamp(adjust(4) ?? 9450, Center));
                break;
            case 89:
                LeftUpArrow(drawing, Clamp(adjust(1) ?? 9257, Full), Clamp(adjust(2) ?? 18514, Full), Clamp(adjust(3) ?? 6171, Full));
                break;
            case 90:
                BentUpArrow(drawing, Clamp(adjust(1) ?? 9257, Full), Clamp(adjust(2) ?? 18514, Full), Clamp(adjust(3) ?? 7200, Full));
                break;
            case 91:
                BentArrow(drawing, Clamp(adjust(1) ?? 15126, Full), Clamp(adjust(2) ?? 2912, 6079));
                break;
            case 93:
                StripedRightArrow(drawing, Clamp(adjust(1) ?? 16200, Full), Clamp(adjust(2) ?? 5400, Center));
                break;
            case 95:
                BlockArc(drawing, (adjust(1) ?? (180 << 16)) / 65536d, Clamp(adjust(2) ?? 5400, Center));
                break;
            case 99:
            case 100:
                CircularArrow(drawing, (adjust(1) ?? -(180 << 16)) / 65536d, (adjust(2) ?? 0) / 65536d, Clamp(adjust(3) ?? 5400, Center));
                break;
            case 101:
                UturnArrow(drawing);
                break;
            case 182:
                LeftRightUpArrow(drawing, Clamp(adjust(1) ?? 6480, Center), Clamp(adjust(2) ?? 8640, Center), Clamp(adjust(3) ?? 6171, Full));
                break;
            default:
                return null;
        }

        drawing.AddSites(shapeType);
        return drawing.ToGeometry();
    }

    // The connection sites that PowerPoint writes, as point and direction in quarter turns, with the default adjust values of the type. It moves
    // them with the adjust values; here they stay, so that a connector keeps its site and its number.
    private static (double X, double Y, int Quarters)[] GetSites(ushort shapeType)
    {
        return shapeType switch
        {
            8 => [(18900, 10800, 0), (10800, 21600, 0), (2700, 10800, 0), (10800, 0, 0)],
            19 => [(0, 0, 0), (21600, 21600, 0), (0, 21600, 0)],
            23 or 57 =>
            [
                (10800, 0, 0), (3163, 3163, 0), (0, 10800, 0), (3163, 18437, 0),
                (10800, 21600, 0), (18437, 18437, 0), (21600, 10800, 0), (18437, 3163, 0),
            ],
            74 => [(10860, 2187, 3), (2928, 10800, 2), (10860, 21600, 1), (18672, 10800, 0)],
            76 or 83 => [(21600, 10800, 0), (10800, 21600, 1), (0, 10800, 2), (10800, 0, 3)],
            89 =>
            [
                (15429, 0, 3), (9257, 6171, 2), (6171, 9257, 3), (0, 15429, 2),
                (6171, 21600, 1), (12343, 18514, 1), (18514, 12343, 0), (21600, 6171, 0),
            ],
            90 => [(15429, 0, 3), (9257, 7200, 2), (0, 18001, 2), (9257, 21600, 1), (18514, 15000, 0), (21600, 7200, 0)],
            91 => [(15126, 0, 3), (15126, 12158, 1), (3237, 21600, 1), (21600, 6079, 0)],
            93 => [(16200, 0, 3), (0, 10800, 2), (16200, 21600, 1), (21600, 10800, 0)],
            95 => [(10800, 0, 0), (2700, 10800, 0), (10800, 5400, 0), (18900, 10800, 0)],
            99 or 100 => [(10800, 0, 0), (2700, 10799, 0), (10800, 5400, 0), (24300, 10800, 0), (18900, 16200, 0), (13500, 10800, 0)],
            101 => [(9250, 0, 3), (3055, 21600, 1), (9725, 8310, 1), (15662, 14285, 1), (21600, 8310, 0)],
            182 => [(10800, 0, 3), (0, 15429, 2), (10800, 18514, 1), (21600, 15429, 0)],
            _ => [],
        };
    }

    private static double Clamp(int value, double maximum)
    {
        return Math.Clamp(value, 0, maximum);
    }

    // Wide at the top: the preset of the model stands on its wide side.
    private static void Trapezoid(Outline drawing, double inset)
    {
        drawing.Polygon((0, 0), (inset, Full), (Full - inset, Full), (Full, 0));
        double margin = 1800 + (inset / 2);
        drawing.SetText(margin, margin, Full - margin, Full - margin);
    }

    // A quarter of an ellipse from the top left to the bottom right; PowerPoint does not use the two angles of the file.
    private static void Arc(Outline drawing)
    {
        drawing.Move(0, 0);
        drawing.Arc(Full, Full, 270, 90);
        drawing.EndPath(PathFillMode.None, true);
        drawing.Move(0, 0);
        drawing.Arc(Full, Full, 270, 90);
        drawing.Line(0, Full);
        drawing.Close();
        drawing.EndPath(PathFillMode.Normal, false);
        drawing.SetText(0, 0, Full, Full);
    }

    private static void Donut(Outline drawing, double width)
    {
        drawing.Circle(Center, 360);
        drawing.Circle(Center - width, -360);
        drawing.SetText(3163, 3163, 18437, 18437);
    }

    private static void NoSmoking(Outline drawing, double width)
    {
        drawing.Circle(Center, 360);
        double radius = Center - width;
        if (radius > width / 2)
        {
            double half = DeterministicMath.Asin(width / 2 / radius) * 180 / Math.PI;
            Segment(drawing, radius, 45 - half, (2 * half) - 180);
            Segment(drawing, radius, -135 - half, (2 * half) - 180);
        }

        drawing.SetText(3163, 3163, 18437, 18437);
    }

    private static void Segment(Outline drawing, double radius, double start, double swing)
    {
        (double x, double y) = OnCircle(radius, start);
        drawing.Move(x, y);
        drawing.Arc(radius, radius, start, swing);
        drawing.Close();
    }

    private static void Heart(Outline drawing)
    {
        drawing.Move(10860, 2187);
        drawing.Curve(10451, 1746, 9529, 1018, 9015, 730);
        drawing.Curve(7865, 152, 6685, 0, 5415, 0);
        drawing.Curve(4175, 152, 2995, 575, 1967, 1305);
        drawing.Curve(1150, 2187, 575, 3222, 242, 4220);
        drawing.Curve(0, 5410, 242, 6560, 575, 7597);
        drawing.Line(10860, 21600);
        drawing.Line(20995, 7597);
        drawing.Curve(21480, 6560, 21600, 5410, 21480, 4220);
        drawing.Curve(21115, 3222, 20420, 2187, 19632, 1305);
        drawing.Curve(18575, 575, 17425, 152, 16275, 0);
        drawing.Curve(15005, 0, 13735, 152, 12705, 730);
        drawing.Curve(12176, 1018, 11254, 1746, 10860, 2187);
        drawing.Close();
        drawing.SetText(5037, 2277, 16557, 13677);
    }

    private static void QuadArrow(Outline drawing, double head, double shaft, double depth)
    {
        drawing.Fourfold([(Center, 0), (head, depth), (shaft, depth), (shaft, shaft), (depth, shaft), (depth, head)]);
        double x = head >= Center ? 0 : depth * (Center - shaft) / (Center - head);
        drawing.SetText(x, shaft, Full - x, Full - shaft);
    }

    private static void QuadArrowCallout(Outline drawing, double box, double head, double depth, double shaft)
    {
        drawing.Polygon(
            (box, box),
            (shaft, box),
            (shaft, depth),
            (head, depth),
            (Center, 0),
            (Full - head, depth),
            (Full - shaft, depth),
            (Full - shaft, box),
            (Full - box, box),
            (Full - box, shaft),
            (Full - depth, shaft),
            (Full - depth, head),
            (Full, Center),
            (Full - depth, Full - head),
            (Full - depth, Full - shaft),
            (Full - box, Full - shaft),
            (Full - box, Full - box),
            (Full - shaft, Full - box),
            (Full - shaft, Full - depth),
            (Full - head, Full - depth),
            (Center, Full),
            (head, Full - depth),
            (shaft, Full - depth),
            (shaft, Full - box),
            (box, Full - box),
            (box, Full - shaft),
            (depth, Full - shaft),
            (depth, Full - head),
            (0, Center),
            (depth, head),
            (depth, shaft),
            (box, shaft));
        drawing.SetText(box, box, Full - box, Full - box);
    }

    private static void LeftUpArrow(Outline drawing, double head, double shaft, double depth)
    {
        double tip = (head + Full) / 2;
        double inner = head + Full - shaft;
        drawing.Polygon(
            (tip, 0),
            (head, depth),
            (inner, depth),
            (inner, inner),
            (depth, inner),
            (depth, head),
            (0, tip),
            (depth, Full),
            (depth, shaft),
            (shaft, shaft),
            (shaft, depth),
            (Full, depth));
        double left = tip <= head ? 0 : depth * (tip - inner) / (tip - head);
        drawing.SetText(left, inner, shaft, shaft);
    }

    private static void BentUpArrow(Outline drawing, double head, double shaft, double depth)
    {
        double tip = (head + Full) / 2;
        double inner = head + Full - shaft;
        double top = shaft <= 0 ? Full : Math.Min(inner * Full / shaft, Full);
        drawing.Polygon((tip, 0), (head, depth), (inner, depth), (inner, top), (0, top), (0, Full), (shaft, Full), (shaft, depth), (Full, depth));
        drawing.SetText(0, top, shaft, Full);
    }

    private static void BentArrow(Outline drawing, double head, double inset)
    {
        const double Bend = 12427;
        const double Half = 6079;
        const double Base = 2 * Half;
        double back = Math.Max(head, Bend);
        double width = (Base - (2 * inset)) * 32768 / 32059;
        drawing.Move(Full, Half);
        drawing.Line(back, 0);
        drawing.Line(back, inset);
        drawing.Line(Bend, inset);
        drawing.Arc(Bend, Base - inset, 270, -90);
        drawing.Line(0, Full);
        drawing.Line(width, Full);
        drawing.Line(width, Base);
        if (width < Bend && inset > 0)
        {
            drawing.Arc(Bend - width, inset, 180, 90);
        }
        else
        {
            drawing.Line(Bend, Base - inset);
        }

        drawing.Line(back, Base - inset);
        drawing.Line(back, Base);
        drawing.Close();
        drawing.SetText(Bend, inset, head + ((Full - head) * inset / Half), Base - inset);
    }

    private static void StripedRightArrow(Outline drawing, double head, double inset)
    {
        drawing.Polygon((head, 0), (head, inset), (3375, inset), (3375, Full - inset), (head, Full - inset), (head, Full), (Full, Center));
        drawing.Polygon((1350, inset), (1350, Full - inset), (2700, Full - inset), (2700, inset));
        drawing.Polygon((0, inset), (0, Full - inset), (675, Full - inset), (675, inset));
        drawing.SetText(3375, inset, head + ((Full - head) * inset / Center), Full - inset);
    }

    private static void BlockArc(Outline drawing, double angle, double radius)
    {
        double swing = Turn(180 - (2 * angle));
        (double x, double y) = OnCircle(radius, angle);
        drawing.Move(x, y);
        drawing.Arc(radius, radius, angle, swing);
        (x, y) = OnCircle(Center, 180 - angle);
        drawing.Line(x, y);
        drawing.Arc(Center, Center, 180 - angle, -swing);
        drawing.Close();
        if (angle is 180 or -180)
        {
            drawing.SetText(0, 0, Full, 7713);
        }
    }

    private static void CircularArrow(Outline drawing, double tail, double head, double radius)
    {
        const double Barb = 2700;
        double swing = Turn(head - tail);
        (double x, double y) = OnCircle(radius, head);
        drawing.Move(x, y);
        drawing.Arc(radius, radius, head, -swing);
        (x, y) = OnCircle(Center, tail);
        drawing.Line(x, y);
        drawing.Arc(Center, Center, tail, swing);
        (x, y) = OnCircle(Center + Barb, head);
        drawing.Line(x, y);
        (x, y) = OnCircle((Center + radius) / 2, head);
        double reach = (Center + (2 * Barb) - radius) / 2;
        (double sin, double cos) = DeterministicMath.SinCos(head * Math.PI / 180);
        drawing.Line(x - (reach * sin), y + (reach * cos));
        (x, y) = OnCircle(radius - Barb, head);
        drawing.Line(x, y);
        drawing.Close();
        drawing.SetText(3163, 3163, 18437, 18437);
    }

    private static void UturnArrow(Outline drawing)
    {
        drawing.Move(15662, 14285);
        drawing.Line(21600, 8310);
        drawing.Line(18630, 8310);
        drawing.Curve(18630, 3721, 14430, 0, 9250, 0);
        drawing.Curve(4141, 0, 0, 3799, 0, 8485);
        drawing.Line(0, 21600);
        drawing.Line(6110, 21600);
        drawing.Line(6110, 8310);
        drawing.Curve(6110, 6947, 7362, 5842, 8907, 5842);
        drawing.Line(9725, 5842);
        drawing.Curve(11269, 5842, 12520, 6947, 12520, 8310);
        drawing.Line(9725, 8310);
        drawing.Close();
        drawing.SetText(0, 8310, 6110, 21600);
    }

    private static void LeftRightUpArrow(Outline drawing, double head, double shaft, double depth)
    {
        double rest = Full - head;
        double top = shaft * Full / rest;
        double barb = head * Full / rest;
        double side = depth * rest / Full;
        double bottom = Full * (Full - shaft) / rest;
        double tip = (barb + Full) / 2;
        drawing.Polygon(
            (Center, 0),
            (head, depth),
            (shaft, depth),
            (shaft, top),
            (side, top),
            (side, barb),
            (0, tip),
            (side, Full),
            (side, bottom),
            (Full - side, bottom),
            (Full - side, Full),
            (Full, tip),
            (Full - side, barb),
            (Full - side, top),
            (Full - shaft, top),
            (Full - shaft, depth),
            (Full - head, depth));
        double left = head >= Center ? 0 : side * (Center - shaft) / (Center - head);
        drawing.SetText(left, top, Full - left, bottom);
    }

    private static double Turn(double degrees)
    {
        return ((degrees % 360) + 360) % 360;
    }

    private static (double X, double Y) OnCircle(double radius, double degrees)
    {
        (double sin, double cos) = DeterministicMath.SinCos(degrees * Math.PI / 180);
        return (Center + (radius * cos), Center + (radius * sin));
    }

    private sealed class Outline
    {
        private readonly List<GeometryPath> _paths = [];
        private readonly List<GeometryGuide> _guides = [];
        private List<PathCommand> _commands = [];
        private readonly List<ConnectionSite> _sites = [];
        private GeometryTextRect? _text;

        internal void Move(double x, double y)
        {
            _commands.Add(new MoveToCommand(Point(x, y)));
        }

        internal void Line(double x, double y)
        {
            _commands.Add(new LineToCommand(Point(x, y)));
        }

        internal void Curve(double x1, double y1, double x2, double y2, double x, double y)
        {
            _commands.Add(new CubicBezierToCommand(Point(x1, y1), Point(x2, y2), Point(x, y)));
        }

        internal void Arc(double radiusX, double radiusY, double start, double swing)
        {
            if (radiusX > 0 && radiusY > 0 && swing != 0)
            {
                _commands.Add(new ArcToCommand(Value(radiusX), Value(radiusY), Angle(start), Angle(swing)));
            }
        }

        internal void Circle(double radius, double swing)
        {
            if (radius > 0)
            {
                Move(Center - radius, Center);
                Arc(radius, radius, 180, swing);
                Close();
            }
        }

        internal void Polygon(params ReadOnlySpan<(double X, double Y)> points)
        {
            for (int i = 0; i < points.Length; i++)
            {
                if (i == 0)
                {
                    Move(points[i].X, points[i].Y);
                }
                else
                {
                    Line(points[i].X, points[i].Y);
                }
            }

            Close();
        }

        // The points of the upper left quarter, counterclockwise from the top; the other quarters are its mirror images.
        internal void Fourfold(ReadOnlySpan<(double X, double Y)> quarter)
        {
            Span<(double X, double Y)> points = stackalloc (double X, double Y)[quarter.Length * 4];
            int count = 0;
            foreach ((double x, double y) in quarter)
            {
                points[count++] = (x, y);
            }

            points[count++] = (0, Center);
            for (int i = quarter.Length - 1; i > 0; i--)
            {
                points[count++] = (quarter[i].X, Full - quarter[i].Y);
            }

            points[count++] = (Center, Full);
            for (int i = 1; i < quarter.Length; i++)
            {
                points[count++] = (Full - quarter[i].X, Full - quarter[i].Y);
            }

            points[count++] = (Full, Center);
            for (int i = quarter.Length - 1; i > 0; i--)
            {
                points[count++] = (Full - quarter[i].X, quarter[i].Y);
            }

            Polygon(points);
        }

        internal void Close()
        {
            _commands.Add(new CloseCommand());
        }

        internal void EndPath(PathFillMode fill, bool stroke)
        {
            const long Size = (long)Full * Fine;
            _paths.Add(new GeometryPath(Size, Size, fill, stroke, true, _commands));
            _commands = [];
        }

        // A rectangle without area is left out: the text then has the box of the shape.
        internal void SetText(double left, double top, double right, double bottom)
        {
            if (left < right && top < bottom)
            {
                _text = new GeometryTextRect(Side("il", left, "w", "l", "r"), Side("it", top, "h", "t", "b"), Side("ir", right, "w", "l", "r"), Side("ib", bottom, "h", "t", "b"));
            }
        }

        internal void AddSites(ushort shapeType)
        {
            foreach ((double x, double y, int quarters) in GetSites(shapeType))
            {
                string number = _sites.Count.ToString(CultureInfo.InvariantCulture);
                var point = new GeometryPoint(Side("cx" + number, x, "w", "l", "r"), Side("cy" + number, y, "h", "t", "b"));
                _sites.Add(new ConnectionSite(Angle(quarters * 90), point));
            }
        }

        internal CustomGeometry ToGeometry()
        {
            if (_commands.Count > 0)
            {
                EndPath(PathFillMode.Normal, true);
            }

            return new CustomGeometry([], _guides, [], _sites, _text, _paths);
        }

        private GeometryValue Side(string name, double value, string extent, string near, string far)
        {
            if (value is 0 or Full)
            {
                return GeometryValue.Guide(value == 0 ? near : far);
            }

            _guides.Add(new GeometryGuide(name, new GuideFormula(GuideOperator.MultiplyDivide, GeometryValue.Guide(extent), Value(value), GeometryValue.Of((long)Full * Fine))));
            return GeometryValue.Guide(name);
        }

        private static GeometryPoint Point(double x, double y)
        {
            return new GeometryPoint(Value(x), Value(y));
        }

        private static GeometryValue Value(double value)
        {
            return GeometryValue.Of((long)Math.Round(value * Fine, MidpointRounding.AwayFromZero));
        }

        private static GeometryValue Angle(double degrees)
        {
            return GeometryValue.Of((long)Math.Round(degrees * 60000, MidpointRounding.AwayFromZero));
        }
    }
}
