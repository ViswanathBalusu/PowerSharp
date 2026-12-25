// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes.Geometry;
using PowerSharp.SmartArt;

namespace PowerSharp.Rendering.SmartArt.Algorithms;

/// <summary>The side of a shape at which a connector ends. A bend leaves a side at a right angle.</summary>
internal enum ConnectorSide
{
    /// <summary>A corner, the center or a point that is no middle of a side.</summary>
    None,
    Left,
    Right,
    Top,
    Bottom,
}

/// <summary>An end of a connector in millimeters.</summary>
internal readonly record struct ConnectorPoint(double X, double Y, ConnectorSide Side = ConnectorSide.None);

/// <summary>What a connector looks like, lengths in millimeters.</summary>
/// <param name="Routing">The route.</param>
/// <param name="Dimension">Whether it is a line, an arrow with an area or the shape of the definition.</param>
/// <param name="Shape">The shape type of the definition when it is a preset, or <see langword="null"/>.</param>
/// <param name="HasBeginArrow">Whether it has an arrowhead at its begin.</param>
/// <param name="HasEndArrow">Whether it has an arrowhead at its end.</param>
/// <param name="Height">The height, which an arrow with an area fills.</param>
/// <param name="Stem">The thickness of the stem.</param>
/// <param name="HeadWidth">The extent of the head along the connector (<c>wArH</c>).</param>
/// <param name="HeadHeight">The extent of the head across the connector (<c>hArH</c>).</param>
/// <param name="BendPoint">Which end the elbow of a bend is counted from.</param>
/// <param name="BendDistance">How far the elbow is from that end.</param>
internal sealed record ConnectorLook(
    DiagramConnectorRouting Routing,
    DiagramConnectorDimension Dimension,
    PresetShape? Shape,
    bool HasBeginArrow,
    bool HasEndArrow,
    double Height,
    double Stem,
    double HeadWidth,
    double HeadHeight,
    DiagramBendPoint BendPoint,
    double BendDistance);

/// <summary>The box, the rotation and the geometry of a connector.</summary>
/// <param name="CenterX">The center of the box.</param>
/// <param name="CenterY">The center of the box.</param>
/// <param name="Width">The width before the rotation.</param>
/// <param name="Height">The height before the rotation.</param>
/// <param name="Rotation">The rotation in degrees.</param>
/// <param name="Geometry">The geometry.</param>
internal readonly record struct ConnectorRoute(double CenterX, double CenterY, double Width, double Height, double Rotation, ShapeGeometry Geometry);

/// <summary>Turns two ends into a shape as PowerPoint 16.0 build 20625 draws it (FR-SMA-177, docs/smartart/engine-notes.md).</summary>
internal static class ConnectorRouting
{
    // PowerPoint draws an arrow without a height, a stem or a head this thick, in millimeters.
    private const double LeastThickness = 0.1;

    // The box of a bend is at least this wide and high; its path starts half as far inside.
    private const double LeastBendBox = 2.54;

    // The end of a bend that is less off the axis is straight.
    private const double Straight = 1e-6;

    /// <summary>Routes a connector.</summary>
    /// <param name="look">What it looks like.</param>
    /// <param name="from">Its begin before the padding.</param>
    /// <param name="to">Its end before the padding.</param>
    /// <param name="beginPadding">The distance that it keeps from the begin.</param>
    /// <param name="endPadding">The distance that it keeps from the end.</param>
    internal static ConnectorRoute Route(ConnectorLook look, ConnectorPoint from, ConnectorPoint to, double beginPadding, double endPadding)
    {
        return look.Shape is not null ? Line(look, from, to, beginPadding, endPadding) : look.Routing switch
        {
            DiagramConnectorRouting.Bend => Bend(look, from, to, beginPadding, endPadding),
            DiagramConnectorRouting.Curve or DiagramConnectorRouting.LongCurve => Curve(look, from, to, beginPadding, endPadding),
            _ => Line(look, from, to, beginPadding, endPadding),
        };
    }

    internal static double Distance(ConnectorPoint from, ConnectorPoint to)
    {
        return Math.Sqrt(((to.X - from.X) * (to.X - from.X)) + ((to.Y - from.Y) * (to.Y - from.Y)));
    }

    private static ConnectorRoute Line(ConnectorLook look, ConnectorPoint from, ConnectorPoint to, double beginPadding, double endPadding)
    {
        double distance = Distance(from, to);
        double length = Math.Max(0, distance - beginPadding - endPadding);
        double part = distance > 0 ? (beginPadding + (length / 2)) / distance : 0;
        double x = from.X + ((to.X - from.X) * part);
        double y = from.Y + ((to.Y - from.Y) * part);
        double degrees = DeterministicMath.Atan2(to.Y - from.Y, to.X - from.X) * 180 / Math.PI;
        degrees = degrees < 0 ? degrees + 360 : degrees;
        if (look.Shape is { } shape)
        {
            return new ConnectorRoute(x, y, length, look.Height, degrees, PresetGeometry.Create(shape));
        }

        if (look.Dimension == DiagramConnectorDimension.OneDimensional)
        {
            return new ConnectorRoute(x, y, length, look.Height, degrees, Path(length, look.Height, (0, look.Height / 2), [(length, look.Height / 2)]));
        }

        double stem = Math.Max(LeastThickness, look.Stem);
        if (look.Dimension == DiagramConnectorDimension.Custom)
        {
            return new ConnectorRoute(x, y, length, look.Height, degrees, PresetGeometry.Create(PresetShape.Rectangle));
        }

        if (!look.HasBeginArrow && !look.HasEndArrow)
        {
            return new ConnectorRoute(x, y, length, stem, degrees, PresetGeometry.Create(PresetShape.Rectangle));
        }

        double height = Math.Max(stem, Math.Max(LeastThickness, look.HeadHeight));
        var arrow = PresetGeometry.Create(look.HasBeginArrow ? look.HasEndArrow ? PresetShape.LeftRightArrow : PresetShape.LeftArrow : PresetShape.RightArrow);
        return new ConnectorRoute(x, y, length, height, degrees, OutputGeometry.Adjust(arrow, [stem / height, Math.Max(LeastThickness, look.HeadWidth) / height]));
    }

    // A half circle over the ends: clockwise for curve and counterclockwise for longCurve. The paddings are lengths on the circle.
    private static ConnectorRoute Curve(ConnectorLook look, ConnectorPoint from, ConnectorPoint to, double beginPadding, double endPadding)
    {
        double radius = Distance(from, to) / 2;
        double x = (from.X + to.X) / 2;
        double y = (from.Y + to.Y) / 2;
        if (look.Dimension == DiagramConnectorDimension.Custom || radius <= 0)
        {
            return new ConnectorRoute(x, y, radius * 2, radius * 2, 0, PresetGeometry.Create(PresetShape.Rectangle));
        }

        bool isClockwise = look.Routing == DiagramConnectorRouting.Curve;
        double turn = isClockwise ? 1 : -1;
        double begin = DeterministicMath.Atan2(from.Y - y, from.X - x) * 180 / Math.PI;
        double cut = double.RadiansToDegrees(beginPadding / radius);
        double sweep = Math.Max(0, 180 - cut - double.RadiansToDegrees(endPadding / radius)) * turn;
        double start = Turn(begin + (cut * turn));
        double end = Turn(start + sweep);
        if (look.Dimension == DiagramConnectorDimension.OneDimensional)
        {
            (double sine, double cosine) = DeterministicMath.SinCosDegrees(start);
            var size = GeometryValue.Of(Emu(radius));
            return new ConnectorRoute(x, y, radius * 2, radius * 2, 0, Path(
                radius * 2,
                radius * 2,
                (radius + (cosine * radius), radius + (sine * radius)),
                [],
                new ArcToCommand(size, size, GeometryValue.Of(Angle(start)), GeometryValue.Of(Angle(sweep)))));
        }

        double stem = Math.Max(LeastThickness, look.Stem);
        if (!look.HasBeginArrow && !look.HasEndArrow)
        {
            double band = (radius * 2) + (stem / 2);
            return new ConnectorRoute(x, y, band, band, 0, Adjust(PresetShape.BlockArc, Angle(isClockwise ? start : end), Angle(isClockwise ? end : start), Part(stem / band)));
        }

        double head = double.RadiansToDegrees(2 * DeterministicMath.Asin(Math.Min(1, Math.Max(LeastThickness, look.HeadWidth) / 2 / radius)));
        double headHeight = Math.Max(LeastThickness, look.HeadHeight);
        double box = (radius * 2) + headHeight + (stem / 2);
        long thickness = Part(stem / box);
        long reach = Part(Math.Max(0, headHeight - (stem / 2)) / box);
        PresetGeometry geometry = (look.HasBeginArrow, look.HasEndArrow) switch
        {
            (true, true) when isClockwise => Adjust(PresetShape.LeftRightCircularArrow, thickness, Angle(head), Angle(Turn(end - head)), Angle(Turn(start + head)), reach),
            (true, true) => Adjust(PresetShape.LeftRightCircularArrow, thickness, Angle(head), Angle(Turn(start + head)), Angle(Turn(end - head)), reach),
            (true, false) when isClockwise => Adjust(PresetShape.LeftCircularArrow, thickness, Angle(head), Angle(Turn(start + head)), Angle(end), reach),
            (true, false) => Adjust(PresetShape.CircularArrow, thickness, Angle(head), Angle(Turn(start - head)), Angle(end), reach),
            _ when isClockwise => Adjust(PresetShape.CircularArrow, thickness, Angle(head), Angle(Turn(end - head)), Angle(start), reach),
            _ => Adjust(PresetShape.LeftCircularArrow, thickness, Angle(head), Angle(Turn(end + head)), Angle(start), reach),
        };
        return new ConnectorRoute(x, y, box, box, 0, geometry);
    }

    private static ConnectorRoute Bend(ConnectorLook look, ConnectorPoint from, ConnectorPoint to, double beginPadding, double endPadding)
    {
        List<(double X, double Y)> points = [(from.X, from.Y)];
        foreach ((double X, double Y) point in (ReadOnlySpan<(double X, double Y)>)[.. Corners(look, from, to), (to.X, to.Y)])
        {
            if (Math.Abs(point.X - points[^1].X) > Straight || Math.Abs(point.Y - points[^1].Y) > Straight)
            {
                points.Add(point);
            }
        }

        Shorten(points, beginPadding);
        points.Reverse();
        Shorten(points, endPadding);
        points.Reverse();
        (double left, double top, double right, double bottom) = (points[0].X, points[0].Y, points[0].X, points[0].Y);
        foreach ((double x, double y) in points)
        {
            (left, top, right, bottom) = (Math.Min(left, x), Math.Min(top, y), Math.Max(right, x), Math.Max(bottom, y));
        }

        double width = right - left;
        double height = bottom - top;
        if (look.Dimension == DiagramConnectorDimension.Custom)
        {
            return new ConnectorRoute(left + (width / 2), top + (height / 2), width, height, 0, PresetGeometry.Create(PresetShape.Rectangle));
        }

        if (width < LeastBendBox)
        {
            (left, width) = (left - (LeastBendBox / 2), LeastBendBox);
        }

        if (height < LeastBendBox)
        {
            (top, height) = (top - (LeastBendBox / 2), LeastBendBox);
        }

        var lines = new (double X, double Y)[points.Count - 1];
        for (int i = 0; i < lines.Length; i++)
        {
            lines[i] = (points[i + 1].X - left, points[i + 1].Y - top);
        }

        return new ConnectorRoute(left + (width / 2), top + (height / 2), width, height, 0, Path(width, height, (points[0].X - left, points[0].Y - top), lines));
    }

    // The corners between the ends; none when the sides do not face each other, which gives a slanted line.
    private static (double X, double Y)[] Corners(ConnectorLook look, ConnectorPoint from, ConnectorPoint to)
    {
        double x = to.X - from.X;
        double y = to.Y - from.Y;
        bool leaves = Goes(from.Side, x, y);
        bool arrives = Goes(to.Side, -x, -y);
        if (!leaves || !arrives || Math.Abs(x) < Straight || Math.Abs(y) < Straight)
        {
            return [];
        }

        bool startsAcross = from.Side is ConnectorSide.Left or ConnectorSide.Right;
        bool endsAcross = to.Side is ConnectorSide.Left or ConnectorSide.Right;
        if (startsAcross != endsAcross)
        {
            return [startsAcross ? (to.X, from.Y) : (from.X, to.Y)];
        }

        double length = Math.Abs(startsAcross ? x : y);
        double at = look.BendPoint switch
        {
            DiagramBendPoint.Begin => look.BendDistance,
            DiagramBendPoint.End => length - look.BendDistance,
            _ => length / 2,
        };
        at = Math.Clamp(at, 0, length);
        double elbow = startsAcross ? from.X + (Math.Sign(x) * at) : from.Y + (Math.Sign(y) * at);
        return startsAcross ? [(elbow, from.Y), (elbow, to.Y)] : [(from.X, elbow), (to.X, elbow)];
    }

    private static bool Goes(ConnectorSide side, double x, double y)
    {
        return side switch
        {
            ConnectorSide.Left => x < 0,
            ConnectorSide.Right => x > 0,
            ConnectorSide.Top => y < 0,
            ConnectorSide.Bottom => y > 0,
            _ => false,
        };
    }

    // Takes a length away from the begin of a path.
    private static void Shorten(List<(double X, double Y)> points, double length)
    {
        while (length > 0 && points.Count > 1)
        {
            (double x, double y) = (points[1].X - points[0].X, points[1].Y - points[0].Y);
            double part = Math.Sqrt((x * x) + (y * y));
            if (part > length)
            {
                points[0] = (points[0].X + (x / part * length), points[0].Y + (y / part * length));
                return;
            }

            if (points.Count == 2)
            {
                points[0] = points[1];
                return;
            }

            length -= part;
            points.RemoveAt(0);
        }
    }

    private static CustomGeometry Path(double width, double height, (double X, double Y) start, (double X, double Y)[] lines, PathCommand? last = null)
    {
        List<PathCommand> commands = [new MoveToCommand(Point(start))];
        foreach ((double X, double Y) line in lines)
        {
            commands.Add(new LineToCommand(Point(line)));
        }

        if (last is not null)
        {
            commands.Add(last);
        }

        return new CustomGeometry([], [], [], [], null, [new GeometryPath(Emu(width), Emu(height), PathFillMode.None, stroke: true, extrusionOk: true, commands)]);

        static GeometryPoint Point((double X, double Y) point)
        {
            return new GeometryPoint(GeometryValue.Of(Emu(point.X)), GeometryValue.Of(Emu(point.Y)));
        }
    }

    private static PresetGeometry Adjust(PresetShape shape, params ReadOnlySpan<long> values)
    {
        var geometry = PresetGeometry.Create(shape);
        for (int i = 0; i < values.Length; i++)
        {
            geometry = geometry.WithAdjustment(string.Create(CultureInfo.InvariantCulture, $"adj{i + 1}"), values[i]);
        }

        return geometry;
    }

    private static double Turn(double degrees)
    {
        double turned = degrees % 360;
        return turned < 0 ? turned + 360 : turned;
    }

    private static long Emu(double millimeters)
    {
        return LayoutUnits.ToLength(millimeters).Emu;
    }

    private static long Angle(double degrees)
    {
        return (long)Math.Round(degrees * 60_000, MidpointRounding.AwayFromZero);
    }

    private static long Part(double fraction)
    {
        return (long)Math.Round(Math.Clamp(fraction, 0, 1000) * 100_000, MidpointRounding.AwayFromZero);
    }
}
