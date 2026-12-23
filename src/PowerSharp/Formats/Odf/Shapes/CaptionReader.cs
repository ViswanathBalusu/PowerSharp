// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Xml;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Odf.Styles;
using PowerSharp.Formats.Odf.Values;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Formats.Odf.Shapes;

/// <summary>Reads <c>draw:caption</c> as a callout (FR-ODP-121).</summary>
/// <remarks>
/// The captioned point is relative to the top left corner of the shape. A caption whose style names a kind of line becomes a callout with a leader; the model has
/// no leader with a bend that is as long as ODF says, so it is straight.
/// </remarks>
internal static class CaptionReader
{
    private const double MaxAdjustment = 1e11;

    /// <summary>Reads the caption.</summary>
    /// <param name="reader">The reader, on the start tag. It ends on the node after the element.</param>
    /// <param name="page">The page.</param>
    /// <param name="drawing">The reader of drawing elements.</param>
    /// <returns>The shape.</returns>
    public static OdfDrawingItem Read(XmlReader reader, OdfPageContext page, OdfDrawingReader drawing)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(drawing);
        OdfPartContext part = page.Part;
        OdfShapeAttributes attributes = ShapeCommonReader.Read(reader, page);

        // The point is given before draw:transform, like the box.
        Size2D size = attributes.Box?.Size ?? default;
        double width = Math.Max(1, size.Width.Emu);
        double height = Math.Max(1, size.Height.Emu);
        bool hasPoint = TryReadPoint(reader, part, "caption-point-x", attributes, out double x);
        hasPoint &= TryReadPoint(reader, part, "caption-point-y", attributes, out double y);
        string? type = Property(attributes, "caption-type", OdfValueKind.Text);
        var shape = new AutoShape();
        if (type is "straight-line" or "angled-line" or "angled-connector-line")
        {
            part.Scope.Diagnostics.Report(DiagnosticDescriptors.CaptionOrMeasureConvertedToShapes, attributes.Location, deduplicationKey: "odf.caption");
            var geometry = PresetGeometry.Create(PresetShape.BorderCallout1);
            if (hasPoint)
            {
                (double fromX, double fromY) = LeaderStart(part, attributes, x, y, width, height);
                geometry = geometry
                    .WithAdjustment("adj1", Adjust(fromY / height))
                    .WithAdjustment("adj2", Adjust(fromX / width))
                    .WithAdjustment("adj3", Adjust(y / height))
                    .WithAdjustment("adj4", Adjust(x / width));
            }

            shape.Geometry = geometry;
        }
        else
        {
            if (type is not null)
            {
                OdfValueSupport.ReportInvalid(part.Scope, "draw:caption-type", attributes.Location);
            }

            PresetGeometry box = BasicShapeReader.Rectangle(OdfNamespaces.GetAttribute(reader, OdfNamespace.Draw, "corner-radius"), part, attributes, size);
            bool round = box.Preset == PresetShape.RoundRectangle;
            var geometry = PresetGeometry.Create(round ? PresetShape.WedgeRoundRectangleCallout : PresetShape.WedgeRectangleCallout);
            if (hasPoint)
            {
                geometry = geometry.WithAdjustment("adj1", Adjust((x / width) - 0.5)).WithAdjustment("adj2", Adjust((y / height) - 0.5));
            }

            shape.Geometry = round ? geometry.WithAdjustment("adj3", box.GetAdjustment("adj")) : geometry;
        }

        ShapeCommonReader.Apply(reader, shape, attributes, page, static r => IsMapped(r));
        drawing.ReadChildren(reader, shape, attributes, page);
        return OdfDrawingReader.CreateItem(shape, attributes);
    }

    // Where the leader leaves the box: draw:caption-escape along the edge that faces the point, draw:caption-gap away from it.
    private static (double X, double Y) LeaderStart(OdfPartContext part, OdfShapeAttributes attributes, double x, double y, double width, double height)
    {
        double gap = OdfLength.TryRead(Property(attributes, "caption-gap", OdfValueKind.Length), part.Scope, "draw:caption-gap", attributes.Location, out Length distance) ? distance.Emu : 0;
        bool horizontal = Property(attributes, "caption-escape-direction", OdfValueKind.Text) switch
        {
            "horizontal" => true,
            "vertical" => false,
            _ => x < 0 || x > width,
        };
        string? escape = Property(attributes, "caption-escape", OdfValueKind.Text);
        double along = horizontal ? height : width;
        double offset = OdfPercent.TryParse(escape, out Ratio ratio) ? ratio.Percent / 100 * along : OdfLength.TryParse(escape, out Length length) ? length.Emu : along / 2;
        return horizontal ? (x < width / 2 ? -gap : width + gap, offset) : (offset, y < height / 2 ? -gap : height + gap);
    }

    private static string? Property(OdfShapeAttributes attributes, string localName, OdfValueKind kind)
    {
        return attributes.Layers.TryResolve(new OdfPropertySpec(OdfPropertyGroup.Graphic, OdfNamespace.Draw, localName, kind), out OdfEmittedValue value) ? value.Value.Trim() : null;
    }

    private static bool TryReadPoint(XmlReader reader, OdfPartContext part, string localName, OdfShapeAttributes attributes, out double value)
    {
        bool read = OdfLength.TryRead(OdfNamespaces.GetAttribute(reader, OdfNamespace.Draw, localName), part.Scope, "draw:" + localName, attributes.Location, out Length length);
        value = length.Emu;
        return read;
    }

    private static long Adjust(double fraction)
    {
        return (long)Math.Round(Math.Clamp(fraction * 100_000, -MaxAdjustment, MaxAdjustment), MidpointRounding.AwayFromZero);
    }

    private static bool IsMapped(XmlReader reader)
    {
        return OdfNamespaces.Identify(reader.NamespaceURI) == OdfNamespace.Draw && reader.LocalName is "caption-point-x" or "caption-point-y" or "corner-radius";
    }
}
