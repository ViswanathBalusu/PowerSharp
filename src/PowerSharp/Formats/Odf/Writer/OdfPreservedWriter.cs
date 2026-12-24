// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Xml;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Formats.Odf.Writer;

/// <summary>Writes the content that was kept from an ODF file back to the element it came from (FR-ODP-393).</summary>
/// <remarks>
/// The payloads were read from a file and checked then: their text is well-formed and holds no document type. Attributes and elements that the writer makes itself
/// come first, so a payload never says the same thing twice.
/// </remarks>
internal static class OdfPreservedWriter
{
    // What the reader keeps of the styles of a shape, because its value in the model is not exact. It is no content of the shape.
    private static readonly HashSet<string> s_resources = new(StringComparer.Ordinal)
    {
        "graphic-properties", "hatch", "marker", "gradient", "opacity", "fill-image", "stroke-dash", "enhanced-geometry",
    };

    /// <summary>Tells whether an element stands for the whole shape: something that the model has no shape for.</summary>
    /// <param name="payload">The payload.</param>
    /// <returns><see langword="true"/> for a 3D scene and a control.</returns>
    private static bool IsWholeShape(PreservedPayload payload)
    {
        ArgumentNullException.ThrowIfNull(payload);
        return IsElement(payload)
            && ((payload.LocalName == "scene" && OdfNamespaces.Identify(payload.NamespaceUri) == OdfNamespace.Dr3d)
                || (payload.LocalName == "control" && OdfNamespaces.Identify(payload.NamespaceUri) == OdfNamespace.Draw));
    }

    /// <summary>Writes the attributes that programs added in namespaces of their own.</summary>
    /// <param name="xml">The writer, in the start tag of the element.</param>
    /// <param name="node">The node.</param>
    /// <remarks>
    /// The attributes of ODF itself that the model does not have are about the look or the place that the element had, which may have changed; they are not written,
    /// and <see cref="WriteElements"/> counts them.
    /// </remarks>
    public static void WriteAttributes(XmlWriter xml, ModelNode node)
    {
        ArgumentNullException.ThrowIfNull(xml);
        ArgumentNullException.ThrowIfNull(node);
        if (!node.HasPreserved)
        {
            return;
        }

        var written = new HashSet<(string, string)>();
        foreach (PreservedPayload payload in node.Preserved)
        {
            if (payload is { Format: PreservedFormat.Odf, Kind: PreservedKind.Attribute, NamespaceUri.Length: > 0, Text: { } text }
                && IsForeign(payload)
                && written.Add((payload.NamespaceUri, payload.LocalName)))
            {
                string prefix = xml.LookupPrefix(payload.NamespaceUri) ?? string.Empty;
                xml.WriteAttributeString(prefix.Length > 0 ? prefix : "ns" + written.Count.ToString(System.Globalization.CultureInfo.InvariantCulture), payload.LocalName, payload.NamespaceUri, text);
            }
        }
    }

    /// <summary>Writes the elements that were kept among the children of an element.</summary>
    /// <param name="xml">The writer, inside the element.</param>
    /// <param name="node">The node.</param>
    /// <param name="profile">Counts what is left out.</param>
    /// <param name="scope">The operation, for its limits.</param>
    /// <remarks>
    /// An element that names a style or a file of the document it comes from is left out and counted: the names mean something else in the new document, or nothing.
    /// </remarks>
    public static void WriteElements(XmlWriter xml, ModelNode node, OdfTargetProfile profile, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(xml);
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(profile);
        if (!node.HasPreserved)
        {
            return;
        }

        foreach (PreservedPayload payload in node.Preserved)
        {
            if (payload.Format != PreservedFormat.Odf || IsResource(payload) || (payload.Kind == PreservedKind.Attribute && IsForeign(payload)))
            {
                continue;
            }

            if (IsElement(payload) && !IsWholeShape(payload) && IsSelfContained(payload))
            {
                WriteElement(xml, payload, scope);
            }
            else
            {
                profile.Omit(OdfTargetProfile.OmissionCode, "kept." + payload.LocalName);
            }
        }
    }

    /// <summary>Writes one kept element.</summary>
    /// <param name="xml">The writer.</param>
    /// <param name="payload">The element.</param>
    /// <param name="scope">The operation, for its limits.</param>
    public static void WriteElement(XmlWriter xml, PreservedPayload payload, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(xml);
        ArgumentNullException.ThrowIfNull(payload);
        ArgumentNullException.ThrowIfNull(scope);
        using XmlReader reader = OdfPayloadXml.Open(payload, scope);
        if (reader.NodeType == XmlNodeType.Element)
        {
            xml.WriteNode(reader, false);
        }
    }

    private static bool IsElement(PreservedPayload payload)
    {
        return payload is { Format: PreservedFormat.Odf, Kind: PreservedKind.Element };
    }

    private static bool IsForeign(PreservedPayload payload)
    {
        return OdfNamespaces.Identify(payload.NamespaceUri) == OdfNamespace.Unknown;
    }

    private static bool IsSelfContained(PreservedPayload payload)
    {
        return payload.Text is { } text && !text.Contains("style-name=", StringComparison.Ordinal) && !text.Contains("href=", StringComparison.Ordinal);
    }

    private static bool IsResource(PreservedPayload payload)
    {
        return s_resources.Contains(payload.LocalName) && OdfNamespaces.Identify(payload.NamespaceUri) is OdfNamespace.Style or OdfNamespace.Draw;
    }
}
