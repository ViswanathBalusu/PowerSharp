// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Xml;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Odf.Formatting;
using PowerSharp.Formats.Odf.Geometry;
using PowerSharp.Formats.Odf.Slides;
using PowerSharp.Formats.Odf.Styles;
using PowerSharp.Formats.Odf.Tables;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Formats.Odf.Shapes;

/// <summary>
/// Reads <c>draw:custom-shape</c> (S23.06): a shape with a preset where the type names one that draws the same, with custom geometry from its enhanced path
/// otherwise, or with a text warp for fontwork.
/// </summary>
/// <remarks>
/// The <c>draw:enhanced-geometry</c> is preserved when the model does not hold all of it: a path used in place of a preset or an unknown name (FR-ODP-141), stretch
/// points, fontwork and extrusion.
/// </remarks>
internal static class CustomShapeReader
{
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
        OdfShapeAttributes attributes = ShapeCommonReader.Read(reader, page);
        var shape = new AutoShape
        {
            Geometry = PresetGeometry.Create(PresetShape.Rectangle),
            IsTextBox = page.Part.Document.Options.UseRoundTripMarkers && OdfNamespaces.GetAttribute(reader, OdfNamespace.PowerSharp, "text-box") == "true",
        };
        ShapeCommonReader.Apply(reader, shape, attributes, page, static r => r.LocalName == "engine" && OdfNamespaces.Identify(r.NamespaceURI) == OdfNamespace.Draw);
        EnhancedGeometry? source = null;
        drawing.ReadChildren(
            reader,
            shape,
            attributes,
            page,
            child =>
            {
                if (source is not null || !OdfNamespaces.IsElement(child, OdfNamespace.Draw, "enhanced-geometry"))
                {
                    return false;
                }

                Primitives.Diagnostics.DiagnosticLocation? location = page.Part.Locate(child);
                source = EnhancedGeometry.Read(OdfStyleElement.Read(child, page.Part.Scope), page.Part.Document, location);
                return true;
            },
            () => source is null ? null : ApplyGeometry(source, shape, page));
        if (source is not null && shape.TextBody is { } body)
        {
            EnhancedGeometryExtras.ApplyTextRotation(source, body);
        }

        if (source is not null)
        {
            CustomShapeResolution resolution = Resolve(source, shape);
            if (source.IsTextPath)
            {
                FontworkMapper.Apply(shape, resolution.Warp, source);
                if (FontworkMapper.IsApproximated(source))
                {
                    page.Part.Document.Losses.Report(DiagnosticDescriptors.TextPictureOrFieldFeatureApproximated, deduplicationKey: "odf.fontwork.mode");
                }
            }
        }

        return OdfDrawingReader.CreateItem(shape, attributes);
    }

    // Before the glue points of the shape are matched with the sites of its geometry.
    private static List<(double X, double Y)>? ApplyGeometry(EnhancedGeometry source, AutoShape shape, OdfPageContext page)
    {
        CustomShapeResolution resolution = Resolve(source, shape);
        OdfReadContext document = page.Part.Document;
        Size2D size = shape.DeclaredTransform?.Extent ?? default;
        bool preserve = false;
        if (!resolution.IsKnown)
        {
            page.Part.Document.Losses.Report(DiagnosticDescriptors.UnknownCustomShapeType, source.Location, deduplicationKey: "odf.shape.type");
            preserve = true;
        }

        bool isFontwork = source.IsTextPath;
        CustomGeometry? custom = null;
        if (!isFontwork && (!resolution.IsExact || resolution.Preset is null))
        {
            custom = EnhancedGeometryBuilder.Build(source, size.Width, size.Height, HasPaint(shape.Format.Line?.Fill), HasPaint(shape.Format.Fill), document);
            preserve |= source.Type is not (null or "non-primitive") || custom is null;
        }

        shape.Geometry = custom is not null ? custom : resolution.Preset ?? PresetGeometry.Create(PresetShape.Rectangle);
        EnhancedGeometryExtras.ApplyMirror(source, shape);
        bool extruded = ExtrusionMapper.Apply(source, shape.Format);
        if (preserve || isFontwork || extruded || (custom is not null && (source.StretchX ?? source.StretchY) is not null))
        {
            OdfResourcePreservation.Preserve(page.Part, shape, source.Element);
        }

        return EnhancedGeometryExtras.ReadGluePlaces(source, size.Width, size.Height, document);
    }

    private static CustomShapeResolution Resolve(EnhancedGeometry source, AutoShape shape)
    {
        Size2D size = shape.DeclaredTransform?.Extent ?? default;
        return CustomShapeTypeResolver.Resolve(source.Type, source.Modifiers, size.Width, size.Height);
    }

    private static bool HasPaint(Fill? fill)
    {
        return fill is not null and not NoFill;
    }
}
