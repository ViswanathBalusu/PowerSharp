// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using PowerSharp.Graphics.Paths;
using PowerSharp.Imaging.Diagnostics;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Imaging.Svg;

/// <summary>
/// The geometry of the basic shapes and of <c>path</c> (spec 14 section 6.9, FR-IMG-507, FR-IMG-508; SVG 1.1 chapters 8 and 9): turns
/// <c>rect</c>, <c>circle</c>, <c>ellipse</c>, <c>line</c>, <c>polyline</c>, <c>polygon</c> and <c>path</c> into a <see cref="Path"/> in
/// the user space of the element.
/// </summary>
/// <remarks>
/// <para>
/// <b>Disabled elements.</b> An element whose size is zero, negative, missing or not a length produces no geometry (<see langword="null"/>)
/// and is not rendered: <c>rect</c> with a <c>width</c> or <c>height</c> that is not above zero, <c>circle</c> with <c>r</c>, and
/// <c>ellipse</c> with <c>rx</c> or <c>ry</c> that is not above zero. A shape whose numbers do not fit the range of the geometry
/// (more than <see cref="SvgArc.MaxCoordinate"/> in magnitude) is disabled in the same way. Lengths resolve through the
/// <see cref="SvgLengthContext"/> of the element, so units, <c>em</c> and percentages work (FR-IMG-504).
/// </para>
/// <para>
/// <b>Corner radii and automatic radii.</b> A <c>rect</c> without <c>rx</c> and <c>ry</c> has square corners; with one of them the other
/// takes the same value; each is limited to half the width or height (SVG 1.1 section 9.2). A value that is not a non-negative length
/// counts as absent, as does <c>auto</c> (SVG 2, CSS lengths in geometry properties). An <c>ellipse</c> with one radius absent takes the
/// value of the other, so that <c>&lt;ellipse rx="5"/&gt;</c> is a circle as in browsers (SVG 2); with both absent it is disabled.
/// </para>
/// <para>
/// <b>Start points and direction.</b> All shapes run clockwise in the y-down user space and start where SVG 1.1 says: <c>rect</c> at
/// its top-left corner (after the corner arc for rounded corners), <c>circle</c> and <c>ellipse</c> at the right end of the x axis.
/// <c>polygon</c> and <c>rect</c> are closed; <c>line</c> and <c>polyline</c> are not.
/// </para>
/// <para>
/// <b>Errors.</b> Path data and point lists render up to the first error (SVG 1.1 appendix F.2) and report PS1410 once for the load;
/// a list of points with an odd number of numbers drops the last one. A list with fewer than two points has no geometry.
/// </para>
/// </remarks>
internal static class SvgShapes
{
    private const string PathDataKey = "path-data";

    private const string PointsKey = "points";

    /// <summary>Tells whether an element name is a shape that <see cref="CreatePath"/> handles.</summary>
    /// <param name="name">The local name of the element.</param>
    /// <returns><see langword="true"/> for <c>rect</c>, <c>circle</c>, <c>ellipse</c>, <c>line</c>, <c>polyline</c>, <c>polygon</c> and <c>path</c>.</returns>
    internal static bool IsShape(string name)
    {
        return name is "rect" or "circle" or "ellipse" or "line" or "polyline" or "polygon" or "path";
    }

    /// <summary>Creates the geometry of a shape element (FR-IMG-507, FR-IMG-508).</summary>
    /// <param name="element">The element.</param>
    /// <param name="context">The length context of the element: its font size and the viewport that it lies in.</param>
    /// <param name="reporter">The reporter that receives PS1410 for path data or points with an error, or <see langword="null"/>.</param>
    /// <returns>The geometry in the user space of the element, or <see langword="null"/> when the element is not a shape or does not render.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="element"/> is <see langword="null"/>.</exception>
    internal static Path? CreatePath(SvgElement element, in SvgLengthContext context, DiagnosticsReporter? reporter = null)
    {
        ArgumentNullException.ThrowIfNull(element);
        Path? path = element.Name switch
        {
            "rect" => CreateRect(element, context),
            "circle" => CreateCircle(element, context),
            "ellipse" => CreateEllipse(element, context),
            "line" => CreateLine(element, context),
            "polyline" => CreatePolyline(element, closed: false, reporter),
            "polygon" => CreatePolyline(element, closed: true, reporter),
            "path" => CreateFromData(element, reporter),
            _ => null,
        };
        return path is { IsEmpty: false } ? path : null;
    }

    private static Path? CreateFromData(SvgElement element, DiagnosticsReporter? reporter)
    {
        if (!element.TryGetAttribute("d", out string? data))
        {
            return null;
        }

        Path path = SvgPathData.Parse(data, out bool isValid);
        if (!isValid)
        {
            ReportIgnored(reporter, PathDataKey);
        }

        return path;
    }

    private static Path? CreateRect(SvgElement element, in SvgLengthContext context)
    {
        double x = GetLength(element, "x", SvgLengthAxis.X, context, 0.0);
        double y = GetLength(element, "y", SvgLengthAxis.Y, context, 0.0);
        double width = GetLength(element, "width", SvgLengthAxis.X, context, 0.0);
        double height = GetLength(element, "height", SvgLengthAxis.Y, context, 0.0);
        if (!(width > 0.0) || !(height > 0.0)
            || !SvgArc.TryGetPoint(x, y, out Vector2 topLeft)
            || !SvgArc.TryGetPoint(x + width, y + height, out Vector2 bottomRight))
        {
            return null;
        }

        bool hasRx = TryGetRadius(element, "rx", SvgLengthAxis.X, context, out double rx);
        bool hasRy = TryGetRadius(element, "ry", SvgLengthAxis.Y, context, out double ry);
        if (hasRx != hasRy)
        {
            // One radius given: the other is the same value (SVG 1.1 section 9.2).
            rx = hasRx ? rx : ry;
            ry = hasRy ? ry : rx;
        }

        rx = Math.Min(rx, width / 2.0);
        ry = Math.Min(ry, height / 2.0);

        var builder = new PathBuilder();
        if (!(rx > 0.0) || !(ry > 0.0))
        {
            builder.MoveTo(topLeft)
                .LineTo(new Vector2(bottomRight.X, topLeft.Y))
                .LineTo(bottomRight)
                .LineTo(new Vector2(topLeft.X, bottomRight.Y))
                .Close();
            return builder.ToPath();
        }

        // M x+rx,y  H x+w-rx  A  V y+h-ry  A  H x+rx  A  V y+ry  A  Z (SVG 1.1 section 9.2); the corner arcs end on the straight sides.
        double right = x + width;
        double bottom = y + height;
        if (!SvgArc.TryGetPoint(x + rx, y + ry, out Vector2 innerTopLeft) || !SvgArc.TryGetPoint(right - rx, bottom - ry, out Vector2 innerBottomRight))
        {
            return null;
        }

        builder.MoveTo(new Vector2(innerTopLeft.X, topLeft.Y));
        LineIfMoved(builder, new Vector2(innerBottomRight.X, topLeft.Y));
        bool ok = SvgArc.TryAppend(builder, rx, ry, 0.0, false, true, new Vector2(bottomRight.X, innerTopLeft.Y));
        LineIfMoved(builder, new Vector2(bottomRight.X, innerBottomRight.Y));
        ok = ok && SvgArc.TryAppend(builder, rx, ry, 0.0, false, true, new Vector2(innerBottomRight.X, bottomRight.Y));
        LineIfMoved(builder, new Vector2(innerTopLeft.X, bottomRight.Y));
        ok = ok && SvgArc.TryAppend(builder, rx, ry, 0.0, false, true, new Vector2(topLeft.X, innerBottomRight.Y));
        LineIfMoved(builder, new Vector2(topLeft.X, innerTopLeft.Y));
        ok = ok && SvgArc.TryAppend(builder, rx, ry, 0.0, false, true, new Vector2(innerTopLeft.X, topLeft.Y));
        builder.Close();
        return ok ? builder.ToPath() : null;
    }

    private static Path? CreateCircle(SvgElement element, in SvgLengthContext context)
    {
        double radius = GetLength(element, "r", SvgLengthAxis.Other, context, 0.0);
        return CreateEllipse(
            GetLength(element, "cx", SvgLengthAxis.X, context, 0.0),
            GetLength(element, "cy", SvgLengthAxis.Y, context, 0.0),
            radius,
            radius);
    }

    private static Path? CreateEllipse(SvgElement element, in SvgLengthContext context)
    {
        bool hasRx = TryGetRadius(element, "rx", SvgLengthAxis.X, context, out double rx);
        bool hasRy = TryGetRadius(element, "ry", SvgLengthAxis.Y, context, out double ry);
        if (hasRx != hasRy)
        {
            // An absent radius is 'auto': the same as the other one (SVG 2); both absent is not an ellipse.
            rx = hasRx ? rx : ry;
            ry = hasRy ? ry : rx;
        }
        else if (!hasRx)
        {
            return null;
        }

        return CreateEllipse(
            GetLength(element, "cx", SvgLengthAxis.X, context, 0.0),
            GetLength(element, "cy", SvgLengthAxis.Y, context, 0.0),
            rx,
            ry);
    }

    private static Path? CreateEllipse(double centerX, double centerY, double radiusX, double radiusY)
    {
        if (!(radiusX > 0.0) || !(radiusY > 0.0))
        {
            return null;
        }

        var builder = new PathBuilder();
        return SvgArc.TryAppendEllipse(builder, centerX, centerY, radiusX, radiusY) ? builder.ToPath() : null;
    }

    private static Path? CreateLine(SvgElement element, in SvgLengthContext context)
    {
        if (!SvgArc.TryGetPoint(GetLength(element, "x1", SvgLengthAxis.X, context, 0.0), GetLength(element, "y1", SvgLengthAxis.Y, context, 0.0), out Vector2 from)
            || !SvgArc.TryGetPoint(GetLength(element, "x2", SvgLengthAxis.X, context, 0.0), GetLength(element, "y2", SvgLengthAxis.Y, context, 0.0), out Vector2 to))
        {
            return null;
        }

        // A line of zero length stays: stroking draws its round and square caps.
        return new PathBuilder().MoveTo(from).LineTo(to).ToPath();
    }

    private static Path? CreatePolyline(SvgElement element, bool closed, DiagnosticsReporter? reporter)
    {
        if (!element.TryGetAttribute("points", out string? text))
        {
            return null;
        }

        List<Vector2> points = ReadPoints(text, out bool isValid);
        if (!isValid)
        {
            ReportIgnored(reporter, PointsKey);
        }

        if (points.Count < 2)
        {
            return null;
        }

        PathBuilder builder = new PathBuilder().MoveTo(points[0]);
        for (int i = 1; i < points.Count; i++)
        {
            builder.LineTo(points[i]);
        }

        if (closed)
        {
            builder.Close();
        }

        return builder.ToPath();
    }

    // The list of points of SVG 1.1 section 9.7.1: pairs of numbers separated by whitespace and at most one comma; an error ends the
    // list after the last complete pair.
    private static List<Vector2> ReadPoints(string text, out bool isValid)
    {
        var points = new List<Vector2>();
        ReadOnlySpan<char> data = text;
        int position = 0;
        isValid = true;
        SvgNumber.SkipWhitespace(data, ref position);
        while (position < data.Length)
        {
            if (!SvgNumber.TryRead(data, ref position, out double x))
            {
                isValid = false;
                break;
            }

            SvgNumber.SkipSeparator(data, ref position);
            if (!SvgNumber.TryRead(data, ref position, out double y) || !SvgArc.TryGetPoint(x, y, out Vector2 point))
            {
                isValid = false;
                break;
            }

            points.Add(point);
            bool comma = SvgNumber.SkipSeparator(data, ref position);
            if (comma && position == data.Length)
            {
                isValid = false;
            }
        }

        return points;
    }

    private static double GetLength(SvgElement element, string name, SvgLengthAxis axis, in SvgLengthContext context, double fallback)
    {
        return context.Resolve(element.GetAttribute(name), axis, fallback);
    }

    // A radius that is given: a length of at least zero; anything else, and 'auto', is absent.
    private static bool TryGetRadius(SvgElement element, string name, SvgLengthAxis axis, in SvgLengthContext context, out double radius)
    {
        radius = 0.0;
        if (!element.TryGetAttribute(name, out string? text) || !SvgLength.TryParse(text, out SvgLength length))
        {
            return false;
        }

        double value = context.Resolve(length, axis);
        if (!(value >= 0.0) || !double.IsFinite(value))
        {
            return false;
        }

        radius = value;
        return true;
    }

    private static void LineIfMoved(PathBuilder builder, Vector2 point)
    {
        if (builder.CurrentPoint != point)
        {
            builder.LineTo(point);
        }
    }

    private static void ReportIgnored(DiagnosticsReporter? reporter, string key)
    {
        if (reporter is not null && reporter.IsEnabled(DiagnosticDescriptors.SvgFeatureIgnored))
        {
            reporter.Report(DiagnosticDescriptors.SvgFeatureIgnored, deduplicationKey: key);
        }
    }
}
