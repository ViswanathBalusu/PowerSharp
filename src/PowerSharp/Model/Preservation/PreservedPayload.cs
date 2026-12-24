// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using PowerSharp.Formats.Pptx.Preservation;

namespace PowerSharp;

/// <summary>The format that produced a <see cref="PreservedPayload"/>; only writers of the same format re-emit it (FR-ARC-021).</summary>
public enum PreservedFormat
{
    /// <summary>Office Open XML (PPTX family): the payload is XML text.</summary>
    Ooxml,

    /// <summary>OpenDocument (ODP family): the payload is XML text.</summary>
    Odf,

    /// <summary>The binary PowerPoint format: the payload is the bytes of a record.</summary>
    Ppt,
}

/// <summary>
/// What a <see cref="PreservedPayload"/> holds. The kind, together with the element name, is what saving to another format
/// reports once (PS0102) and what the preserved-content inventory lists.
/// </summary>
public enum PreservedKind
{
    /// <summary>An element that the reader does not model.</summary>
    Element,

    /// <summary>An attribute that the reader does not model; the payload text is the attribute value.</summary>
    Attribute,

    /// <summary>One extension (<c>ext</c>) of an extension list whose URI the reader does not model.</summary>
    Extension,

    /// <summary>A whole <c>mc:AlternateContent</c> block (ECMA-376 part 3), kept with the branch that was selected.</summary>
    AlternateContent,

    /// <summary>The start tag of an <c>mc:ProcessContent</c> wrapper whose content the reader processed.</summary>
    ProcessContentWrapper,

    /// <summary>A binary record of the PowerPoint format that the reader does not map.</summary>
    Record,
}

/// <summary>A namespace declaration (<c>xmlns:prefix="uri"</c>) that a payload needs to be written standalone.</summary>
/// <param name="Prefix">The prefix; the empty string declares the default namespace.</param>
/// <param name="NamespaceUri">The namespace name; empty only when <paramref name="Prefix"/> is empty (an undeclaration).</param>
public readonly record struct PreservedNamespace(string Prefix, string NamespaceUri);

/// <summary>
/// The place in the text of a payload at which the reader recorded a relationship ID: the value of an attribute such as
/// <c>r:id</c>, <c>r:embed</c>, <c>r:link</c>, <c>r:pict</c> or <c>r:href</c>. Rewriting on clone touches these places only
/// and never searches the text (spec 01 section 6.4).
/// </summary>
/// <param name="AttributeName">The qualified name of the attribute as written in the text, for example <c>r:embed</c>.</param>
/// <param name="ValueStart">The index in <see cref="PreservedPayload.Text"/> of the first character of the attribute value, between the quotes.</param>
/// <param name="ValueLength">The number of characters of the attribute value; at least 1.</param>
public readonly record struct PreservedRelationshipReference(string AttributeName, int ValueStart, int ValueLength);

/// <summary>
/// The markup-compatibility context (ECMA-376 part 3, MCE) that a payload was read in and has to be written with.
/// Immutable.
/// </summary>
/// <remarks>
/// The lists hold the tokens of the attribute values in document order, as the reader found them: prefixes for
/// <c>mc:Ignorable</c>, qualified names (possibly with a <c>*</c> wildcard) for the others. The prefixes resolve through
/// <see cref="PreservedPayload.Namespaces"/>.
/// </remarks>
public sealed class PreservedMceContext
{
    /// <summary><see cref="SelectedChoice"/> value for a block whose <c>mc:Fallback</c> was selected.</summary>
    public const int FallbackChoice = -1;

    /// <summary><see cref="SelectedChoice"/> value for a block of which no branch was selected.</summary>
    public const int NoChoice = -2;

    private static readonly string[] s_none = [];

    private readonly string[] _ignorable;
    private readonly string[] _processContent;
    private readonly string[] _mustUnderstand;
    private readonly string[] _preserveElements;
    private readonly string[] _preserveAttributes;

    /// <summary>Initializes a context; omitted lists are empty.</summary>
    /// <param name="ignorable">The prefixes of <c>mc:Ignorable</c> in effect where the payload was read.</param>
    /// <param name="processContent">The names of <c>mc:ProcessContent</c> in effect.</param>
    /// <param name="mustUnderstand">The prefixes of <c>mc:MustUnderstand</c> on the payload's root element.</param>
    /// <param name="preserveElements">The names of <c>mc:PreserveElements</c> in effect.</param>
    /// <param name="preserveAttributes">The names of <c>mc:PreserveAttributes</c> in effect.</param>
    /// <param name="selectedChoice">
    /// For an <c>mc:AlternateContent</c> block, the index of the selected <c>mc:Choice</c>, <see cref="FallbackChoice"/> or
    /// <see cref="NoChoice"/>; <see langword="null"/> for every other payload.
    /// </param>
    /// <exception cref="ArgumentException">A token is empty or contains white space, or <paramref name="selectedChoice"/> is below <see cref="NoChoice"/>.</exception>
    public PreservedMceContext(
        IEnumerable<string>? ignorable = null,
        IEnumerable<string>? processContent = null,
        IEnumerable<string>? mustUnderstand = null,
        IEnumerable<string>? preserveElements = null,
        IEnumerable<string>? preserveAttributes = null,
        int? selectedChoice = null)
    {
        if (selectedChoice < NoChoice)
        {
            throw new ArgumentException("The selected choice must be an index, -1 (fallback) or -2 (none).", nameof(selectedChoice));
        }

        _ignorable = CopyTokens(ignorable, nameof(ignorable));
        _processContent = CopyTokens(processContent, nameof(processContent));
        _mustUnderstand = CopyTokens(mustUnderstand, nameof(mustUnderstand));
        _preserveElements = CopyTokens(preserveElements, nameof(preserveElements));
        _preserveAttributes = CopyTokens(preserveAttributes, nameof(preserveAttributes));
        SelectedChoice = selectedChoice;
    }

    /// <summary>Gets the prefixes of <c>mc:Ignorable</c> in effect where the payload was read.</summary>
    public IReadOnlyList<string> Ignorable => _ignorable;

    /// <summary>Gets the names of <c>mc:ProcessContent</c> in effect.</summary>
    public IReadOnlyList<string> ProcessContent => _processContent;

    /// <summary>Gets the prefixes of <c>mc:MustUnderstand</c> on the payload's root element.</summary>
    public IReadOnlyList<string> MustUnderstand => _mustUnderstand;

    /// <summary>Gets the names of <c>mc:PreserveElements</c> in effect; they are re-emitted with the payload (FR-PKG-241).</summary>
    public IReadOnlyList<string> PreserveElements => _preserveElements;

    /// <summary>Gets the names of <c>mc:PreserveAttributes</c> in effect; they are re-emitted with the payload (FR-PKG-241).</summary>
    public IReadOnlyList<string> PreserveAttributes => _preserveAttributes;

    /// <summary>
    /// Gets the index of the selected <c>mc:Choice</c> of an <c>mc:AlternateContent</c> payload, <see cref="FallbackChoice"/>
    /// or <see cref="NoChoice"/>; <see langword="null"/> when the payload is not an alternate-content block.
    /// </summary>
    public int? SelectedChoice { get; }

    /// <summary>Gets where the payload stood in its part, beyond its anchor, or <see langword="null"/> when the reader did not keep it. Every copy of the payload shares it.</summary>
    internal PreservedPlacement? Placement { get; init; }

    private static string[] CopyTokens(IEnumerable<string>? tokens, string parameterName)
    {
        if (tokens is null)
        {
            return s_none;
        }

        var list = new List<string>();
        foreach (string token in tokens)
        {
            if (string.IsNullOrEmpty(token) || ContainsWhiteSpace(token))
            {
                throw new ArgumentException("An MCE token must be a non-empty string without white space.", parameterName);
            }

            list.Add(token);
        }

        return list.Count == 0 ? s_none : list.ToArray();
    }

    private static bool ContainsWhiteSpace(string value)
    {
        foreach (char c in value)
        {
            if (char.IsWhiteSpace(c))
            {
                return true;
            }
        }

        return false;
    }
}

/// <summary>
/// A piece of content that the model does not understand, kept so that saving to the same format re-emits it unchanged
/// (AP2, spec 01 section 6.4, FR-ARC-020). A payload records the format that produced it, what it is, where it sits in its
/// node (<see cref="Anchor"/>), its raw content, the namespace declarations and markup-compatibility context needed to
/// write it standalone, and the places in its text that hold relationship IDs.
/// </summary>
/// <remarks>
/// <para>
/// Payloads are immutable. Moving a payload to another anchor, which the model does when known children are inserted or
/// removed, creates a new instance with <see cref="WithAnchor"/> that shares the content. The content is stored exactly
/// as the reader found it, so that re-emission is byte-identical; a payload does not check that its text is well-formed
/// XML, because readers produce it from an XML reader.
/// </para>
/// <para>
/// A payload of <see cref="PreservedFormat.Ooxml"/> or <see cref="PreservedFormat.Odf"/> holds XML text
/// (<see cref="Text"/>); a payload of <see cref="PreservedFormat.Ppt"/> holds bytes (<see cref="Data"/>). The XML text is the
/// element exactly as written, including the <c>xmlns</c> declarations that sat on the element itself;
/// <see cref="Namespaces"/> lists the declarations the text relies on that were made further out, so a writer can declare
/// them when the place it emits to does not. The size limit <c>MaxPreservedBytesPerPart</c> (spec 05) is enforced by the
/// readers while they collect payloads; <see cref="ByteSize"/> is the amount they count.
/// </para>
/// </remarks>
public sealed class PreservedPayload
{
    private static readonly PreservedNamespace[] s_noNamespaces = [];
    private static readonly PreservedRelationshipReference[] s_noReferences = [];

    private readonly byte[]? _data;

    // The XML text of a long element, which is ASCII; _text is null then.
    private readonly byte[]? _ascii;
    private readonly string? _text;
    private readonly PreservedNamespace[] _namespaces;
    private readonly PreservedRelationshipReference[] _references;

    // Shared by every copy made with WithAnchor or WithText, so that a holder of an older copy still finds the payload in its content.
    private readonly object _lineage;

    private PreservedPayload(
        PreservedFormat format,
        PreservedKind kind,
        PreservedAnchor anchor,
        string? namespaceUri,
        string localName,
        string? prefix,
        string? extensionUri,
        string? text,
        byte[]? data,
        PreservedNamespace[] namespaces,
        PreservedMceContext? mce,
        PreservedRelationshipReference[] references)
    {
        Format = format;
        Kind = kind;
        Anchor = anchor;
        NamespaceUri = namespaceUri;
        LocalName = localName;
        Prefix = prefix;
        ExtensionUri = extensionUri;
        _text = text;
        _data = data;
        _namespaces = namespaces;
        Mce = mce;
        _references = references;
        _lineage = new object();
        ByteSize = text is not null ? Encoding.UTF8.GetByteCount(text) : data!.Length;
    }

    private PreservedPayload(PreservedPayload source, string text, PreservedRelationshipReference[] references)
        : this(source.Format, source.Kind, source.Anchor, source.NamespaceUri, source.LocalName, source.Prefix, source.ExtensionUri, text, null, source._namespaces, source.Mce, references)
    {
        _lineage = source._lineage;
    }

    private PreservedPayload(PreservedPayload source, byte[] ascii)
        : this(source, source.Anchor)
    {
        _text = null;
        _ascii = ascii;
        ByteSize = ascii.Length;
    }

    private PreservedPayload(PreservedPayload source, PreservedAnchor anchor)
    {
        Format = source.Format;
        Kind = source.Kind;
        Anchor = anchor;
        NamespaceUri = source.NamespaceUri;
        LocalName = source.LocalName;
        Prefix = source.Prefix;
        ExtensionUri = source.ExtensionUri;
        _text = source._text;
        _ascii = source._ascii;
        _data = source._data;
        _namespaces = source._namespaces;
        Mce = source.Mce;
        _references = source._references;
        _lineage = source._lineage;
        ByteSize = source.ByteSize;
        Element = source.Element;
    }

    /// <summary>Gets the format that produced the payload.</summary>
    public PreservedFormat Format { get; }

    /// <summary>Gets what the payload holds.</summary>
    public PreservedKind Kind { get; }

    /// <summary>Gets where the payload sits in its node.</summary>
    public PreservedAnchor Anchor { get; }

    /// <summary>
    /// Gets the namespace name of the payload's root element or attribute, or <see langword="null"/> when it has none (for
    /// a record, <see langword="null"/>).
    /// </summary>
    public string? NamespaceUri { get; }

    /// <summary>
    /// Gets the local name of the payload's root element or attribute, or the record type name of a
    /// <see cref="PreservedKind.Record"/>. Together with <see cref="NamespaceUri"/> it identifies the content in
    /// diagnostics and in the inventory.
    /// </summary>
    public string LocalName { get; }

    /// <summary>Gets the prefix the root element or attribute had in the source, or <see langword="null"/> when it had none.</summary>
    public string? Prefix { get; }

    /// <summary>Gets the URI of a <see cref="PreservedKind.Extension"/> (the <c>uri</c> attribute of its <c>ext</c> element), or <see langword="null"/>.</summary>
    public string? ExtensionUri { get; }

    /// <summary>
    /// Gets the XML text of the element exactly as read (the attribute value for <see cref="PreservedKind.Attribute"/>), or
    /// <see langword="null"/> for a binary payload.
    /// </summary>
    /// <remarks>The timing of a slide is kept in a more compact form and its text is made anew at each call, so ask once.</remarks>
    public string? Text => _ascii is null ? _text : Encoding.ASCII.GetString(_ascii);

    /// <summary>Gets the XML text as ASCII when the payload keeps it like that; empty for every other payload.</summary>
    internal ReadOnlyMemory<byte> AsciiText => _ascii;

    /// <summary>Tells whether the XML text contains some characters, without making the text for it.</summary>
    /// <param name="value">The characters.</param>
    /// <returns><see langword="true"/> when it does; <see langword="false"/> for a binary payload.</returns>
    internal bool TextContains(string value)
    {
        if (_ascii is null)
        {
            return _text is not null && _text.Contains(value, StringComparison.Ordinal);
        }

        Span<byte> bytes = value.Length <= 256 ? stackalloc byte[value.Length] : new byte[value.Length];
        return Ascii.FromUtf16(value, bytes, out _) == OperationStatus.Done && _ascii.AsSpan().IndexOf(bytes) >= 0;
    }

    /// <summary>Returns the same XML payload with its text kept as ASCII.</summary>
    /// <param name="ascii">The text, which is not copied.</param>
    /// <returns>The payload.</returns>
    internal PreservedPayload WithAscii(byte[] ascii)
    {
        return new PreservedPayload(this, ascii);
    }

    /// <summary>Gets the bytes of a binary payload; empty for an XML payload. The bytes must not be modified.</summary>
    public ReadOnlyMemory<byte> Data => _data;

    /// <summary>Gets a value indicating whether the payload holds bytes (<see cref="Data"/>) rather than XML text.</summary>
    public bool IsBinary => _data is not null;

    /// <summary>Gets the namespace declarations that the text needs and that were made outside it, in document order.</summary>
    public IReadOnlyList<PreservedNamespace> Namespaces => _namespaces;

    /// <summary>Gets the markup-compatibility context of the payload, or <see langword="null"/> when it was read outside any.</summary>
    public PreservedMceContext? Mce { get; }

    /// <summary>Gets the recorded places of relationship IDs in <see cref="Text"/>, in ascending order of position.</summary>
    public IReadOnlyList<PreservedRelationshipReference> RelationshipReferences => _references;

    /// <summary>Gets the size of the content in bytes: the UTF-8 length of <see cref="Text"/>, or the length of <see cref="Data"/>.</summary>
    public int ByteSize { get; }

    /// <summary>Creates a payload that holds XML text of the OOXML or ODF format.</summary>
    /// <param name="format"><see cref="PreservedFormat.Ooxml"/> or <see cref="PreservedFormat.Odf"/>.</param>
    /// <param name="kind">What the text is; not <see cref="PreservedKind.Record"/>.</param>
    /// <param name="anchor">Where the payload sits; it must fit the kind (see remarks).</param>
    /// <param name="namespaceUri">The namespace name of the root element or attribute; <see langword="null"/> or empty for none.</param>
    /// <param name="localName">The local name of the root element or attribute.</param>
    /// <param name="text">The element text exactly as read (not empty), or the attribute value for an attribute.</param>
    /// <param name="prefix">The prefix of the root element or attribute in the source, or <see langword="null"/>.</param>
    /// <param name="namespaces">The declarations the text needs from outside; a prefix may appear once.</param>
    /// <param name="mce">The markup-compatibility context, or <see langword="null"/>.</param>
    /// <param name="relationshipReferences">The recorded relationship-ID places in <paramref name="text"/>, ascending and not overlapping.</param>
    /// <param name="extensionUri">The URI of an extension; only for <see cref="PreservedKind.Extension"/>.</param>
    /// <returns>The payload.</returns>
    /// <remarks>
    /// An <see cref="PreservedKind.Attribute"/> sits at <see cref="PreservedAnchor.Attributes"/> and nowhere else; an
    /// <see cref="PreservedKind.Extension"/> sits at <see cref="PreservedAnchor.ExtensionList"/>; an
    /// <see cref="PreservedKind.AlternateContent"/> needs an <paramref name="mce"/> with a selected choice and no other kind
    /// may have one; MCE context and alternate content exist in OOXML only.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="localName"/> or <paramref name="text"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">An argument breaks one of the rules above.</exception>
    public static PreservedPayload CreateXml(
        PreservedFormat format,
        PreservedKind kind,
        PreservedAnchor anchor,
        string? namespaceUri,
        string localName,
        string text,
        string? prefix = null,
        IEnumerable<PreservedNamespace>? namespaces = null,
        PreservedMceContext? mce = null,
        IEnumerable<PreservedRelationshipReference>? relationshipReferences = null,
        string? extensionUri = null)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (format is not (PreservedFormat.Ooxml or PreservedFormat.Odf))
        {
            throw new ArgumentException("An XML payload is of the OOXML or ODF format; binary PPT records use CreateRecord.", nameof(format));
        }

        if (kind is PreservedKind.Record || !Enum.IsDefined(kind))
        {
            throw new ArgumentException("An XML payload cannot be a record.", nameof(kind));
        }

        ArgumentException.ThrowIfNullOrEmpty(localName);
        if (kind != PreservedKind.Attribute && text.Length == 0)
        {
            throw new ArgumentException("The text of an element payload must not be empty.", nameof(text));
        }

        if (extensionUri is not null && kind != PreservedKind.Extension)
        {
            throw new ArgumentException("Only an extension has an extension URI.", nameof(extensionUri));
        }

        if (mce is not null && format != PreservedFormat.Ooxml)
        {
            throw new ArgumentException("Markup-compatibility context exists in OOXML only.", nameof(mce));
        }

        ValidateAnchor(kind, anchor, nameof(anchor));
        bool alternateContent = kind == PreservedKind.AlternateContent;
        if (alternateContent && mce?.SelectedChoice is null)
        {
            throw new ArgumentException("An alternate-content payload needs an MCE context with the selected choice.", nameof(mce));
        }

        if (!alternateContent && mce?.SelectedChoice is not null)
        {
            throw new ArgumentException("Only an alternate-content payload has a selected choice.", nameof(mce));
        }

        PreservedNamespace[] declared = CopyNamespaces(namespaces);
        PreservedRelationshipReference[] references = CopyReferences(relationshipReferences, text);
        return new PreservedPayload(
            format,
            kind,
            anchor,
            string.IsNullOrEmpty(namespaceUri) ? null : namespaceUri,
            localName,
            string.IsNullOrEmpty(prefix) ? null : prefix,
            extensionUri,
            text,
            null,
            declared,
            mce,
            references);
    }

    /// <summary>Creates a payload that holds the bytes of a record of the binary PowerPoint format.</summary>
    /// <param name="anchor">Where the payload sits: before or after a child, or part level.</param>
    /// <param name="recordName">The record type name, for example <c>RT_ExternalOleObjectStg</c>; shown in diagnostics and the inventory.</param>
    /// <param name="data">The bytes; they are copied.</param>
    /// <returns>The payload, of format <see cref="PreservedFormat.Ppt"/> and kind <see cref="PreservedKind.Record"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="recordName"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="recordName"/> is empty or <paramref name="anchor"/> is attributes or extension list.</exception>
    public static PreservedPayload CreateRecord(PreservedAnchor anchor, string recordName, ReadOnlySpan<byte> data)
    {
        ArgumentException.ThrowIfNullOrEmpty(recordName);
        ValidateAnchor(PreservedKind.Record, anchor, nameof(anchor));
        return new PreservedPayload(
            PreservedFormat.Ppt,
            PreservedKind.Record,
            anchor,
            null,
            recordName,
            null,
            null,
            null,
            data.ToArray(),
            s_noNamespaces,
            null,
            s_noReferences);
    }

    /// <summary>Returns the same payload at another anchor.</summary>
    /// <param name="anchor">The new anchor; it must fit the kind of the payload.</param>
    /// <returns>A payload that shares the content of this one; this payload when the anchor is unchanged.</returns>
    /// <exception cref="ArgumentException"><paramref name="anchor"/> does not fit the kind of the payload.</exception>
    public PreservedPayload WithAnchor(PreservedAnchor anchor)
    {
        if (anchor == Anchor)
        {
            return this;
        }

        ValidateAnchor(Kind, anchor, nameof(anchor));
        return new PreservedPayload(this, anchor);
    }

    /// <summary>Returns the same XML payload with other attribute values in its text; a holder of this one still finds it in its content.</summary>
    /// <param name="text">The text, which names the same prefixes.</param>
    /// <param name="relationshipReferences">The recorded relationship-ID places in <paramref name="text"/>.</param>
    /// <returns>The payload.</returns>
    internal PreservedPayload WithText(string text, IEnumerable<PreservedRelationshipReference> relationshipReferences)
    {
        ArgumentException.ThrowIfNullOrEmpty(text);
        return new PreservedPayload(this, text, CopyReferences(relationshipReferences, text));
    }

    /// <summary>Returns the relationship ID that <paramref name="reference"/> records, read from <see cref="Text"/>.</summary>
    /// <param name="reference">One of <see cref="RelationshipReferences"/>.</param>
    /// <returns>The attribute value.</returns>
    /// <exception cref="ArgumentException">The reference lies outside the text, or the payload is binary.</exception>
    public string GetRelationshipId(PreservedRelationshipReference reference)
    {
        if (Text is null || reference.ValueStart < 0 || reference.ValueLength < 0 || reference.ValueStart + reference.ValueLength > Text.Length)
        {
            throw new ArgumentException("The reference does not lie inside the text of this payload.", nameof(reference));
        }

        return Text.Substring(reference.ValueStart, reference.ValueLength);
    }

    /// <summary>Returns a text such as <c>Ooxml Element p14:foo at BeforeChild(2)</c> for messages and tests.</summary>
    /// <returns>The text.</returns>
    public override string ToString()
    {
        string name = Prefix is { Length: > 0 } ? Prefix + ":" + LocalName : LocalName;
        return Format + " " + Kind + " " + name + " at " + Anchor + " (" + ByteSize.ToString(CultureInfo.InvariantCulture) + " bytes)";
    }

    /// <summary>Gets the element that held the payload, when that is an element below the one of the node and the model holds it as a value; <see langword="null"/> for the element of the node.</summary>
    internal PreservedElement? Element { get; private init; }

    /// <summary>Gives the payload the element that held it. A payload other than an attribute moves to <see cref="PreservedAnchor.PartLevel"/>.</summary>
    /// <param name="path">The path of the element from the element of the node.</param>
    /// <param name="position">The number of known children of the element in front of the payload.</param>
    /// <returns>The copy.</returns>
    internal PreservedPayload InElement(string path, int position)
    {
        return new PreservedPayload(this, Kind == PreservedKind.Attribute ? Anchor : PreservedAnchor.PartLevel) { Element = new PreservedElement(path, position) };
    }

    /// <summary>Returns whether <paramref name="other"/> is this payload or a copy of it at another anchor.</summary>
    internal bool IsSameEntryAs(PreservedPayload other)
    {
        return ReferenceEquals(_lineage, other._lineage);
    }

    private static void ValidateAnchor(PreservedKind kind, PreservedAnchor anchor, string parameterName)
    {
        PreservedAnchorKind anchorKind = anchor.Kind;
        bool onAttributes = anchorKind == PreservedAnchorKind.Attributes;
        if ((kind == PreservedKind.Attribute) != onAttributes)
        {
            throw new ArgumentException("An attribute sits at the attributes anchor, and nothing else does.", parameterName);
        }

        if (kind == PreservedKind.Extension && anchorKind != PreservedAnchorKind.ExtensionList)
        {
            throw new ArgumentException("An extension sits in the extension list.", parameterName);
        }

        if (kind == PreservedKind.Record && anchorKind == PreservedAnchorKind.ExtensionList)
        {
            throw new ArgumentException("A binary record does not sit in an extension list.", parameterName);
        }
    }

    private static PreservedNamespace[] CopyNamespaces(IEnumerable<PreservedNamespace>? namespaces)
    {
        if (namespaces is null)
        {
            return s_noNamespaces;
        }

        var list = new List<PreservedNamespace>();
        foreach (PreservedNamespace declaration in namespaces)
        {
            if (declaration.Prefix is null || declaration.NamespaceUri is null
                || (declaration.NamespaceUri.Length == 0 && declaration.Prefix.Length != 0))
            {
                throw new ArgumentException("A namespace declaration needs a prefix and a namespace name; only the default namespace can be undeclared.", nameof(namespaces));
            }

            foreach (PreservedNamespace existing in list)
            {
                if (string.Equals(existing.Prefix, declaration.Prefix, StringComparison.Ordinal))
                {
                    throw new ArgumentException("The prefix '" + declaration.Prefix + "' is declared twice.", nameof(namespaces));
                }
            }

            list.Add(declaration);
        }

        return list.Count == 0 ? s_noNamespaces : list.ToArray();
    }

    private static PreservedRelationshipReference[] CopyReferences(IEnumerable<PreservedRelationshipReference>? references, string text)
    {
        if (references is null)
        {
            return s_noReferences;
        }

        var list = new List<PreservedRelationshipReference>();
        int previousEnd = 0;
        foreach (PreservedRelationshipReference reference in references)
        {
            if (string.IsNullOrEmpty(reference.AttributeName))
            {
                throw new ArgumentException("A relationship reference needs the name of its attribute.", nameof(references));
            }

            if (reference.ValueStart < previousEnd || reference.ValueLength < 1 || reference.ValueStart > text.Length - reference.ValueLength)
            {
                throw new ArgumentException(
                    "Relationship references must be non-empty, lie inside the text, ascend and not overlap (offending attribute '" + reference.AttributeName + "').",
                    nameof(references));
            }

            previousEnd = reference.ValueStart + reference.ValueLength;
            list.Add(reference);
        }

        return list.Count == 0 ? s_noReferences : list.ToArray();
    }
}

/// <summary>The element that held a payload: one below the element of the node that keeps it.</summary>
/// <param name="Path">The path from the element of the node, which the mapper of the node makes.</param>
/// <param name="Position">The number of known children of the element in front of the payload.</param>
internal sealed record PreservedElement(string Path, int Position);
