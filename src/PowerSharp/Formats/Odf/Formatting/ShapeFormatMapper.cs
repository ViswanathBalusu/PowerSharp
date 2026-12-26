// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Formats.Odf.Masters;
using PowerSharp.Formats.Odf.Shapes;
using PowerSharp.Formats.Odf.Styles;
using PowerSharp.Formats.Odf.Text;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Formatting;
using PowerSharp.Objects;
using PowerSharp.Pictures;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.Formats.Odf.Formatting;

/// <summary>Applies the graphic properties of an element to its shape (FR-ODP-160 to FR-ODP-175).</summary>
/// <remarks>
/// A shape that is not a placeholder has nothing in the model to inherit from, so everything its styles resolve to is declared. A placeholder of a slide
/// declares a fill, a line or effects only when one of their properties differs from the outline style of its master page (FR-ODP-053), and a setting of the
/// text area only when that setting differs. Placeholders of a master page declare everything, because that is what the slides inherit.
/// </remarks>
internal static class ShapeFormatMapper
{
    private static readonly string[] s_displayProperties =
    [
        "draw-aspect", "ole-draw-aspect", "visible-area-left", "visible-area-top", "visible-area-width", "visible-area-height",
        "frame-display-border", "frame-display-scrollbar", "frame-margin-horizontal", "frame-margin-vertical",
    ];

    /// <summary>Applies the fill, the line, the effects, the decorative mark and the display properties.</summary>
    /// <param name="shape">The shape, with its position.</param>
    /// <param name="attributes">The attributes of the element.</param>
    /// <param name="page">The page.</param>
    public static void Apply(Shape shape, OdfShapeAttributes attributes, OdfPageContext page)
    {
        ArgumentNullException.ThrowIfNull(shape);
        ArgumentNullException.ThrowIfNull(attributes);
        ArgumentNullException.ThrowIfNull(page);
        OdfPropertyReader properties = CreateReader(attributes, page, null);
        ShapeFormat? format = shape switch
        {
            AutoShape auto => auto.Format,
            Connector connector => connector.Format,
            PictureFrame picture => picture.Format,
            _ => null,
        };
        if (format is not null)
        {
            OdfEmittedProperties? declared = Declared(attributes, page);
            void Preserve(OdfStyleElement element)
            {
                OdfResourcePreservation.Preserve(page.Part, shape, element);
            }

            if (shape is not Connector && (declared is null || Has(declared, IsFill)))
            {
                format.Fill = new OdfFillMapper(page.Part.Document).Map(
                    attributes.Layers, OdfPropertyGroup.Graphic, page.Part.Source, attributes.Location, shape.DeclaredTransform?.Extent, Preserve);
                if (shape is AutoShape auto
                    && (properties.GetBoolean(OdfNamespace.Draw, "fill-use-slide-background") ?? properties.GetBoolean(OdfNamespace.Loext, "fill-use-slide-background")) == true)
                {
                    auto.UseBackgroundFill = true;
                }
            }

            if (declared is null || Has(declared, IsStroke))
            {
                format.Line = OdfStrokeMapper.Map(properties, Preserve);
            }

            if (declared is null || Has(declared, IsEffect))
            {
                // Without effects of its own a placeholder that differs has none, whatever the master has.
                format.Effects = OdfEffectMapper.Map(properties) ?? (declared is null ? null : EffectList.Empty);
            }
        }

        if ((properties.GetBoolean(OdfNamespace.Draw, "decorative") ?? properties.GetBoolean(OdfNamespace.Loext, "decorative")) == true)
        {
            shape.IsDecorative = true;
        }

        ApplyDisplay(shape, properties, page);
    }

    /// <summary>Applies the text-area properties to the text body of a shape.</summary>
    /// <param name="body">The text body, detached.</param>
    /// <param name="shape">The shape it is for.</param>
    /// <param name="attributes">The attributes of the element.</param>
    /// <param name="page">The page.</param>
    public static void ApplyText(TextBody body, Shape shape, OdfShapeAttributes attributes, OdfPageContext page)
    {
        ArgumentNullException.ThrowIfNull(body);
        ArgumentNullException.ThrowIfNull(shape);
        ArgumentNullException.ThrowIfNull(attributes);
        ArgumentNullException.ThrowIfNull(page);
        OdfEmittedProperties? declared = Declared(attributes, page);
        TextAreaMapper.Apply(
            CreateReader(attributes, page, declared),
            declared is null || Has(declared, IsFit) ? CreateReader(attributes, page, null) : null,
            body.Properties,
            attributes.Placeholder is not null || shape is AutoShape { IsTextBox: true });
        page.Part.InlineImages.Complete(body, shape, page);
        WindowFontColor.Apply(body, (shape as AutoShape)?.Format.Fill);
        body.MarkLayoutClean();
    }

    private static OdfPropertyReader CreateReader(OdfShapeAttributes attributes, OdfPageContext page, OdfEmittedProperties? declared)
    {
        return new OdfPropertyReader(page.Part.Document, attributes.Layers, OdfPropertyGroup.Graphic, page.Part.Source, attributes.Location, declared);
    }

    // The properties that a placeholder of a slide has beyond its master, or null when everything is declared.
    private static OdfEmittedProperties? Declared(OdfShapeAttributes attributes, OdfPageContext page)
    {
        return attributes.Placeholder is { } placeholder && !page.IsMaster
            ? page.Part.Document.ShapeStyles.EmitPlaceholder(attributes.Styles, OutlineStyleMapper.StylesOf(page.MasterPage.Name, placeholder.Class))
            : null;
    }

    private static bool Has(OdfEmittedProperties declared, Func<OdfPropertySpec, bool> isMember)
    {
        foreach (OdfEmittedValue value in declared.Values)
        {
            if (isMember(value.Property))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsFill(OdfPropertySpec property)
    {
        return property.LocalName.StartsWith("fill", StringComparison.Ordinal)
            || property.LocalName is "opacity" or "opacity-name" or "gradient-step-count" or "repeat" or "tile-repeat-offset";
    }

    private static bool IsStroke(OdfPropertySpec property)
    {
        return property.LocalName.StartsWith("stroke", StringComparison.Ordinal) || property.LocalName.StartsWith("marker", StringComparison.Ordinal);
    }

    private static bool IsEffect(OdfPropertySpec property)
    {
        return property.LocalName.StartsWith("shadow", StringComparison.Ordinal)
            || property.LocalName.StartsWith("glow", StringComparison.Ordinal)
            || property.LocalName.StartsWith("softedge", StringComparison.Ordinal);
    }

    private static bool IsFit(OdfPropertySpec property)
    {
        return property.LocalName is "auto-grow-height" or "auto-grow-width" or "fit-to-size" or "shrink-to-fit";
    }

    // How an object shows itself has no place in the model but "as an icon", so the properties are kept (FR-ODP-175).
    private static void ApplyDisplay(Shape shape, OdfPropertyReader properties, OdfPageContext page)
    {
        List<OdfStyleAttribute>? kept = null;
        foreach (string name in s_displayProperties)
        {
            if (properties.Get(OdfNamespace.Draw, name) is { } value)
            {
                (kept ??= []).Add(new OdfStyleAttribute(OdfNamespace.Draw, OdfNamespaces.UriOf(OdfNamespace.Draw)!, name, "draw", value));
            }
        }

        if (kept is null)
        {
            return;
        }

        OdfResourcePreservation.Preserve(page.Part, shape, new OdfStyleElement(OdfNamespaces.UriOf(OdfNamespace.Style)!, "graphic-properties", "style", kept, [], string.Empty));
        if (shape is OleObjectFrame frame && (properties.Get(OdfNamespace.Draw, "draw-aspect") == "icon" || properties.Get(OdfNamespace.Draw, "ole-draw-aspect") == "4"))
        {
            // 4 is DVASPECT_ICON of OLE.
            frame.DisplayAsIcon = true;
        }
    }
}
