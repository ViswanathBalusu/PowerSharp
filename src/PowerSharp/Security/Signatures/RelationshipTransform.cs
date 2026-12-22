// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml;
using PowerSharp.Packaging.Opc;
using PowerSharp.Packaging.Xml;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Security.Signatures;

/// <summary>
/// The relationships that a Relationships Transform selects: the <c>SourceId</c> values of its <c>RelationshipReference</c> elements and the
/// <c>SourceType</c> values of its <c>RelationshipsGroupReference</c> elements (ECMA-376-2:2021 clause 13.2.4.24, FR-SEC-112).
/// </summary>
internal sealed class RelationshipSelection
{
    private readonly HashSet<string> _ids;
    private readonly HashSet<string> _types;

    /// <summary>Initializes a selection.</summary>
    /// <param name="sourceIds">The <c>SourceId</c> values, in the order of the transform.</param>
    /// <param name="sourceTypes">The <c>SourceType</c> values, in the order of the transform.</param>
    internal RelationshipSelection(IReadOnlyList<string> sourceIds, IReadOnlyList<string> sourceTypes)
    {
        ArgumentNullException.ThrowIfNull(sourceIds);
        ArgumentNullException.ThrowIfNull(sourceTypes);
        SourceIds = sourceIds;
        SourceTypes = sourceTypes;
        _ids = new HashSet<string>(sourceIds.Select(AsciiLower), StringComparer.Ordinal);
        _types = new HashSet<string>(sourceTypes.Select(AsciiLower), StringComparer.Ordinal);
    }

    /// <summary>Gets the <c>SourceId</c> values, in the order of the transform; a value can repeat.</summary>
    internal IReadOnlyList<string> SourceIds { get; }

    /// <summary>Gets the <c>SourceType</c> values, in the order of the transform; a value can repeat.</summary>
    internal IReadOnlyList<string> SourceTypes { get; }

    /// <summary>
    /// Tells whether a relationship is selected: its <c>Id</c> is one of <see cref="SourceIds"/> or its <c>Type</c> one of <see cref="SourceTypes"/>.
    /// The values are compared case-sensitively and as written; a type is never resolved or normalized first (ECMA-376-2:2021 clause 13.2.4.24).
    /// </summary>
    /// <param name="id">The <c>Id</c> of the relationship, or <see langword="null"/> when it has none.</param>
    /// <param name="type">The <c>Type</c> of the relationship as written, or <see langword="null"/> when it has none.</param>
    /// <returns><see langword="true"/> when the relationship is selected.</returns>
    internal bool Selects(string? id, string? type)
    {
        return (id is not null && _ids.Contains(AsciiLower(id))) || (type is not null && _types.Contains(AsciiLower(type)));
    }

    // ECMA-376 Part 2 clause 10.6 step 2: the selectors match without regard to ASCII case (clause 3.3.11 folds A to Z only).
    private static string AsciiLower(string value)
    {
        return string.Create(value.Length, value, static (span, source) =>
        {
            for (int i = 0; i < span.Length; i++)
            {
                span[i] = char.IsAsciiLetterUpper(source[i]) ? (char)(source[i] | 0x20) : source[i];
            }
        });
    }
}

/// <summary>
/// The Relationships Transform of the Open Packaging Conventions (<c>http://schemas.openxmlformats.org/package/2006/RelationshipTransform</c>,
/// ECMA-376-2:2021 clause 13.2.4.24, FR-SEC-112): it turns a relationships part into the document that the canonicalization that follows it signs.
/// </summary>
/// <remarks>
/// <para>
/// The transform keeps of a relationships part only what a signature should cover, so that a producer can add relationships that a signature does
/// not select, or write the part again in another order, without breaking the signature. The steps of the standard are applied in order:
/// </para>
/// <list type="number">
/// <item>Versioning instructions are processed with the Relationships namespace as the only known namespace: every attribute in another namespace
/// (markup-compatibility attributes such as <c>mc:Ignorable</c> included) and every element other than <c>Relationship</c> is removed.</item>
/// <item>Namespace declarations other than the one of the Relationships namespace on the root are removed; a <c>Relationship</c> element is kept
/// only when its <c>Id</c> matches a <c>SourceId</c> or its <c>Type</c> a <c>SourceType</c> of the transform (case-sensitive, as written); the kept
/// elements are sorted by <c>Id</c> in ascending ordinal order (elements with the same <c>Id</c> keep the order of the part).</item>
/// <item>The text between and inside the elements is removed, and so is the text of a root without selected relationships.</item>
/// <item>A <c>Relationship</c> element without <c>TargetMode</c> gets <c>TargetMode="Internal"</c>, the default of the schema.</item>
/// <item>Empty elements are left to the canonicalization that follows, which writes every element as a start tag and an end tag.</item>
/// </list>
/// <para>
/// The input is read with <see cref="SafeXml"/> (no DTD, no resolver, characters checked and not repaired, the XML limits of the operation), and
/// the <c>Relationship</c> elements count against <see cref="ResourceLimits.MaxRelationshipsPerPart"/> as they do when the part is read. The
/// output is a new <see cref="XmlDocument"/> that holds only the root, its unqualified attributes, the Relationships namespace declaration and the
/// selected elements with their unqualified attributes; it is meant for a C14N transform. Markup-compatibility content is not interpreted further:
/// <c>AlternateContent</c> is not a <c>Relationship</c> element and is removed with its content, as the package reader ignores it.
/// </para>
/// </remarks>
internal static class RelationshipTransform
{
    /// <summary>The algorithm URI of the transform.</summary>
    internal const string Algorithm = "http://schemas.openxmlformats.org/package/2006/RelationshipTransform";

    /// <summary>The namespace of the selector elements, the OPC digital-signature namespace.</summary>
    internal const string SelectorNamespace = "http://schemas.openxmlformats.org/package/2006/digital-signature";

    private const string RelationshipReferenceName = "RelationshipReference";
    private const string RelationshipsGroupReferenceName = "RelationshipsGroupReference";
    private const string SourceIdName = "SourceId";
    private const string SourceTypeName = "SourceType";
    private const string RootName = "Relationships";
    private const string RelationshipName = "Relationship";
    private const string IdName = "Id";
    private const string TypeName = "Type";
    private const string TargetModeName = "TargetMode";
    private const string DefaultTargetMode = "Internal";
    private const string XmlnsNamespace = "http://www.w3.org/2000/xmlns/";

    // The part is read as it is: a character that XML forbids is not repaired, because a repaired part is not the part that was signed.
    private static readonly SafeXmlReaderOptions s_readerOptions = new(RecoverInvalidCharacters: false);

    /// <summary>
    /// Reads the selection of a <c>Transform</c> element of this algorithm: its <c>RelationshipReference</c> and <c>RelationshipsGroupReference</c>
    /// children in the OPC digital-signature namespace.
    /// </summary>
    /// <param name="transform">The <c>Transform</c> element.</param>
    /// <param name="selection">The selection, or <see langword="null"/> when the element is malformed.</param>
    /// <returns>
    /// <see langword="false"/> when the element has another child element, a selector without its attribute, or text other than white space. A
    /// transform without selectors is well-formed and selects nothing.
    /// </returns>
    internal static bool TryReadSelection(XmlElement transform, out RelationshipSelection? selection)
    {
        ArgumentNullException.ThrowIfNull(transform);
        selection = null;
        var ids = new List<string>();
        var types = new List<string>();
        for (XmlNode? child = transform.FirstChild; child is not null; child = child.NextSibling)
        {
            switch (child.NodeType)
            {
                case XmlNodeType.Element:
                    if (!string.Equals(child.NamespaceURI, SelectorNamespace, StringComparison.Ordinal))
                    {
                        return false;
                    }

                    var element = (XmlElement)child;
                    if (string.Equals(child.LocalName, RelationshipReferenceName, StringComparison.Ordinal) && element.GetAttributeNode(SourceIdName) is { } id)
                    {
                        ids.Add(id.Value);
                    }
                    else if (string.Equals(child.LocalName, RelationshipsGroupReferenceName, StringComparison.Ordinal) && element.GetAttributeNode(SourceTypeName) is { } type)
                    {
                        types.Add(type.Value);
                    }
                    else
                    {
                        return false;
                    }

                    break;
                case XmlNodeType.Text:
                case XmlNodeType.CDATA:
                    if (!string.IsNullOrWhiteSpace(child.Value))
                    {
                        return false;
                    }

                    break;
                default:
                    // White space, comments and processing instructions carry nothing.
                    break;
            }
        }

        selection = new RelationshipSelection(ids, types);
        return true;
    }

    /// <summary>Applies the transform to the XML of a relationships part.</summary>
    /// <param name="relationshipsPart">The bytes of the part. The method does not close the stream.</param>
    /// <param name="selection">The relationships to keep.</param>
    /// <param name="scope">The operation: limits, diagnostics, cancellation.</param>
    /// <param name="partName">The name of the part, for diagnostics and limit failures, or <see langword="null"/>.</param>
    /// <returns>The transformed document, or <see langword="null"/> when the root of the part is not <c>Relationships</c> in the Relationships namespace.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="relationshipsPart"/>, <paramref name="selection"/> or <paramref name="scope"/> is <see langword="null"/>.</exception>
    /// <exception cref="XmlException">The part is not well-formed XML or has a document type declaration.</exception>
    /// <exception cref="CorruptDocumentException">The part has a character that XML forbids (PS0692).</exception>
    /// <exception cref="ResourceLimitExceededException">The part has more relationships than <see cref="ResourceLimits.MaxRelationshipsPerPart"/>, or exceeds an XML limit.</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    internal static XmlDocument? Apply(Stream relationshipsPart, RelationshipSelection selection, OperationScope scope, PartName? partName = null)
    {
        ArgumentNullException.ThrowIfNull(relationshipsPart);
        ArgumentNullException.ThrowIfNull(selection);
        ArgumentNullException.ThrowIfNull(scope);
        string? partText = partName is { } name ? MessageText.Sanitize(name.Value) : null;
        using XmlReader reader = SafeXml.CreateReader(relationshipsPart, s_readerOptions, scope, partText);
        if (reader.MoveToContent() != XmlNodeType.Element
            || !string.Equals(reader.LocalName, RootName, StringComparison.Ordinal)
            || !string.Equals(reader.NamespaceURI, RelationshipsReader.Namespace, StringComparison.Ordinal))
        {
            return null;
        }

        List<KeyValuePair<string, string>> rootAttributes = ReadUnqualifiedAttributes(reader);
        var selected = new List<SelectedRelationship>();
        if (!reader.IsEmptyElement)
        {
            ReadRelationships(reader, selection, scope, partText, selected);
        }

        // The rest of the part (comments, processing instructions, white space) is not part of the output, but it must be well-formed.
        while (reader.Read())
        {
        }

        // Ascending by Id, ordinal; equal Ids (which a valid part does not have) keep the order of the part, so the output is deterministic.
        selected.Sort(static (a, b) =>
        {
            int order = string.CompareOrdinal(a.Id, b.Id);
            return order != 0 ? order : a.Index.CompareTo(b.Index);
        });
        return Build(rootAttributes, selected);
    }

    private static void ReadRelationships(XmlReader reader, RelationshipSelection selection, OperationScope scope, string? partText, List<SelectedRelationship> selected)
    {
        long maxRelationships = scope.Limits.MaxRelationshipsPerPart;
        long count = 0;
        int rootDepth = reader.Depth;
        reader.Read();
        while (!reader.EOF && !(reader.NodeType == XmlNodeType.EndElement && reader.Depth == rootDepth))
        {
            if (reader.NodeType != XmlNodeType.Element)
            {
                reader.Read();
                continue;
            }

            if (string.Equals(reader.LocalName, RelationshipName, StringComparison.Ordinal)
                && string.Equals(reader.NamespaceURI, RelationshipsReader.Namespace, StringComparison.Ordinal))
            {
                if (++count > maxRelationships)
                {
                    scope.Diagnostics.ThrowLimitExceeded(LimitIds.MaxRelationshipsPerPart, maxRelationships, count, new DiagnosticLocation(PartName: partText));
                }

                if ((count & 0xFF) == 0)
                {
                    scope.Cancellation.ThrowIfCancellationRequested();
                }

                if (selection.Selects(reader.GetAttribute(IdName), reader.GetAttribute(TypeName)))
                {
                    List<KeyValuePair<string, string>> attributes = ReadUnqualifiedAttributes(reader);
                    selected.Add(new SelectedRelationship(reader.GetAttribute(IdName) ?? string.Empty, selected.Count, attributes));
                }
            }

            // The content of a Relationship element and every other element are removed with what they hold.
            reader.Skip();
        }
    }

    // The attributes without a namespace, in the order of the element: namespace declarations and attributes in another namespace (xml:*,
    // mc:Ignorable and other versioning instructions, extensions) are not part of the output. The reader is moved back to its element.
    private static List<KeyValuePair<string, string>> ReadUnqualifiedAttributes(XmlReader reader)
    {
        var attributes = new List<KeyValuePair<string, string>>();
        if (reader.MoveToFirstAttribute())
        {
            do
            {
                if (reader.NamespaceURI.Length == 0)
                {
                    attributes.Add(new KeyValuePair<string, string>(reader.LocalName, reader.Value));
                }
            }
            while (reader.MoveToNextAttribute());

            reader.MoveToElement();
        }

        return attributes;
    }

    private static XmlDocument Build(List<KeyValuePair<string, string>> rootAttributes, List<SelectedRelationship> selected)
    {
        var document = new XmlDocument { PreserveWhitespace = true, XmlResolver = null };
        XmlElement root = document.CreateElement(RootName, RelationshipsReader.Namespace);

        // The declaration is an attribute of the tree, so that every canonicalization renders it on the root.
        XmlAttribute declaration = document.CreateAttribute("xmlns", XmlnsNamespace);
        declaration.Value = RelationshipsReader.Namespace;
        root.Attributes.Append(declaration);
        foreach (KeyValuePair<string, string> attribute in rootAttributes)
        {
            root.SetAttribute(attribute.Key, attribute.Value);
        }

        foreach (SelectedRelationship relationship in selected)
        {
            XmlElement element = document.CreateElement(RelationshipName, RelationshipsReader.Namespace);
            bool hasTargetMode = false;
            foreach (KeyValuePair<string, string> attribute in relationship.Attributes)
            {
                element.SetAttribute(attribute.Key, attribute.Value);
                hasTargetMode |= string.Equals(attribute.Key, TargetModeName, StringComparison.Ordinal);
            }

            if (!hasTargetMode)
            {
                element.SetAttribute(TargetModeName, DefaultTargetMode);
            }

            root.AppendChild(element);
        }

        document.AppendChild(root);
        return document;
    }

    private readonly record struct SelectedRelationship(string Id, int Index, List<KeyValuePair<string, string>> Attributes);
}
