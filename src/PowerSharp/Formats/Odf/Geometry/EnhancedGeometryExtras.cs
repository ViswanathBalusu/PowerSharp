// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Formats.Odf.Styles;
using PowerSharp.Formats.Odf.Tables;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Primitives;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Formats.Odf.Geometry;

/// <summary>Maps what an enhanced geometry has besides its path: handles, text areas, glue points, mirroring and the turn of the text (FR-ODP-144, FR-ODP-145, FR-ODP-147).</summary>
internal static class EnhancedGeometryExtras
{
    private const int UnitsPerDegree = 60_000;
    private const int QuarterTurn = 90 * UnitsPerDegree;

    /// <summary>The number of the first glue point of <c>draw:glue-points</c>; the ones before it are the edges.</summary>
    internal const int FirstGluePoint = GluePointMap.DefaultCount;

    /// <summary>Applies <c>draw:mirror-horizontal</c> and <c>draw:mirror-vertical</c> to the position of a shape.</summary>
    /// <param name="source">The element.</param>
    /// <param name="shape">The shape, with its position.</param>
    public static void ApplyMirror(EnhancedGeometry source, Shape shape)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(shape);
        bool horizontal = source.GetBoolean("mirror-horizontal");
        bool vertical = source.GetBoolean("mirror-vertical");
        if ((horizontal || vertical) && shape.DeclaredTransform is { } transform)
        {
            shape.DeclaredTransform = transform with
            {
                FlipHorizontal = horizontal ^ (transform.FlipHorizontal == true) ? true : null,
                FlipVertical = vertical ^ (transform.FlipVertical == true) ? true : null,
            };
        }
    }

    /// <summary>Applies <c>draw:text-rotate-angle</c>, degrees counterclockwise, to the text of a shape.</summary>
    /// <param name="source">The element.</param>
    /// <param name="body">The text.</param>
    public static void ApplyTextRotation(EnhancedGeometry source, TextBody body)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(body);
        if (source.GetNumber("text-rotate-angle") is { } degrees && degrees % 360 != 0)
        {
            body.Properties.Rotation = Angle.FromDegrees(-(degrees % 360));
        }
    }

    /// <summary>Reads the first rectangle of <c>draw:text-areas</c>; a second one is for text in the other direction.</summary>
    /// <param name="source">The element.</param>
    /// <param name="builder">The geometry.</param>
    /// <returns>The rectangle, or <see langword="null"/> when there is none.</returns>
    public static GeometryTextRect? ReadTextRectangle(EnhancedGeometry source, EnhancedGeometryBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(builder);
        List<OdfExpression> edges = EnhancedPathParser.ParseList(source.Get("text-areas"), 4);
        return edges.Count < 4
            ? null
            : new GeometryTextRect(builder.ToShapeX(edges[0]), builder.ToShapeY(edges[1]), builder.ToShapeX(edges[2]), builder.ToShapeY(edges[3]));
    }

    /// <summary>Reads the connection sites: the centers of the edges, which every ODF shape has, and the points of <c>draw:glue-points</c>.</summary>
    /// <param name="source">The element.</param>
    /// <param name="builder">The geometry.</param>
    /// <param name="limit">The most sites that the geometry of a shape may have.</param>
    /// <returns>The sites.</returns>
    public static List<ConnectionSite> ReadSites(EnhancedGeometry source, EnhancedGeometryBuilder builder, long limit)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(builder);
        var sites = new List<ConnectionSite>(GluePointMap.DefaultSites);
        int most = (int)Math.Clamp((limit - sites.Count) * 2, 0, int.MaxValue);
        List<OdfExpression> points = EnhancedPathParser.ParseList(source.Get("glue-points"), most);
        string[] directions = source.Get("glue-point-leaving-directions")?.Split(',', StringSplitOptions.TrimEntries) ?? [];
        for (int i = 0; i + 1 < points.Count; i += 2)
        {
            long angle = (i / 2 < directions.Length ? ToAngle(directions[i / 2]) : null) ?? ToAngle(builder, points[i], points[i + 1]);
            sites.Add(new ConnectionSite(GeometryValue.Of(angle), new GeometryPoint(builder.ToShapeX(points[i]), builder.ToShapeY(points[i + 1]))));
        }

        return sites;
    }

    /// <summary>Computes the glue points as parts of the size of the shape, to find the sites of a preset that they are.</summary>
    /// <param name="source">The element.</param>
    /// <param name="width">The width of the shape.</param>
    /// <param name="height">The height of the shape.</param>
    /// <param name="document">The context of the document.</param>
    /// <returns>The places, in the order of <c>draw:glue-points</c>.</returns>
    public static List<(double X, double Y)> ReadGluePlaces(EnhancedGeometry source, Length width, Length height, OdfReadContext document)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(document);
        var places = new List<(double X, double Y)>();
        List<OdfExpression> points = EnhancedPathParser.ParseList(source.Get("glue-points"), (int)Math.Clamp(document.Scope.Limits.MaxGeometryConnectionSites * 2, 0, int.MaxValue));
        if (points.Count < 2 || width <= Length.Zero || height <= Length.Zero)
        {
            return places;
        }

        var space = new OdfGeometrySpace(source.ViewBox, width, height, source.StretchX, source.StretchY, true, true);
        var stretch = EnhancedStretch.Create(space);
        var formulas = new OdfFormulaToGuides(source.Modifiers, source.Equations, space, document.Scope.Diagnostics, source.Location, document.Losses);
        for (int i = 0; i + 1 < points.Count; i += 2)
        {
            double x = formulas.Evaluate(points[i]);
            double y = formulas.Evaluate(points[i + 1]);
            places.Add(stretch is null
                ? ((x - space.ValueOf(OdfGeometryConstant.Left)) / space.ValueOf(OdfGeometryConstant.Width), (y - space.ValueOf(OdfGeometryConstant.Top)) / space.ValueOf(OdfGeometryConstant.Height))
                : (stretch.MapX(x) / width.Emu, stretch.MapY(y) / height.Emu));
        }

        return places;
    }

    /// <summary>Reads the handles.</summary>
    /// <param name="source">The element.</param>
    /// <param name="builder">The geometry.</param>
    /// <param name="limit">The most handles that the geometry of a shape may have.</param>
    /// <returns>The handles that change a modifier; the others only show a place.</returns>
    public static List<AdjustHandle> ReadHandles(EnhancedGeometry source, EnhancedGeometryBuilder builder, long limit)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(builder);
        var handles = new List<AdjustHandle>();
        foreach (OdfStyleElement element in source.Handles)
        {
            if (handles.Count >= limit)
            {
                break;
            }

            // ODF 1.4 has an attribute for each axis in place of the one that has both.
            List<OdfExpression> position = List(element, "handle-position");
            if (position.Count < 2)
            {
                position = [.. List(element, "handle-position-x"), .. List(element, "handle-position-y")];
            }

            if (position.Count < 2)
            {
                continue;
            }

            List<OdfExpression> pole = List(element, "handle-polar");
            AdjustHandle? handle = pole.Count == 2 ? ToPolarHandle(element, position, pole, builder) : ToXYHandle(element, position, builder);
            if (handle is not null)
            {
                handles.Add(handle);
            }
        }

        return handles;
    }

    private static XYHandle? ToXYHandle(OdfStyleElement element, List<OdfExpression> position, EnhancedGeometryBuilder builder)
    {
        // The axes change places in a shape that is higher than wide.
        bool switched = IsTrue(element, "handle-switched") && builder.Space.Height > builder.Space.Width;
        (string? Guide, GeometryValue? Least, GeometryValue? Most) x = ReadAxis(element, position[0], "handle-range-x-minimum", "handle-range-x-maximum", builder);
        (string? Guide, GeometryValue? Least, GeometryValue? Most) y = ReadAxis(element, position[1], "handle-range-y-minimum", "handle-range-y-maximum", builder);
        if (x.Guide is null && y.Guide is null)
        {
            return null;
        }

        OdfExpression left = Mirror(position[0], IsTrue(element, "handle-mirror-horizontal"), OdfGeometryConstant.Left, OdfGeometryConstant.Right);
        OdfExpression top = Mirror(position[1], IsTrue(element, "handle-mirror-vertical"), OdfGeometryConstant.Top, OdfGeometryConstant.Bottom);
        return switched
            ? new XYHandle(new GeometryPoint(builder.ToShapeX(top), builder.ToShapeY(left)), y.Guide, y.Least, y.Most, x.Guide, x.Least, x.Most)
            : new XYHandle(new GeometryPoint(builder.ToShapeX(left), builder.ToShapeY(top)), x.Guide, x.Least, x.Most, y.Guide, y.Least, y.Most);
    }

    // The position is a radius and an angle in degrees around the pole. The model measures angles in other units than the modifier, so the angle has no limits.
    private static PolarHandle? ToPolarHandle(OdfStyleElement element, List<OdfExpression> position, List<OdfExpression> pole, EnhancedGeometryBuilder builder)
    {
        (string? guide, GeometryValue? least, GeometryValue? most) = ReadAxis(element, position[0], "handle-radius-range-minimum", "handle-radius-range-maximum", builder);
        string? angleGuide = position[1].Kind == OdfExpressionKind.Modifier ? builder.Formulas.AdjustName(position[1].Index) : null;
        if (guide is null && angleGuide is null)
        {
            return null;
        }

        var angle = new OdfExpression(OdfExpressionKind.Divide, new OdfExpression(OdfExpressionKind.Multiply, position[1], new OdfExpression(OdfExpressionKind.Constant)), OdfExpression.Of(180));
        OdfExpression Place(OdfExpression center, OdfExpressionKind turn)
        {
            return new OdfExpression(OdfExpressionKind.Add, center, new OdfExpression(OdfExpressionKind.Multiply, position[0], new OdfExpression(turn, angle)));
        }

        return new PolarHandle(
            new GeometryPoint(builder.ToShapeX(Place(pole[0], OdfExpressionKind.Cos)), builder.ToShapeY(Place(pole[1], OdfExpressionKind.Sin))),
            guide,
            least,
            most,
            angleGuide,
            null,
            null);
    }

    private static (string? Guide, GeometryValue? Least, GeometryValue? Most) ReadAxis(
        OdfStyleElement element,
        OdfExpression position,
        string least,
        string most,
        EnhancedGeometryBuilder builder)
    {
        return position.Kind == OdfExpressionKind.Modifier && builder.Formulas.AdjustName(position.Index) is { } name
            ? (name, Bound(least), Bound(most))
            : (null, null, null);

        GeometryValue? Bound(string attribute)
        {
            List<OdfExpression> value = List(element, attribute);
            int scale = builder.Formulas.AdjustScale(position.Index);
            return value.Count == 0
                ? null
                : builder.Formulas.ToValue(scale == 1 ? value[0] : new OdfExpression(OdfExpressionKind.Multiply, value[0], OdfExpression.Of(scale)));
        }
    }

    private static OdfExpression Mirror(OdfExpression position, bool mirrored, OdfGeometryConstant near, OdfGeometryConstant far)
    {
        return !mirrored
            ? position
            : new OdfExpression(
                OdfExpressionKind.Subtract,
                new OdfExpression(
                    OdfExpressionKind.Add,
                    new OdfExpression(OdfExpressionKind.Constant) { Constant = near },
                    new OdfExpression(OdfExpressionKind.Constant) { Constant = far }),
                position);
    }

    private static List<OdfExpression> List(OdfStyleElement element, string localName)
    {
        return EnhancedPathParser.ParseList(element.GetAttribute(OdfNamespace.Draw, localName), 2);
    }

    private static bool IsTrue(OdfStyleElement element, string localName)
    {
        return element.GetAttribute(OdfNamespace.Draw, localName) == "true";
    }

    private static long? ToAngle(string direction)
    {
        return direction switch
        {
            "right" => 0,
            "down" => QuarterTurn,
            "left" => 2 * QuarterTurn,
            "up" => 3 * QuarterTurn,
            _ => null,
        };
    }

    // Away from the center of the shape, along the nearer axis.
    private static long ToAngle(EnhancedGeometryBuilder builder, OdfExpression x, OdfExpression y)
    {
        OdfGeometrySpace space = builder.Space;
        double across = ((builder.Formulas.Evaluate(x) - space.ValueOf(OdfGeometryConstant.Left)) / Math.Max(space.ValueOf(OdfGeometryConstant.Width), 1)) - 0.5;
        double down = ((builder.Formulas.Evaluate(y) - space.ValueOf(OdfGeometryConstant.Top)) / Math.Max(space.ValueOf(OdfGeometryConstant.Height), 1)) - 0.5;
        return Math.Abs(across) > Math.Abs(down) ? (across < 0 ? 2 * QuarterTurn : 0) : (down <= 0 ? 3 * QuarterTurn : QuarterTurn);
    }
}
