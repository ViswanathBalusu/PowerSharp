// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Xml;
using System.Xml.Linq;

namespace PowerSharp.Spreadsheet.Package;

/// <summary>
/// The pieces with which the writer of edited workbooks copies a source part into its rewritten form (spec 16 FR-CHM-280, SR-CHM-129): elements,
/// attributes and namespace declarations are copied as the source has them, so that unknown content and extensions are re-emitted at their anchors.
/// </summary>
/// <remarks>
/// The reader is a <see cref="PowerSharp.Packaging.Namespaces.NamespaceNormalizingReader"/>, so Strict namespaces arrive as Transitional ones; the
/// writer of a Strict part maps them back (<see cref="StrictNamespaceWriter"/>).
/// </remarks>
internal static class XmlCopy
{
    private const string XmlnsNamespace = "http://www.w3.org/2000/xmlns/";

    /// <summary>Tells whether the reader is on an element of the SpreadsheetML main namespace with a local name.</summary>
    /// <param name="reader">The reader.</param>
    /// <param name="localName">The local name.</param>
    /// <returns><see langword="true"/> when it is.</returns>
    internal static bool IsMain(XmlReader reader, string localName)
    {
        return reader.NodeType == XmlNodeType.Element && reader.NamespaceURI == SpreadsheetXml.Main && reader.LocalName == localName;
    }

    /// <summary>
    /// Writes the start tag of the element the reader is on, with its namespace declarations and its attributes, leaving out the attributes without a
    /// namespace that <paramref name="skip"/> names. The reader stays on the element.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="reader">The reader, on an element.</param>
    /// <param name="skip">Tells which attributes without a namespace to leave out, by local name; <see langword="null"/> to copy all.</param>
    internal static void WriteStartElement(XmlWriter writer, XmlReader reader, Func<string, bool>? skip = null)
    {
        writer.WriteStartElement(reader.Prefix, reader.LocalName, reader.NamespaceURI);
        CopyAttributes(writer, reader, skip);
    }

    /// <summary>Copies the attributes of the element the reader is on, as <see cref="WriteStartElement"/> does. The reader stays on the element.</summary>
    /// <param name="writer">The writer, after the start of an element.</param>
    /// <param name="reader">The reader, on an element.</param>
    /// <param name="skip">Tells which attributes without a namespace to leave out, by local name; <see langword="null"/> to copy all.</param>
    internal static void CopyAttributes(XmlWriter writer, XmlReader reader, Func<string, bool>? skip = null)
    {
        if (!reader.MoveToFirstAttribute())
        {
            return;
        }

        do
        {
            bool declaration = reader.NamespaceURI == XmlnsNamespace;
            if (!declaration && skip is not null && reader.NamespaceURI.Length == 0 && skip(reader.LocalName))
            {
                continue;
            }

            writer.WriteAttributeString(reader.Prefix, reader.LocalName, reader.NamespaceURI, reader.Value);
        }
        while (reader.MoveToNextAttribute());

        _ = reader.MoveToElement();
    }

    /// <summary>Lists the attributes of the element the reader is on, namespace declarations included, in document order. The reader stays on the element.</summary>
    /// <param name="reader">The reader, on an element.</param>
    /// <returns>The attributes.</returns>
    internal static List<XmlAttributeCopy> ReadAttributes(XmlReader reader)
    {
        var attributes = new List<XmlAttributeCopy>(reader.AttributeCount);
        if (reader.MoveToFirstAttribute())
        {
            do
            {
                attributes.Add(new XmlAttributeCopy(reader.Prefix, reader.LocalName, reader.NamespaceURI, reader.Value));
            }
            while (reader.MoveToNextAttribute());

            _ = reader.MoveToElement();
        }

        return attributes;
    }

    /// <summary>
    /// Walks the children of the element the reader is on. For each child element <paramref name="handler"/> is called first: when it returns
    /// <see langword="true"/> it has consumed the element; otherwise the element is copied. Every other node (white space, comments) is copied.
    /// The end tag of the parent is consumed and not written.
    /// </summary>
    /// <param name="reader">The reader, on the parent element.</param>
    /// <param name="writer">The writer, inside the copy of the parent.</param>
    /// <param name="handler">Handles a child element.</param>
    internal static void CopyChildren(XmlReader reader, XmlWriter writer, Func<bool> handler)
    {
        if (reader.IsEmptyElement)
        {
            _ = reader.Read();
            return;
        }

        int depth = reader.Depth;
        _ = reader.Read();
        while (!SpreadsheetXml.AtEnd(reader, depth))
        {
            if (reader.NodeType == XmlNodeType.Element && handler())
            {
                continue;
            }

            writer.WriteNode(reader, defattr: false);
        }

        _ = reader.Read();
    }

    /// <summary>Reads the element the reader is on into a tree and moves past it.</summary>
    /// <param name="reader">The reader, on an element.</param>
    /// <returns>The element.</returns>
    internal static XElement ReadElement(XmlReader reader)
    {
        return (XElement)XNode.ReadFrom(reader);
    }
}

/// <summary>An attribute as the source wrote it: prefix, local name, namespace and value.</summary>
/// <param name="Prefix">The prefix.</param>
/// <param name="LocalName">The local name.</param>
/// <param name="Namespace">The namespace URI; empty for an attribute without one.</param>
/// <param name="Value">The value.</param>
internal readonly record struct XmlAttributeCopy(string Prefix, string LocalName, string Namespace, string Value)
{
    /// <summary>Writes the attribute.</summary>
    /// <param name="writer">The writer, after the start of an element.</param>
    internal void WriteTo(XmlWriter writer)
    {
        writer.WriteAttributeString(Prefix, LocalName, Namespace, Value);
    }
}
