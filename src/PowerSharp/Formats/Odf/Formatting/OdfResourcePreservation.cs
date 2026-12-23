// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Text;
using System.Xml;
using PowerSharp.Formats.Odf.Styles;
using PowerSharp.Formats.Odf.Xml;

namespace PowerSharp.Formats.Odf.Formatting;

/// <summary>Keeps an element of the styles with the model node that only approximates it (FR-ODP-165, FR-ODP-175).</summary>
internal static class OdfResourcePreservation
{
    /// <summary>Preserves a copy of an element; it counts against the limit of the part.</summary>
    /// <param name="part">The part.</param>
    /// <param name="target">The node that gets it.</param>
    /// <param name="element">The element.</param>
    public static void Preserve(OdfPartContext part, ModelNode target, OdfStyleElement element)
    {
        ArgumentNullException.ThrowIfNull(part);
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(element);
        using var buffer = new MemoryStream();
        using (var writer = XmlWriter.Create(buffer, new XmlWriterSettings { Encoding = new UTF8Encoding(false), OmitXmlDeclaration = true }))
        {
            Write(writer, element);
        }

        buffer.Position = 0;
        using XmlReader reader = OdfXmlReaderFactory.Create(buffer, part.Scope, part.PartName);
        _ = reader.MoveToContent();
        part.Capture.CaptureElement(reader, target, PreservedAnchor.PartLevel);
    }

    // The depth of the element is bounded by the XML limits of the part it was read from.
    private static void Write(XmlWriter writer, OdfStyleElement element)
    {
        writer.WriteStartElement(element.Prefix, element.LocalName, element.NamespaceUri);
        foreach (OdfStyleAttribute attribute in element.Attributes)
        {
            writer.WriteAttributeString(attribute.Prefix, attribute.LocalName, attribute.NamespaceUri, attribute.Value);
        }

        if (element.Text.Length > 0)
        {
            writer.WriteString(element.Text);
        }

        foreach (OdfStyleElement child in element.Children)
        {
            Write(writer, child);
        }

        writer.WriteEndElement();
    }
}
