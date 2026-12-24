// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Xml;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Odf.Slides;
using PowerSharp.Formats.Odf.Styles;
using PowerSharp.Formats.Odf.Values;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;

namespace PowerSharp.Formats.Odf.Shapes;

/// <summary>The attributes that every drawing element shares, as they were on its start tag (FR-ODP-110 to FR-ODP-113).</summary>
internal sealed record OdfShapeAttributes
{
    /// <summary>Gets the style names.</summary>
    public required OdfShapeStyleRefs Styles { get; init; }

    /// <summary>Gets the places the properties of the shape are looked for.</summary>
    public required OdfStyleLayers Layers { get; init; }

    /// <summary>Gets where the element is, or <see langword="null"/>.</summary>
    public DiagnosticLocation? Location { get; init; }

    /// <summary>Gets the name, or <see langword="null"/>.</summary>
    public string? Name { get; init; }

    /// <summary>Gets the layer, or <see langword="null"/>.</summary>
    public string? Layer { get; init; }

    /// <summary>Gets the paint order, or <see langword="null"/>.</summary>
    public int? ZIndex { get; init; }

    /// <summary>Gets the shape ID that PowerSharp wrote (<c>ps:shape-id</c>), or <see langword="null"/>.</summary>
    public uint? ShapeId { get; init; }

    /// <summary>Gets a value indicating whether a master page marks the element as one of its layout (<c>ps:layout-shape</c>).</summary>
    public bool IsLayoutShape { get; init; }

    /// <summary>Gets the box before <c>draw:transform</c>, or <see langword="null"/> when the element has no valid size.</summary>
    public Rect2D? Box { get; init; }

    /// <summary>Gets the map of <c>draw:transform</c>, or <see langword="null"/>.</summary>
    public OdfTransform? Transform { get; init; }

    /// <summary>Gets the placeholder the element is, or <see langword="null"/>.</summary>
    public OdfPlaceholderFrame? Placeholder { get; init; }

    /// <summary>Gets the placeholder of the model that PowerSharp wrote the element for (<c>ps:placeholder</c>, FR-ODP-089), or <see langword="null"/>.</summary>
    public Placeholder? Marker { get; init; }

    /// <summary>Gets the place of the shape among those of its master or layout (<c>ps:order</c>, FR-ODP-089), or <see langword="null"/>.</summary>
    public int? Order { get; init; }
}

/// <summary>Reads what the drawing elements have in common and applies it to a shape (FR-ODP-110 to FR-ODP-113).</summary>
internal static class ShapeCommonReader
{
    /// <summary>Reads the shared attributes of the element the reader is on.</summary>
    /// <param name="reader">The reader, on the start tag. It is not moved.</param>
    /// <param name="page">The page.</param>
    /// <returns>The attributes.</returns>
    public static OdfShapeAttributes Read(XmlReader reader, OdfPageContext page)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(page);
        OdfPartContext part = page.Part;
        DiagnosticLocation? location = part.Locate(reader);
        var styles = new OdfShapeStyleRefs(
            OdfNamespaces.GetAttribute(reader, OdfNamespace.Presentation, "style-name"),
            OdfNamespaces.GetAttribute(reader, OdfNamespace.Draw, "style-name"),
            OdfNamespaces.GetAttribute(reader, OdfNamespace.Draw, "text-style-name"),
            part.Source,
            location);

        Rect2D? box = ReadBox(reader, part, location);
        OdfTransform? transform = null;
        if (OdfNamespaces.GetAttribute(reader, OdfNamespace.Draw, "transform") is { } text && !string.IsNullOrWhiteSpace(text))
        {
            if (OdfTransform.TryRead(text, out OdfTransform read))
            {
                transform = read;
            }
            else
            {
                OdfValueSupport.ReportInvalid(part.Scope, "draw:transform", location);
            }
        }

        int? zIndex = OdfNumber.TryReadInt32(OdfNamespaces.GetAttribute(reader, OdfNamespace.Draw, "z-index"), part.Scope, "draw:z-index", location, out int z) ? z : null;
        uint? shapeId = null;
        bool layoutShape = false;
        int? order = null;
        Placeholder? marker = null;
        if (part.Document.Options.UseRoundTripMarkers)
        {
            if (OdfNumber.TryParseInt64(OdfNamespaces.GetAttribute(reader, OdfNamespace.PowerSharp, "shape-id"), out long id) && id is > 0 and <= uint.MaxValue)
            {
                shapeId = (uint)id;
            }

            layoutShape = OdfBoolean.TryParse(OdfNamespaces.GetAttribute(reader, OdfNamespace.PowerSharp, "layout-shape"), out bool marked) && marked;
            order = OdfNumber.TryParseInt64(OdfNamespaces.GetAttribute(reader, OdfNamespace.PowerSharp, "order"), out long place) && place is >= 0 and <= int.MaxValue ? (int)place : null;
            marker = PlaceholderMarker.Parse(OdfNamespaces.GetAttribute(reader, OdfNamespace.PowerSharp, "placeholder"));
        }

        // A turned frame has a position of its own, whatever the flag says.
        OdfPlaceholderFrame? placeholder = PlaceholderReader.Read(reader, part, styles, transform is null ? box : null);
        return new OdfShapeAttributes
        {
            Styles = styles,
            Layers = part.Document.ShapeStyles.ResolveLayers(styles),
            Location = location,
            Name = OdfNamespaces.GetAttribute(reader, OdfNamespace.Draw, "name"),
            Layer = OdfNamespaces.GetAttribute(reader, OdfNamespace.Draw, "layer"),
            ZIndex = zIndex,
            ShapeId = shapeId,
            IsLayoutShape = layoutShape,
            Order = order,
            Marker = marker,
            Box = box,
            Transform = transform,
            Placeholder = placeholder is not null && transform is not null ? placeholder with { UserTransformed = true } : placeholder,
        };
    }

    /// <summary>
    /// Applies the shared attributes to the shape of the element the reader is on: name, position, style names, layer and identifier, and keeps the attributes
    /// that nothing maps.
    /// </summary>
    /// <param name="reader">The reader, still on the start tag. It is not moved.</param>
    /// <param name="shape">The detached shape.</param>
    /// <param name="attributes">What <see cref="Read"/> returned.</param>
    /// <param name="page">The page.</param>
    /// <param name="isMapped">Tells for the attribute the reader is on whether the reader of the element maps it, or <see langword="null"/>.</param>
    /// <param name="position">Whether the box of the element is the box of the shape; a line or a connector has its own.</param>
    public static void Apply(XmlReader reader, Shape shape, OdfShapeAttributes attributes, OdfPageContext page, Func<XmlReader, bool>? isMapped = null, bool position = true)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(shape);
        ArgumentNullException.ThrowIfNull(attributes);
        ArgumentNullException.ThrowIfNull(page);
        bool keepTransform = false;
        if (position)
        {
            shape.DeclaredTransform = Place(attributes, page.Part, out keepTransform);
        }

        Capture(reader, shape, page, keepTransform, isMapped);
        ApplyValues(shape, attributes, page);
        page.RegisterShape(reader, shape);
    }

    /// <summary>Keeps the style names of the element the reader is on and the attributes that nothing maps.</summary>
    /// <param name="reader">The reader, on the start tag. It is not moved.</param>
    /// <param name="target">The shape, or a node that holds the attributes until the shape is known.</param>
    /// <param name="page">The page.</param>
    /// <param name="keepTransform">Whether <c>draw:transform</c> has more than the model holds.</param>
    /// <param name="isMapped">Tells for the attribute the reader is on whether the reader of the element maps it, or <see langword="null"/>.</param>
    public static void Capture(XmlReader reader, Shape target, OdfPageContext page, bool keepTransform, Func<XmlReader, bool>? isMapped = null)
    {
        ArgumentNullException.ThrowIfNull(page);
        _ = page.Part.Names.RecordFrom(reader, target);
        _ = page.Part.Capture.CaptureAttributes(reader, target, r => IsShared(r, keepTransform) || PlaceholderReader.IsMapped(r) || (isMapped is not null && isMapped(r)));
    }

    /// <summary>Applies the values that need no reader: name, identifier, layer and format.</summary>
    /// <param name="shape">The detached shape, after <see cref="Capture"/>.</param>
    /// <param name="attributes">What <see cref="Read"/> returned.</param>
    /// <param name="page">The page.</param>
    public static void ApplyValues(Shape shape, OdfShapeAttributes attributes, OdfPageContext page)
    {
        ArgumentNullException.ThrowIfNull(shape);
        ArgumentNullException.ThrowIfNull(attributes);
        ArgumentNullException.ThrowIfNull(page);
        if (attributes.Name is { Length: > 0 } name)
        {
            shape.Name = name;
        }

        if (attributes.ShapeId is { } id)
        {
            shape.SetIdFromFile(id);
        }

        page.Layers.Apply(shape, attributes.Layer, page.Part.Names);
        OdfDrawingReader.Format(shape, attributes, page);
    }

    /// <summary>Gives the declared position of a box under a <c>draw:transform</c>, reporting a dropped skew (PS2317).</summary>
    /// <param name="attributes">The attributes.</param>
    /// <param name="part">The part.</param>
    /// <param name="keepOriginal">Whether the original transform has more than the model holds and must be preserved.</param>
    /// <returns>The transform, or <see langword="null"/> when the element has no valid box.</returns>
    public static DeclaredTransform? Place(OdfShapeAttributes attributes, OdfPartContext part, out bool keepOriginal)
    {
        ArgumentNullException.ThrowIfNull(attributes);
        ArgumentNullException.ThrowIfNull(part);
        keepOriginal = false;
        if (attributes.Box is not { } box)
        {
            return null;
        }

        if (attributes.Transform is { } transform)
        {
            if (transform.TryDecompose(box, out DeclaredTransform result, out bool skewed))
            {
                if (skewed)
                {
                    keepOriginal = true;
                    part.Document.Losses.Report(DiagnosticDescriptors.TransformSkewDropped, attributes.Location, deduplicationKey: "odf.transform.skew");
                }

                return result;
            }

            keepOriginal = true;
            OdfValueSupport.ReportInvalid(part.Scope, "draw:transform", attributes.Location);
        }

        return new DeclaredTransform(box.Location, box.Size, null, null, null);
    }

    /// <summary>Reads a child that every drawing element can have: <c>svg:title</c> and <c>svg:desc</c> (FR-ODP-111).</summary>
    /// <param name="reader">The reader, on the start tag of the child. It ends on the node after the element when the method returns <see langword="true"/>.</param>
    /// <param name="shape">The shape of the element.</param>
    /// <returns><see langword="true"/> when the child was read.</returns>
    public static bool TryReadChild(XmlReader reader, Shape shape)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(shape);
        if (OdfNamespaces.IsElement(reader, OdfNamespace.Svg, "title"))
        {
            shape.AltTextTitle = ReadText(reader);
            return true;
        }

        if (OdfNamespaces.IsElement(reader, OdfNamespace.Svg, "desc"))
        {
            shape.AltText = ReadText(reader);
            return true;
        }

        return false;
    }

    /// <summary>Reads a coordinate attribute, reporting one that the model cannot hold (PS2308).</summary>
    /// <param name="reader">The reader, on the element.</param>
    /// <param name="part">The part.</param>
    /// <param name="localName">The local name in the <c>svg:</c> namespace.</param>
    /// <param name="location">Where the element is, or <see langword="null"/>.</param>
    /// <param name="value">The coordinate.</param>
    /// <returns><see langword="true"/> when the attribute is present and valid.</returns>
    public static bool TryReadCoordinate(XmlReader reader, OdfPartContext part, string localName, DiagnosticLocation? location, out Length value)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(part);
        if (!OdfLength.TryRead(OdfNamespaces.GetAttribute(reader, OdfNamespace.Svg, localName), part.Scope, "svg:" + localName, location, out value))
        {
            return false;
        }

        if (value.IsCoordinate)
        {
            return true;
        }

        OdfValueSupport.ReportInvalid(part.Scope, "svg:" + localName, location);
        value = default;
        return false;
    }

    private static string? ReadText(XmlReader reader)
    {
        string text = reader.IsEmptyElement ? string.Empty : string.Concat(ReadParts(reader));
        if (reader.NodeType is XmlNodeType.EndElement or XmlNodeType.Element)
        {
            _ = reader.Read();
        }

        return text.Length == 0 ? null : text;
    }

    // The character data of an element with text content; an element inside it, which the schema does not allow, is skipped.
    private static List<string> ReadParts(XmlReader reader)
    {
        var parts = new List<string>();
        int depth = reader.Depth;
        _ = reader.Read();
        while (!reader.EOF && !(reader.NodeType == XmlNodeType.EndElement && reader.Depth == depth))
        {
            if (reader.NodeType == XmlNodeType.Element)
            {
                reader.Skip();
                continue;
            }

            if (reader.NodeType is XmlNodeType.Text or XmlNodeType.CDATA or XmlNodeType.SignificantWhitespace or XmlNodeType.Whitespace)
            {
                parts.Add(reader.Value);
            }

            _ = reader.Read();
        }

        return parts;
    }

    private static Rect2D? ReadBox(XmlReader reader, OdfPartContext part, DiagnosticLocation? location)
    {
        _ = TryReadCoordinate(reader, part, "x", location, out Length x);
        _ = TryReadCoordinate(reader, part, "y", location, out Length y);
        bool hasWidth = TryReadCoordinate(reader, part, "width", location, out Length width);
        bool hasHeight = TryReadCoordinate(reader, part, "height", location, out Length height);
        if (!hasWidth || !hasHeight)
        {
            return null;
        }

        if (width < Length.Zero || height < Length.Zero)
        {
            OdfValueSupport.ReportInvalid(part.Scope, width < Length.Zero ? "svg:width" : "svg:height", location);
            return null;
        }

        return new Rect2D(x, y, width, height);
    }

    private static bool IsShared(XmlReader reader, bool keepTransform)
    {
        switch (OdfNamespaces.Identify(reader.NamespaceURI))
        {
            case OdfNamespace.Svg:
                return reader.LocalName is "x" or "y" or "width" or "height";
            case OdfNamespace.Draw:
                return reader.LocalName is "name" or "style-name" or "text-style-name" or "class-names" or "layer" or "z-index" or "id" || (!keepTransform && reader.LocalName == "transform");
            case OdfNamespace.Presentation:
                return reader.LocalName == "class-names";
            case OdfNamespace.PowerSharp:
                return reader.LocalName is "shape-id" or "layout-shape" or "placeholder" or "order";
            case OdfNamespace.Xml:
                return reader.LocalName == "id";
            default:
                return false;
        }
    }
}
