// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Formats.Odf.Shapes;
using PowerSharp.Formats.Odf.Tables;
using PowerSharp.Formats.Odf.Values;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Formats.Odf.Geometry;

/// <summary>The rectangle of an <c>svg:viewBox</c>.</summary>
/// <param name="X">The left edge.</param>
/// <param name="Y">The top edge.</param>
/// <param name="Width">The width; zero for a vertical line.</param>
/// <param name="Height">The height; zero for a horizontal line.</param>
internal readonly record struct OdfViewBox(double X, double Y, double Width, double Height);

/// <summary>
/// Makes custom geometry from the points and paths of ODF drawing elements (FR-ODP-117, FR-ODP-119). The path data is read by the SVG path reader of the
/// shape model; this class places it in the view box and turns elliptical arcs into arcs of the model.
/// </summary>
/// <remarks>
/// An arc whose axes are those of the shape is an arc of the model, computed by the endpoint-to-center conversion of SVG 1.1 appendix F.6.5 after scaling. A
/// turned ellipse has no counterpart in the model and becomes cubic curves.
/// </remarks>
internal static class OdfPathGeometry
{
    private const double UnitsPerRadian = Angle.FullCircleUnits / Math.Tau;

    /// <summary>Reads the value of an <c>svg:viewBox</c>: four numbers.</summary>
    /// <param name="text">The value, or <see langword="null"/>.</param>
    /// <param name="box">The rectangle.</param>
    /// <returns><see langword="false"/> when the value is missing, is not four finite numbers or has a negative size.</returns>
    public static bool TryReadViewBox(string? text, out OdfViewBox box)
    {
        box = default;
        Span<double> values = stackalloc double[4];
        ReadOnlySpan<char> rest = text;
        for (int i = 0; i < values.Length; i++)
        {
            if (!TryReadNumber(ref rest, out values[i]))
            {
                return false;
            }
        }

        if (!rest.Trim(" \t\r\n,").IsEmpty || values[2] < 0 || values[3] < 0)
        {
            return false;
        }

        box = new OdfViewBox(values[0], values[1], values[2], values[3]);
        return true;
    }

    /// <summary>Reads the value of a <c>draw:points</c>: pairs of numbers.</summary>
    /// <param name="text">The value, or <see langword="null"/>.</param>
    /// <param name="document">The context of the document, for the limit of commands in a shape.</param>
    /// <param name="location">Where the element is, or <see langword="null"/>.</param>
    /// <param name="points">The points; at least two.</param>
    /// <returns><see langword="false"/> when the value is not such a list.</returns>
    /// <exception cref="ResourceLimitExceededException">There are more points than <see cref="OdpLimits.MaxSvgPathCommandsPerShape"/> (PS0511).</exception>
    public static bool TryReadPoints(string? text, OdfReadContext document, DiagnosticLocation? location, out List<(double X, double Y)> points)
    {
        ArgumentNullException.ThrowIfNull(document);
        points = [];
        ReadOnlySpan<char> rest = text;
        while (TryReadNumber(ref rest, out double x))
        {
            if (!TryReadNumber(ref rest, out double y))
            {
                return false;
            }

            document.Limits.RequireSvgPathCommands(document.Scope.Diagnostics, points.Count + 1L, location);
            points.Add((x, y));
        }

        return points.Count >= 2 && rest.Trim(" \t\r\n,").IsEmpty;
    }

    /// <summary>Makes the geometry of a polyline or a polygon.</summary>
    /// <param name="points">The points.</param>
    /// <param name="closed">Whether the last point is joined to the first; an open line has no fill.</param>
    /// <param name="viewBox">The view box, or <see langword="null"/> for the extent of the points.</param>
    /// <param name="width">The width of the shape.</param>
    /// <param name="height">The height of the shape.</param>
    /// <returns>The geometry, or <see langword="null"/> when a point is outside what the model holds.</returns>
    public static CustomGeometry? FromPoints(IReadOnlyList<(double X, double Y)> points, bool closed, OdfViewBox? viewBox, Length width, Length height)
    {
        ArgumentNullException.ThrowIfNull(points);
        var space = new Space(viewBox ?? BoundsOf(points), width, height);
        var commands = new List<PathCommand>(points.Count + 1);
        foreach ((double x, double y) in points)
        {
            if (!space.TryMap(x, y, out GeometryPoint point))
            {
                return null;
            }

            commands.Add(commands.Count == 0 ? new MoveToCommand(point) : new LineToCommand(point));
        }

        if (closed)
        {
            commands.Add(new CloseCommand());
        }

        return Create(commands, closed, width, height);
    }

    /// <summary>Makes the geometry of a <c>draw:path</c>.</summary>
    /// <param name="data">The path data (<c>svg:d</c>), or <see langword="null"/>.</param>
    /// <param name="viewBox">The view box, or <see langword="null"/> for the extent of the path.</param>
    /// <param name="width">The width of the shape.</param>
    /// <param name="height">The height of the shape.</param>
    /// <param name="document">The context of the document, for the limit of commands in a shape.</param>
    /// <param name="location">Where the element is, or <see langword="null"/>.</param>
    /// <returns>The geometry, or <see langword="null"/> when the data is not a path or a coordinate is outside what the model holds.</returns>
    /// <exception cref="ResourceLimitExceededException">The path has more commands than <see cref="OdpLimits.MaxSvgPathCommandsPerShape"/> (PS0511).</exception>
    public static CustomGeometry? FromPath(string? data, OdfViewBox? viewBox, Length width, Length height, OdfReadContext document, DiagnosticLocation? location)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (string.IsNullOrWhiteSpace(data) || !SvgPathParser.TryParse(data, out SvgPath? path, out _) || path.Commands.Count == 0)
        {
            return null;
        }

        document.Limits.RequireSvgPathCommands(document.Scope.Diagnostics, path.SourceCommandCount, location);
        var space = new Space(viewBox ?? BoundsOf(path), width, height);
        var commands = new List<PathCommand>(path.Commands.Count);
        bool closed = false;
        foreach (SvgPathCommand command in path.Commands)
        {
            if (!space.TryMap(command.X, command.Y, out GeometryPoint end))
            {
                return null;
            }

            switch (command.Kind)
            {
                case SvgPathCommandKind.MoveTo:
                    commands.Add(new MoveToCommand(end));
                    break;
                case SvgPathCommandKind.LineTo:
                    commands.Add(new LineToCommand(end));
                    break;
                case SvgPathCommandKind.QuadTo:
                    if (!space.TryMap(command.X1, command.Y1, out GeometryPoint control))
                    {
                        return null;
                    }

                    commands.Add(new QuadraticBezierToCommand(control, end));
                    break;
                case SvgPathCommandKind.CubicTo:
                    if (!space.TryMap(command.X1, command.Y1, out GeometryPoint first) || !space.TryMap(command.X2, command.Y2, out GeometryPoint second))
                    {
                        return null;
                    }

                    commands.Add(new CubicBezierToCommand(first, second, end));
                    break;
                case SvgPathCommandKind.ArcTo:
                    if (!TryAddArc(command, space, end, commands))
                    {
                        return null;
                    }

                    break;
                default:
                    commands.Add(new CloseCommand());
                    closed = true;
                    break;
            }
        }

        return Create(commands, closed, width, height);
    }

    // The rotation of an ellipse is without effect for a circle that stays one, and a half turn changes nothing.
    private static bool TryAddArc(SvgPathCommand arc, Space space, GeometryPoint end, List<PathCommand> commands)
    {
        double radiusX = Math.Abs(arc.RadiusX) * space.ScaleX;
        double radiusY = Math.Abs(arc.RadiusY) * space.ScaleY;
        bool aligned = arc.RotationDegrees % 180 == 0 || (Math.Abs(arc.RadiusX) == Math.Abs(arc.RadiusY) && space.ScaleX == space.ScaleY);
        if (aligned)
        {
            double halfX = (arc.StartX - arc.X) * space.ScaleX / 2;
            double halfY = (arc.StartY - arc.Y) * space.ScaleY / 2;
            if (halfX == 0 && halfY == 0)
            {
                return true;
            }

            if (radiusX == 0 || radiusY == 0)
            {
                commands.Add(new LineToCommand(end));
                return true;
            }

            // F.6.6: radii that cannot span the chord grow until they do.
            double ratio = ((halfX / radiusX) * (halfX / radiusX)) + ((halfY / radiusY) * (halfY / radiusY));
            if (ratio > 1)
            {
                double factor = Math.Sqrt(ratio);
                radiusX *= factor;
                radiusY *= factor;
                ratio = 1;
            }

            // F.6.5 on the unit circle: the center relative to the middle of the chord, and the angles of both ends.
            double unitX = halfX / radiusX;
            double unitY = halfY / radiusY;
            double distance = Math.Sqrt(Math.Max(0, (1 - ratio) / ratio)) * (arc.LargeArc == arc.Sweep ? -1 : 1);
            double centerX = distance * unitY;
            double centerY = -distance * unitX;
            double from = DeterministicMath.Atan2(unitY - centerY, unitX - centerX);
            double to = DeterministicMath.Atan2(-unitY - centerY, -unitX - centerX);
            double swing = to - from;
            if (arc.Sweep && swing < 0)
            {
                swing += Math.Tau;
            }
            else if (!arc.Sweep && swing > 0)
            {
                swing -= Math.Tau;
            }

            double start = ToModelAngle(from, radiusX, radiusY);
            double modelSwing = ToModelAngle(from + swing, radiusX, radiusY) - start;
            if (!Space.IsInRange(radiusX) || !Space.IsInRange(radiusY) || !double.IsFinite(modelSwing))
            {
                return false;
            }

            long width = Round(radiusX);
            long height = Round(radiusY);
            if (width > 0 && height > 0)
            {
                commands.Add(new ArcToCommand(
                    GeometryValue.Of(width),
                    GeometryValue.Of(height),
                    GeometryValue.Of(NormalizeUnits(Round(start * UnitsPerRadian))),
                    GeometryValue.Of(Round(modelSwing * UnitsPerRadian))));
                return true;
            }

            commands.Add(new LineToCommand(end));
            return true;
        }

        Span<SvgCubic> pieces = stackalloc SvgCubic[SvgArcToCubics.MaxPieces];
        SvgArcOutcome outcome = SvgArcToCubics.Convert(
            arc.StartX, arc.StartY, arc.RadiusX, arc.RadiusY, arc.RotationDegrees, arc.LargeArc, arc.Sweep, arc.X, arc.Y, pieces, out int count);
        if (outcome == SvgArcOutcome.Line)
        {
            commands.Add(new LineToCommand(end));
        }
        else if (outcome == SvgArcOutcome.Curves)
        {
            foreach (SvgCubic piece in pieces[..count])
            {
                if (!space.TryMap(piece.X1, piece.Y1, out GeometryPoint first) || !space.TryMap(piece.X2, piece.Y2, out GeometryPoint second)
                    || !space.TryMap(piece.X, piece.Y, out GeometryPoint point))
                {
                    return false;
                }

                commands.Add(new CubicBezierToCommand(first, second, point));
            }
        }

        return true;
    }

    /// <summary>
    /// Gives the angle at which the model sees a point of an ellipse: ODF and SVG count along the circle that was stretched, the model measures the direction
    /// from the center. Full turns are kept, so differences of results are swings.
    /// </summary>
    /// <param name="parameter">The angle on the circle, in radians.</param>
    /// <param name="radiusX">The horizontal radius.</param>
    /// <param name="radiusY">The vertical radius.</param>
    /// <returns>The direction in radians.</returns>
    internal static double ToModelAngle(double parameter, double radiusX, double radiusY)
    {
        (double sin, double cos) = DeterministicMath.SinCos(parameter);
        double direction = DeterministicMath.Atan2(radiusY * sin, radiusX * cos);
        return direction + (Math.Tau * Math.Round((parameter - direction) / Math.Tau));
    }

    /// <summary>Brings an angle in 60,000ths of a degree into one turn.</summary>
    /// <param name="units">The angle.</param>
    /// <returns>The angle from 0 to less than 21,600,000.</returns>
    internal static long NormalizeUnits(long units)
    {
        long rest = units % Angle.FullCircleUnits;
        return rest < 0 ? rest + Angle.FullCircleUnits : rest;
    }

    private static CustomGeometry Create(List<PathCommand> commands, bool filled, Length width, Length height)
    {
        return new CustomGeometry(
            [],
            [],
            [],
            GluePointMap.DefaultSites,
            null,
            [new GeometryPath(width.Emu, height.Emu, filled ? PathFillMode.Normal : PathFillMode.None, true, true, commands)]);
    }

    private static OdfViewBox BoundsOf(IReadOnlyList<(double X, double Y)> points)
    {
        double left = double.PositiveInfinity;
        double top = double.PositiveInfinity;
        double right = double.NegativeInfinity;
        double bottom = double.NegativeInfinity;
        foreach ((double x, double y) in points)
        {
            left = Math.Min(left, x);
            top = Math.Min(top, y);
            right = Math.Max(right, x);
            bottom = Math.Max(bottom, y);
        }

        return new OdfViewBox(left, top, right - left, bottom - top);
    }

    private static OdfViewBox BoundsOf(SvgPath path)
    {
        var points = new List<(double X, double Y)>(path.Commands.Count);
        foreach (SvgPathCommand command in path.Commands)
        {
            points.Add((command.X, command.Y));
        }

        return BoundsOf(points);
    }

    private static bool TryReadNumber(ref ReadOnlySpan<char> text, out double value)
    {
        text = text.TrimStart(" \t\r\n,");
        int end = text.IndexOfAny(" \t\r\n,");
        ReadOnlySpan<char> token = end < 0 ? text : text[..end];
        if (!OdfNumber.TryParseDouble(token, out value) || !double.IsFinite(value))
        {
            value = 0;
            return false;
        }

        text = text[token.Length..];
        return true;
    }

    private static long Round(double value)
    {
        return (long)Math.Round(value, MidpointRounding.AwayFromZero);
    }

    // The map from the view box to the box of the shape. An axis without extent has everything at 0.
    private readonly struct Space
    {
        private readonly OdfViewBox _box;

        public Space(OdfViewBox box, Length width, Length height)
        {
            _box = box;
            ScaleX = box.Width > 0 ? width.Emu / box.Width : 0;
            ScaleY = box.Height > 0 ? height.Emu / box.Height : 0;
        }

        public double ScaleX { get; }

        public double ScaleY { get; }

        public static bool IsInRange(double value)
        {
            return Math.Abs(value) <= GeometryValue.MaxLiteralMagnitude;
        }

        public bool TryMap(double x, double y, out GeometryPoint point)
        {
            double left = (x - _box.X) * ScaleX;
            double top = (y - _box.Y) * ScaleY;
            if (!IsInRange(left) || !IsInRange(top))
            {
                point = default;
                return false;
            }

            point = new GeometryPoint(GeometryValue.Of(Round(left)), GeometryValue.Of(Round(top)));
            return true;
        }
    }
}
