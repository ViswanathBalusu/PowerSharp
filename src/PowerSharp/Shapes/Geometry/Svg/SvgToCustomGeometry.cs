// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Shapes.Geometry;

/// <summary>
/// Turns parsed SVG path data into custom geometry (T09.22.02, FR-SHP-165): arcs become cubic Béziers by SVG 1.1 Appendix F.6
/// (<see cref="SvgArcToCubics"/>), and the coordinates are scaled from the <c>viewBox</c> to a path whose <c>w</c> and <c>h</c> are the size of the shape.
/// </summary>
/// <remarks>
/// <para>
/// <b>Result.</b> One path with fill mode <see cref="PathFillMode.Normal"/>, stroked, with every subpath of the data in order: <c>M</c> becomes
/// <c>moveTo</c>, <c>L</c>, <c>H</c> and <c>V</c> <c>lnTo</c>, <c>Q</c> and <c>T</c> <c>quadBezTo</c>, <c>C</c> and <c>S</c> <c>cubicBezTo</c>,
/// <c>A</c> one to eight <c>cubicBezTo</c> (or a <c>lnTo</c> for a radius of zero, and nothing for equal end points), and <c>Z</c> <c>close</c>. Empty data
/// gives geometry without a path. The path has <c>w</c> and <c>h</c> equal to the shape size in EMU, which makes it follow a resize of the shape
/// as the geometry of PowerPoint does; the coordinates are integers in that space (rounded half away from zero).
/// </para>
/// <para>
/// <b>Scaling.</b> See <see cref="SvgImportOptions"/>. A coordinate that scales to more than 2^40 EMU, which the file format cannot hold, or that is
/// not finite, fails with <c>PSA0916</c> at the offset of its command, as does a coordinate that a conversion pushed out of the range of
/// <see cref="double"/>. The commands of the result number at most nine for each command of the data (an arc, and the move that follows a
/// <c>Z</c>), so at most 900,000 for data at the limit of FR-SHP-306, below the default limit of path commands.
/// </para>
/// </remarks>
internal static class SvgToCustomGeometry
{
    private const long MaxMagnitude = GeometryValue.MaxLiteralMagnitude;

    /// <summary>Converts parsed path data.</summary>
    /// <param name="path">The parsed data.</param>
    /// <param name="options">The options.</param>
    /// <param name="data">The path data the path was parsed from, for the line and column of an error.</param>
    /// <param name="reporter">The reporter that receives the diagnostic of a failure, or <see langword="null"/>.</param>
    /// <returns>The geometry.</returns>
    /// <exception cref="ArgumentException">The view box of the options is the default value, or the shape size that follows from the options is not from 1 to 2^40 EMU.</exception>
    /// <exception cref="SvgPathException">A coordinate is beyond what the geometry holds (<c>PSA0916</c>).</exception>
    internal static CustomGeometry Convert(SvgPath path, SvgImportOptions options, string data, DiagnosticsReporter? reporter)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(data);

        if (options.ViewBox is { } box && !(box.Width > 0.0 && box.Height > 0.0))
        {
            throw new ArgumentException("The view box has no extent; make it with the constructor of SvgViewBox.", nameof(options));
        }

        if (path.Commands.Count == 0)
        {
            return new CustomGeometry([], [], [], [], null, []);
        }

        var primitives = new List<Primitive>(path.Commands.Count);
        (double maxX, double maxY) = Flatten(path, primitives);

        double emuPerUnit = SvgPathWriter.EmuPerUnit(options.Unit, options.Dpi);
        double originX = 0.0;
        double originY = 0.0;
        double scaleX = emuPerUnit;
        double scaleY = emuPerUnit;
        long width;
        long height;
        if (options.ViewBox is { } viewBox)
        {
            originX = viewBox.MinX;
            originY = viewBox.MinY;
            width = options.Width?.Emu ?? SizeOf(viewBox.Width * emuPerUnit, "view box width");
            height = options.Height?.Emu ?? SizeOf(viewBox.Height * emuPerUnit, "view box height");
            scaleX = width / viewBox.Width;
            scaleY = height / viewBox.Height;
        }
        else
        {
            width = options.Width?.Emu ?? SizeOfPath(Math.Max(maxX, 0.0) * emuPerUnit);
            height = options.Height?.Emu ?? SizeOfPath(Math.Max(maxY, 0.0) * emuPerUnit);
        }

        var commands = new List<PathCommand>(primitives.Count);
        foreach (Primitive primitive in primitives)
        {
            switch (primitive.Kind)
            {
                case SvgPathCommandKind.MoveTo:
                    commands.Add(new MoveToCommand(Point(primitive.X, primitive.Y, primitive.Offset)));
                    break;
                case SvgPathCommandKind.LineTo:
                    commands.Add(new LineToCommand(Point(primitive.X, primitive.Y, primitive.Offset)));
                    break;
                case SvgPathCommandKind.QuadTo:
                    commands.Add(new QuadraticBezierToCommand(Point(primitive.X1, primitive.Y1, primitive.Offset), Point(primitive.X, primitive.Y, primitive.Offset)));
                    break;
                case SvgPathCommandKind.CubicTo:
                    commands.Add(new CubicBezierToCommand(
                        Point(primitive.X1, primitive.Y1, primitive.Offset),
                        Point(primitive.X2, primitive.Y2, primitive.Offset),
                        Point(primitive.X, primitive.Y, primitive.Offset)));
                    break;
                default:
                    commands.Add(new CloseCommand());
                    break;
            }
        }

        return new CustomGeometry([], [], [], [], null, [new GeometryPath(width, height, PathFillMode.Normal, true, true, commands)]);

        // A coordinate in the path space of the shape.
        GeometryPoint Point(double x, double y, int offset)
        {
            return new GeometryPoint(
                GeometryValue.Of(ToPathSpace(x, originX, scaleX, offset)),
                GeometryValue.Of(ToPathSpace(y, originY, scaleY, offset)));
        }

        long ToPathSpace(double value, double origin, double scale, int offset)
        {
            double scaled = Math.Round((value - origin) * scale, MidpointRounding.AwayFromZero);
            if (!(Math.Abs(scaled) <= MaxMagnitude))
            {
                string found = double.IsFinite(scaled)
                    ? string.Create(CultureInfo.InvariantCulture, $"a coordinate of {scaled:R} EMU")
                    : "a coordinate that is not finite";
                SvgPathException.Throw(
                    reporter,
                    data,
                    new SvgPathError(offset, "a coordinate within 1,099,511,627,776 EMU (2^40) of the shape after scaling", found));
            }

            return (long)scaled;
        }
    }

    // The size of a shape in EMU from a length in EMU: rounded, at least 1.
    private static long SizeOf(double emu, string what)
    {
        double rounded = Math.Round(emu, MidpointRounding.AwayFromZero);
        if (!(rounded <= MaxMagnitude))
        {
            throw new ArgumentException(
                string.Create(CultureInfo.InvariantCulture, $"The {what} is more than 2^40 EMU; give a size of the shape, or a smaller view box."));
        }

        return rounded < 1.0 ? 1L : (long)rounded;
    }

    // The size of a shape that is the extent of the path: as SizeOf, except that an extent beyond the limit is cut to it, because the coordinate that
    // is beyond it then fails at its own command, with its offset.
    private static long SizeOfPath(double emu)
    {
        return SizeOf(Math.Min(emu, MaxMagnitude), "path extent");
    }

    // Writes the commands of the data in user coordinates, with the arcs converted, and returns the largest x and y of any point.
    private static (double MaxX, double MaxY) Flatten(SvgPath path, List<Primitive> primitives)
    {
        double maxX = double.NegativeInfinity;
        double maxY = double.NegativeInfinity;
        Span<SvgCubic> pieces = stackalloc SvgCubic[SvgArcToCubics.MaxPieces];
        foreach (SvgPathCommand command in path.Commands)
        {
            switch (command.Kind)
            {
                case SvgPathCommandKind.MoveTo:
                case SvgPathCommandKind.LineTo:
                case SvgPathCommandKind.Close:
                    primitives.Add(new Primitive(command.Kind, command.Offset, 0, 0, 0, 0, command.X, command.Y));
                    Include(command.X, command.Y);
                    break;
                case SvgPathCommandKind.QuadTo:
                    primitives.Add(new Primitive(command.Kind, command.Offset, command.X1, command.Y1, 0, 0, command.X, command.Y));
                    Include(command.X1, command.Y1);
                    Include(command.X, command.Y);
                    break;
                case SvgPathCommandKind.CubicTo:
                    primitives.Add(new Primitive(command.Kind, command.Offset, command.X1, command.Y1, command.X2, command.Y2, command.X, command.Y));
                    Include(command.X1, command.Y1);
                    Include(command.X2, command.Y2);
                    Include(command.X, command.Y);
                    break;
                default:
                    SvgArcOutcome outcome = SvgArcToCubics.Convert(
                        command.StartX,
                        command.StartY,
                        command.RadiusX,
                        command.RadiusY,
                        command.RotationDegrees,
                        command.LargeArc,
                        command.Sweep,
                        command.X,
                        command.Y,
                        pieces,
                        out int count);
                    if (outcome == SvgArcOutcome.Line)
                    {
                        primitives.Add(new Primitive(SvgPathCommandKind.LineTo, command.Offset, 0, 0, 0, 0, command.X, command.Y));
                        Include(command.X, command.Y);
                    }
                    else if (outcome == SvgArcOutcome.Curves)
                    {
                        for (int i = 0; i < count; i++)
                        {
                            SvgCubic piece = pieces[i];
                            primitives.Add(new Primitive(SvgPathCommandKind.CubicTo, command.Offset, piece.X1, piece.Y1, piece.X2, piece.Y2, piece.X, piece.Y));
                            Include(piece.X1, piece.Y1);
                            Include(piece.X2, piece.Y2);
                            Include(piece.X, piece.Y);
                        }
                    }

                    break;
            }
        }

        return (maxX, maxY);

        void Include(double x, double y)
        {
            maxX = Math.Max(maxX, x);
            maxY = Math.Max(maxY, y);
        }
    }

    // A command in user coordinates, after the arcs are converted; the coordinates a kind does not use are 0.
    private readonly record struct Primitive(SvgPathCommandKind Kind, int Offset, double X1, double Y1, double X2, double Y2, double X, double Y);
}
