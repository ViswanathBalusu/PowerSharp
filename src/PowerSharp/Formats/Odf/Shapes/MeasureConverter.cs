// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Xml;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Odf.Styles;
using PowerSharp.Formats.Odf.Values;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Formats.Odf.Shapes;

/// <summary>Reads <c>draw:measure</c> as a group of a dimension line, two extension lines and the measurement (FR-ODP-122).</summary>
/// <remarks>
/// ODF leaves the distances to the consumer when no style gives them. LibreOffice 26.8 draws the line 0.8 cm from the measured points and the extension lines from
/// 0.1 cm beside the points to 0.2 cm behind the line; those are the values used here. The number has no trailing zeros, as there.
/// </remarks>
internal static class MeasureConverter
{
    private const long DefaultLineDistance = 288_000;
    private const long DefaultGuideOverhang = 72_000;
    private const long DefaultGuideDistance = 36_000;
    private const long TextHeight = 360_000;
    private const double MaxReach = 1e12;

    private static readonly (string Name, string Symbol, double Emu)[] s_units =
    [
        ("mm", "mm", 36_000), ("cm", "cm", 360_000), ("m", "m", 36_000_000), ("km", "km", 36_000_000_000), ("pt", "pt", 12_700), ("pc", "pc", 152_400),
        ("inch", "in", 914_400), ("ft", "ft", 10_972_800), ("mi", "mi", 57_936_384_000),
    ];

    /// <summary>Reads the measure.</summary>
    /// <param name="reader">The reader, on the start tag. It ends on the node after the element.</param>
    /// <param name="page">The page.</param>
    /// <returns>The group, which keeps the element.</returns>
    public static OdfDrawingItem Read(XmlReader reader, OdfPageContext page)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(page);
        OdfPartContext part = page.Part;
        OdfShapeAttributes attributes = ShapeCommonReader.Read(reader, page);
        var ends = OdfLineEnds.Read(reader, part, attributes);
        var group = new GroupShape();
        if (attributes.Name is { Length: > 0 } name)
        {
            group.Name = name;
        }

        page.RegisterShape(reader, group);
        page.Layers.Apply(group, attributes.Layer, part.Names);
        part.Document.Losses.Report(DiagnosticDescriptors.CaptionOrMeasureConvertedToShapes, attributes.Location, deduplicationKey: "odf.measure");
        part.Capture.CaptureElement(reader, group, PreservedAnchor.PartLevel);

        double dx = (double)ends.X2 - ends.X1;
        double dy = (double)ends.Y2 - ends.Y1;
        double length = Math.Sqrt((dx * dx) + (dy * dy));
        (double ux, double uy) = length > 0 ? (dx / length, dy / length) : (1.0, 0.0);
        double side = Text(attributes, "placing") == "below" ? -1 : 1;
        (double nx, double ny) = (uy * side, -ux * side);
        double lineDistance = Distance(part, attributes, "line-distance", DefaultLineDistance);
        double outer = lineDistance + Distance(part, attributes, "guide-overhang", DefaultGuideOverhang);
        double inner = Distance(part, attributes, "guide-distance", DefaultGuideDistance);
        double startInner = inner - Distance(part, attributes, "start-guide", 0);
        double endInner = inner - Distance(part, attributes, "end-guide", 0);

        AddLine(group, attributes, page, ends.X1 + (nx * lineDistance), ends.Y1 + (ny * lineDistance), ends.X2 + (nx * lineDistance), ends.Y2 + (ny * lineDistance));
        AddLine(group, attributes, page, ends.X1 + (nx * startInner), ends.Y1 + (ny * startInner), ends.X1 + (nx * outer), ends.Y1 + (ny * outer));
        AddLine(group, attributes, page, ends.X2 + (nx * endInner), ends.Y2 + (ny * endInner), ends.X2 + (nx * outer), ends.Y2 + (ny * outer));
        double middleX = ends.X1 + (dx / 2) + (nx * lineDistance);
        double middleY = ends.Y1 + (dy / 2) + (ny * lineDistance);
        AddText(group, attributes, page, Format(part, attributes, length), middleX, middleY, ux, uy, length);

        Rect2D union = ShapeTree.GetUnion(group.Shapes);
        if (union.X.IsCoordinate && union.Y.IsCoordinate && union.Width.IsCoordinate && union.Height.IsCoordinate)
        {
            group.DeclaredGroupTransform = new DeclaredGroupTransform(union.Location, union.Size, union.Location, union.Size, null, null, null);
        }

        return OdfDrawingReader.CreateItem(group, attributes);
    }

    private static void AddLine(GroupShape group, OdfShapeAttributes attributes, OdfPageContext page, double x1, double y1, double x2, double y2)
    {
        var line = new Connector { Geometry = PresetGeometry.Create(PresetShape.StraightConnector1) };
        line.DeclaredTransform = new OdfLineEnds(Limit(x1), Limit(y1), Limit(x2), Limit(y2), true, true).ToTransform();
        OdfDrawingReader.Format(line, attributes, page);
        group.Shapes.AttachLast(line);
    }

    // The text runs along the line and is never upside down.
    private static void AddText(GroupShape group, OdfShapeAttributes attributes, OdfPageContext page, string text, double x, double y, double ux, double uy, double length)
    {
        double angle = DeterministicMath.Atan2(uy, ux);
        bool turned = angle is > (Math.PI / 2) + 1e-9 or <= (-Math.PI / 2) + 1e-9;
        if (turned)
        {
            angle += angle > 0 ? -Math.PI : Math.PI;
        }

        (double sin, double cos) = DeterministicMath.SinCos(angle);
        double width = Math.Max(length, 3 * TextHeight);

        // Up and to the side as the reader of the text sees them.
        double up = Text(attributes, "measure-vertical-align") switch
        {
            "below" => -TextHeight / 2.0,
            "center" => 0,
            _ => TextHeight / 2.0,
        };
        double along = 0;
        TextAlignment alignment = TextAlignment.Center;
        switch (Text(attributes, "measure-align"))
        {
            case "left-outside":
                along = -(length + width) / 2;
                alignment = TextAlignment.Right;
                break;
            case "right-outside":
                along = (length + width) / 2;
                alignment = TextAlignment.Left;
                break;
            default:
                break;
        }

        double centerX = x + (cos * along) + (sin * up);
        double centerY = y + (sin * along) - (cos * up);
        if (Text(attributes, "parallel") == "false")
        {
            angle -= Math.PI / 2;
        }

        Angle rotation = Angle.FromRadians(angle).Normalize();
        var shape = new AutoShape { IsTextBox = true };
        shape.DeclaredTransform = new DeclaredTransform(
            new Point2D(new Length(Limit(centerX - (width / 2))), new Length(Limit(centerY - (TextHeight / 2.0)))),
            new Size2D(new Length(Limit(width)), new Length(TextHeight)),
            rotation == Angle.Zero ? null : rotation,
            null,
            null);
        TextBody body = page.Part.BeginText(attributes.Styles, null, null).Complete();
        _ = body.Paragraphs[0].AppendRun(text);
        body.Paragraphs[0].Properties.Alignment = alignment;
        body.Properties.Anchor = TextAnchor.Center;
        body.Properties.InsetTop = Length.Zero;
        body.Properties.InsetBottom = Length.Zero;
        body.Properties.Wrap = TextWrapping.None;
        ((ITextBodyOwner)shape).SetTextBody(body);
        group.Shapes.AttachLast(shape);
    }

    private static string Format(OdfPartContext part, OdfShapeAttributes attributes, double length)
    {
        string unit = Text(attributes, "unit") ?? "automatic";
        (string Name, string Symbol, double Emu) row = Array.Find(s_units, candidate => candidate.Name == unit);
        if (row.Name is null)
        {
            if (unit != "automatic")
            {
                OdfValueSupport.ReportInvalid(part.Scope, "draw:unit", attributes.Location);
            }

            row = s_units[1];
        }

        int decimals = OdfNumber.TryReadInt32(Text(attributes, "decimal-places"), part.Scope, "draw:decimal-places", attributes.Location, out int read) ? Math.Clamp(read, 0, 10) : 2;
        string number = Math.Round((decimal)(length / row.Emu), decimals, MidpointRounding.AwayFromZero).ToString("0.##########", CultureInfo.InvariantCulture);
        bool showUnit = OdfBoolean.TryRead(Text(attributes, "show-unit"), part.Scope, "draw:show-unit", attributes.Location, out bool shown) && shown;
        return showUnit ? number + " " + row.Symbol : number;
    }

    private static double Distance(OdfPartContext part, OdfShapeAttributes attributes, string localName, long missing)
    {
        return OdfLength.TryRead(Text(attributes, localName), part.Scope, "draw:" + localName, attributes.Location, out Length value) ? value.Emu : missing;
    }

    private static string? Text(OdfShapeAttributes attributes, string localName)
    {
        return attributes.Layers.TryResolve(new OdfPropertySpec(OdfPropertyGroup.Graphic, OdfNamespace.Draw, localName), out OdfEmittedValue value) ? value.Value.Trim() : null;
    }

    private static long Limit(double value)
    {
        return (long)Math.Round(Math.Clamp(value, -MaxReach, MaxReach), MidpointRounding.AwayFromZero);
    }
}
