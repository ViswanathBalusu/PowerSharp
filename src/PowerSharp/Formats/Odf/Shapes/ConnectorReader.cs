// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Xml;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Odf.Geometry;
using PowerSharp.Formats.Odf.Tables;
using PowerSharp.Formats.Odf.Values;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Formats.Odf.Shapes;

/// <summary>Reads connectors and attaches them to their shapes (FR-ODP-120).</summary>
/// <remarks>
/// The route a producer wrote in <c>svg:d</c> decides the preset and its adjust values, because ODF leaves the default route to the consumer: LibreOffice 26.8
/// draws a standard connector with one, two or more bends. Without a usable route the connector has two bends, the line between them in the middle, moved by
/// <c>draw:line-skew</c>. The ends are attached when the whole document was read, since a connector can come before its shapes.
/// </remarks>
internal sealed class ConnectorReader
{
    // Corners further away than this make adjust values that the model does not hold.
    private const double MaxReach = 1e11;

    private readonly List<Pending> _pending = [];

    /// <summary>Reads a <c>draw:connector</c>.</summary>
    /// <param name="reader">The reader, on the start tag. It ends on the node after the element.</param>
    /// <param name="page">The page.</param>
    /// <param name="drawing">The reader of drawing elements.</param>
    /// <returns>The connector.</returns>
    public OdfDrawingItem Read(XmlReader reader, OdfPageContext page, OdfDrawingReader drawing)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(drawing);
        OdfPartContext part = page.Part;
        OdfShapeAttributes attributes = ShapeCommonReader.Read(reader, page);
        var ends = OdfLineEnds.Read(reader, part, attributes);
        string type = Draw(reader, "type") ?? "standard";
        if (type is not ("standard" or "lines" or "line" or "curve"))
        {
            OdfValueSupport.ReportInvalid(part.Scope, "draw:type", attributes.Location);
            type = "standard";
        }

        var plan = new Plan(type, OdfNamespaces.GetAttribute(reader, OdfNamespace.Svg, "d"), ReadSkew(reader, part, attributes), ReadGlue(reader, part, "start-glue-point", attributes), ReadGlue(reader, part, "end-glue-point", attributes));
        var connector = new Connector();
        string? start = Draw(reader, "start-shape");
        string? end = Draw(reader, "end-shape");

        // The model has one kind of elbow, so the type stays with the connector when it was the other one.
        ShapeCommonReader.Apply(reader, connector, attributes, page, r => OdfLineEnds.IsMapped(r) || IsMapped(r, type), position: false);
        Shape(connector, plan, ends);
        if (start is not null || end is not null)
        {
            _pending.Add(new Pending(connector, page, plan, ends, start, end, attributes.Location));
        }

        drawing.ReadChildren(reader, connector, attributes, page);
        return OdfDrawingReader.CreateItem(connector, attributes);
    }

    /// <summary>Attaches the ends of every connector read so far. Shapes have their final identifiers by now.</summary>
    public void Resolve()
    {
        foreach (Pending pending in _pending)
        {
            if (pending.Connector.Tree is not { } tree)
            {
                // The connector of a master page whose shapes another page of the same master already gave.
                continue;
            }

            (ConnectionEnd End, ResolvedEnd? Place)? start = Find(pending, pending.Start, pending.Plan.StartGlue, pending.Ends.X1, pending.Ends.Y1, pending.Ends.HasStart, tree);
            (ConnectionEnd End, ResolvedEnd? Place)? end = Find(pending, pending.End, pending.Plan.EndGlue, pending.Ends.X2, pending.Ends.Y2, pending.Ends.HasEnd, tree);
            OdfLineEnds ends = pending.Ends;
            bool moved = false;
            if (!ends.HasStart && start?.Place is { } from && TryPlace(from, out long x1, out long y1))
            {
                ends = ends with { X1 = x1, Y1 = y1 };
                moved = true;
            }

            if (!ends.HasEnd && end?.Place is { } to && TryPlace(to, out long x2, out long y2))
            {
                ends = ends with { X2 = x2, Y2 = y2 };
                moved = true;
            }

            if (moved)
            {
                Shape(pending.Connector, pending.Plan, ends);
            }

            pending.Connector.SetEndsAsRead(start?.End, end?.End);
        }

        _pending.Clear();
    }

    private static (ConnectionEnd End, ResolvedEnd? Place)? Find(Pending pending, string? id, int? glue, long x, long y, bool hasPoint, ShapeTree tree)
    {
        if (id is null)
        {
            return null;
        }

        OdfPartContext part = pending.Page.Part;
        if (!part.ShapeIds.TryResolve(id, out Shape target) || !ReferenceEquals(target.Tree, tree) || !target.HasId || target is GroupShape)
        {
            part.Scope.Diagnostics.Report(DiagnosticDescriptors.UnresolvedOrDuplicateReference, pending.Location, deduplicationKey: "odf.connector:" + id);
            return null;
        }

        ResolvedEnd[] sites = ConnectionResolver.ResolveAll(target);
        int? site = null;
        if (glue is { } number)
        {
            if (number < GluePointMap.DefaultCount)
            {
                Size2D size = target.DeclaredTransform?.Extent ?? default;
                site = GluePointMap.FindSite(number, target.CurrentGeometry, size.Width, size.Height);
            }
            else if (pending.Page.TryFindGluePoint(target, number, out int custom))
            {
                site = custom;
            }
        }

        // Without a glue point the consumer chooses one; the end of the line tells which one it was.
        if (site is null && sites.Length > 0)
        {
            site = hasPoint ? Nearest(sites, x, y) : 0;
        }

        return site is { } index && index < sites.Length ? (new ConnectionEnd(target.Id, index), sites[index]) : null;
    }

    private static int Nearest(ResolvedEnd[] sites, long x, long y)
    {
        int best = 0;
        double least = double.PositiveInfinity;
        for (int i = 0; i < sites.Length; i++)
        {
            double dx = sites[i].X - x;
            double dy = sites[i].Y - y;
            double distance = (dx * dx) + (dy * dy);
            if (distance < least - 1)
            {
                least = distance;
                best = i;
            }
        }

        return best;
    }

    private static bool TryPlace(ResolvedEnd end, out long x, out long y)
    {
        y = 0;
        bool valid = OdfTransform.TryRound(end.X, out Length left) & OdfTransform.TryRound(end.Y, out Length top);
        x = left.Emu;
        y = top.Emu;
        return valid;
    }

    private static void Shape(Connector connector, Plan plan, OdfLineEnds ends)
    {
        if (plan.Type != "line")
        {
            ElbowRoute? route = plan.Type == "lines" ? null : RouteOf(plan, ends);
            if ((route ?? DefaultRoute(plan, ends)) is { } elbow && IsWithinReach(elbow))
            {
                RoutedConnector routed = plan.Type == "curve" ? CurvedConnectorGeometry.Create(elbow) : BentConnectorGeometry.Create(elbow);
                ShapeFrame frame = routed.Pose.ToFrameIn(null);
                connector.Geometry = routed.Geometry;
                connector.DeclaredTransform = new DeclaredTransform(
                    frame.Offset,
                    frame.Extent,
                    frame.Rotation == Angle.Zero ? null : frame.Rotation,
                    frame.FlipHorizontal ? true : null,
                    frame.FlipVertical ? true : null);
                return;
            }
        }

        connector.Geometry = PresetGeometry.Create(PresetShape.StraightConnector1);
        connector.DeclaredTransform = ends.ToTransform();
    }

    private static bool IsWithinReach(ElbowRoute route)
    {
        (double startX, double startY) = route.Points[0];
        foreach ((double x, double y) in route.Points)
        {
            if (!(Math.Abs(x - startX) <= MaxReach && Math.Abs(y - startY) <= MaxReach && Math.Abs(x) <= MaxReach && Math.Abs(y) <= MaxReach))
            {
                return false;
            }
        }

        return true;
    }

    // Two bends, with the line between them in the middle. A positive offset moves it to the right or down (observed in LibreOffice 26.8).
    private static ElbowRoute DefaultRoute(Plan plan, OdfLineEnds ends)
    {
        double dx = (double)ends.X2 - ends.X1;
        double dy = (double)ends.Y2 - ends.Y1;
        bool horizontal = plan.StartGlue is { } glue and < GluePointMap.DefaultCount ? glue is 1 or 3 : Math.Abs(dx) >= Math.Abs(dy);
        if (horizontal)
        {
            double middle = ends.X1 + (dx / 2) + plan.Skew;
            return new ElbowRoute(dx < 0 ? RouteSide.Left : RouteSide.Right, [(ends.X1, ends.Y1), (middle, ends.Y1), (middle, ends.Y2), (ends.X2, ends.Y2)]);
        }

        double level = ends.Y1 + (dy / 2) + plan.Skew;
        return new ElbowRoute(dy < 0 ? RouteSide.Top : RouteSide.Bottom, [(ends.X1, ends.Y1), (ends.X1, level), (ends.X2, level), (ends.X2, ends.Y2)]);
    }

    // The route of svg:d. Its units and origin differ between producers, but its ends are those of the connector.
    private static ElbowRoute? RouteOf(Plan plan, OdfLineEnds ends)
    {
        if (string.IsNullOrWhiteSpace(plan.Path) || !SvgPathParser.TryParse(plan.Path, out SvgPath? path, out _) || path.Commands.Count is < 2 or > 6)
        {
            return null;
        }

        var points = new List<(double X, double Y)>(6);
        bool curve = plan.Type == "curve";
        foreach (SvgPathCommand command in path.Commands)
        {
            bool isFirst = points.Count == 0;
            if (isFirst != (command.Kind == SvgPathCommandKind.MoveTo)
                || (!isFirst && command.Kind != (curve ? SvgPathCommandKind.CubicTo : SvgPathCommandKind.LineTo)))
            {
                return null;
            }

            points.Add((command.X, command.Y));
        }

        bool horizontal;
        (double X, double Y)[] route;
        if (curve)
        {
            SvgPathCommand first = path.Commands[1];
            horizontal = Math.Abs(first.X1 - first.StartX) >= Math.Abs(first.Y1 - first.StartY);
            (double X, double Y) from = points[0];
            (double X, double Y) to = points[^1];
            switch (points.Count)
            {
                case 2:
                    route = [from, horizontal ? (to.X, from.Y) : (from.X, to.Y), to];
                    break;
                case 3:
                    (double X, double Y) middle = points[1];
                    route = horizontal ? [from, (middle.X, from.Y), (middle.X, to.Y), to] : [from, (from.X, middle.Y), (to.X, middle.Y), to];
                    break;
                default:
                    return null;
            }
        }
        else
        {
            horizontal = points[1].Y == points[0].Y;
            for (int i = 1; i < points.Count; i++)
            {
                bool alongX = horizontal == (i % 2 == 1);
                if (alongX ? points[i].Y != points[i - 1].Y : points[i].X != points[i - 1].X)
                {
                    return null;
                }
            }

            if (points.Count is < 3 or > 6)
            {
                return null;
            }

            route = [.. points];
        }

        double spanX = route[^1].X - route[0].X;
        double spanY = route[^1].Y - route[0].Y;
        double scaleX = spanX == 0 ? 0 : (ends.X2 - ends.X1) / spanX;
        double scaleY = spanY == 0 ? 0 : (ends.Y2 - ends.Y1) / spanY;

        // An axis along which the ends are level has the scale of the other one.
        scaleX = scaleX == 0 ? Math.Abs(scaleY) : scaleX;
        scaleY = scaleY == 0 ? Math.Abs(scaleX) : scaleY;
        if (scaleX == 0 || scaleX < 0 || scaleY < 0)
        {
            return null;
        }

        (double originX, double originY) = route[0];
        for (int i = 0; i < route.Length; i++)
        {
            route[i] = (ends.X1 + ((route[i].X - originX) * scaleX), ends.Y1 + ((route[i].Y - originY) * scaleY));
        }

        // The ends are exact, whatever the rounding of the route.
        route[^1] = (ends.X2, ends.Y2);
        bool backwards = horizontal ? route[1].X < route[0].X : route[1].Y < route[0].Y;
        return new ElbowRoute(horizontal ? (backwards ? RouteSide.Left : RouteSide.Right) : (backwards ? RouteSide.Top : RouteSide.Bottom), route);
    }

    private static long ReadSkew(XmlReader reader, OdfPartContext part, OdfShapeAttributes attributes)
    {
        string? text = Draw(reader, "line-skew")?.Trim();
        if (string.IsNullOrEmpty(text))
        {
            return 0;
        }

        // Only the first offset has a line in the model.
        int end = text.AsSpan().IndexOfAny(" \t\r\n");
        return OdfLength.TryRead(end < 0 ? text : text[..end], part.Scope, "draw:line-skew", attributes.Location, out Length skew) ? skew.Emu : 0;
    }

    private static int? ReadGlue(XmlReader reader, OdfPartContext part, string localName, OdfShapeAttributes attributes)
    {
        if (!OdfNumber.TryReadInt32(Draw(reader, localName), part.Scope, "draw:" + localName, attributes.Location, out int value))
        {
            return null;
        }

        if (value >= 0)
        {
            return value;
        }

        OdfValueSupport.ReportInvalid(part.Scope, "draw:" + localName, attributes.Location);
        return null;
    }

    private static bool IsMapped(XmlReader reader, string type)
    {
        return OdfNamespaces.Identify(reader.NamespaceURI) switch
        {
            OdfNamespace.Draw => (reader.LocalName == "type" && type != "lines")
                || reader.LocalName is "start-shape" or "end-shape" or "start-glue-point" or "end-glue-point" or "line-skew",
            OdfNamespace.Svg => reader.LocalName is "d" or "viewBox",
            _ => false,
        };
    }

    private static string? Draw(XmlReader reader, string localName)
    {
        return OdfNamespaces.GetAttribute(reader, OdfNamespace.Draw, localName);
    }

    private sealed record Plan(string Type, string? Path, long Skew, int? StartGlue, int? EndGlue);

    private sealed record Pending(Connector Connector, OdfPageContext Page, Plan Plan, OdfLineEnds Ends, string? Start, string? End, DiagnosticLocation? Location);
}

/// <summary>A <c>draw:glue-point</c> of a shape (FR-ODP-130).</summary>
/// <param name="Id">The number that connectors use; from 4 on.</param>
/// <param name="X">The place across, as a fraction of the width.</param>
/// <param name="Y">The place down, as a fraction of the height.</param>
/// <param name="Angle">The direction a connector leaves in, clockwise from the right in 60,000ths of a degree.</param>
internal readonly record struct OdfGluePoint(int Id, double X, double Y, long Angle)
{
    // Further than a thousand times the shape away nothing can be glued.
    private const double MaxFraction = 1_000;

    /// <summary>Reads the element.</summary>
    /// <param name="reader">The reader, on the start tag. It is not moved.</param>
    /// <param name="part">The part.</param>
    /// <param name="size">The size of the shape.</param>
    /// <param name="point">The point.</param>
    /// <returns><see langword="false"/> when the element has no valid number or place (PS2308).</returns>
    public static bool TryRead(XmlReader reader, OdfPartContext part, Size2D size, out OdfGluePoint point)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(part);
        point = default;
        DiagnosticLocation? location = part.Locate(reader);
        string align = OdfNamespaces.GetAttribute(reader, OdfNamespace.Draw, "align") ?? "center";
        double baseX = align.EndsWith("left", StringComparison.Ordinal) ? 0 : align.EndsWith("right", StringComparison.Ordinal) ? 1 : 0.5;
        double baseY = align.StartsWith("top", StringComparison.Ordinal) ? 0 : align.StartsWith("bottom", StringComparison.Ordinal) ? 1 : 0.5;
        if (!OdfNumber.TryParseInt32(OdfNamespaces.GetAttribute(reader, OdfNamespace.Draw, "id"), out int id) || id < 0)
        {
            OdfValueSupport.ReportInvalid(part.Scope, "draw:id", location);
            return false;
        }

        if (!TryReadPlace(OdfNamespaces.GetAttribute(reader, OdfNamespace.Svg, "x"), baseX, size.Width, out double x))
        {
            OdfValueSupport.ReportInvalid(part.Scope, "svg:x", location);
            return false;
        }

        if (!TryReadPlace(OdfNamespaces.GetAttribute(reader, OdfNamespace.Svg, "y"), baseY, size.Height, out double y))
        {
            OdfValueSupport.ReportInvalid(part.Scope, "svg:y", location);
            return false;
        }

        long angle = OdfNamespaces.GetAttribute(reader, OdfNamespace.Draw, "escape-direction") switch
        {
            "right" => 0,
            "down" => 5_400_000,
            "left" => 10_800_000,
            "up" => 16_200_000,
            "horizontal" => x < 0.5 ? 10_800_000 : 0,
            "vertical" => y < 0.5 ? 16_200_000 : 5_400_000,
            _ => Math.Abs(x - 0.5) >= Math.Abs(y - 0.5) ? (x < 0.5 ? 10_800_000 : 0) : (y < 0.5 ? 16_200_000 : 5_400_000),
        };
        point = new OdfGluePoint(id, x, y, angle);
        return true;
    }

    /// <summary>Adds glue points to geometry as connection sites after those it has, at the same part of the shape whatever its size.</summary>
    /// <param name="geometry">The geometry.</param>
    /// <param name="points">The points.</param>
    /// <returns>The geometry with the sites.</returns>
    public static CustomGeometry AddSites(CustomGeometry geometry, IReadOnlyList<OdfGluePoint> points)
    {
        ArgumentNullException.ThrowIfNull(geometry);
        ArgumentNullException.ThrowIfNull(points);
        var guides = new List<GeometryGuide>(geometry.Guides);
        var sites = new List<ConnectionSite>(geometry.ConnectionSites);
        foreach (OdfGluePoint point in points)
        {
            string number = sites.Count.ToString(System.Globalization.CultureInfo.InvariantCulture);
            GeometryValue x = AddGuide(guides, "odfGlueX" + number, "w", point.X);
            GeometryValue y = AddGuide(guides, "odfGlueY" + number, "h", point.Y);
            sites.Add(new ConnectionSite(GeometryValue.Of(point.Angle), new GeometryPoint(x, y)));
        }

        return new CustomGeometry(geometry.AdjustValues, guides, geometry.Handles, sites, geometry.TextRect, geometry.Paths);
    }

    private static GeometryValue AddGuide(List<GeometryGuide> guides, string name, string extent, double fraction)
    {
        long part = (long)Math.Round(fraction * 100_000, MidpointRounding.AwayFromZero);
        guides.Add(new GeometryGuide(name, new GuideFormula(GuideOperator.MultiplyDivide, GeometryValue.Guide(extent), GeometryValue.Of(part), GeometryValue.Of(100_000))));
        return GeometryValue.Guide(name);
    }

    // A percentage is relative to the center, a length to the edge that draw:align names.
    private static bool TryReadPlace(string? text, double origin, Length extent, out double fraction)
    {
        if (OdfPercent.TryParse(text, out Ratio ratio))
        {
            fraction = 0.5 + (ratio.Percent / 100);
        }
        else if (OdfLength.TryParse(text, out Length length))
        {
            fraction = extent > Length.Zero ? origin + ((double)length.Emu / extent.Emu) : origin;
        }
        else
        {
            fraction = 0;
            return false;
        }

        return Math.Abs(fraction) <= MaxFraction;
    }
}
