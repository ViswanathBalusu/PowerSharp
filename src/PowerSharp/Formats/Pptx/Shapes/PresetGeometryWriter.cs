// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Xml;
using PowerSharp.Primitives.Values;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Formats.Pptx.Shapes;

/// <summary>
/// Writes <c>a:prstGeom</c> (<c>CT_PresetGeometry2D</c>, ECMA-376 Part 1 section 20.1.9.18) from <see cref="PresetGeometry"/>, the counterpart of <see cref="PresetGeometryReader"/> (spec 09 section 3.5,
/// SR-SHP-050, SR-SHP-051, FR-SHP-083, FR-SHP-087).
/// </summary>
/// <remarks>
/// <para>
/// <b>Preset.</b> <c>prst</c> is the token of the preset; for <see cref="PresetShape.Unknown"/> it is the raw token that was read, written back unchanged (FR-SHP-087), and <c>rect</c>, which an unknown
/// preset is evaluated as, when it has none (<see cref="PresetGeometry.Token"/>).
/// </para>
/// <para>
/// <b>Adjust values.</b> <c>a:avLst</c> is always written, as PowerPoint writes it, and holds one <c>a:gd</c> for each declared adjust value, in order, and no other: a value that was never declared is not
/// written, so that it keeps its default (SR-SHP-050). A value set through the API (<see cref="PresetGeometry.WithAdjustment"/>) has the formula <c>val N</c> and is written as such; a formula that was read
/// is written as the text of the file as long as it is unchanged (<see cref="GuideFormula.Text"/>, SR-SHP-051, FR-SHP-122).
/// </para>
/// <para>
/// <b>Preserved content.</b> What the reader kept (<see cref="PresetGeometryRead.Preserved"/>, <see cref="PresetGeometryRead.AdjustmentListPreserved"/>, held in <see cref="ShapeGeometryTable"/>) goes back in
/// place: the attributes behind <c>prst</c> or the list's own, and the children at the anchors of the read, among the generated <c>a:avLst</c> and <c>a:gd</c> (FR-SHP-028). A payload that the shape does not
/// hold any more is left out.
/// </para>
/// <para>
/// <b>Wiring.</b> <see cref="Write(ShapeWriteServices, Shape)"/> has the shape of <see cref="ShapeChildWriter"/>: the writer of the content of <c>p:spPr</c> (chapter 10) calls it after <c>a:xfrm</c>, and
/// falls through to the writer of custom geometry when it returns <see langword="false"/>.
/// </para>
/// </remarks>
internal static class PresetGeometryWriter
{
    private static readonly PptxAttributeOrder s_geometryOrder = new("prst");
    private static readonly PptxAttributeOrder s_guideOrder = new("name", "fmla");

    /// <summary>Writes the preset geometry of a shape, when it has one.</summary>
    /// <param name="services">The services of the write.</param>
    /// <param name="shape">The shape.</param>
    /// <returns><see langword="true"/> when <c>a:prstGeom</c> was written; <see langword="false"/> when the shape has no preset geometry (none, or custom geometry), before anything was written.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> or <paramref name="shape"/> is <see langword="null"/>.</exception>
    public static bool Write(ShapeWriteServices services, Shape shape)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(shape);
        if (services.State.Geometries?.Get(shape) is not PresetGeometry geometry)
        {
            return false;
        }

        Write(services, shape, geometry);
        return true;
    }

    /// <summary>Writes <c>a:prstGeom</c> for a geometry, with what the read of the shape kept for it.</summary>
    /// <param name="services">The services of the write.</param>
    /// <param name="shape">The shape that holds the geometry, whose payloads the read recorded.</param>
    /// <param name="geometry">The geometry.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public static void Write(ShapeWriteServices services, Shape shape, PresetGeometry geometry)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(shape);
        ArgumentNullException.ThrowIfNull(geometry);
        ShapeGeometryTable.Entry? entry = null;
        _ = services.State.Geometries?.TryGetEntry(shape, out entry);

        PptxXmlWriter writer = services.Writer;
        writer.StartElement("a", "prstGeom", s_geometryOrder);
        writer.WriteAttribute("prst", Encode(geometry.Token));
        List<PreservedPayload> kept = ShapeWriteServices.Resolve(shape, entry?.Preserved);
        services.WriteAttributes(kept);
        var children = new PreservedChildWriter(services, kept);
        children.Before(0, counting: true);
        WriteList(services, shape, geometry, entry);
        children.After(counting: true);
        children.Finish();
        writer.EndElement();
    }

    private static void WriteList(ShapeWriteServices services, Shape shape, PresetGeometry geometry, ShapeGeometryTable.Entry? entry)
    {
        PptxXmlWriter writer = services.Writer;
        writer.StartElement("a", "avLst");
        List<PreservedPayload> kept = ShapeWriteServices.Resolve(shape, entry?.AdjustmentListPreserved);
        services.WriteAttributes(kept);
        var guides = new PreservedChildWriter(services, kept);
        var content = new GeometryElementContent(services, shape, GeometryElementContent.Preset);
        foreach (GeometryGuide guide in geometry.Adjustments)
        {
            guides.Before(0, counting: true);
            writer.StartElement("a", "gd", s_guideOrder);
            writer.WriteAttribute("name", Encode(guide.Name));
            writer.WriteAttribute("fmla", guide.Formula.Text);
            content.WriteGuide(GeometryElementContent.Preset + "/avLst", guide.Name);
            writer.EndElement();
            guides.After(counting: true);
        }

        guides.Finish();
        writer.EndElement();
    }

    // A name or a token is written as it is, which is how the reader takes it; only a character that XML 1.0 forbids (a name made through the API) is escaped, the way the xstring of chapter 04 does.
    // CustomGeometryWriter writes its names the same way.
    internal static string Encode(string value)
    {
        for (int i = 0; i < value.Length; i++)
        {
            char c = value[i];
            if (char.IsHighSurrogate(c) && i + 1 < value.Length && XmlConvert.IsXmlSurrogatePair(value[i + 1], c))
            {
                i++;
            }
            else if (!XmlConvert.IsXmlChar(c))
            {
                return OoxmlValues.EncodeXstring(value);
            }
        }

        return value;
    }
}
