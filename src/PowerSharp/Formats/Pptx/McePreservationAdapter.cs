// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Xml;
using PowerSharp.Packaging.Mce;
using PowerSharp.Packaging.Xml;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Formats.Pptx;

/// <summary>
/// The preservation sink of an <see cref="MceXmlReader"/> in the OOXML readers: it turns what the reader leaves out of the processed view,
/// and every <c>mc:AlternateContent</c> block, into <see cref="PreservedPayload"/>s of the model node being read, with the namespace
/// declarations and the markup-compatibility context they are written back with (spec 01 section 6.4, spec 06 section 6.7, FR-PKG-232,
/// FR-PKG-233, FR-PKG-236, FR-PKG-240, FR-PKG-241, FR-ARC-020).
/// </summary>
/// <remarks>
/// <para>
/// <b>Target.</b> Payloads go to <see cref="Target"/>, which the format reader sets as it moves from one model node to the next
/// (<see cref="SetTarget"/>); the reader keeps calling this sink. An ignored element, a wrapper and a block sit at
/// <see cref="PreservedAnchor.BeforeChild"/> of the child index the reader gives, which the format reader can map to the index among the
/// node's known children; an attribute sits at <see cref="PreservedAnchor.Attributes"/>.
/// </para>
/// <para>
/// <b>Payloads.</b> The kinds are <see cref="PreservedKind.Element"/>, <see cref="PreservedKind.Attribute"/>,
/// <see cref="PreservedKind.ProcessContentWrapper"/> and <see cref="PreservedKind.AlternateContent"/>, of format
/// <see cref="PreservedFormat.Ooxml"/>; the text is what the reader delivered, unchanged. The name is that of the root element of the text
/// or of the attribute.
/// </para>
/// <para>
/// <b>Namespaces.</b> <see cref="PreservedPayload.Namespaces"/> lists the declarations made outside the text that it needs: for an
/// attribute, its own prefix; for a block, <see cref="AlternateContentRecord.NamespaceContext"/> and, as for an ignored element or a wrapper, the
/// prefixes that markup-compatibility values in the text use (<c>mc:Ignorable</c>, <c>mc:ProcessContent</c>, <c>mc:MustUnderstand</c>,
/// <c>mc:PreserveElements</c>, <c>mc:PreserveAttributes</c> and <c>Requires</c> of <c>mc:Choice</c>) and that the text does not declare,
/// as the reader resolves them. Then come the prefixes of the tokens of the MCE context. Each prefix is declared once.
/// </para>
/// <para>
/// <b>MCE context.</b> <see cref="PreservedPayload.Mce"/> holds the tokens of <see cref="MceXmlReader.GetPreservationScope"/> where the
/// payload goes back, and for a block the selected choice; it is <see langword="null"/> for other payloads read outside any
/// markup-compatibility value. A prefix bound to two namespaces in scope keeps the binding of the innermost element, or the one the text
/// needs; a token whose prefix then names another namespace is left out of the context.
/// </para>
/// <para>
/// <b>Relationship references.</b> Every attribute in the relationships namespace (<c>r:id</c>, <c>r:embed</c>, <c>r:link</c>, <c>r:pict</c> and any
/// other <c>r:</c> attribute) with a value is recorded in <see cref="PreservedPayload.RelationshipReferences"/>: in the text of an element, wrapper
/// or block where its value stands between the quotes, and for an attribute payload as the whole value (FR-PPTX-108, spec 01 section 6.4).
/// </para>
/// <para>
/// <b>Limit.</b> The UTF-8 size of every payload counts against <see cref="ResourceLimits.MaxPreservedBytesPerPart"/>; the payload that
/// exceeds it reports PS0511 and fails with <see cref="ResourceLimitExceededException"/> before it is added. One adapter serves one part;
/// the <see cref="Preservation.PreservedXmlRecorder"/> of the part adds the elements and attributes that no mapper reads through it, so they count against
/// the same limit.
/// </para>
/// </remarks>
internal sealed class McePreservationAdapter : IMcePreservationSink
{
    private const string MceUri = "http://schemas.openxmlformats.org/markup-compatibility/2006";
    private const string XmlPrefix = "xml";
    private const string XmlnsPrefix = "xmlns";
    private const string RelationshipsUri = PowerSharp.Packaging.Namespaces.OoxmlNamespaces.RelationshipsTransitional;
    private const string RelationshipsStrictUri = PowerSharp.Packaging.Namespaces.OoxmlNamespaces.RelationshipsStrict;

    private readonly MceXmlReader _reader;
    private readonly DiagnosticsReporter _diagnostics;
    private readonly long _maxBytes;
    private readonly string? _partName;
    private ModelNode _target;
    private Func<int, int>? _childIndexMap;
    private long _bytes;

    /// <summary>Initializes a new instance.</summary>
    /// <param name="reader">The reader of the part; the adapter asks it for the scope of delivered content and for prefixes.</param>
    /// <param name="target">The model node that receives the first payloads.</param>
    /// <param name="scope">The operation, which gives the limit and the diagnostics.</param>
    /// <param name="partName">The part name that diagnostics name, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="reader"/>, <paramref name="target"/> or <paramref name="scope"/> is <see langword="null"/>.</exception>
    /// <remarks>The adapter does not attach itself: give it to the reader with <see cref="MceXmlReader.SetPreservationSink"/>.</remarks>
    public McePreservationAdapter(MceXmlReader reader, ModelNode target, OperationScope scope, string? partName = null)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(scope);
        _reader = reader;
        _target = target;
        _diagnostics = scope.Diagnostics;
        _maxBytes = scope.Limits.MaxPreservedBytesPerPart;
        _partName = partName;
    }

    /// <summary>Gets the model node that receives the payloads.</summary>
    public ModelNode Target => _target;

    /// <summary>Gets the UTF-8 size of the payloads added so far, which counts against <see cref="ResourceLimits.MaxPreservedBytesPerPart"/>.</summary>
    public long PreservedBytes => _bytes;

    /// <summary>Sets the model node that receives the payloads from the next delivery on.</summary>
    /// <param name="target">The node.</param>
    /// <param name="childIndexMap">
    /// Maps the child index the reader gives, which counts the elements of the processed view, to the index among the known children of
    /// <paramref name="target"/> that the anchor counts; <see langword="null"/> when they are the same.
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="target"/> is <see langword="null"/>.</exception>
    public void SetTarget(ModelNode target, Func<int, int>? childIndexMap = null)
    {
        ArgumentNullException.ThrowIfNull(target);
        _target = target;
        _childIndexMap = childIndexMap;
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentException"><paramref name="rawXml"/> is not a well-formed element.</exception>
    public void OnIgnoredElement(string rawXml, int childIndex)
    {
        AddIgnoredElement(rawXml, childIndex, placement: null);
    }

    /// <summary>Adds an element that the reader left out (<see cref="OnIgnoredElement"/>) with the place where it stood.</summary>
    /// <param name="rawXml">The element as XML.</param>
    /// <param name="childIndex">The child index that the map of the target takes.</param>
    /// <param name="placement">Where the element stood, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentException"><paramref name="rawXml"/> is not a well-formed element.</exception>
    public void AddIgnoredElement(string rawXml, int childIndex, Preservation.PreservedPlacement? placement)
    {
        ArgumentNullException.ThrowIfNull(rawXml);
        Count(rawXml);
        Fragment fragment = Inspect(rawXml, scanValues: true, nameof(rawXml));
        Add(PreservedKind.Element, Anchor(childIndex), fragment, rawXml, fragment.Needed, selectedChoice: null, _reader.GetPreservationScope(), placement: placement);
    }

    /// <inheritdoc />
    public void OnIgnoredAttribute(string namespaceUri, string localName, string prefix, string value)
    {
        _ = AddAttribute(namespaceUri, localName, prefix, value, _reader.GetPreservationScope());
    }

    /// <summary>
    /// Adds an element, as raw XML, at an anchor that the caller chose, with the markup-compatibility values in scope where it goes back: an element
    /// of the processed view that no mapper reads (<see cref="Preservation.PreservedXmlRecorder"/>, FR-PPTX-100), or an extension (FR-PPTX-102).
    /// </summary>
    /// <param name="kind"><see cref="PreservedKind.Element"/> or <see cref="PreservedKind.Extension"/>.</param>
    /// <param name="anchor">Where the payload sits; it must fit the kind.</param>
    /// <param name="rawXml">The element as XML, with the declarations its names need (<see cref="MceXmlReader.ReadRawElement(out PowerSharp.Packaging.Mce.MceScope)"/>).</param>
    /// <param name="scope">The markup-compatibility values in scope where the element goes back.</param>
    /// <param name="extensionUri">The URI of an extension, or <see langword="null"/>.</param>
    /// <returns>The payload, which is added to <see cref="Target"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="rawXml"/> or <paramref name="scope"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="rawXml"/> is not a well-formed element, or the anchor does not fit the kind.</exception>
    /// <exception cref="ResourceLimitExceededException">The payload exceeds <see cref="ResourceLimits.MaxPreservedBytesPerPart"/> (PS0511).</exception>
    public PreservedPayload AddElement(PreservedKind kind, PreservedAnchor anchor, string rawXml, MceScope scope, string? extensionUri = null)
    {
        return AddElement(kind, anchor, rawXml, scope, extensionUri, isFromReader: false);
    }

    /// <summary>Adds an element like the public method; <paramref name="isFromReader"/> says that the text is just as <see cref="MceXmlReader.ReadRawElement(out PowerSharp.Packaging.Mce.MceScope)"/> gave it.</summary>
    internal PreservedPayload AddElement(PreservedKind kind, PreservedAnchor anchor, string rawXml, MceScope scope, string? extensionUri, bool isFromReader)
    {
        ArgumentNullException.ThrowIfNull(rawXml);
        ArgumentNullException.ThrowIfNull(scope);
        if (kind is not (PreservedKind.Element or PreservedKind.Extension))
        {
            throw new ArgumentException("Only an element or an extension is added as raw XML at a chosen anchor.", nameof(kind));
        }

        Count(rawXml);
        Fragment fragment = isFromReader && TryInspect(rawXml, out Fragment simple) ? simple : Inspect(rawXml, scanValues: true, nameof(rawXml));
        return Add(kind, anchor, fragment, rawXml, fragment.Needed, selectedChoice: null, scope, extensionUri);
    }

    /// <summary>
    /// Adds an attribute at <see cref="PreservedAnchor.Attributes"/>: one in an ignored namespace that the reader left out, or one that no mapper
    /// reads (FR-PPTX-101). The payload's text is the value.
    /// </summary>
    /// <param name="namespaceUri">The attribute's namespace, empty for none.</param>
    /// <param name="localName">The attribute's local name.</param>
    /// <param name="prefix">The prefix the attribute was written with, empty for none.</param>
    /// <param name="value">The attribute's value.</param>
    /// <param name="scope">The markup-compatibility values in scope at the element the attribute sits on.</param>
    /// <param name="placement">The element that the attribute sits on, when it is below the element of the target, or <see langword="null"/>.</param>
    /// <returns>The payload, which is added to <see cref="Target"/>.</returns>
    /// <exception cref="ArgumentNullException">An argument other than <paramref name="placement"/> is <see langword="null"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">The payload exceeds <see cref="ResourceLimits.MaxPreservedBytesPerPart"/> (PS0511).</exception>
    public PreservedPayload AddAttribute(string namespaceUri, string localName, string prefix, string value, MceScope scope, Preservation.PreservedPlacement? placement = null)
    {
        ArgumentNullException.ThrowIfNull(namespaceUri);
        ArgumentNullException.ThrowIfNull(localName);
        ArgumentNullException.ThrowIfNull(prefix);
        ArgumentNullException.ThrowIfNull(value);
        ArgumentNullException.ThrowIfNull(scope);
        Count(value);
        var needed = new List<PreservedNamespace>(1);
        if (prefix.Length != 0 && namespaceUri.Length != 0 && IsDeclarable(prefix))
        {
            needed.Add(new PreservedNamespace(prefix, namespaceUri));
        }

        List<PreservedRelationshipReference>? references = null;
        if (IsRelationshipsNamespace(namespaceUri) && value.Length != 0)
        {
            references = [new PreservedRelationshipReference(prefix.Length == 0 ? localName : prefix + ":" + localName, 0, value.Length)];
        }

        var name = new Fragment(namespaceUri, localName, prefix, needed, references);
        return Add(PreservedKind.Attribute, PreservedAnchor.Attributes, name, value, needed, selectedChoice: null, scope, placement: placement);
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentException">The raw XML of <paramref name="record"/> is not a well-formed element.</exception>
    public void OnAlternateContent(AlternateContentRecord record, int childIndex)
    {
        AddAlternateContent(record, childIndex, placement: null);
    }

    /// <summary>Adds an <c>mc:AlternateContent</c> block (<see cref="OnAlternateContent"/>) with the place where it stood.</summary>
    /// <param name="record">The block.</param>
    /// <param name="childIndex">The child index that the map of the target takes.</param>
    /// <param name="placement">Where the block stood, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentException">The raw XML of <paramref name="record"/> is not a well-formed element.</exception>
    public void AddAlternateContent(AlternateContentRecord record, int childIndex, Preservation.PreservedPlacement? placement)
    {
        ArgumentNullException.ThrowIfNull(record);
        ArgumentNullException.ThrowIfNull(record.RawXml);
        ArgumentNullException.ThrowIfNull(record.NamespaceContext);
        Count(record.RawXml);
        Fragment fragment = Inspect(record.RawXml, scanValues: true, nameof(record));
        var needed = new List<PreservedNamespace>(record.NamespaceContext.Count);
        var prefixes = new HashSet<string>(StringComparer.Ordinal);
        foreach (KeyValuePair<string, string> declaration in record.NamespaceContext)
        {
            if (IsDeclarable(declaration.Key) && declaration.Value.Length != 0 && prefixes.Add(declaration.Key))
            {
                needed.Add(new PreservedNamespace(declaration.Key, declaration.Value));
            }
        }

        // A reader that cannot list its declarations gives the default namespace only, so a prefix that only a value names (Requires of an mc:Choice, mc:Ignorable) comes from the
        // values of the text, as for an ignored element.
        foreach (PreservedNamespace declaration in fragment.Needed)
        {
            if (prefixes.Add(declaration.Prefix))
            {
                needed.Add(declaration);
            }
        }

        Add(PreservedKind.AlternateContent, Anchor(childIndex), fragment, record.RawXml, needed, record.SelectedChoice, _reader.GetPreservationScope(), placement: placement);
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentException"><paramref name="rawStartTag"/> is not a well-formed start tag.</exception>
    public void OnProcessContentWrapper(string rawStartTag, int childIndex)
    {
        ArgumentNullException.ThrowIfNull(rawStartTag);
        Count(rawStartTag);

        // The start tag alone is not well-formed; closed with the end tag of its name, it is.
        int end = 1;
        while (end < rawStartTag.Length && rawStartTag[end] is not (' ' or '\t' or '\r' or '\n' or '/' or '>'))
        {
            end++;
        }

        string closed = rawStartTag.EndsWith("/>", StringComparison.Ordinal) || end <= 1
            ? rawStartTag
            : rawStartTag + "</" + rawStartTag[1..end] + ">";
        Fragment fragment = Inspect(closed, scanValues: true, nameof(rawStartTag));
        Add(PreservedKind.ProcessContentWrapper, Anchor(childIndex), fragment, rawStartTag, fragment.Needed, selectedChoice: null, _reader.GetPreservationScope());
    }

    private static bool IsDeclarable(string prefix)
    {
        return !string.Equals(prefix, XmlPrefix, StringComparison.Ordinal) && !string.Equals(prefix, XmlnsPrefix, StringComparison.Ordinal);
    }

    // The prefix of a token: the token itself for mc:Ignorable and mc:MustUnderstand, the part before the colon of a qualified name,
    // or the empty string for a name without one.
    private static string PrefixOf(string token, bool isPrefixKind)
    {
        if (isPrefixKind)
        {
            return token;
        }

        int colon = token.IndexOf(':', StringComparison.Ordinal);
        return colon < 0 ? string.Empty : token[..colon];
    }

    private static XmlReaderSettings CreateFragmentSettings()
    {
        return new XmlReaderSettings
        {
            ConformanceLevel = ConformanceLevel.Fragment,
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            CheckCharacters = false,
            IgnoreComments = true,
            IgnoreProcessingInstructions = true,
            IgnoreWhitespace = true,
            CloseInput = true,
        };
    }

    // Counts the size of a payload against MaxPreservedBytesPerPart before anything of it is built.
    private void Count(string text)
    {
        Count(Encoding.UTF8.GetByteCount(text));
    }

    private void Count(int bytes)
    {
        long next = _bytes + bytes;
        if (next > _maxBytes)
        {
            bool hasLine = _reader.HasLineInfo();
            _diagnostics.ThrowLimitExceeded(
                LimitIds.MaxPreservedBytesPerPart,
                _maxBytes,
                next,
                new DiagnosticLocation(PartName: _partName, Line: hasLine ? _reader.LineNumber : null, Column: hasLine ? _reader.LinePosition : null));
        }

        _bytes = next;
    }

    private PreservedAnchor Anchor(int childIndex)
    {
        return PreservedAnchor.BeforeChild(_childIndexMap is null ? childIndex : _childIndexMap(childIndex));
    }

    /// <summary>
    /// Adds an element from its raw XML in UTF-8 when it is plain (<see cref="Preservation.RawXmlScan.TryGetPlainStartTag"/>) and names no relationship and nothing of markup compatibility. The payload keeps the bytes.
    /// </summary>
    /// <param name="anchor">Where the element goes.</param>
    /// <param name="xml">The element as the raw reader wrote it, which is copied.</param>
    /// <param name="scope">The markup-compatibility values in scope where the element was.</param>
    /// <param name="startTag">The start tag of the element.</param>
    /// <returns>The payload, or <see langword="null"/> when the element has to be added as text.</returns>
    internal PreservedPayload? TryAddPlainElement(PreservedAnchor anchor, ReadOnlySpan<byte> xml, MceScope scope, out string? startTag)
    {
        if (!Preservation.RawXmlScan.TryGetPlainStartTag(xml, out startTag) || !TryInspect(startTag, out Fragment fragment))
        {
            return null;
        }

        Count(xml.Length);
        return Add(PreservedKind.Element, anchor, fragment, startTag, fragment.Needed, selectedChoice: null, scope, ascii: xml.ToArray());
    }

    // Without the namespaces of relationships and markup compatibility in the text there is only the name to read.
    private static bool TryInspect(string xml, out Fragment fragment)
    {
        fragment = default;
        if (xml.Contains(MceUri, StringComparison.Ordinal)
            || xml.Contains(RelationshipsUri, StringComparison.Ordinal)
            || xml.Contains(RelationshipsStrictUri, StringComparison.Ordinal)
            || !Preservation.RawXmlScan.TryGetRootName(xml, out string? namespaceUri, out string? localName, out string? prefix))
        {
            return false;
        }

        fragment = new Fragment(namespaceUri, localName, prefix, []);
        return true;
    }

    // Reads the name of the root element of the XML, the places of the relationship references in it and, when asked, the prefixes that
    // markup-compatibility values in it use without a declaration in it, resolved by the MCE reader where the content was.
    private Fragment Inspect(string xml, bool scanValues, string parameterName)
    {
        string? namespaceUri = null;
        string? localName = null;
        string? prefix = null;
        var needed = new List<PreservedNamespace>();
        var neededPrefixes = new HashSet<string>(StringComparer.Ordinal);
        List<(string Value, bool IsPrefixKind)> values = [];
        List<PreservedRelationshipReference>? references = null;
        List<int>? lineStarts = null;
        try
        {
            XmlReaderSettings settings = CreateFragmentSettings();
            using XmlReader reader = SafeXml.TryCreatePieceReader(xml, settings) ?? XmlReader.Create(new StringReader(xml), settings);
            while (reader.Read())
            {
                if (reader.NodeType != XmlNodeType.Element)
                {
                    continue;
                }

                if (localName is null)
                {
                    namespaceUri = reader.NamespaceURI;
                    localName = reader.LocalName;
                    prefix = reader.Prefix;
                }

                CollectReferences(reader, xml, ref lineStarts, ref references);
                if (!scanValues)
                {
                    continue;
                }

                CollectMceValues(reader, values);
                foreach ((string value, bool isPrefixKind) in values)
                {
                    AddUndeclared(reader, value, isPrefixKind, needed, neededPrefixes);
                }

                values.Clear();
            }
        }
        catch (XmlException exception)
        {
            throw new ArgumentException("The preserved XML is not well-formed: " + exception.Message, parameterName, exception);
        }

        if (localName is null)
        {
            throw new ArgumentException("The preserved XML has no element.", parameterName);
        }

        return new Fragment(namespaceUri!, localName, prefix!, needed, references);
    }

    private static bool IsRelationshipsNamespace(string namespaceUri)
    {
        return string.Equals(namespaceUri, RelationshipsUri, StringComparison.Ordinal)
            || string.Equals(namespaceUri, RelationshipsStrictUri, StringComparison.Ordinal);
    }

    // Records where the value of each attribute in the relationships namespace of the element the reader is on stands in the text: the line and
    // column of the attribute name, which the reader of the fragment gives, then the quoted value that follows the name (FR-PPTX-108).
    private static void CollectReferences(XmlReader reader, string xml, ref List<int>? lineStarts, ref List<PreservedRelationshipReference>? references)
    {
        if (!reader.MoveToFirstAttribute())
        {
            return;
        }

        do
        {
            if (!IsRelationshipsNamespace(reader.NamespaceURI) || reader.Value.Length == 0 || reader is not IXmlLineInfo info || !info.HasLineInfo())
            {
                continue;
            }

            lineStarts ??= FindLineStarts(xml);
            int line = info.LineNumber - 1;
            if (line < 0 || line >= lineStarts.Count)
            {
                continue;
            }

            int position = lineStarts[line] + info.LinePosition - 1;
            if (TryFindQuotedValue(xml, position, out int start, out int length))
            {
                (references ??= []).Add(new PreservedRelationshipReference(reader.Name, start, length));
            }
        }
        while (reader.MoveToNextAttribute());

        _ = reader.MoveToElement();
    }

    // The index of the first character of each line, with the line breaks of XML 1.0 (CR LF, CR and LF) that line numbers count.
    private static List<int> FindLineStarts(string xml)
    {
        var starts = new List<int> { 0 };
        for (int i = 0; i < xml.Length; i++)
        {
            char c = xml[i];
            if (c == '\r')
            {
                if (i + 1 < xml.Length && xml[i + 1] == '\n')
                {
                    i++;
                }

                starts.Add(i + 1);
            }
            else if (c == '\n')
            {
                starts.Add(i + 1);
            }
        }

        return starts;
    }

    // From the first character of an attribute name: the value between the quotes that follow the '='.
    private static bool TryFindQuotedValue(string xml, int position, out int start, out int length)
    {
        start = 0;
        length = 0;
        if (position < 0 || position >= xml.Length)
        {
            return false;
        }

        int equals = xml.IndexOf('=', position);
        if (equals < 0)
        {
            return false;
        }

        int quote = equals + 1;
        while (quote < xml.Length && IsXmlWhiteSpace(xml[quote]))
        {
            quote++;
        }

        if (quote >= xml.Length || xml[quote] is not ('"' or '\''))
        {
            return false;
        }

        int end = xml.IndexOf(xml[quote], quote + 1);
        if (end <= quote + 1)
        {
            return false;
        }

        start = quote + 1;
        length = end - start;
        return true;
    }

    // The markup-compatibility values of the element the reader is on, and whether their tokens are prefixes or qualified names.
    private static void CollectMceValues(XmlReader reader, List<(string Value, bool IsPrefixKind)> values)
    {
        bool isChoice = string.Equals(reader.NamespaceURI, MceUri, StringComparison.Ordinal)
            && string.Equals(reader.LocalName, "Choice", StringComparison.Ordinal);
        if (!reader.MoveToFirstAttribute())
        {
            return;
        }

        do
        {
            if (string.Equals(reader.NamespaceURI, MceUri, StringComparison.Ordinal))
            {
                switch (reader.LocalName)
                {
                    case "Ignorable":
                    case "MustUnderstand":
                        values.Add((reader.Value, true));
                        break;
                    case "ProcessContent":
                    case "PreserveElements":
                    case "PreserveAttributes":
                        values.Add((reader.Value, false));
                        break;
                    default:
                        break;
                }
            }
            else if (isChoice && reader.NamespaceURI.Length == 0 && string.Equals(reader.LocalName, "Requires", StringComparison.Ordinal))
            {
                values.Add((reader.Value, true));
            }
        }
        while (reader.MoveToNextAttribute());

        _ = reader.MoveToElement();
    }

    // Adds the declarations of the prefixes of a value's tokens that the fragment does not declare where the value is.
    private void AddUndeclared(XmlReader fragment, string value, bool isPrefixKind, List<PreservedNamespace> needed, HashSet<string> neededPrefixes)
    {
        int position = 0;
        while (position < value.Length)
        {
            while (position < value.Length && IsXmlWhiteSpace(value[position]))
            {
                position++;
            }

            int start = position;
            while (position < value.Length && !IsXmlWhiteSpace(value[position]))
            {
                position++;
            }

            if (position == start)
            {
                break;
            }

            string token = value[start..position];
            string prefix = PrefixOf(token, isPrefixKind);
            if (prefix.Length == 0 || !IsDeclarable(prefix) || neededPrefixes.Contains(prefix) || fragment.LookupNamespace(prefix) is not null)
            {
                continue;
            }

            // Not declared in the text: as the reader resolves it where the content was. A prefix it cannot resolve was reported (PS0650).
            if (_reader.LookupNamespace(prefix) is { Length: > 0 } namespaceUri && neededPrefixes.Add(prefix))
            {
                needed.Add(new PreservedNamespace(prefix, namespaceUri));
            }
        }
    }

    private static bool IsXmlWhiteSpace(char c)
    {
        return c is ' ' or '\t' or '\r' or '\n';
    }

    // Builds the payload with the declarations the text needs, the MCE context where it goes back and the relationship references in the text,
    // and adds it to the target.
    private PreservedPayload Add(
        PreservedKind kind,
        PreservedAnchor anchor,
        Fragment name,
        string text,
        List<PreservedNamespace> needed,
        int? selectedChoice,
        MceScope scope,
        string? extensionUri = null,
        Preservation.PreservedPlacement? placement = null,
        byte[]? ascii = null)
    {
        var namespaces = new List<PreservedNamespace>(needed);

        // The binding of each prefix: the one the text needs, else that of the innermost token (the lists run outermost first).
        var bindings = new Dictionary<string, string>(StringComparer.Ordinal);
        var declared = new HashSet<string>(StringComparer.Ordinal);
        foreach (PreservedNamespace declaration in needed)
        {
            bindings[declaration.Prefix] = declaration.NamespaceUri;
            _ = declared.Add(declaration.Prefix);
        }

        Bind(scope.PreserveAttributes, isPrefixKind: false, bindings);
        Bind(scope.PreserveElements, isPrefixKind: false, bindings);
        Bind(scope.MustUnderstand, isPrefixKind: true, bindings);
        Bind(scope.ProcessContent, isPrefixKind: false, bindings);
        Bind(scope.Ignorable, isPrefixKind: true, bindings);

        List<string> ignorable = Keep(scope.Ignorable, isPrefixKind: true, bindings, namespaces, declared);
        List<string> processContent = Keep(scope.ProcessContent, isPrefixKind: false, bindings, namespaces, declared);
        List<string> mustUnderstand = Keep(scope.MustUnderstand, isPrefixKind: true, bindings, namespaces, declared);
        List<string> preserveElements = Keep(scope.PreserveElements, isPrefixKind: false, bindings, namespaces, declared);
        List<string> preserveAttributes = Keep(scope.PreserveAttributes, isPrefixKind: false, bindings, namespaces, declared);

        bool hasContext = ignorable.Count + processContent.Count + mustUnderstand.Count + preserveElements.Count + preserveAttributes.Count > 0;
        PreservedMceContext? mce = hasContext || selectedChoice is not null || placement is not null
            ? new PreservedMceContext(ignorable, processContent, mustUnderstand, preserveElements, preserveAttributes, selectedChoice) { Placement = placement }
            : null;
        var payload = PreservedPayload.CreateXml(
            PreservedFormat.Ooxml,
            kind,
            anchor,
            name.NamespaceUri,
            name.LocalName,
            text,
            name.Prefix,
            namespaces,
            mce,
            name.References,
            extensionUri);
        if (ascii is not null)
        {
            payload = payload.WithAscii(ascii);
        }

        _target.Preserved.Add(payload);
        return payload;
    }

    // Binds the prefixes of the tokens that no binding has yet, innermost token first.
    private static void Bind(IReadOnlyList<KeyValuePair<string, string>> tokens, bool isPrefixKind, Dictionary<string, string> bindings)
    {
        for (int i = tokens.Count - 1; i >= 0; i--)
        {
            KeyValuePair<string, string> token = tokens[i];
            string prefix = PrefixOf(token.Key, isPrefixKind);
            if (token.Value.Length != 0 && IsDeclarable(prefix))
            {
                _ = bindings.TryAdd(prefix, token.Value);
            }
        }
    }

    // The tokens whose prefix keeps their namespace, in order, with a declaration of each prefix the first time it is used.
    private static List<string> Keep(
        IReadOnlyList<KeyValuePair<string, string>> tokens,
        bool isPrefixKind,
        Dictionary<string, string> bindings,
        List<PreservedNamespace> namespaces,
        HashSet<string> declared)
    {
        var kept = new List<string>(tokens.Count);
        foreach (KeyValuePair<string, string> token in tokens)
        {
            string prefix = PrefixOf(token.Key, isPrefixKind);
            if (token.Value.Length == 0)
            {
                // A name in no namespace: an unprefixed attribute name of mc:PreserveAttributes needs no declaration.
                kept.Add(token.Key);
                continue;
            }

            if (!IsDeclarable(prefix) || !bindings.TryGetValue(prefix, out string? bound) || !string.Equals(bound, token.Value, StringComparison.Ordinal))
            {
                continue;
            }

            kept.Add(token.Key);
            if (declared.Add(prefix))
            {
                namespaces.Add(new PreservedNamespace(prefix, token.Value));
            }
        }

        return kept;
    }

    // The name of the root element or attribute of a payload, the declarations made outside its text that it needs, and its relationship references.
    private readonly record struct Fragment(string NamespaceUri, string LocalName, string Prefix, List<PreservedNamespace> Needed, List<PreservedRelationshipReference>? References = null);
}
