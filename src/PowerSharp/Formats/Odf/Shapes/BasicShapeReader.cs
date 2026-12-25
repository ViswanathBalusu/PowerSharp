// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Xml;
using PowerSharp.Formats.Odf.Geometry;
using PowerSharp.Formats.Odf.Tables;
using PowerSharp.Formats.Odf.Values;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Formats.Odf.Shapes;

/// <summary>Reads rectangles, ellipses, lines, polygons and paths (FR-ODP-114 to FR-ODP-119).</summary>
internal static class BasicShapeReader
{
    private const double RoundnessLimit = 50_000;

    // The stars of the model whose points are where a regular polygon has them, by their number of points.
    private static readonly (int Corners, PresetShape Preset)[] s_stars =
    [
        (4, PresetShape.Star4), (5, PresetShape.Star5), (6, PresetShape.Star6), (7, PresetShape.Star7), (8, PresetShape.Star8),
        (10, PresetShape.Star10), (12, PresetShape.Star12),
    ];

    /// <summary>Tells whether this class reads an element of the drawing namespace.</summary>
    /// <param name="localName">The local name.</param>
    /// <returns><see langword="true"/> when it does.</returns>
    public static bool Reads(string localName)
    {
        return localName is "rect" or "ellipse" or "circle" or "line" or "polyline" or "polygon" or "regular-polygon" or "path";
    }

    /// <summary>Reads the element.</summary>
    /// <param name="reader">The reader, on the start tag. It ends on the node after the element.</param>
    /// <param name="page">The page.</param>
    /// <param name="drawing">The reader of drawing elements.</param>
    /// <returns>The shape.</returns>
    public static OdfDrawingItem Read(XmlReader reader, OdfPageContext page, OdfDrawingReader drawing)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(drawing);
        if (reader.LocalName == "line")
        {
            return ReadLine(reader, page, drawing);
        }

        OdfShapeAttributes attributes = ShapeCommonReader.Read(reader, page);
        if (reader.LocalName is "ellipse" or "circle" && attributes.Box is null)
        {
            attributes = attributes with { Box = ReadRound(reader, page.Part, attributes) };
        }

        // The geometry is that of the element before draw:transform, which may scale it; the shape is as large as the map makes it.
        Size2D size = ShapeCommonReader.Place(attributes, page.Part, out _)?.Extent ?? default;
        ShapeGeometry geometry = CreateGeometry(reader, page.Part, attributes, size, out bool understood);
        var shape = new AutoShape { Geometry = geometry };
        ShapeCommonReader.Apply(reader, shape, attributes, page, r => IsMapped(r, understood));
        if (geometry is PresetGeometry { Preset: PresetShape.Arc })
        {
            // The arc of the model fills its section; that of ODF is a line.
            shape.Format.Fill = Fill.None;
        }

        drawing.ReadChildren(reader, shape, attributes, page);
        return OdfDrawingReader.CreateItem(shape, attributes);
    }

    // FR-ODP-116.
    private static OdfDrawingItem ReadLine(XmlReader reader, OdfPageContext page, OdfDrawingReader drawing)
    {
        OdfShapeAttributes attributes = ShapeCommonReader.Read(reader, page);
        var ends = OdfLineEnds.Read(reader, page.Part, attributes);
        var line = new Connector { Geometry = PresetGeometry.Create(PresetShape.StraightConnector1) };
        ShapeCommonReader.Apply(reader, line, attributes, page, static r => OdfLineEnds.IsMapped(r), position: false);
        line.DeclaredTransform = ends.ToTransform();
        drawing.ReadChildren(reader, line, attributes, page);
        return OdfDrawingReader.CreateItem(line, attributes);
    }

    private static bool IsMapped(XmlReader reader, bool understood)
    {
        if (!understood)
        {
            return false;
        }

        return OdfNamespaces.Identify(reader.NamespaceURI) switch
        {
            OdfNamespace.Draw => reader.LocalName is "corner-radius" or "kind" or "start-angle" or "end-angle" or "points" or "corners" or "concave" or "sharpness",
            OdfNamespace.Svg => reader.LocalName is "d" or "viewBox" or "cx" or "cy" or "r" or "rx" or "ry",
            _ => false,
        };
    }

    private static ShapeGeometry CreateGeometry(XmlReader reader, OdfPartContext part, OdfShapeAttributes attributes, Size2D size, out bool understood)
    {
        understood = true;
        switch (reader.LocalName)
        {
            case "ellipse" or "circle":
                return Ellipse(reader, part, attributes, size, out understood);
            case "polyline" or "polygon":
                if (OdfPathGeometry.TryReadPoints(Draw(reader, "points"), part.Document, attributes.Location, out List<(double X, double Y)> points)
                    && OdfPathGeometry.FromPoints(points, reader.LocalName == "polygon", ViewBox(reader, part, attributes), size.Width, size.Height) is { } outline)
                {
                    return outline;
                }

                return Invalid(part, "draw:points", attributes, out understood);
            case "path":
                if (OdfPathGeometry.FromPath(
                    OdfNamespaces.GetAttribute(reader, OdfNamespace.Svg, "d"),
                    ViewBox(reader, part, attributes),
                    size.Width,
                    size.Height,
                    part.Document,
                    attributes.Location) is { } path)
                {
                    return path;
                }

                return Invalid(part, "svg:d", attributes, out understood);
            case "regular-polygon":
                return RegularPolygon(reader, part, attributes, size, out understood);
            default:
                return Rectangle(Draw(reader, "corner-radius"), part, attributes, size);
        }
    }

    /// <summary>Gives the rectangle for a <c>draw:corner-radius</c> (FR-ODP-114).</summary>
    /// <param name="cornerRadius">The value, or <see langword="null"/>.</param>
    /// <param name="part">The part.</param>
    /// <param name="attributes">The attributes of the element.</param>
    /// <param name="size">The size of the shape.</param>
    /// <returns>A rectangle, or one with rounded corners when the radius is more than zero.</returns>
    internal static PresetGeometry Rectangle(string? cornerRadius, OdfPartContext part, OdfShapeAttributes attributes, Size2D size)
    {
        long shorter = Math.Min(size.Width.Emu, size.Height.Emu);
        if (!OdfLength.TryRead(cornerRadius, part.Scope, "draw:corner-radius", attributes.Location, out Length radius) || radius <= Length.Zero || shorter <= 0)
        {
            return PresetGeometry.Create(PresetShape.Rectangle);
        }

        double roundness = Math.Min(RoundnessLimit, radius.Emu * 100_000.0 / shorter);
        return PresetGeometry.Create(PresetShape.RoundRectangle).WithAdjustment("adj", (long)Math.Round(roundness, MidpointRounding.AwayFromZero));
    }

    // FR-ODP-115. ODF counts counterclockwise from the right along the circle that was stretched to the ellipse, and draws from the start to the end that
    // way; the model turns clockwise and measures directions, so the ends change places. LibreOffice 26.8 draws the angles so.
    private static PresetGeometry Ellipse(XmlReader reader, OdfPartContext part, OdfShapeAttributes attributes, Size2D size, out bool understood)
    {
        understood = true;
        PresetShape preset;
        switch (Draw(reader, "kind"))
        {
            case null or "full":
                return PresetGeometry.Create(PresetShape.Ellipse);
            case "section":
                preset = PresetShape.Pie;
                break;
            case "cut":
                preset = PresetShape.Chord;
                break;
            case "arc":
                preset = PresetShape.Arc;
                break;
            default:
                _ = Invalid(part, "draw:kind", attributes, out understood);
                return PresetGeometry.Create(PresetShape.Ellipse);
        }

        // The angles of circles are in degrees in every version, whatever a producer writes elsewhere.
        double start = ReadAngle(reader, part, "start-angle", 0, attributes);
        double end = ReadAngle(reader, part, "end-angle", 360, attributes);
        if (Math.Abs(end - start) >= 360 && preset != PresetShape.Arc)
        {
            return PresetGeometry.Create(PresetShape.Ellipse);
        }

        double radiusX = Math.Max(1, size.Width.Emu);
        double radiusY = Math.Max(1, size.Height.Emu);
        long first = Direction(end, radiusX, radiusY);
        long second = Direction(start, radiusX, radiusY);
        if (first == second && Math.Abs(end - start) < 360)
        {
            // Without a swing the model would draw the whole ellipse, ODF only the radius.
            second = OdfPathGeometry.NormalizeUnits(second + 1);
        }

        return PresetGeometry.Create(preset).WithAdjustment("adj1", first).WithAdjustment("adj2", second);
    }

    private static long Direction(double degrees, double radiusX, double radiusY)
    {
        double direction = OdfPathGeometry.ToModelAngle(-degrees * Math.PI / 180, radiusX, radiusY);
        return OdfPathGeometry.NormalizeUnits((long)Math.Round(direction * Angle.FullCircleUnits / Math.Tau, MidpointRounding.AwayFromZero));
    }

    private static double ReadAngle(XmlReader reader, OdfPartContext part, string localName, double missing, OdfShapeAttributes attributes)
    {
        string? text = Draw(reader, localName);
        if (text is null)
        {
            return missing;
        }

        if (OdfNumber.TryParseDouble(text, out double plain) && Math.Abs(plain) <= 1_000_000)
        {
            return plain;
        }

        if (OdfAngle.TryParse(text, unitlessIsTenthsOfDegree: false, out Angle angle, out _))
        {
            return angle.Degrees;
        }

        OdfValueSupport.ReportInvalid(part.Scope, "draw:" + localName, attributes.Location);
        return missing;
    }

    // FR-ODP-118. The first corner is at the top, and the basic model is stretched until its bounding box is the box of the element.
    private static ShapeGeometry RegularPolygon(XmlReader reader, OdfPartContext part, OdfShapeAttributes attributes, Size2D size, out bool understood)
    {
        understood = true;
        if (!OdfNumber.TryParseInt64(Draw(reader, "corners"), out long count) || count < 3)
        {
            return Invalid(part, "draw:corners", attributes, out understood);
        }

        bool concave = OdfBoolean.TryRead(Draw(reader, "concave"), part.Scope, "draw:concave", attributes.Location, out bool star) && star;
        double inner = 1;
        if (concave)
        {
            Ratio sharpness = OdfPercent.TryRead(Draw(reader, "sharpness"), part.Scope, "draw:sharpness", attributes.Location, out Ratio read) ? read : Ratio.Zero;
            inner = DeterministicMath.Cos(Math.PI / count) * Math.Clamp(1 - (sharpness.Percent / 100), 0, 1);
            foreach ((int corners, PresetShape preset) in s_stars)
            {
                if (corners == count)
                {
                    return PresetGeometry.Create(preset).WithAdjustment("adj", (long)Math.Round(inner * 50_000, MidpointRounding.AwayFromZero));
                }
            }
        }
        else
        {
            switch (count)
            {
                case 3:
                    return PresetGeometry.Create(PresetShape.Triangle);
                case 4:
                    return PresetGeometry.Create(PresetShape.Diamond);
                case 5:
                    return PresetGeometry.Create(PresetShape.Pentagon);
                case 6 when size.Width > Length.Zero && size.Height > Length.Zero:
                    // A quarter of the width, which the model counts from the shorter side.
                    long side = Math.Min(size.Width.Emu, size.Height.Emu);
                    return PresetGeometry.Create(PresetShape.Hexagon).WithAdjustment("adj", (long)Math.Round(size.Width.Emu * 25_000.0 / side, MidpointRounding.AwayFromZero));
                case 8 when size.Width == size.Height:
                    return PresetGeometry.Create(PresetShape.Octagon);
                default:
                    break;
            }
        }

        part.Document.Limits.RequireSvgPathCommands(part.Scope.Diagnostics, concave && count <= long.MaxValue / 2 ? count * 2 : count, attributes.Location);
        int steps = (int)(concave ? count * 2 : count);
        var points = new List<(double X, double Y)>(steps);
        for (int i = 0; i < steps; i++)
        {
            double radius = concave && i % 2 == 1 ? inner : 1;
            (double sin, double cos) = DeterministicMath.SinCos(Math.Tau * i / steps);
            points.Add((radius * sin, -radius * cos));
        }

        return OdfPathGeometry.FromPoints(points, closed: true, null, size.Width, size.Height)!;
    }

    private static PresetGeometry Invalid(OdfPartContext part, string attribute, OdfShapeAttributes attributes, out bool understood)
    {
        understood = false;
        OdfValueSupport.ReportInvalid(part.Scope, attribute, attributes.Location);
        return PresetGeometry.Create(PresetShape.Rectangle);
    }

    private static OdfViewBox? ViewBox(XmlReader reader, OdfPartContext part, OdfShapeAttributes attributes)
    {
        string? text = OdfNamespaces.GetAttribute(reader, OdfNamespace.Svg, "viewBox");
        if (OdfPathGeometry.TryReadViewBox(text, out OdfViewBox box))
        {
            return box;
        }

        if (text is not null)
        {
            OdfValueSupport.ReportInvalid(part.Scope, "svg:viewBox", attributes.Location);
        }

        return null;
    }

    // A circle or an ellipse by its center and radii.
    private static Rect2D? ReadRound(XmlReader reader, OdfPartContext part, OdfShapeAttributes attributes)
    {
        if (!ShapeCommonReader.TryReadCoordinate(reader, part, "cx", attributes.Location, out Length x) || !ShapeCommonReader.TryReadCoordinate(reader, part, "cy", attributes.Location, out Length y))
        {
            return null;
        }

        Length radiusX;
        Length radiusY;
        if (ShapeCommonReader.TryReadCoordinate(reader, part, "r", attributes.Location, out Length radius))
        {
            radiusX = radius;
            radiusY = radius;
        }
        else if (!ShapeCommonReader.TryReadCoordinate(reader, part, "rx", attributes.Location, out radiusX) || !ShapeCommonReader.TryReadCoordinate(reader, part, "ry", attributes.Location, out radiusY))
        {
            return null;
        }

        var width = new Length(radiusX.Emu * 2);
        var height = new Length(radiusY.Emu * 2);
        var left = new Length(x.Emu - radiusX.Emu);
        var top = new Length(y.Emu - radiusY.Emu);
        if (radiusX < Length.Zero || radiusY < Length.Zero || !width.IsCoordinate || !height.IsCoordinate || !left.IsCoordinate || !top.IsCoordinate)
        {
            OdfValueSupport.ReportInvalid(part.Scope, "svg:r", attributes.Location);
            return null;
        }

        return new Rect2D(left, top, width, height);
    }

    private static string? Draw(XmlReader reader, string localName)
    {
        return OdfNamespaces.GetAttribute(reader, OdfNamespace.Draw, localName);
    }
}

/// <summary>The end points of a line, a connector or a measure (<c>svg:x1</c> to <c>svg:y2</c>), after <c>draw:transform</c>.</summary>
/// <param name="X1">The x of the start in EMU.</param>
/// <param name="Y1">The y of the start in EMU.</param>
/// <param name="X2">The x of the end in EMU.</param>
/// <param name="Y2">The y of the end in EMU.</param>
/// <param name="HasStart">Whether the start is given.</param>
/// <param name="HasEnd">Whether the end is given.</param>
internal readonly record struct OdfLineEnds(long X1, long Y1, long X2, long Y2, bool HasStart, bool HasEnd)
{
    /// <summary>Reads the end points; what is missing is 0.</summary>
    /// <param name="reader">The reader, on the element.</param>
    /// <param name="part">The part.</param>
    /// <param name="attributes">The attributes of the element.</param>
    /// <returns>The points.</returns>
    public static OdfLineEnds Read(XmlReader reader, OdfPartContext part, OdfShapeAttributes attributes)
    {
        bool hasStart = ShapeCommonReader.TryReadCoordinate(reader, part, "x1", attributes.Location, out Length x1);
        hasStart &= ShapeCommonReader.TryReadCoordinate(reader, part, "y1", attributes.Location, out Length y1);
        bool hasEnd = ShapeCommonReader.TryReadCoordinate(reader, part, "x2", attributes.Location, out Length x2);
        hasEnd &= ShapeCommonReader.TryReadCoordinate(reader, part, "y2", attributes.Location, out Length y2);
        if (attributes.Transform is { } map)
        {
            if (map.TryApply(ref x1, ref y1) && map.TryApply(ref x2, ref y2))
            {
                return new OdfLineEnds(x1.Emu, y1.Emu, x2.Emu, y2.Emu, hasStart, hasEnd);
            }

            OdfValueSupport.ReportInvalid(part.Scope, "draw:transform", attributes.Location);
        }

        return new OdfLineEnds(x1.Emu, y1.Emu, x2.Emu, y2.Emu, hasStart, hasEnd);
    }

    /// <summary>Tells whether <see cref="Read"/> reads the attribute the reader is on.</summary>
    /// <param name="reader">The reader, on an attribute.</param>
    /// <returns><see langword="true"/> when it does.</returns>
    public static bool IsMapped(XmlReader reader)
    {
        return OdfNamespaces.Identify(reader.NamespaceURI) == OdfNamespace.Svg && reader.LocalName is "x1" or "y1" or "x2" or "y2";
    }

    /// <summary>Gives the frame of a straight line: the box of both points, flipped where the line runs to the left or up.</summary>
    /// <returns>The transform.</returns>
    public DeclaredTransform ToTransform()
    {
        // Two coordinates can be further apart than the longest extent.
        long width = Math.Min(Math.Abs(X2 - X1), Length.MaxCoordinate.Emu);
        long height = Math.Min(Math.Abs(Y2 - Y1), Length.MaxCoordinate.Emu);
        return new DeclaredTransform(
            new Point2D(new Length(Math.Min(X1, X2)), new Length(Math.Min(Y1, Y2))),
            new Size2D(new Length(width), new Length(height)),
            null,
            X2 < X1 ? true : null,
            Y2 < Y1 ? true : null);
    }
}
