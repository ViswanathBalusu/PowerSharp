// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Text;
using PowerSharp.RichText;

namespace PowerSharp.Equations;

/// <summary>
/// An equation in a paragraph (<c>a14:m</c> in the namespace <c>http://schemas.microsoft.com/office/drawing/2010/main</c>; spec
/// 11 section 3.3, FR-TXT-002, FR-TXT-012, SR-TXT-130). It is an inline item of the text model and is atomic: a text range may
/// enclose it but never split it (spec 11 section 3.2 invariant 5).
/// </summary>
/// <remarks>
/// <para>
/// The math model of chapter 19 (<c>Content</c>, <c>IsDisplay</c>, the LaTeX and MathML conversions) is added to this class by
/// E19; the type is declared once, here in <c>PowerSharp.Equations</c>, and derives from <see cref="InlineItem"/> of
/// <c>PowerSharp.RichText</c> (docs/api/namespaces.md C5).
/// </para>
/// <para>
/// Until then the item anchors the <c>a14:m</c> element at its position in the paragraph, keeps its XML verbatim for the writer,
/// and contributes U+FFFC to agent text (FR-TXT-012, spec 11 section 6.5). Only format readers create math items for now.
/// </para>
/// </remarks>
public sealed class MathItem : InlineItem
{
    /// <summary>The namespace of the <c>a14:m</c> element.</summary>
    internal const string ElementNamespace = "http://schemas.microsoft.com/office/drawing/2010/main";

    /// <summary>The local name of the <c>a14:m</c> element.</summary>
    internal const string ElementName = "m";

    /// <summary>Initializes a detached math item that holds the <c>a14:m</c> element exactly as read. For readers.</summary>
    /// <param name="xml">The element, an XML payload named <c>m</c> in <see cref="ElementNamespace"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="xml"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="xml"/> is not the XML of an <c>a14:m</c> element.</exception>
    internal MathItem(PreservedPayload xml)
    {
        ArgumentNullException.ThrowIfNull(xml);
        if (xml.IsBinary
            || xml.Kind != PreservedKind.Element
            || !string.Equals(xml.LocalName, ElementName, StringComparison.Ordinal)
            || !string.Equals(xml.NamespaceUri, ElementNamespace, StringComparison.Ordinal))
        {
            throw new ArgumentException(
                "A math item holds the XML of an a14:m element (namespace " + ElementNamespace + "), not " + xml + ".",
                nameof(xml));
        }

        Xml = xml;
    }

    /// <summary>Gets 1: until the math model of chapter 19 exists, an equation contributes U+FFFC to agent text (FR-TXT-012).</summary>
    public override int AgentLength => 1;

    /// <summary>Gets the <c>a14:m</c> element exactly as read, for the writer.</summary>
    internal PreservedPayload Xml { get; }

    /// <inheritdoc/>
    internal override string DiagnosticName => "MathItem";

    /// <inheritdoc/>
    internal override void AppendAgentText(StringBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.Append(TextValidation.ObjectReplacement);
    }
}
