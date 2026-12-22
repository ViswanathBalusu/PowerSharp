// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Xml;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Values;
using PowerSharp.Shapes;

namespace PowerSharp.Formats.Pptx.Shapes;

/// <summary>
/// Writes the non-visual properties of a shape element, the counterpart of <see cref="NonVisualPropertiesReader"/> (spec 09 sections 3.4 and 5.2): the container
/// (<c>p:nvSpPr</c> and its kin) with <c>p:cNvPr</c>, the kind-specific properties with their lock element (<see cref="LockWriter"/>) and connection ends, and
/// <c>p:nvPr</c> with the placeholder marker.
/// </summary>
/// <remarks>
/// <para>
/// <c>cNvPr@id</c> and <c>cNvPr@name</c> are always written, an empty name included (SR-SHP-036); <c>descr</c> and <c>title</c> when the shape has them. A boolean attribute
/// (<c>hidden</c>, <c>txBox</c>, <c>isPhoto</c>, <c>userDrawn</c>) is written when it is true, or when the file had it (<see cref="NonVisualPreservation.DeclaredAttributes"/>),
/// so a default is left out unless it was read (FR-SHP-008). The creation ID and the decorative flag go into the extension list of <c>p:cNvPr</c> through the rows of
/// <see cref="NonVisualPropertiesReader.CommonPropertiesExtensionHandler"/>, in the order of the read (FR-SHP-028).
/// </para>
/// <para>
/// What the read kept (<see cref="NonVisualPreservation"/>) goes back inside the element it came from. Hyperlinks are written with
/// <see cref="ShapeTreeWriteSeams.Hyperlinks"/>; a shape with a hyperlink cannot be written without one.
/// </para>
/// </remarks>
internal static class NonVisualPropertiesWriter
{
    private const string P = PptxNames.PresentationMl;
    private const string P14 = "http://schemas.microsoft.com/office/powerpoint/2010/main";
    private const string A = PptxNames.DrawingMl;
    private const string A16 = "http://schemas.microsoft.com/office/drawing/2014/main";
    private const string Adec = "http://schemas.microsoft.com/office/drawing/2017/decorative";
    private const string CNvPr = "cNvPr";
    private const string NvPr = "nvPr";

    private static readonly PptxAttributeOrder s_commonOrder = new("id", "name", "descr", "hidden", "title");
    private static readonly PptxAttributeOrder s_textBoxOrder = new("txBox");
    private static readonly PptxAttributeOrder s_pictureOrder = new("preferRelativeResize");
    private static readonly PptxAttributeOrder s_noAttributes = new();
    private static readonly PptxAttributeOrder s_connectionOrder = new("id", "idx");
    private static readonly PptxAttributeOrder s_applicationOrder = new("isPhoto", "userDrawn");
    private static readonly (string, string)[] s_hyperlinkSlots = [(A, "hlinkClick"), (A, "hlinkHover")];

    /// <summary>Writes the non-visual container of a shape element.</summary>
    /// <param name="services">The services of the write.</param>
    /// <param name="kind">The kind of the shape element.</param>
    /// <param name="shape">The shape.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="kind"/> has no non-visual container (<see cref="ShapeElementKind.SpTree"/>).</exception>
    /// <exception cref="InvalidOperationException">The shape has a hyperlink and <see cref="ShapeTreeWriteSeams.Hyperlinks"/> is <see langword="null"/>.</exception>
    public static void Write(ShapeWriteServices services, ShapeElementKind kind, Shape shape)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(shape);
        (string container, string properties) = kind switch
        {
            ShapeElementKind.Sp => ("nvSpPr", "cNvSpPr"),
            ShapeElementKind.GrpSp => ("nvGrpSpPr", "cNvGrpSpPr"),
            ShapeElementKind.CxnSp => ("nvCxnSpPr", "cNvCxnSpPr"),
            ShapeElementKind.GraphicFrame => ("nvGraphicFramePr", "cNvGraphicFramePr"),
            ShapeElementKind.Pic => ("nvPicPr", "cNvPicPr"),
            ShapeElementKind.ContentPart => ("nvContentPartPr", "cNvContentPartPr"),
            _ => throw new ArgumentException("The element kind " + kind + " has no non-visual container.", nameof(kind)),
        };
        string prefix = kind == ShapeElementKind.ContentPart ? "p14" : "p";
        string containerNamespace = kind == ShapeElementKind.ContentPart ? P14 : P;
        NonVisualPreservation? kept = services.GetNonVisual(shape);
        PptxXmlWriter writer = services.Writer;
        writer.StartElement(prefix, container, s_noAttributes);
        List<PreservedPayload> own = ShapeWriteServices.Resolve(shape, kept?.Container);
        services.WriteAttributes(own);
        var children = new PreservedChildWriter(services, own);

        children.Before(0, counting: true);
        WriteCommonProperties(services, prefix, containerNamespace, shape, kept);
        children.After(counting: true);

        children.Before(0, counting: true);
        WriteShapeProperties(services, prefix, containerNamespace, properties, kind, shape, kept);
        children.After(counting: true);

        children.Before(0, counting: true);
        WriteApplicationProperties(services, prefix, containerNamespace, shape, kept);
        children.After(counting: true);

        children.Finish();
        writer.EndElement();
    }

    /// <summary>Writes the content of the creation-ID extension of <c>p:cNvPr</c>, <c>a16:creationId</c> (SR-SHP-021): the write delegate of its extension row.</summary>
    /// <param name="writer">The writer, inside the <c>a:ext</c> element.</param>
    /// <param name="owner">The shape.</param>
    internal static void WriteCreationId(PptxXmlWriter writer, object owner)
    {
        if (owner is not Shape { CreationId: { } id })
        {
            return;
        }

        Span<char> buffer = stackalloc char[64];
        _ = OoxmlValues.TryFormatGuid(id, buffer, out int written);
        XmlWriter xml = writer.Writer;
        xml.WriteStartElement("a16", "creationId", A16);
        xml.WriteStartAttribute("id");
        xml.WriteString(buffer[..written].ToString());
        xml.WriteEndAttribute();
        xml.WriteEndElement();
    }

    /// <summary>Returns whether a shape has a creation ID to write: the presence delegate of its extension row.</summary>
    /// <param name="owner">The shape.</param>
    /// <returns><see langword="true"/> when <see cref="Shape.CreationId"/> is set.</returns>
    internal static bool HasCreationId(object owner)
    {
        return owner is Shape { CreationId: not null };
    }

    /// <summary>Writes the content of the decorative extension of <c>p:cNvPr</c>, <c>adec:decorative</c> with its value as declared (SR-SHP-022).</summary>
    /// <param name="writer">The writer, inside the <c>a:ext</c> element.</param>
    /// <param name="owner">The shape.</param>
    internal static void WriteDecorative(PptxXmlWriter writer, object owner)
    {
        if (owner is not Shape { DeclaredDecorative: { } decorative })
        {
            return;
        }

        XmlWriter xml = writer.Writer;
        xml.WriteStartElement("adec", "decorative", Adec);
        xml.WriteAttributeString("val", decorative ? "1" : "0");
        xml.WriteEndElement();
    }

    /// <summary>Returns whether a shape declares the decorative flag: the presence delegate of its extension row.</summary>
    /// <param name="owner">The shape.</param>
    /// <returns><see langword="true"/> when the flag is declared, as true or as an explicit false.</returns>
    internal static bool HasDecorative(object owner)
    {
        return owner is Shape { DeclaredDecorative: not null };
    }

    // ---- p:cNvPr (CT_NonVisualDrawingProps) ----

    private static void WriteCommonProperties(ShapeWriteServices services, string prefix, string containerNamespace, Shape shape, NonVisualPreservation? kept)
    {
        PptxXmlWriter writer = services.Writer;
        writer.StartElement(prefix, CNvPr, s_commonOrder);
        writer.WriteInt64("id", shape.Id);
        writer.WriteAttribute("name", OoxmlValues.EncodeXstring(shape.Name));
        if (shape.AltText is { } description)
        {
            writer.WriteAttribute("descr", OoxmlValues.EncodeXstring(description));
        }

        if (shape.IsHidden || Declares(kept, NonVisualAttributes.Hidden))
        {
            writer.WriteBoolean("hidden", shape.IsHidden);
        }

        if (shape.AltTextTitle is { } title)
        {
            writer.WriteAttribute("title", OoxmlValues.EncodeXstring(title));
        }

        List<PreservedPayload> own = ShapeWriteServices.Resolve(shape, kept?.CommonProperties);
        services.WriteAttributes(own);
        var children = new PreservedChildWriter(services, own, s_hyperlinkSlots);
        WriteHyperlink(services, children, 0, shape, shape.ClickAction, HyperlinkTrigger.Click, kept?.ClickExtensions ?? default);
        WriteHyperlink(services, children, 1, shape, shape.HoverAction, HyperlinkTrigger.Hover, kept?.HoverExtensions ?? default);
        children.Finish();
        _ = services.WriteExtensions(
            "a",
            containerNamespace,
            CNvPr,
            shape,
            own,
            kept?.CommonPropertiesExtensions,
            NonVisualPropertiesReader.CommonPropertiesExtensionHandler);
        writer.EndElement();
    }

    private static void WriteHyperlink(
        ShapeWriteServices services,
        PreservedChildWriter children,
        int slot,
        Shape shape,
        Hyperlink? link,
        HyperlinkTrigger trigger,
        ImmutableArray<string> extensions)
    {
        if (link is null)
        {
            return;
        }

        IHyperlinkWriteHost host = services.Seams.Hyperlinks
            ?? throw new InvalidOperationException(
                "Cannot write the hyperlinks of " + shape.DiagnosticName + ": the shape-tree writer has no hyperlink host (ShapeTreeWriteSeams.Hyperlinks).");

        // A link that the model holds replaces an element of the same name that a read without a host kept verbatim.
        children.Suppress(slot);
        children.Before(slot, counting: true);
        if (HyperlinkMapper.Write(services.Writer, link, shape, trigger, HyperlinkOwnerKind.Shape, host, extensions: DrawingML.RawXmlRelationships.RewriteExtensions(extensions, services.Current?.MapRelationship)))
        {
            children.After(counting: true);
        }
    }

    // ---- p:cNvSpPr and its kin ----

    private static void WriteShapeProperties(
        ShapeWriteServices services,
        string prefix,
        string containerNamespace,
        string localName,
        ShapeElementKind kind,
        Shape shape,
        NonVisualPreservation? kept)
    {
        PptxXmlWriter writer = services.Writer;
        bool isShape = kind == ShapeElementKind.Sp;
        writer.StartElement(prefix, localName, isShape ? s_textBoxOrder : kind == ShapeElementKind.Pic ? s_pictureOrder : s_noAttributes);
        if (isShape && shape is AutoShape autoShape && (autoShape.IsTextBox || Declares(kept, NonVisualAttributes.TextBox)))
        {
            writer.WriteBoolean("txBox", autoShape.IsTextBox);
        }

        // SR-IMG-003: preferRelativeResize defaults to true, so it is written when it is false or the file had it.
        if (kind == ShapeElementKind.Pic && shape is PictureFrame picture && (!picture.PreferRelativeResize || Declares(kept, NonVisualAttributes.PreferRelativeResize)))
        {
            writer.WriteBoolean("preferRelativeResize", picture.PreferRelativeResize);
        }

        List<PreservedPayload> own = ShapeWriteServices.Resolve(shape, kept?.ShapeProperties);
        services.WriteAttributes(own);
        var children = new PreservedChildWriter(services, own);
        if (LockWriter.IsNeeded(shape, kept) || services.MathPicture is not null)
        {
            children.Before(0, counting: true);
            LockWriter.Write(services, kind, shape, kept);
            children.After(counting: true);
        }

        if (kind == ShapeElementKind.CxnSp && shape is Connector connector)
        {
            WriteConnection(services, children, "stCxn", connector.Start);
            WriteConnection(services, children, "endCxn", connector.End);
        }

        children.Finish();
        _ = services.WriteExtensions("a", containerNamespace, localName, shape, own, kept?.ShapePropertiesExtensions);
        writer.EndElement();
    }

    // a:stCxn and a:endCxn (CT_Connection).
    private static void WriteConnection(ShapeWriteServices services, PreservedChildWriter children, string localName, ConnectionEnd? end)
    {
        if (end is not { } value)
        {
            return;
        }

        children.Before(0, counting: true);
        PptxXmlWriter writer = services.Writer;
        writer.StartElement("a", localName, s_connectionOrder);
        writer.WriteInt64("id", value.ShapeId);
        writer.WriteInt64("idx", value.SiteIndex);
        writer.EndElement();
        children.After(counting: true);
    }

    // ---- p:nvPr (CT_ApplicationNonVisualDrawingProps) ----

    private static void WriteApplicationProperties(ShapeWriteServices services, string prefix, string containerNamespace, Shape shape, NonVisualPreservation? kept)
    {
        PptxXmlWriter writer = services.Writer;
        writer.StartElement(prefix, NvPr, s_applicationOrder);
        if (shape.IsPhoto || Declares(kept, NonVisualAttributes.IsPhoto))
        {
            writer.WriteBoolean("isPhoto", shape.IsPhoto);
        }

        if (shape.IsUserDrawn || Declares(kept, NonVisualAttributes.UserDrawn))
        {
            writer.WriteBoolean("userDrawn", shape.IsUserDrawn);
        }

        List<PreservedPayload> own = services.Seams.ApplicationPayloads?.Invoke(shape) ?? ShapeWriteServices.Resolve(shape, kept?.Application);
        services.WriteAttributes(own);
        var children = new PreservedChildWriter(services, own);
        if (shape.Placeholder is { } placeholder)
        {
            children.Before(0, counting: true);
            PlaceholderPreservation placeholderKept = kept?.Placeholder ?? PlaceholderPreservation.None;
            if (placeholderKept.IsEmpty)
            {
                PlaceholderMapper.Write(writer, "p", placeholder);
            }
            else
            {
                var current = new PlaceholderPreservation([.. ShapeWriteServices.Resolve(shape, placeholderKept.Payloads.IsDefault ? [] : placeholderKept.Payloads)], placeholderKept.ExtensionLayout);
                PlaceholderMapper.Write(writer, "p", placeholder, current, services.Emitter);
            }

            children.After(counting: true);
        }

        WriteSeam(services, children, services.Seams.Media, shape);
        WriteSeam(services, children, services.Seams.CustomData, shape);
        children.Finish();
        _ = services.WriteExtensions("p", containerNamespace, NvPr, shape, own, kept?.ApplicationExtensions);
        writer.EndElement();
    }

    private static void WriteSeam(ShapeWriteServices services, PreservedChildWriter children, ShapeChildWriter? seam, Shape shape)
    {
        if (seam is null)
        {
            return;
        }

        children.Before(0, counting: true);
        if (seam(services, shape))
        {
            children.After(counting: true);
        }
    }

    private static bool Declares(NonVisualPreservation? kept, NonVisualAttributes attribute)
    {
        return kept is not null && (kept.DeclaredAttributes & attribute) != 0;
    }
}
