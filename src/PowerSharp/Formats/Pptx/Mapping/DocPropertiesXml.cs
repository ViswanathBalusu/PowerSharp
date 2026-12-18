// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Text;
using System.Xml;

namespace PowerSharp.Formats.Pptx.Mapping;

/// <summary>
/// The names and the reading helpers that the mappers of the extended and the custom properties part share (T07.17.02, T07.17.03): the namespaces of
/// the two parts and of their variant types, and the walk over the children of an element in the processed view of a part.
/// </summary>
/// <remarks>
/// A walk uses the depth of the parent: <see cref="NextChild"/> moves to the next element child, the caller consumes that child completely (with
/// <see cref="ReadText"/>, or with the recorder, which leaves the reader on the end tag of the element or on an empty element), and the next call goes on
/// behind it. Every method reads only as far as the reader holds nodes, so a damaged part cannot make the walk read past its end.
/// </remarks>
internal static class DocPropertiesXml
{
    /// <summary>The namespace of the extended properties part (<c>Properties</c>, ECMA-376 Part 1 section 22.2).</summary>
    public const string ExtendedNamespace = "http://schemas.openxmlformats.org/officeDocument/2006/extended-properties";

    /// <summary>The namespace of the custom properties part (<c>Properties</c>, ECMA-376 Part 1 section 22.3).</summary>
    public const string CustomNamespace = "http://schemas.openxmlformats.org/officeDocument/2006/custom-properties";

    /// <summary>The namespace of the variant types (<c>vt:</c>, ECMA-376 Part 1 section 22.4).</summary>
    public const string VariantTypesNamespace = "http://schemas.openxmlformats.org/officeDocument/2006/docPropsVTypes";

    /// <summary>The prefix that the writers give the variant types.</summary>
    public const string VariantTypesPrefix = "vt";

    /// <summary>Moves to the next element child of the element at <paramref name="depth"/>.</summary>
    /// <param name="reader">The reader, on the parent, on a child that was consumed, or on a text node inside the parent.</param>
    /// <param name="depth">The depth of the parent.</param>
    /// <returns><see langword="true"/> when the reader is on the start tag of the next child; <see langword="false"/> on the end tag of the parent or at the end of the part.</returns>
    public static bool NextChild(PptxPartReader reader, int depth)
    {
        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.EndElement && reader.Depth == depth)
            {
                return false;
            }

            if (reader.NodeType == XmlNodeType.Element && reader.Depth == depth + 1)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Tells whether the element the reader is on has the given namespace and local name.</summary>
    /// <param name="reader">The reader.</param>
    /// <param name="namespaceUri">The namespace.</param>
    /// <param name="localName">The local name.</param>
    /// <returns><see langword="true"/> when both match.</returns>
    public static bool Is(PptxPartReader reader, string namespaceUri, string localName)
    {
        return string.Equals(reader.LocalName, localName, StringComparison.Ordinal)
            && string.Equals(reader.NamespaceURI, namespaceUri, StringComparison.Ordinal);
    }

    /// <summary>
    /// Reads the text of the element the reader is on (its text and CDATA nodes, without the text of nested elements) and consumes the element: the reader
    /// ends on its end tag, or stays on it when it is empty.
    /// </summary>
    /// <param name="reader">The reader, on the start tag of the element.</param>
    /// <returns>The text; empty for an element without text.</returns>
    public static string ReadText(PptxPartReader reader)
    {
        if (reader.IsEmptyElement)
        {
            return string.Empty;
        }

        int depth = reader.Depth;
        string? single = null;
        StringBuilder? builder = null;
        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.EndElement && reader.Depth == depth)
            {
                break;
            }

            if (reader.Depth == depth + 1
                && reader.NodeType is XmlNodeType.Text or XmlNodeType.CDATA or XmlNodeType.Whitespace or XmlNodeType.SignificantWhitespace)
            {
                if (single is null)
                {
                    single = reader.Value;
                }
                else
                {
                    builder ??= new StringBuilder(single);
                    _ = builder.Append(reader.Value);
                }
            }
        }

        return builder?.ToString() ?? single ?? string.Empty;
    }

    /// <summary>Moves the reader to the root element of the part.</summary>
    /// <param name="reader">The reader, before the first node.</param>
    /// <returns><see langword="true"/> when the reader is on the root; <see langword="false"/> when the part has no element.</returns>
    public static bool MoveToRoot(PptxPartReader reader)
    {
        while (reader.NodeType != XmlNodeType.Element)
        {
            if (!reader.Read())
            {
                return false;
            }
        }

        return true;
    }
}
