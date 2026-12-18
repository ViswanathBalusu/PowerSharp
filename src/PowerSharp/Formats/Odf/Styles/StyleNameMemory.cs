// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Text;
using System.Xml;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Formats.Odf.Styles;

/// <summary>
/// Keeps the style names that an element used as preserved data of its model node (FR-ODP-058, spec 23 section 6.2 step 4), so that the ODP writer
/// reuses a name when the element's resolved properties are unchanged (FR-ODP-371, section 6.8 step 4).
/// </summary>
/// <remarks>
/// <para>
/// <b>Form.</b> Each name is a <see cref="PreservedKind.Attribute"/> payload of <see cref="PreservedFormat.Odf"/> at <see cref="PreservedAnchor.Attributes"/>,
/// named after the attribute that carried it (<c>draw:style-name</c>, <c>presentation:style-name</c>, <c>draw:text-style-name</c>,
/// <c>text:style-name</c>, <c>text:class-names</c>, <c>text:cond-style-name</c>, <c>table:style-name</c> and the other style references of
/// <see cref="ReferenceAttributes"/>), whose text is the value as written: for a list of names the whole list. The same form is what the writer reads
/// back through <see cref="TryGet"/>, and a save to another format reports it with the other preserved content (PS0102). The payload carries the
/// namespace declaration of the attribute, so it is written standalone.
/// </para>
/// <para>
/// <b>Once per attribute.</b> Recording a name for an attribute that the node already has replaces the earlier payload, so reading the same element
/// again does not duplicate it. A name that is null or empty records nothing.
/// </para>
/// <para>
/// <b>Limit.</b> The UTF-8 size of every payload counts against <see cref="ResourceLimits.MaxPreservedBytesPerPart"/>; one memory serves one part, as
/// <see cref="OdfPreservationCapture"/> does. The payload that exceeds the limit reports PS0511 and fails with
/// <see cref="ResourceLimitExceededException"/> before it is added. A replaced payload still counts: the size is what the part has been asked to hold.
/// </para>
/// </remarks>
internal sealed class StyleNameMemory
{
    private static readonly (OdfNamespace Namespace, string LocalName)[] s_referenceAttributes =
    [
        (OdfNamespace.Draw, "style-name"),
        (OdfNamespace.Presentation, "style-name"),
        (OdfNamespace.Draw, "text-style-name"),
        (OdfNamespace.Draw, "class-names"),
        (OdfNamespace.Presentation, "class-names"),
        (OdfNamespace.Text, "style-name"),
        (OdfNamespace.Text, "class-names"),
        (OdfNamespace.Text, "cond-style-name"),
        (OdfNamespace.Table, "style-name"),
        (OdfNamespace.Table, "default-cell-style-name"),
        (OdfNamespace.Style, "data-style-name"),
    ];

    private readonly OperationScope _scope;
    private readonly string? _partName;
    private readonly long _maxBytes;
    private long _bytes;

    /// <summary>Initializes a memory for one part.</summary>
    /// <param name="scope">The operation, which gives the limit and the diagnostics.</param>
    /// <param name="partName">The part name that diagnostics name, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="scope"/> is <see langword="null"/>.</exception>
    public StyleNameMemory(OperationScope scope, string? partName = null)
    {
        ArgumentNullException.ThrowIfNull(scope);
        _scope = scope;
        _partName = partName;
        _maxBytes = scope.Limits.MaxPreservedBytesPerPart;
    }

    /// <summary>Gets the attributes that name a style or a list of styles, the ones <see cref="RecordFrom"/> keeps.</summary>
    public static ReadOnlySpan<(OdfNamespace Namespace, string LocalName)> ReferenceAttributes => s_referenceAttributes;

    /// <summary>Gets the number of bytes of names this memory has recorded.</summary>
    public long RecordedBytes => _bytes;

    /// <summary>Records one name as the value of the attribute that carried it.</summary>
    /// <param name="target">The model node the element became.</param>
    /// <param name="ns">The namespace of the attribute.</param>
    /// <param name="localName">The local name of the attribute, for example <c>style-name</c>.</param>
    /// <param name="value">The attribute value, or <see langword="null"/> or empty for none (nothing is recorded).</param>
    /// <returns><see langword="true"/> when a name was recorded.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="target"/> or <paramref name="localName"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="ns"/> has no namespace name in the table.</exception>
    /// <exception cref="ResourceLimitExceededException">The names of the part exceed <see cref="ResourceLimits.MaxPreservedBytesPerPart"/> (PS0511).</exception>
    public bool Record(ModelNode target, OdfNamespace ns, string localName, string? value)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentException.ThrowIfNullOrEmpty(localName);
        string uri = OdfNamespaces.UriOf(ns) ?? throw new ArgumentException("The namespace has no name in the table.", nameof(ns));
        if (string.IsNullOrEmpty(value))
        {
            return false;
        }

        long next = _bytes + Encoding.UTF8.GetByteCount(value);
        if (next > _maxBytes)
        {
            _scope.Diagnostics.ThrowLimitExceeded(LimitIds.MaxPreservedBytesPerPart, _maxBytes, next, _partName is null ? null : new DiagnosticLocation(PartName: _partName));
        }

        _bytes = next;
        if (Find(target, uri, localName) is { } existing)
        {
            _ = target.Preserved.Remove(existing);
        }

        string prefix = OdfNamespaces.PrefixOf(ns) ?? string.Empty;
        target.Preserved.Add(PreservedPayload.CreateXml(
            PreservedFormat.Odf,
            PreservedKind.Attribute,
            PreservedAnchor.Attributes,
            uri,
            localName,
            value,
            prefix,
            [new PreservedNamespace(prefix, uri)]));
        return true;
    }

    /// <summary>Records the style names of the element the reader is on: every attribute of <see cref="ReferenceAttributes"/> it has.</summary>
    /// <param name="reader">The reader, on an element (it is not moved).</param>
    /// <param name="target">The model node the element became.</param>
    /// <returns>The number of names recorded.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">The names of the part exceed <see cref="ResourceLimits.MaxPreservedBytesPerPart"/> (PS0511).</exception>
    public int RecordFrom(XmlReader reader, ModelNode target)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(target);
        if (reader.NodeType != XmlNodeType.Element || !reader.HasAttributes)
        {
            return 0;
        }

        int count = 0;
        foreach ((OdfNamespace ns, string localName) in s_referenceAttributes)
        {
            if (OdfNamespaces.GetAttribute(reader, ns, localName) is { } value && Record(target, ns, localName, value))
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>Records the style names of a shape: <c>draw:style-name</c>, <c>presentation:style-name</c> and <c>draw:text-style-name</c>.</summary>
    /// <param name="target">The model node the shape became.</param>
    /// <param name="refs">The names the shape used.</param>
    /// <returns>The number of names recorded.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="target"/> is <see langword="null"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">The names of the part exceed <see cref="ResourceLimits.MaxPreservedBytesPerPart"/> (PS0511).</exception>
    public int RecordShape(ModelNode target, OdfShapeStyleRefs refs)
    {
        return Count(Record(target, OdfNamespace.Draw, "style-name", refs.GraphicStyleName))
            + Count(Record(target, OdfNamespace.Presentation, "style-name", refs.PresentationStyleName))
            + Count(Record(target, OdfNamespace.Draw, "text-style-name", refs.TextStyleName));
    }

    /// <summary>Records the style names of a paragraph: <c>text:style-name</c>, <c>text:class-names</c> and <c>text:cond-style-name</c>.</summary>
    /// <param name="target">The model node the paragraph became.</param>
    /// <param name="refs">The names the paragraph used.</param>
    /// <returns>The number of names recorded.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="target"/> is <see langword="null"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">The names of the part exceed <see cref="ResourceLimits.MaxPreservedBytesPerPart"/> (PS0511).</exception>
    public int RecordParagraph(ModelNode target, OdfParagraphStyleRefs refs)
    {
        return Count(Record(target, OdfNamespace.Text, "style-name", refs.StyleName))
            + Count(Record(target, OdfNamespace.Text, "class-names", refs.ClassNames))
            + Count(Record(target, OdfNamespace.Text, "cond-style-name", refs.CondStyleName));
    }

    /// <summary>Records the style name of a span: <c>text:style-name</c>.</summary>
    /// <param name="target">The model node the span became.</param>
    /// <param name="refs">The name the span used.</param>
    /// <returns>The number of names recorded.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="target"/> is <see langword="null"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">The names of the part exceed <see cref="ResourceLimits.MaxPreservedBytesPerPart"/> (PS0511).</exception>
    public int RecordSpan(ModelNode target, OdfSpanStyleRefs refs)
    {
        return Count(Record(target, OdfNamespace.Text, "style-name", refs.StyleName));
    }

    /// <summary>Gets the name a node recorded for an attribute: what the ODP writer looks for before it generates a style name (FR-ODP-371).</summary>
    /// <param name="node">The model node.</param>
    /// <param name="ns">The namespace of the attribute.</param>
    /// <param name="localName">The local name of the attribute.</param>
    /// <param name="value">The recorded value, when the method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> when the node has a recorded name for the attribute.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="node"/> or <paramref name="localName"/> is <see langword="null"/>.</exception>
    public static bool TryGet(ModelNode node, OdfNamespace ns, string localName, out string value)
    {
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(localName);
        if (node.HasPreserved && OdfNamespaces.UriOf(ns) is { } uri && Find(node, uri, localName) is { Text: { } text })
        {
            value = text;
            return true;
        }

        value = string.Empty;
        return false;
    }

    private static int Count(bool recorded)
    {
        return recorded ? 1 : 0;
    }

    private static PreservedPayload? Find(ModelNode node, string uri, string localName)
    {
        if (!node.HasPreserved)
        {
            return null;
        }

        foreach (PreservedPayload payload in node.Preserved)
        {
            if (payload.Format == PreservedFormat.Odf
                && payload.Kind == PreservedKind.Attribute
                && string.Equals(payload.NamespaceUri, uri, StringComparison.Ordinal)
                && string.Equals(payload.LocalName, localName, StringComparison.Ordinal))
            {
                return payload;
            }
        }

        return null;
    }
}
