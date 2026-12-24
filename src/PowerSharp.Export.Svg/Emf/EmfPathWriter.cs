// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Export.Svg.Emf;

/// <summary>Writes paths, solid fills and clips (spec 29 FR-SVG-117 to FR-SVG-119, FR-SVG-129, SR-SVG-041, SR-SVG-045).</summary>
/// <remarks>
/// [MS-EMFPLUS] gives a path object and the records that fill it or clip to it no fill mode, and players use the even-odd rule. A path whose nonzero fill
/// differs is therefore written as the outline of that fill (<see cref="EvenOddOutline"/>); all others keep their curves. GDI records have both rules.
/// </remarks>
internal static class EmfPathWriter
{
    /// <summary>The largest distance in points on the page between an outline that is made for a path and the exact one.</summary>
    public const float OutlineTolerance = 0.01f;

    /// <summary>The most points of one GDI record; a multiple of three ([MS-EMF] section 2.3.5.17 names 1360 points for wide lines).</summary>
    public const int MaxPoints = 1359;

    private const byte LineTo = 1;
    private const byte BezierTo = 3;
    private const byte CloseSubpath = 0x80;

    /// <summary>Gets the path whose even-odd fill a fill of a path is, in the current space.</summary>
    public static Path ToAlternate(EmfCanvas canvas, Path path, FillRule rule, CancellationToken ct)
    {
        return EvenOddOutline.Create(path, rule, Flattener.UserSpaceTolerance(canvas.State.ToPage, OutlineTolerance), ct);
    }

    /// <summary>Makes an EMF+ path object ([MS-EMFPLUS] section 2.2.1.6).</summary>
    /// <param name="path">The path.</param>
    /// <returns>The object, or <see langword="null"/> for a path without a line.</returns>
    public static byte[]? ToObject(Path path)
    {
        List<Figure> figures = Figures(path);
        int count = 0;
        foreach (Figure figure in figures)
        {
            count++;
            foreach (Segment segment in figure.Segments)
            {
                count += segment.IsCurve ? 3 : 1;
            }
        }

        var points = new List<Vector2>(count);
        var types = new List<byte>(count);
        foreach (Figure figure in figures)
        {
            types.Add(0);
            points.Add(figure.Start);
            foreach (Segment segment in figure.Segments)
            {
                if (segment.IsCurve)
                {
                    points.Add(segment.Control1);
                    points.Add(segment.Control2);
                    types.Add(BezierTo);
                    types.Add(BezierTo);
                }

                points.Add(segment.End);
                types.Add(segment.IsCurve ? BezierTo : LineTo);
            }

            types[^1] |= figure.IsClosed ? CloseSubpath : (byte)0;
        }

        if (points.Count == 0)
        {
            return null;
        }

        var data = new EmfBuffer(16 + (points.Count * 9));
        data.U32(EmfPlusCommentWriter.Version);
        data.U32((uint)points.Count);
        data.U32(0);
        foreach (Vector2 point in points)
        {
            data.Point(point);
        }

        foreach (byte type in types)
        {
            data.U8(type);
        }

        data.Align();
        return data.Written.ToArray();
    }

    /// <summary>Writes a GDI path bracket.</summary>
    /// <returns><see langword="false"/> for a path without a line, for which nothing is written.</returns>
    public static bool Bracket(EmfCanvas canvas, Path path)
    {
        List<Figure> figures = Figures(path);
        if (figures.Count == 0)
        {
            return false;
        }

        EmfRecordWriter records = canvas.Records;
        records.Write(EmfRecordType.BeginPath);
        var run = new List<Vector2>();
        foreach (Figure figure in figures)
        {
            EmfBuffer move = records.Begin(EmfRecordType.MoveToEx);
            move.I32(canvas.State.ToUnits(figure.Start.X));
            move.I32(canvas.State.ToUnits(figure.Start.Y));
            records.End();
            for (int i = 0; i < figure.Segments.Count; i++)
            {
                Segment segment = figure.Segments[i];
                if (segment.IsCurve)
                {
                    run.Add(segment.Control1);
                    run.Add(segment.Control2);
                }

                run.Add(segment.End);
                if (i + 1 == figure.Segments.Count || figure.Segments[i + 1].IsCurve != segment.IsCurve || run.Count == MaxPoints)
                {
                    EmfBuffer data = records.Begin(segment.IsCurve ? EmfRecordType.PolyBezierTo : EmfRecordType.PolyLineTo);
                    records.EmptyBounds();
                    data.U32((uint)run.Count);
                    foreach (Vector2 point in run)
                    {
                        data.I32(canvas.State.ToUnits(point.X));
                        data.I32(canvas.State.ToUnits(point.Y));
                    }

                    records.End();
                    run.Clear();
                }
            }

            if (figure.IsClosed)
            {
                records.Write(EmfRecordType.CloseFigure);
            }
        }

        records.Write(EmfRecordType.EndPath);
        return true;
    }

    /// <summary>Fills a path with a color in the EMF+ records.</summary>
    /// <param name="canvas">The canvas.</param>
    /// <param name="path">A path object, for the even-odd rule.</param>
    /// <param name="color">The color.</param>
    public static void FillPlus(EmfCanvas canvas, ReadOnlySpan<byte> path, ColorF color)
    {
        const ushort IsColor = 0x8000;
        canvas.State.SetPixelOffset(half: false);
        ushort index = canvas.Use(EmfPlusObjectType.Path, path);
        canvas.Plus!.Write(EmfPlusRecordType.FillPath, (ushort)(IsColor | index), EmfColor.ToArgb(color));
    }

    /// <summary>Fills a path with a brush in the EMF+ records.</summary>
    public static void FillPlus(EmfCanvas canvas, ReadOnlySpan<byte> path, ReadOnlySpan<byte> brush)
    {
        canvas.State.SetPixelOffset(EmfTextureBrushWriter.IsTexture(brush));
        ushort brushIndex = canvas.Use(EmfPlusObjectType.Brush, brush);
        ushort index = canvas.Use(EmfPlusObjectType.Path, path);
        canvas.Plus!.Write(EmfPlusRecordType.FillPath, index, brushIndex);
    }

    /// <summary>Fills a path with an opaque color in the GDI records.</summary>
    public static void FillGdi(EmfCanvas canvas, Path path, FillRule rule, ColorF color)
    {
        canvas.State.SetFillMode(rule == FillRule.NonZero);
        if (!Bracket(canvas, path))
        {
            return;
        }

        canvas.State.SelectBrush(EmfColor.ToColorRef(color));
        _ = canvas.Records.Begin(EmfRecordType.FillPath);
        canvas.Records.EmptyBounds();
        canvas.Records.End();
    }

    /// <summary>Cuts the clip of the EMF+ records to a path.</summary>
    public static void ClipPlus(EmfCanvas canvas, Path path, FillRule rule, CancellationToken ct)
    {
        const ushort Intersect = 1 << 8;
        ushort index = canvas.Use(EmfPlusObjectType.Path, ToObject(ToAlternate(canvas, path, rule, ct)) ?? s_nothing);
        canvas.Plus!.Write(EmfPlusRecordType.SetClipPath, (ushort)(Intersect | index));
    }

    /// <summary>Cuts the clip of the GDI records to a path.</summary>
    public static void ClipGdi(EmfCanvas canvas, Path path, FillRule rule)
    {
        const uint And = 1;
        canvas.State.SetFillMode(rule == FillRule.NonZero);
        if (!Bracket(canvas, path))
        {
            _ = Bracket(canvas, Path.Empty.Equals(path) ? s_point : Collapsed(path));
        }

        canvas.Records.Write(EmfRecordType.SelectClipPath, And);
    }

    private static readonly Path s_point = new PathBuilder().MoveTo(Vector2.Zero).LineTo(Vector2.Zero).LineTo(Vector2.Zero).Close().ToPath();
    private static readonly byte[] s_nothing = ToObject(s_point)!;

    private static Path Collapsed(Path path)
    {
        RectangleF box = path.Bounds;
        var at = new Vector2(box.X, box.Y);
        return new PathBuilder().MoveTo(at).LineTo(at).LineTo(at).Close().ToPath();
    }

    // The figures of a path that have a segment, with quadratic curves raised to cubic ones.
    private static List<Figure> Figures(Path path)
    {
        var figures = new List<Figure>();
        ReadOnlySpan<Vector2> points = path.Points;
        Vector2 start = default;
        Vector2 at = default;
        Figure? open = null;
        int next = 0;
        ReadOnlySpan<PathVerb> verbs = path.Verbs;
        for (int index = 0; index < verbs.Length; index++)
        {
            PathVerb verb = verbs[index];
            switch (verb)
            {
                case PathVerb.MoveTo:
                    start = at = points[next++];
                    open = null;
                    continue;
                case PathVerb.Close:
                    if (open is not null)
                    {
                        open.IsClosed = true;
                    }

                    at = start;
                    open = null;
                    continue;
                default:
                    break;
            }

            if (open is null)
            {
                open = new Figure(at, SegmentsFrom(verbs[index..]));
                figures.Add(open);
            }

            switch (verb)
            {
                case PathVerb.LineTo:
                    at = points[next++];
                    open.Segments.Add(new Segment(false, default, default, at));
                    break;
                case PathVerb.QuadTo:
                    Vector2 control = points[next];
                    Vector2 end = points[next + 1];
                    open.Segments.Add(new Segment(true, Raise(at, control), Raise(end, control), end));
                    at = end;
                    next += 2;
                    break;
                default:
                    at = points[next + 2];
                    open.Segments.Add(new Segment(true, points[next], points[next + 1], at));
                    next += 3;
                    break;
            }
        }

        return figures;
    }

    private static int SegmentsFrom(ReadOnlySpan<PathVerb> verbs)
    {
        int end = verbs.IndexOfAny(PathVerb.MoveTo, PathVerb.Close);
        return end < 0 ? verbs.Length : end;
    }

    // The control point of the cubic curve that a quadratic one is: two thirds of the way from the end to its control point.
    private static Vector2 Raise(Vector2 end, Vector2 control)
    {
        return new Vector2((float)((end.X + (2.0 * control.X)) / 3.0), (float)((end.Y + (2.0 * control.Y)) / 3.0));
    }

    private readonly record struct Segment(bool IsCurve, Vector2 Control1, Vector2 Control2, Vector2 End);

    private sealed class Figure(Vector2 start, int segments)
    {
        public Vector2 Start { get; } = start;

        public List<Segment> Segments { get; } = new(segments);

        public bool IsClosed { get; set; }
    }
}
