// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO;
using System.Text;
using System.Xml;
using PowerSharp.Diagnostics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Formats.Odf.Xml;

/// <summary>
/// Turns the foreign and the unmapped content of an ODF part into <see cref="PreservedPayload"/>s of format <see cref="PreservedFormat.Odf"/>
/// on the model node being read, so that the ODP writer can put it back and the other writers can report its loss (spec 23 section 4.3,
/// FR-ODP-033, FR-ODP-034, spec 01 section 6.4).
/// </summary>
/// <remarks>
/// <para>
/// <b>What is captured.</b> The format reader decides what it maps and calls the capture for the rest: <see cref="CaptureElement"/> for an element
/// in a foreign namespace (<see cref="OdfNamespace.Unknown"/>, which includes no namespace) or an ODF element that the mapping does not consume,
/// and <see cref="CaptureAttributes"/> for the attributes of the element it is on. An attribute is preserved when its namespace is foreign, when the
/// mapping does not consume it, or when it is an extension attribute (<c>loext:</c>, <c>officeooo:</c>, <c>drawooo:</c>, <c>tableooo:</c>) and
/// <see cref="OdpLoadOptions.ReadExtensions"/> is not set (FR-ODP-034): <see cref="IsHonoured"/> tells the mapping which attributes it may apply.
/// Namespace declarations (<c>xmlns</c>) are never payloads of their own; a payload carries the declarations it needs.
/// </para>
/// <para>
/// <b>Payloads.</b> An element becomes a <see cref="PreservedKind.Element"/> payload at the anchor the reader gives (a child position:
/// <see cref="PreservedAnchor.BeforeChild"/>, <see cref="PreservedAnchor.AfterChild"/> or <see cref="PreservedAnchor.PartLevel"/>); everything
/// below it, foreign or not, stays inside its text and makes no payload of its own. An attribute becomes a <see cref="PreservedKind.Attribute"/>
/// payload at <see cref="PreservedAnchor.Attributes"/> whose text is the value. The text of an element is the element as the reader delivered it,
/// written by one deterministic <see cref="XmlWriter"/> (no indentation, no declaration, an empty element stays empty and an element with an end
/// tag keeps it, line breaks in attribute values and carriage returns in text as character references): the same element always gives the same
/// text, and the payload re-emits that text as it is. The text declares every prefix its element and attribute names use.
/// </para>
/// <para>
/// <b>Namespaces.</b> <see cref="PreservedPayload.Namespaces"/> lists what the text relies on that was declared outside it: for an attribute the
/// attribute's own prefix, and for both kinds the prefixes that a token of an attribute value starts with (<c>xsd:integer</c> in the <c>type</c>
/// of a form binding, <c>of:</c> in a formula) when the source binds them outside the text. A prefix in the text content of an element is not
/// looked at. The <c>xml</c> prefix is never listed.
/// </para>
/// <para>
/// <b>Diagnostics.</b> Each name is reported once with PS2305 (info) in a part: an element by its namespace and local name, an attribute by its
/// namespace and local name, kept apart from elements. The UTF-8 size of every payload counts against
/// <see cref="ResourceLimits.MaxPreservedBytesPerPart"/>; the payload that exceeds it reports PS0511 and fails with
/// <see cref="ResourceLimitExceededException"/> before it is added, and the text of an element is never built beyond what is left of the limit.
/// One capture serves one part.
/// </para>
/// </remarks>
internal sealed class OdfPreservationCapture
{
    private const string XmlnsUri = "http://www.w3.org/2000/xmlns/";
    private const string XmlPrefix = "xml";
    private const string XmlnsPrefix = "xmlns";

    private readonly DiagnosticsReporter _diagnostics;
    private readonly long _maxBytes;
    private readonly string? _partName;
    private long _bytes;

    /// <summary>Initializes a capture for one part.</summary>
    /// <param name="scope">The operation, which gives the limit and the diagnostics.</param>
    /// <param name="readExtensions">Whether the mapping honours the extension attributes that it knows (<see cref="OdpLoadOptions.ReadExtensions"/>).</param>
    /// <param name="partName">The part name that diagnostics name, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="scope"/> is <see langword="null"/>.</exception>
    public OdfPreservationCapture(OperationScope scope, bool readExtensions, string? partName = null)
    {
        ArgumentNullException.ThrowIfNull(scope);
        _diagnostics = scope.Diagnostics;
        _maxBytes = scope.Limits.MaxPreservedBytesPerPart;
        _partName = partName;
        ReadExtensions = readExtensions;
    }

    /// <summary>Initializes a capture for one part from the load options.</summary>
    /// <param name="scope">The operation, which gives the limit and the diagnostics.</param>
    /// <param name="options">The load options; <see cref="OdpLoadOptions.ReadExtensions"/> decides what happens to extension attributes.</param>
    /// <param name="partName">The part name that diagnostics name, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="scope"/> or <paramref name="options"/> is <see langword="null"/>.</exception>
    public OdfPreservationCapture(OperationScope scope, OdpLoadOptions options, string? partName = null)
        : this(scope, (options ?? throw new ArgumentNullException(nameof(options))).ReadExtensions, partName)
    {
    }

    /// <summary>Gets a value indicating whether the mapping honours the extension attributes that it knows; otherwise they are preserved.</summary>
    public bool ReadExtensions { get; }

    /// <summary>Gets the UTF-8 size of the payloads added so far, which counts against <see cref="ResourceLimits.MaxPreservedBytesPerPart"/>.</summary>
    public long PreservedBytes => _bytes;

    /// <summary>Tells whether a namespace is one of the extension namespaces whose attributes <see cref="OdpLoadOptions.ReadExtensions"/> governs.</summary>
    /// <param name="ns">The namespace.</param>
    /// <returns><see langword="true"/> for <c>loext:</c>, <c>officeooo:</c>, <c>drawooo:</c> and <c>tableooo:</c> (FR-ODP-034).</returns>
    public static bool IsExtension(OdfNamespace ns)
    {
        return ns is OdfNamespace.Loext or OdfNamespace.Officeooo or OdfNamespace.Drawooo or OdfNamespace.Tableooo;
    }

    /// <summary>Tells whether a namespace is foreign: not one that the table of <see cref="OdfNamespaces"/> lists, or none at all (FR-ODP-033).</summary>
    /// <param name="namespaceUri">The namespace name of an element or attribute, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when <see cref="OdfNamespaces.Identify"/> gives <see cref="OdfNamespace.Unknown"/>.</returns>
    public static bool IsForeign(string? namespaceUri)
    {
        return OdfNamespaces.Identify(namespaceUri) == OdfNamespace.Unknown;
    }

    /// <summary>Tells whether the mapping may apply an attribute of a namespace, as far as the namespace goes (FR-ODP-034).</summary>
    /// <param name="namespaceUri">The namespace name of the attribute, or <see langword="null"/>.</param>
    /// <returns>
    /// <see langword="false"/> for a foreign namespace, and for an extension namespace when <see cref="ReadExtensions"/> is not set (the attribute
    /// is preserved instead); <see langword="true"/> for every other namespace of the table, whose attributes the mapping consumes when it knows them.
    /// </returns>
    public bool IsHonoured(string? namespaceUri)
    {
        OdfNamespace ns = OdfNamespaces.Identify(namespaceUri);
        return ns != OdfNamespace.Unknown && (ReadExtensions || !IsExtension(ns));
    }

    /// <summary>
    /// Preserves the element the reader is on, with everything below it, as an <see cref="PreservedKind.Element"/> payload of
    /// <paramref name="target"/>, and moves the reader behind the element.
    /// </summary>
    /// <param name="reader">The reader, on the start tag of the element (or an empty element).</param>
    /// <param name="target">The model node that gets the payload.</param>
    /// <param name="anchor">Where the payload sits among the known children of <paramref name="target"/>; not <see cref="PreservedAnchor.Attributes"/> or <see cref="PreservedAnchor.ExtensionList"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="reader"/> or <paramref name="target"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="reader"/> is not on an element or <paramref name="anchor"/> is an attributes or extension-list anchor.</exception>
    /// <exception cref="ResourceLimitExceededException">The payload does not fit in <see cref="ResourceLimits.MaxPreservedBytesPerPart"/>, or the element is deeper than the XML depth limit.</exception>
    /// <exception cref="CorruptDocumentException">The element uses a name or prefix that XML reserves, so that it cannot be written.</exception>
    /// <remarks>
    /// Like <see cref="XmlReader.Skip"/>, the call leaves the reader on the node after the element: a loop that reads on must not call
    /// <see cref="XmlReader.Read"/> before it looks at that node. PS2305 is reported once for the name of the element.
    /// </remarks>
    public void CaptureElement(XmlReader reader, ModelNode target, PreservedAnchor anchor)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(target);
        if (reader.NodeType != XmlNodeType.Element)
        {
            throw new ArgumentException("The reader must be on an element.", nameof(reader));
        }

        if (anchor.Kind is PreservedAnchorKind.Attributes or PreservedAnchorKind.ExtensionList)
        {
            throw new ArgumentException("An element payload sits among the children of its node, not among the attributes or in the extension list.", nameof(anchor));
        }

        DiagnosticLocation? location = Locate(reader);
        string namespaceUri = reader.NamespaceURI;
        string localName = reader.LocalName;
        string prefix = reader.Prefix;
        var scan = new Scan();
        string text = Serialize(reader, scan, location);
        var payload = PreservedPayload.CreateXml(
            PreservedFormat.Odf,
            PreservedKind.Element,
            anchor,
            namespaceUri,
            localName,
            text,
            prefix,
            scan.Outer);
        Add(target, payload, "{" + namespaceUri + "}" + localName, location);
    }

    /// <summary>
    /// Preserves the attributes of the element the reader is on that the mapping does not take (FR-ODP-033, FR-ODP-034), each as an
    /// <see cref="PreservedKind.Attribute"/> payload of <paramref name="target"/> at <see cref="PreservedAnchor.Attributes"/>, in document order.
    /// </summary>
    /// <param name="reader">The reader, on the element whose attributes are looked at. It is left on the element.</param>
    /// <param name="target">The model node of the element.</param>
    /// <param name="isMapped">
    /// Tells for the attribute the reader is on whether the mapping consumes it; <see langword="null"/> when the mapping consumes none. It is asked
    /// for attributes of a namespace of the table that <see cref="IsHonoured"/> accepts only.
    /// </param>
    /// <returns>The number of payloads added.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="reader"/> or <paramref name="target"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="reader"/> is not on an element.</exception>
    /// <exception cref="ResourceLimitExceededException">A payload does not fit in <see cref="ResourceLimits.MaxPreservedBytesPerPart"/>.</exception>
    /// <remarks>
    /// An attribute is preserved when its namespace is foreign (including an attribute without a namespace), when the mapping does not consume it,
    /// and when it is an extension attribute and <see cref="ReadExtensions"/> is not set. The <c>xmlns</c> declarations are skipped. PS2305 is
    /// reported once for the name of each attribute.
    /// </remarks>
    public int CaptureAttributes(XmlReader reader, ModelNode target, Func<XmlReader, bool>? isMapped = null)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(target);
        if (reader.NodeType != XmlNodeType.Element)
        {
            throw new ArgumentException("The reader must be on an element.", nameof(reader));
        }

        if (!reader.HasAttributes)
        {
            return 0;
        }

        int added = 0;
        try
        {
            _ = reader.MoveToFirstAttribute();
            do
            {
                if (IsNamespaceDeclaration(reader))
                {
                    continue;
                }

                bool taken = IsHonoured(reader.NamespaceURI) && isMapped is not null && isMapped(reader);
                if (!taken)
                {
                    AddAttribute(reader, target);
                    added++;
                }
            }
            while (reader.MoveToNextAttribute());
        }
        finally
        {
            _ = reader.MoveToElement();
        }

        return added;
    }

    /// <summary>Preserves the attribute the reader is on as an <see cref="PreservedKind.Attribute"/> payload of <paramref name="target"/>.</summary>
    /// <param name="reader">The reader, on an attribute. It is not moved.</param>
    /// <param name="target">The model node of the element the attribute belongs to.</param>
    /// <exception cref="ArgumentNullException"><paramref name="reader"/> or <paramref name="target"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="reader"/> is not on an attribute, or on a namespace declaration.</exception>
    /// <exception cref="ResourceLimitExceededException">The payload does not fit in <see cref="ResourceLimits.MaxPreservedBytesPerPart"/>.</exception>
    public void CaptureAttribute(XmlReader reader, ModelNode target)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(target);
        if (reader.NodeType != XmlNodeType.Attribute || IsNamespaceDeclaration(reader))
        {
            throw new ArgumentException("The reader must be on an attribute that is not a namespace declaration.", nameof(reader));
        }

        AddAttribute(reader, target);
    }

    private static bool IsNamespaceDeclaration(XmlReader reader)
    {
        return string.Equals(reader.NamespaceURI, XmlnsUri, StringComparison.Ordinal);
    }

    private static bool IsNcNameStart(char c)
    {
        return c == '_' || char.IsLetter(c);
    }

    private static bool IsNcNameChar(char c)
    {
        return IsNcNameStart(c) || char.IsLetterOrDigit(c) || c is '-' or '.';
    }

    private static bool IsXmlWhiteSpace(char c)
    {
        return c is ' ' or '\t' or '\r' or '\n';
    }

    private static int Utf8Length(ReadOnlySpan<char> text)
    {
        // Valid text: 1 to 3 bytes for a UTF-16 unit, 4 for a surrogate pair (two units counted as two bytes each).
        int length = 0;
        foreach (char c in text)
        {
            length += c < 0x80 ? 1 : (c < 0x800 || char.IsSurrogate(c) ? 2 : 3);
        }

        return length;
    }

    private DiagnosticLocation? Locate(XmlReader reader)
    {
        if (reader is IXmlLineInfo info && info.HasLineInfo())
        {
            return new DiagnosticLocation(PartName: _partName, Line: info.LineNumber, Column: info.LinePosition);
        }

        return _partName is null ? null : new DiagnosticLocation(PartName: _partName);
    }

    private void AddAttribute(XmlReader reader, ModelNode target)
    {
        DiagnosticLocation? location = Locate(reader);
        string namespaceUri = reader.NamespaceURI;
        string localName = reader.LocalName;
        string prefix = reader.Prefix;
        string value = reader.Value;
        Count(Utf8Length(value), location);

        var scan = new Scan();
        if (prefix.Length != 0 && namespaceUri.Length != 0 && !string.Equals(prefix, XmlPrefix, StringComparison.Ordinal))
        {
            scan.AddOuter(prefix, namespaceUri);
        }

        ScanValue(reader, value, scan);
        var payload = PreservedPayload.CreateXml(
            PreservedFormat.Odf,
            PreservedKind.Attribute,
            PreservedAnchor.Attributes,
            namespaceUri,
            localName,
            value,
            prefix,
            scan.Outer);
        target.Preserved.Add(payload);
        ReportOnce("@{" + namespaceUri + "}" + localName, location);
    }

    // Adds the payload to the target; the size was counted while the text was built.
    private void Add(ModelNode target, PreservedPayload payload, string key, DiagnosticLocation? location)
    {
        target.Preserved.Add(payload);
        ReportOnce(key, location);
    }

    private void ReportOnce(string key, DiagnosticLocation? location)
    {
        _diagnostics.Report(DiagnosticDescriptors.ForeignOrUnmappedContentPreserved, location, deduplicationKey: key);
    }

    // Counts bytes of a payload against the limit before they are kept.
    private void Count(long bytes, DiagnosticLocation? location)
    {
        long next = _bytes + bytes;
        if (next > _maxBytes)
        {
            _diagnostics.ThrowLimitExceeded(LimitIds.MaxPreservedBytesPerPart, _maxBytes, next, location);
        }

        _bytes = next;
    }

    // Writes the element the reader is on, to its end, with the settings of one deterministic writer; the reader ends behind the element.
    private string Serialize(XmlReader reader, Scan scan, DiagnosticLocation? location)
    {
        using var output = new BudgetWriter(this, location);
        XmlWriterSettings settings = CreateWriterSettings();
        try
        {
            using (var writer = XmlWriter.Create(output, settings))
            {
                CopyElement(reader, writer, scan);
            }
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException)
        {
            // The reader accepts names that XML reserves (an element named xmlns:x) and the writer refuses them: damaged input is a corrupt
            // document, never a raw framework exception.
            ThrowUnwritable(location, exception);
        }

        // The size of the whole text, which the writer counted as it went and kept within the limit.
        _bytes += output.Size;
        return output.ToString();
    }

    private static XmlWriterSettings CreateWriterSettings()
    {
        return new XmlWriterSettings
        {
            OmitXmlDeclaration = true,
            Indent = false,
            NewLineHandling = NewLineHandling.Entitize,
            NewLineChars = "\r\n",
            NewLineOnAttributes = false,
            NamespaceHandling = NamespaceHandling.OmitDuplicates,
            CheckCharacters = false,
            ConformanceLevel = ConformanceLevel.Fragment,
            CloseOutput = false,
            DoNotEscapeUriAttributes = false,
            WriteEndDocumentOnClose = false,
            Async = false,
        };
    }

    [DoesNotReturn]
    private void ThrowUnwritable(DiagnosticLocation? location, Exception cause)
    {
        const string Message = "The foreign OpenDocument content is not valid XML with namespaces: it uses a name or prefix that XML reserves, so the part was not read.";
        var diagnostic = new Diagnostic
        {
            Code = FormatErrorCodes.Read,
            Severity = DiagnosticSeverity.Error,
            Category = DiagnosticCategory.SourceCorruption,
            Message = Message,
            Location = location,
        };
        _diagnostics.ReportAndThrow(diagnostic, new CorruptDocumentException(FormatErrorCodes.Read, Message, location ?? new DiagnosticLocation(), cause));
    }

    private static void CopyElement(XmlReader reader, XmlWriter writer, Scan scan)
    {
        int startDepth = reader.Depth;
        CopyStart(reader, writer, scan);
        if (reader.IsEmptyElement)
        {
            writer.WriteEndElement();
            scan.Close(reader.Depth);
            _ = reader.Read();
            return;
        }

        while (reader.Read())
        {
            switch (reader.NodeType)
            {
                case XmlNodeType.Element:
                    CopyStart(reader, writer, scan);
                    if (reader.IsEmptyElement)
                    {
                        writer.WriteEndElement();
                        scan.Close(reader.Depth);
                    }

                    break;
                case XmlNodeType.EndElement:
                    writer.WriteFullEndElement();
                    scan.Close(reader.Depth);
                    if (reader.Depth == startDepth)
                    {
                        _ = reader.Read();
                        return;
                    }

                    break;
                case XmlNodeType.Text:
                    writer.WriteString(reader.Value);
                    break;
                case XmlNodeType.CDATA:
                    writer.WriteCData(reader.Value);
                    break;
                case XmlNodeType.Whitespace:
                case XmlNodeType.SignificantWhitespace:
                    writer.WriteWhitespace(reader.Value);
                    break;
                case XmlNodeType.Comment:
                    writer.WriteComment(reader.Value);
                    break;
                case XmlNodeType.ProcessingInstruction:
                    writer.WriteProcessingInstruction(reader.Name, reader.Value);
                    break;
                default:
                    break;
            }
        }

        // The reader ended inside the element: it is not well-formed, which the reader reports itself; there is nothing more to copy.
    }

    // Copies a start tag with its attributes, and learns which prefixes the attribute values use from outside the copy.
    private static void CopyStart(XmlReader reader, XmlWriter writer, Scan scan)
    {
        writer.WriteStartElement(reader.Prefix, reader.LocalName, reader.NamespaceURI);
        int depth = reader.Depth;
        scan.Declare(depth, reader.Prefix);
        if (reader.AttributeCount == 0)
        {
            return;
        }

        // The declarations of the element first, so that every one is known before the values of its attributes are looked at: the ones it
        // writes itself, and the ones the writer adds for the prefixes of the element and its attributes.
        if (reader.MoveToFirstAttribute())
        {
            do
            {
                if (IsNamespaceDeclaration(reader))
                {
                    scan.Declare(depth, reader.Prefix.Length == 0 ? string.Empty : reader.LocalName);
                }
                else if (reader.Prefix.Length != 0)
                {
                    scan.Declare(depth, reader.Prefix);
                }
            }
            while (reader.MoveToNextAttribute());
        }

        _ = reader.MoveToElement();
        if (reader.MoveToFirstAttribute())
        {
            do
            {
                if (!IsNamespaceDeclaration(reader))
                {
                    ScanValue(reader, reader.Value, scan);
                }
            }
            while (reader.MoveToNextAttribute());
        }

        _ = reader.MoveToElement();
        writer.WriteAttributes(reader, defattr: false);
        _ = reader.MoveToElement();
    }

    // Finds the tokens of an attribute value that start with a prefix, and records the outer binding of the prefix where the copy does not
    // declare it: a QName such as xsd:integer or a formula such as of:=SUM() names a namespace by prefix, and the text must be written where
    // that prefix is declared.
    private static void ScanValue(XmlReader reader, string value, Scan scan)
    {
        if (value.IndexOf(':', StringComparison.Ordinal) < 0)
        {
            return;
        }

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

            int end = start;
            if (start < value.Length && IsNcNameStart(value[start]))
            {
                end = start + 1;
                while (end < position && IsNcNameChar(value[end]))
                {
                    end++;
                }
            }

            if (end > start && end < position && value[end] == ':')
            {
                string prefix = value[start..end];
                if (!string.Equals(prefix, XmlPrefix, StringComparison.Ordinal)
                    && !string.Equals(prefix, XmlnsPrefix, StringComparison.Ordinal)
                    && !scan.IsDeclared(prefix)
                    && reader.LookupNamespace(prefix) is { Length: > 0 } namespaceUri)
                {
                    scan.AddOuter(prefix, namespaceUri);
                }
            }
        }
    }

    /// <summary>What the copy of one element or attribute learns about the declarations it needs from outside.</summary>
    private sealed class Scan
    {
        private readonly List<(int Depth, string Prefix)> _declared = [];
        private readonly HashSet<string> _outerPrefixes = new(StringComparer.Ordinal);

        public List<PreservedNamespace> Outer { get; } = [];

        public void Declare(int depth, string prefix)
        {
            _declared.Add((depth, prefix));
        }

        public bool IsDeclared(string prefix)
        {
            foreach ((int _, string declared) in _declared)
            {
                if (string.Equals(declared, prefix, StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }

        // The declarations of the element at this depth go out of scope with its end.
        public void Close(int depth)
        {
            for (int i = _declared.Count - 1; i >= 0 && _declared[i].Depth >= depth; i--)
            {
                _declared.RemoveAt(i);
            }
        }

        public void AddOuter(string prefix, string namespaceUri)
        {
            if (_outerPrefixes.Add(prefix))
            {
                Outer.Add(new PreservedNamespace(prefix, namespaceUri));
            }
        }
    }

    /// <summary>The text that the writer fills: it counts the UTF-8 size against the limit and fails before a longer text is built.</summary>
    private sealed class BudgetWriter : TextWriter
    {
        private readonly OdfPreservationCapture _owner;
        private readonly DiagnosticLocation? _location;
        private readonly StringBuilder _text = new();
        private readonly long _start;
        private long _size;

        public BudgetWriter(OdfPreservationCapture owner, DiagnosticLocation? location)
        {
            _owner = owner;
            _location = location;
            _start = owner._bytes;
        }

        public override Encoding Encoding => Encoding.UTF8;

        public override IFormatProvider FormatProvider => CultureInfo.InvariantCulture;

        public override void Write(char value)
        {
            Take(Utf8Length(new ReadOnlySpan<char>(in value)));
            _ = _text.Append(value);
        }

        public override void Write(char[] buffer, int index, int count)
        {
            Write(new ReadOnlySpan<char>(buffer, index, count));
        }

        public override void Write(ReadOnlySpan<char> buffer)
        {
            Take(Utf8Length(buffer));
            _ = _text.Append(buffer);
        }

        public override void Write(string? value)
        {
            if (value is not null)
            {
                Write(value.AsSpan());
            }
        }

        public long Size => _size;

        public override string ToString()
        {
            return _text.ToString();
        }

        private void Take(int bytes)
        {
            _size += bytes;
            long next = _start + _size;
            if (next > _owner._maxBytes)
            {
                _owner._diagnostics.ThrowLimitExceeded(LimitIds.MaxPreservedBytesPerPart, _owner._maxBytes, next, _location);
            }
        }
    }
}
