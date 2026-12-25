// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using PowerSharp.Formatting;
using PowerSharp.Import.Pdf.Content;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Import.Pdf.Conversion.Editable;

/// <summary>A shape that is not on a slide yet, with the first part of its name.</summary>
/// <param name="Shape">The shape.</param>
/// <param name="Kind">The part of the name in front of the ID (spec 31 SR-IMP-019).</param>
internal readonly record struct NamedShape(Shape Shape, string Kind)
{
    /// <summary>Appends the shape to a collection and names it.</summary>
    /// <param name="shapes">The collection.</param>
    /// <returns>The shape.</returns>
    public Shape AddTo(ShapeCollection shapes)
    {
        ArgumentNullException.ThrowIfNull(shapes);
        shapes.Add(Shape);
        Shape.Name = Kind + " " + Shape.Id.ToString(CultureInfo.InvariantCulture);
        return Shape;
    }
}

/// <summary>Makes shapes of paths (spec 31 section 6.6.1, FR-IMP-290, FR-IMP-291): rectangles, ellipses, straight connectors and freeforms.</summary>
internal static class PathConverter
{
    /// <summary>The first part of the name of a freeform.</summary>
    public const string FreeformKind = "Freeform";

    /// <summary>The first part of the name of a rectangle.</summary>
    public const string RectangleKind = "Rectangle";

    /// <summary>The first part of the name of an ellipse.</summary>
    public const string OvalKind = "Oval";

    /// <summary>The first part of the name of a straight line.</summary>
    public const string ConnectorKind = "Straight Connector";

    // The distance in points up to which a corner lies where a rectangle has it.
    private const double RectangleTolerance = 0.01;

    // The part of a semiaxis up to which a point lies where an ellipse has it, and the distance of its control points.
    private const double EllipseTolerance = 0.005;
    private const double EllipseControl = 0.5522847498307936;

    private static readonly long s_maxCommands = ResourceLimits.Server.MaxGeometryPathCommands;

    /// <summary>Makes a shape.</summary>
    /// <param name="path">The path on the slide in points; it is not empty.</param>
    /// <param name="fill">The fill, or <see langword="null"/> for none.</param>
    /// <param name="line">The line, or <see langword="null"/> for none.</param>
    /// <returns>The shape.</returns>
    public static NamedShape Convert(PdfPath path, Fill? fill, LineProperties? line)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (fill is null && line is not null && path.Verbs is [PdfPathVerb.Move, PdfPathVerb.Line])
        {
            return CreateConnector(path.Points[0], path.Points[1], line);
        }

        (ShapeGeometry geometry, string kind, Rect2D frame) = CreateGeometry(path, isStroked: line is not null);
        var shape = new AutoShape
        {
            DeclaredTransform = new DeclaredTransform(frame.Location, frame.Size, null, null, null),
            DeclaredGeometry = geometry,
        };
        shape.Format.Fill = fill ?? Fill.None;
        shape.Format.Line = line ?? new LineProperties(fill: Fill.None);
        return new NamedShape(shape, kind);
    }

    /// <summary>Transforms a path.</summary>
    /// <param name="path">The path.</param>
    /// <param name="matrix">The matrix.</param>
    /// <returns>The transformed path.</returns>
    public static PdfPath Transform(PdfPath path, in PdfMatrix matrix)
    {
        ArgumentNullException.ThrowIfNull(path);
        var points = new PdfPoint[path.Points.Length];
        for (int i = 0; i < points.Length; i++)
        {
            points[i] = matrix.Transform(path.Points[i]);
        }

        return new PdfPath(path.Verbs, ImmutableArray.Create(points));
    }

    /// <summary>Recognizes an upright rectangle: four sides within 0.01 pt.</summary>
    /// <param name="path">The path.</param>
    /// <param name="mustClose">Whether the last side must have been drawn, as for a line around the rectangle.</param>
    /// <returns>The rectangle, or <see langword="null"/>.</returns>
    public static PdfRectangle? ToRectangle(PdfPath path, bool mustClose = false)
    {
        ArgumentNullException.ThrowIfNull(path);
        bool isClosed = path.Verbs.Length > 0 && path.Verbs[^1] == PdfPathVerb.Close;
        int count = path.Points.Length;
        if (count is not (4 or 5) || path.Verbs.Length != count + (isClosed ? 1 : 0) || path.Verbs.AsSpan().Contains(PdfPathVerb.Cubic)
            || path.Verbs.AsSpan()[1..].Contains(PdfPathVerb.Move)
            || (count == 5 && !IsNear(path.Points[4], path.Points[0]))
            || (mustClose && !isClosed && count == 4))
        {
            return null;
        }

        ImmutableArray<PdfPoint> p = path.Points;
        bool acrossFirst = IsNear(p[0].Y, p[1].Y) && IsNear(p[1].X, p[2].X) && IsNear(p[2].Y, p[3].Y) && IsNear(p[3].X, p[0].X);
        bool downFirst = IsNear(p[0].X, p[1].X) && IsNear(p[1].Y, p[2].Y) && IsNear(p[2].X, p[3].X) && IsNear(p[3].Y, p[0].Y);
        return acrossFirst || downFirst ? path.Bounds : null;
    }

    /// <summary>Gets the bounds of a path without the control points that lie outside of it.</summary>
    /// <param name="path">The path; it is not empty.</param>
    /// <returns>The bounds.</returns>
    public static PdfRectangle GetBounds(PdfPath path)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (!path.Verbs.AsSpan().Contains(PdfPathVerb.Cubic))
        {
            return path.Bounds;
        }

        double left = double.PositiveInfinity;
        double top = double.PositiveInfinity;
        double right = double.NegativeInfinity;
        double bottom = double.NegativeInfinity;
        int next = 0;
        foreach (PdfPathVerb verb in path.Verbs)
        {
            if (verb == PdfPathVerb.Cubic)
            {
                PdfPoint a = path.Points[next - 1];
                PdfPoint b = path.Points[next];
                PdfPoint c = path.Points[next + 1];
                PdfPoint d = path.Points[next + 2];
                Include(ref left, ref right, a.X, b.X, c.X, d.X);
                Include(ref top, ref bottom, a.Y, b.Y, c.Y, d.Y);
                next += 3;
            }
            else if (verb != PdfPathVerb.Close)
            {
                PdfPoint point = path.Points[next++];
                (left, right) = (Math.Min(left, point.X), Math.Max(right, point.X));
                (top, bottom) = (Math.Min(top, point.Y), Math.Max(bottom, point.Y));
            }
        }

        return new PdfRectangle(left, top, right, bottom);
    }

    private static NamedShape CreateConnector(PdfPoint start, PdfPoint end, LineProperties line)
    {
        Rect2D frame = ToFrame(PdfRectangle.Around([start, end]), smallest: 0);
        var shape = new Connector
        {
            DeclaredTransform = new DeclaredTransform(frame.Location, frame.Size, null, end.X < start.X ? true : null, end.Y < start.Y ? true : null),
            DeclaredGeometry = PresetGeometry.Create(PresetShape.Line),
        };
        shape.Format.Line = line;
        return new NamedShape(shape, ConnectorKind);
    }

    private static (ShapeGeometry Geometry, string Kind, Rect2D Frame) CreateGeometry(PdfPath path, bool isStroked)
    {
        if (ToRectangle(path, isStroked) is { } rectangle)
        {
            return (PresetGeometry.Create(PresetShape.Rectangle), RectangleKind, ToFrame(rectangle, smallest: 1));
        }

        Rect2D frame = ToFrame(GetBounds(path), smallest: 1);
        if (IsEllipse(path, isStroked))
        {
            return (PresetGeometry.Create(PresetShape.Ellipse), OvalKind, frame);
        }

        List<PathCommand> commands = [];
        int next = 0;
        foreach (PdfPathVerb verb in path.Verbs)
        {
            if (commands.Count >= s_maxCommands)
            {
                break;
            }

            switch (verb)
            {
                case PdfPathVerb.Move:
                    commands.Add(new MoveToCommand(Next()));
                    break;

                case PdfPathVerb.Line:
                    commands.Add(new LineToCommand(Next()));
                    break;

                case PdfPathVerb.Cubic:
                    commands.Add(new CubicBezierToCommand(Next(), Next(), Next()));
                    break;

                default:
                    commands.Add(new CloseCommand());
                    break;
            }
        }

        var text = new GeometryTextRect(GeometryValue.Of(0), GeometryValue.Of(0), GeometryValue.Guide("r"), GeometryValue.Guide("b"));
        var outline = new GeometryPath(frame.Width.Emu, frame.Height.Emu, PathFillMode.Normal, stroke: true, extrusionOk: true, commands);
        return (new CustomGeometry([], [], [], [], text, [outline]), FreeformKind, frame);

        GeometryPoint Next()
        {
            PdfPoint point = path.Points[next++];
            return new GeometryPoint(
                GeometryValue.Of((PageToSlideTransform.ToEmu(point.X) - frame.Location.X).Emu), GeometryValue.Of((PageToSlideTransform.ToEmu(point.Y) - frame.Location.Y).Emu));
        }
    }

    private static Rect2D ToFrame(in PdfRectangle bounds, long smallest)
    {
        Length x = PageToSlideTransform.ToEmu(bounds.X0);
        Length y = PageToSlideTransform.ToEmu(bounds.Y0);
        return new Rect2D(
            x, y, new Length(Math.Max(smallest, (PageToSlideTransform.ToEmu(bounds.X1) - x).Emu)), new Length(Math.Max(smallest, (PageToSlideTransform.ToEmu(bounds.Y1) - y).Emu)));
    }

    // Four quarters that each run from the end of one semiaxis to the end of the next, in either direction.
    private static bool IsEllipse(PdfPath path, bool mustClose)
    {
        if (path.Points.Length != 13 || path.Verbs.Length is not (5 or 6) || path.Verbs.AsSpan(1, 4).ContainsAnyExcept(PdfPathVerb.Cubic)
            || (path.Verbs.Length == 6 && path.Verbs[5] != PdfPathVerb.Close) || (mustClose && path.Verbs.Length == 5))
        {
            return false;
        }

        ReadOnlySpan<PdfPoint> p = path.Points.AsSpan();
        var box = PdfRectangle.Around([p[0], p[3], p[6], p[9]]);
        if (!(box.Width > RectangleTolerance && box.Height > RectangleTolerance))
        {
            return false;
        }

        Span<PdfPoint> u = stackalloc PdfPoint[13];
        for (int i = 0; i < u.Length; i++)
        {
            u[i] = new PdfPoint(((p[i].X - box.X0) / box.Width * 2) - 1, ((p[i].Y - box.Y0) / box.Height * 2) - 1);
        }

        for (int i = 0; i < 12; i += 3)
        {
            PdfPoint start = u[i];
            PdfPoint end = u[i + 3];
            if (!IsUnit(start) || !IsUnit(end) || Math.Abs((start.X * end.X) + (start.Y * end.Y)) > EllipseTolerance
                || !IsOn(u[i + 1], start, end) || !IsOn(u[i + 2], end, start))
            {
                return false;
            }
        }

        return IsOn(u[12], u[0], default) && !IsOn(u[6], u[0], default) && !IsOn(u[9], u[3], default);

        static bool IsUnit(PdfPoint point)
        {
            return Math.Abs(DeterministicMath.Hypot(point.X, point.Y) - 1) <= EllipseTolerance && Math.Min(Math.Abs(point.X), Math.Abs(point.Y)) <= EllipseTolerance;
        }

        static bool IsOn(PdfPoint control, PdfPoint near, PdfPoint far)
        {
            return Math.Abs(control.X - near.X - (EllipseControl * far.X)) <= EllipseTolerance && Math.Abs(control.Y - near.Y - (EllipseControl * far.Y)) <= EllipseTolerance;
        }
    }

    private static void Include(ref double low, ref double high, double a, double b, double c, double d)
    {
        low = Math.Min(low, Math.Min(a, d));
        high = Math.Max(high, Math.Max(a, d));
        if (b >= low && b <= high && c >= low && c <= high)
        {
            return;
        }

        // The derivative, divided by 3: (1-t)²(b-a) + 2t(1-t)(c-b) + t²(d-c).
        double squared = d - c - (2 * (c - b)) + (b - a);
        double half = c - b - (b - a);
        double constant = b - a;
        double root = (half * half) - (squared * constant);
        if (root < 0)
        {
            return;
        }

        // The form that does not cancel; a division by 0 gives a t outside of the curve.
        double q = -(half + Math.CopySign(Math.Sqrt(root), half));
        foreach (double t in (ReadOnlySpan<double>)[q / squared, constant / q])
        {
            if (t is > 0 and < 1)
            {
                double s = 1 - t;
                double value = (s * s * s * a) + (3 * s * s * t * b) + (3 * s * t * t * c) + (t * t * t * d);
                low = Math.Min(low, value);
                high = Math.Max(high, value);
            }
        }
    }

    private static bool IsNear(double a, double b)
    {
        return Math.Abs(a - b) <= RectangleTolerance;
    }

    private static bool IsNear(PdfPoint a, PdfPoint b)
    {
        return IsNear(a.X, b.X) && IsNear(a.Y, b.Y);
    }
}
