// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Text;
using PowerSharp.RichText;

namespace PowerSharp.Equations;

/// <summary>
/// An equation in a paragraph (<c>a14:m</c> in the namespace <c>http://schemas.microsoft.com/office/drawing/2010/main</c>; spec
/// 11 section 3.3, FR-TXT-002, FR-TXT-012, SR-TXT-130, spec 19 section 3.3, FR-MTH-001). It is an inline item of the text model and
/// is atomic: a text range may enclose it but never split it (spec 11 section 3.2 invariant 5).
/// </summary>
/// <remarks>
/// <para>
/// The item holds either a <see cref="MathParagraph"/> (display math, <c>m:oMathPara</c>) or a <see cref="MathZone"/> (inline math,
/// <c>m:oMath</c>) as its <see cref="Content"/>, which it owns (FR-MTH-009), and reports which through <see cref="IsDisplay"/>.
/// Replace the content with <see cref="SetContent(MathContent)"/> or edit it in place; every change records one change of the
/// presentation and marks the text body layout-dirty (FR-MTH-010). The LaTeX and MathML conversions of chapter 19 are added to this
/// class by later tasks of E19; the type is declared once, here in <c>PowerSharp.Equations</c>, and derives from
/// <see cref="InlineItem"/> of <c>PowerSharp.RichText</c> (docs/api/namespaces.md C5).
/// </para>
/// <para>
/// The item contributes U+FFFC to agent text (FR-TXT-012, spec 11 section 6.5) until the LaTeX conversion defines its agent text
/// (FR-MTH-011). Only format readers create math items for now. An item that a reader created from the XML of an <c>a14:m</c>
/// element keeps that XML verbatim for the writer and holds the content that the OMML reader of S19.02 read from it, or an empty zone
/// when it was created without the reader; <see cref="SetContent(MathContent)"/> drops the verbatim XML, because the content is then
/// authoritative.
/// </para>
/// </remarks>
public sealed partial class MathItem : InlineItem
{
    /// <summary>The namespace of the <c>a14:m</c> element.</summary>
    internal const string ElementNamespace = "http://schemas.microsoft.com/office/drawing/2010/main";

    /// <summary>The local name of the <c>a14:m</c> element.</summary>
    internal const string ElementName = "m";

    private MathContent? _content;

    /// <summary>
    /// Initializes a detached math item that holds the <c>a14:m</c> element exactly as read, with an empty zone as its content. For
    /// readers.
    /// </summary>
    /// <param name="xml">The element, an XML payload named <c>m</c> in <see cref="ElementNamespace"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="xml"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="xml"/> is not the XML of an <c>a14:m</c> element.</exception>
    internal MathItem(PreservedPayload xml)
        : this(xml, new MathZone())
    {
    }

    /// <summary>
    /// Initializes a detached math item that holds the <c>a14:m</c> element exactly as read, for the writer, and the content that the OMML reader built from it
    /// (T19.02.01). For readers.
    /// </summary>
    /// <param name="xml">The element, an XML payload named <c>m</c> in <see cref="ElementNamespace"/>.</param>
    /// <param name="content">The detached content read from <paramref name="xml"/>, which the item takes over.</param>
    /// <exception cref="ArgumentNullException"><paramref name="xml"/> or <paramref name="content"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="xml"/> is not the XML of an <c>a14:m</c> element.</exception>
    /// <exception cref="InvalidOperationException"><paramref name="content"/> already has an owner (the message names it).</exception>
    internal MathItem(PreservedPayload xml, MathContent content)
    {
        ArgumentNullException.ThrowIfNull(xml);
        ArgumentNullException.ThrowIfNull(content);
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
        _content = Adopt(content);
    }

    private MathItem(MathContent content)
    {
        ArgumentNullException.ThrowIfNull(content);
        _content = Adopt(content);
    }

    /// <summary>
    /// Gets the math of the item: a <see cref="MathParagraph"/> for display math or a <see cref="MathZone"/> for inline math. It is
    /// never <see langword="null"/>.
    /// </summary>
    public MathContent Content => _content!;

    /// <summary>Gets a value indicating whether the item is display math (<see cref="Content"/> is a <see cref="MathParagraph"/>).</summary>
    public bool IsDisplay => _content is MathParagraph;

    /// <summary>Gets 1: until the math model of chapter 19 defines agent text, an equation contributes U+FFFC to it (FR-TXT-012).</summary>
    public override int AgentLength => 1;

    /// <summary>Gets the <c>a14:m</c> element exactly as read, for the writer, or <see langword="null"/> for an item that was built or whose content was set.</summary>
    internal PreservedPayload? Xml { get; private set; }

    /// <inheritdoc/>
    internal override string DiagnosticName => "MathItem";

    /// <summary>
    /// Replaces the content of the item. The item then owns <paramref name="content"/> and the former content is detached with all of
    /// its nodes. Setting the content the item already holds changes nothing.
    /// </summary>
    /// <param name="content">The new content, a detached <see cref="MathParagraph"/> or <see cref="MathZone"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="content"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException"><paramref name="content"/> already has an owner (the message names it). Nothing changes.</exception>
    public void SetContent(MathContent content)
    {
        ArgumentNullException.ThrowIfNull(content);
        if (ReferenceEquals(content, _content))
        {
            return;
        }

        content.ThrowIfCannotAttachTo(this);
        TextBody.MarkLayoutDirty(this);
        Xml = null;
        _ = SetChild(ref _content, content);
    }

    /// <summary>Creates a detached item that holds <paramref name="content"/>. For readers and the builders of chapter 19.</summary>
    /// <param name="content">The detached content, which the item takes over.</param>
    /// <returns>The item.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="content"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException"><paramref name="content"/> already has an owner (the message names it).</exception>
    internal static MathItem FromContent(MathContent content)
    {
        return new MathItem(content);
    }

    /// <inheritdoc/>
    internal override void AppendAgentText(StringBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.Append(TextValidation.ObjectReplacement);
    }
}
