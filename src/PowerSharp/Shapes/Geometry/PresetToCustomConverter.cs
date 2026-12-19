// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Primitives;

namespace PowerSharp.Shapes.Geometry;

/// <summary>
/// Converts a preset shape, at a shape size and with its adjust values, into custom geometry with literal coordinates only (spec 09
/// section 4.6, FR-SHP-089): <see cref="PresetGeometry.ToCustomGeometry"/>.
/// </summary>
/// <remarks>
/// <para>
/// <b>What is converted.</b> The guides of the preset are evaluated once for the size, with the adjust values the geometry declares
/// (the same evaluation as <see cref="GeometryEvaluator"/>), and the evaluated paths, connection sites and text rectangle are written
/// as literals rounded to the nearest EMU (halves away from zero). Every coordinate is then within 0.5 EMU of the evaluated value,
/// so the custom geometry evaluates at the same size to the preset's outline within 1 EMU. The adjust values, guides and handles of
/// the preset are not carried over: the result has none, as the shape an editor makes of "Edit Points".
/// </para>
/// <para>
/// <b>Paths.</b> A path keeps its fill mode, stroke flag, extrusion flag and paint order. Every path gets the shape's width and
/// height in EMU as its coordinate space (<c>w</c> and <c>h</c>), also where the preset's path has none of its own, so that the
/// literals are the EMU of the converted size and the outline follows when the converted geometry is resized, as the freeform an
/// editor makes of "Edit Points" does. An axis of a shape that has no extent has no space (<c>w</c> or <c>h</c> of 0, shape
/// coordinates): there is nothing to scale from. The sizes are limited to 2^40 EMU, far below what <c>w</c> and <c>h</c>
/// (<c>ST_PositiveCoordinate</c>) hold. Arcs are written as the cubic Bézier segments that evaluation makes of them, a move to the
/// current point that evaluation implies is written out, and a path that evaluation drops because a coordinate is not finite is
/// dropped (FR-SHP-139).
/// </para>
/// <para>
/// <b>Sites and text rectangle.</b> The connection sites keep their order, so a site index still means the same site; the angle is
/// the evaluated direction within one turn, in 60,000ths of a degree. The text rectangle is the evaluated, normalized rectangle, or
/// none when the preset has none (the whole shape). Positions in <c>cxnLst</c> and <c>rect</c> are shape coordinates, not path
/// coordinates, and FR-SHP-089 asks for literals: they do not scale and stay where they are when the converted geometry is drawn at
/// another size. A value that is not finite is 0 and a
/// literal is limited to <see cref="GeometryValue.MaxLiteralMagnitude"/> in magnitude.
/// </para>
/// </remarks>
internal static class PresetToCustomConverter
{
    // 21,600,000: one turn in 60,000ths of a degree.
    private const double FullTurn = 21_600_000.0;

    /// <summary>Converts preset geometry at a size.</summary>
    /// <param name="geometry">The preset geometry; its declared adjust values are applied.</param>
    /// <param name="width">The width of the shape.</param>
    /// <param name="height">The height of the shape.</param>
    /// <returns>The custom geometry.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="geometry"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="width"/> or <paramref name="height"/> is negative or beyond <see cref="GeometryValue.MaxLiteralMagnitude"/>.</exception>
    internal static CustomGeometry Convert(PresetGeometry geometry, Length width, Length height)
    {
        ArgumentNullException.ThrowIfNull(geometry);
        CheckSize(width, nameof(width));
        CheckSize(height, nameof(height));

        var program = GuideProgram.ForPreset(geometry.Preset);
        var body = GeometryBody.ForPreset(geometry.Preset);
        double[] slots = new double[program.SlotCount];
        GeometryEvaluator.EvaluateGuides(program, slots, width.Emu, height.Emu, geometry.Adjustments, default);

        var paths = new List<GeometryPath>(body.Paths.Length);
        foreach (CompiledPath path in body.Paths)
        {
            EvaluatedSegment[] segments = PathEvaluator.EvaluatePath(path, slots, width.Emu, height.Emu);
            if (AllFinite(segments))
            {
                paths.Add(ConvertPath(path, segments, width.Emu, height.Emu));
            }
        }

        var sites = new List<ConnectionSite>(body.Sites.Length);
        foreach (CompiledSite site in body.Sites)
        {
            sites.Add(new ConnectionSite(
                GeometryValue.Of(ToAngle(SiteEvaluator.Read(site.Angle, slots))),
                new GeometryPoint(
                    GeometryValue.Of(ToLiteral(SiteEvaluator.Read(site.X, slots))),
                    GeometryValue.Of(ToLiteral(SiteEvaluator.Read(site.Y, slots))))));
        }

        GeometryTextRect? textRect = null;
        if (body.TextRect is not null)
        {
            EvaluatedRect rect = TextRectEvaluator.Evaluate(body, slots, width.Emu, height.Emu);
            textRect = new GeometryTextRect(
                GeometryValue.Of(ToLiteral(rect.Left)),
                GeometryValue.Of(ToLiteral(rect.Top)),
                GeometryValue.Of(ToLiteral(rect.Right)),
                GeometryValue.Of(ToLiteral(rect.Bottom)));
        }

        return new CustomGeometry([], [], [], sites, textRect, paths);
    }

    private static void CheckSize(Length size, string name)
    {
        if (size.Emu is < 0 or > GeometryValue.MaxLiteralMagnitude)
        {
            throw new ArgumentOutOfRangeException(name, size, "A shape size is from 0 to 2^40 EMU.");
        }
    }

    private static GeometryPath ConvertPath(CompiledPath path, EvaluatedSegment[] segments, double width, double height)
    {
        var commands = new List<PathCommand>(segments.Length);
        foreach (EvaluatedSegment s in segments)
        {
            commands.Add(s.Kind switch
            {
                SegmentKind.MoveTo => new MoveToCommand(Point(s.X1, s.Y1)),
                SegmentKind.LineTo => new LineToCommand(Point(s.X1, s.Y1)),
                SegmentKind.QuadTo => new QuadraticBezierToCommand(Point(s.X1, s.Y1), Point(s.X2, s.Y2)),
                SegmentKind.CubicTo => new CubicBezierToCommand(Point(s.X1, s.Y1), Point(s.X2, s.Y2), Point(s.X3, s.Y3)),
                _ => new CloseCommand(),
            });
        }

        // The literals are the EMU of this size, so the space of every path is that size and the path scales with the shape.
        long pathWidth = (long)width;
        long pathHeight = (long)height;
        return new GeometryPath(pathWidth, pathHeight, path.Fill, path.Stroke, path.ExtrusionOk, commands);
    }

    private static GeometryPoint Point(double x, double y)
    {
        return new GeometryPoint(GeometryValue.Of(ToLiteral(x)), GeometryValue.Of(ToLiteral(y)));
    }

    // The nearest integer, halves away from zero, within the range a literal may have; 0 when the value is not finite.
    private static long ToLiteral(double value)
    {
        if (!double.IsFinite(value))
        {
            return 0;
        }

        double rounded = Math.Round(value, MidpointRounding.AwayFromZero);
        return (long)Math.Clamp(rounded, -(double)GeometryValue.MaxLiteralMagnitude, GeometryValue.MaxLiteralMagnitude);
    }

    // An angle in 60,000ths of a degree as one turn from 0 (included) to 21,600,000 (excluded), the form the site evaluation reads.
    private static long ToAngle(double value)
    {
        if (!double.IsFinite(value))
        {
            return 0;
        }

        double turn = value % FullTurn;
        if (turn < 0.0)
        {
            turn += FullTurn;
        }

        long rounded = (long)Math.Round(turn, MidpointRounding.AwayFromZero);
        return rounded >= (long)FullTurn ? 0 : rounded;
    }

    private static bool AllFinite(EvaluatedSegment[] segments)
    {
        foreach (EvaluatedSegment s in segments)
        {
            if (!double.IsFinite(s.X1) || !double.IsFinite(s.Y1) || !double.IsFinite(s.X2) || !double.IsFinite(s.Y2)
                || !double.IsFinite(s.X3) || !double.IsFinite(s.Y3))
            {
                return false;
            }
        }

        return true;
    }
}
