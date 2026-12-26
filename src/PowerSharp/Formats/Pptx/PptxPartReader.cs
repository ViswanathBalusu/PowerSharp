// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Xml;
using PowerSharp.Packaging.Mce;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Progress;

namespace PowerSharp.Formats.Pptx;

/// <summary>
/// The streaming reader of one XML part of a PPTX package, the top of the reader stack that <see cref="PptxReadContext"/> builds (spec 21 section 4.2,
/// FR-PPTX-023 to FR-PPTX-026, FR-PPTX-031, FR-PPTX-006): the mappers read through it and the reader's diagnostics are reported through it.
/// </summary>
/// <remarks>
/// <para>
/// <b>What it adds</b> to the stack of spec 06 section 6.15 (safe reader with limits, Strict to Transitional translation, markup compatibility)
/// that it wraps:
/// </para>
/// <list type="bullet">
/// <item><description><b>Atomized names.</b> <see cref="LocalName"/>, <see cref="NamespaceURI"/> and <see cref="Prefix"/> are the instances of the load's <see cref="PptxNameTable"/>,
/// which is also the <see cref="NameTable"/>, so they compare by reference with <see cref="PptxNames"/>. Strict namespaces already are Transitional.</description></item>
/// <item><description><b>The element path.</b> <see cref="Path"/> names the open elements (<c>p:sld/p:cSld/p:spTree/p:sp[3]</c>) in the processed view; <see cref="CurrentLocation"/> and
/// <see cref="Report(DiagnosticDescriptor, ReadOnlySpan{KeyValuePair{string, string}}, string?)"/> put it, the part name, the line and the column in every diagnostic.</description></item>
/// <item><description><b>Cancellation</b> is checked at the start of every <see cref="Read"/> that counts, once for every <see cref="PptxReadContext.CancellationInterval"/> nodes. The wrapped
/// reader checks as well, more often.</description></item>
/// </list>
/// <para>
/// The path stays on an element until the next <see cref="Read"/> after its end tag (or after the element, when it is empty), so a diagnostic raised at
/// the end of an element names that element. A text node, a comment and an attribute are located at the element that holds them; an attribute adds <c>/@name</c>.
/// </para>
/// <para>
/// Disposing the reader disposes the stack and the stream of the part when the context opened it. The reader is for one thread.
/// </para>
/// </remarks>
internal sealed class PptxPartReader : XmlReader, IXmlLineInfo
{
    private readonly MceXmlReader _inner;
    private readonly PptxNameTable _names;
    private readonly OperationScope _scope;
    private readonly Stream? _ownedStream;
    private readonly string? _partName;
    private CancellationCheckpoint _checkpoint;
    private bool _popPending;
    private bool _closed;
    private long _nodes;
    private DiagnosticLocation? _origin;
    private int _originDepth;

    // The last name that was looked up by each accessor, so that a name read twice (element and end tag, or an accessor called repeatedly) costs a reference comparison.
    private string? _localIn;
    private string? _localOut;
    private string? _namespaceIn;
    private string? _namespaceOut;
    private string? _prefixIn;
    private string? _prefixOut;

    /// <summary>Initializes a reader over the processed view of a part.</summary>
    /// <param name="inner">The markup-compatibility reader on top of the stack, positioned before the first node; this reader disposes it.</param>
    /// <param name="names">The name table of the load.</param>
    /// <param name="scope">The operation, which gives the diagnostics and the cancellation.</param>
    /// <param name="partName">The part name that diagnostics name, or <see langword="null"/>.</param>
    /// <param name="ownedStream">The stream of the part, which this reader disposes, or <see langword="null"/>.</param>
    /// <param name="cancellationInterval">The number of nodes between two looks at the cancellation.</param>
    /// <exception cref="ArgumentNullException"><paramref name="inner"/>, <paramref name="names"/> or <paramref name="scope"/> is <see langword="null"/>.</exception>
    internal PptxPartReader(
        MceXmlReader inner,
        PptxNameTable names,
        OperationScope scope,
        string? partName,
        Stream? ownedStream,
        int cancellationInterval)
    {
        ArgumentNullException.ThrowIfNull(inner);
        ArgumentNullException.ThrowIfNull(names);
        ArgumentNullException.ThrowIfNull(scope);
        _inner = inner;
        _names = names;
        _scope = scope;
        _partName = partName;
        _ownedStream = ownedStream;
        _checkpoint = scope.CreateCheckpoint(cancellationInterval);
        Path = ElementPath.Rent();
    }

    /// <summary>Gets the part name that diagnostics name, or <see langword="null"/>.</summary>
    public string? PartName => _partName;

    /// <summary>Gets the path of the open elements in the processed view (FR-PPTX-031).</summary>
    public ElementPath Path { get; }

    /// <summary>Gets the markup-compatibility reader that the stack ends in, which preservation sinks attach to and which holds the part's markup-compatibility values.</summary>
    public MceXmlReader Mce => _inner;

    /// <summary>Gets the name table of the load.</summary>
    public PptxNameTable Names => _names;

    /// <summary>
    /// Gets or sets what is called once, when the element that the reader moves to is open in <see cref="Path"/>: a preservation sink gets the attributes of an element before that. It is reset by the call.
    /// </summary>
    internal Action? ElementOpened { get; set; }

    /// <summary>Gets the number of nodes that <see cref="Read"/> has returned.</summary>
    public long NodesRead => _nodes;

    /// <inheritdoc />
    public override int AttributeCount => _inner.AttributeCount;

    /// <inheritdoc />
    public override string BaseURI => _inner.BaseURI;

    /// <inheritdoc />
    public override bool CanResolveEntity => _inner.CanResolveEntity;

    /// <inheritdoc />
    public override bool CanReadValueChunk => _inner.CanReadValueChunk;

    /// <inheritdoc />
    public override int Depth => _inner.Depth;

    /// <inheritdoc />
    public override bool EOF => _inner.EOF;

    /// <inheritdoc />
    public override bool HasValue => _inner.HasValue;

    /// <inheritdoc />
    public override bool IsDefault => _inner.IsDefault;

    /// <inheritdoc />
    public override bool IsEmptyElement => _inner.IsEmptyElement;

    /// <summary>Gets the local name of the current node, as the instance of the load's name table.</summary>
    public override string LocalName => Atomize(_inner.LocalName, ref _localIn, ref _localOut);

    /// <inheritdoc />
    public override string Name => _inner.Name;

    /// <summary>Gets the namespace URI of the current node, Transitional for a Strict input, as the instance of the load's name table.</summary>
    public override string NamespaceURI => Atomize(_inner.NamespaceURI, ref _namespaceIn, ref _namespaceOut);

    /// <summary>Gets the name table of the load, which is the table of <see cref="Names"/>.</summary>
    public override XmlNameTable NameTable => _names.Table;

    /// <inheritdoc />
    public override XmlNodeType NodeType => _inner.NodeType;

    /// <summary>Gets the prefix of the current node as the document wrote it, as the instance of the load's name table.</summary>
    public override string Prefix => Atomize(_inner.Prefix, ref _prefixIn, ref _prefixOut);

    /// <inheritdoc />
    public override char QuoteChar => _inner.QuoteChar;

    /// <inheritdoc />
    public override ReadState ReadState => _inner.ReadState;

    /// <inheritdoc />
    public override XmlReaderSettings? Settings => _inner.Settings;

    /// <inheritdoc />
    public override string Value => _inner.Value;

    /// <inheritdoc />
    public override string XmlLang => _inner.XmlLang;

    /// <inheritdoc />
    public override XmlSpace XmlSpace => _inner.XmlSpace;

    /// <inheritdoc />
    public int LineNumber => _inner.LineNumber;

    /// <inheritdoc />
    public int LinePosition => _inner.LinePosition;

    /// <inheritdoc />
    public bool HasLineInfo()
    {
        return _inner.HasLineInfo();
    }

    /// <summary>Gets where the reader is for a diagnostic: the part, the line and column of the current node, and the element path.</summary>
    /// <param name="attributeName">
    /// The name of the attribute the diagnostic is about, appended to the path as <c>/@name</c>; <see langword="null"/> to name the attribute that the reader is on, if it is on one.
    /// </param>
    /// <returns>The location.</returns>
    public DiagnosticLocation CurrentLocation(string? attributeName = null)
    {
        string path = Path.ToString();
        if (attributeName is null && _inner.NodeType == XmlNodeType.Attribute)
        {
            attributeName = _inner.Name;
        }

        if (attributeName is not null)
        {
            path = path.Length == 0 ? "@" + attributeName : path + "/@" + attributeName;
        }

        if (_origin is { } origin)
        {
            return origin with { XmlPath = AppendToOrigin(origin.XmlPath, path) };
        }

        bool hasLine = _inner.HasLineInfo() && _inner.LineNumber > 0;
        return new DiagnosticLocation(
            PartName: _partName,
            Line: hasLine ? _inner.LineNumber : null,
            Column: hasLine ? _inner.LinePosition : null,
            XmlPath: path.Length == 0 ? null : path);
    }

    /// <summary>
    /// Tells where the content of this reader stands in the part, for a reader over the raw XML of an element that another reader of the part gave
    /// (<see cref="ReadRawElement(out PowerSharp.Packaging.Mce.MceScope)"/>): <see cref="CurrentLocation"/> then gives the line and column of that element and its path, followed by the path inside it.
    /// </summary>
    /// <param name="origin">The location of the element in the part.</param>
    /// <param name="depth">How many of the outermost elements of this reader the origin stands for: the element, and a wrapper around it.</param>
    internal void SetOrigin(DiagnosticLocation origin, int depth)
    {
        _origin = origin;
        _originDepth = depth;
    }

    /// <summary>Reports a diagnostic located at the current node, with the element path (FR-PPTX-031).</summary>
    /// <param name="descriptor">The descriptor of the code.</param>
    /// <param name="arguments">The template arguments, by placeholder name.</param>
    /// <param name="deduplicationKey">The raise-site de-duplication key, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="descriptor"/> is <see langword="null"/>.</exception>
    public void Report(DiagnosticDescriptor descriptor, ReadOnlySpan<KeyValuePair<string, string>> arguments = default, string? deduplicationKey = null)
    {
        ArgumentNullException.ThrowIfNull(descriptor);
        _scope.Diagnostics.Report(descriptor, CurrentLocation(), arguments, deduplicationKey);
    }

    /// <summary>Reads the next node of the processed view and moves the element path.</summary>
    /// <returns><see langword="true"/> when a node was read; <see langword="false"/> at the end of the part.</returns>
    /// <exception cref="OperationCanceledException">The caller cancelled the operation.</exception>
    public override bool Read()
    {
        if (_popPending)
        {
            _popPending = false;
            Path.Pop();
        }

        _checkpoint.Tick();
        if (!_inner.Read())
        {
            Path.Clear();
            return false;
        }

        _nodes++;
        switch (_inner.NodeType)
        {
            case XmlNodeType.Element:
                Path.Push(NamespaceURI, LocalName, Prefix);
                _popPending = _inner.IsEmptyElement;
                if (ElementOpened is { } opened)
                {
                    ElementOpened = null;
                    opened();
                }

                break;
            case XmlNodeType.EndElement:
                _popPending = true;
                break;
            default:
                break;
        }

        return true;
    }

    /// <summary>
    /// Reads the element that the reader is on, with all its content, as the raw XML of the input (<see cref="MceXmlReader.ReadRawElement(out PowerSharp.Packaging.Mce.MceScope)"/>), for
    /// the preservation of an element that no mapper reads (FR-PPTX-030, FR-PPTX-100).
    /// </summary>
    /// <param name="scope">The markup-compatibility values in scope where the element goes back.</param>
    /// <returns>The element as XML.</returns>
    /// <remarks>
    /// The reader ends on the end tag of the element, or on the element when it is empty; the element path names the element until the next
    /// <see cref="Read"/>, which moves to the node after it. <see cref="NodesRead"/> does not count the nodes inside.
    /// </remarks>
    /// <exception cref="InvalidOperationException">The reader is not on an element, or on an attribute of one.</exception>
    public string ReadRawElement(out MceScope scope)
    {
        string xml = _inner.ReadRawElement(out scope);
        _popPending = true;
        return xml;
    }

    /// <summary>Reads the element that the reader is on as <see cref="ReadRawElement(out MceScope)"/> does, and writes its raw XML in UTF-8 to a stream, without a string of it.</summary>
    /// <param name="output">The stream.</param>
    /// <param name="scope">The markup-compatibility values in scope where the element goes back.</param>
    /// <exception cref="InvalidOperationException">The reader is not on an element, or on an attribute of one.</exception>
    public void ReadRawElement(Stream output, out MceScope scope)
    {
        _inner.ReadRawElement(output, out scope);
        _popPending = true;
    }

    /// <summary>Reads an element whose only content is a child of the given name with a text and nothing else, and moves to the end tag of the element (<see cref="MceXmlReader.TryReadTextOfOnlyChild"/>).</summary>
    /// <param name="localName">The local name of the child.</param>
    /// <param name="namespaceUri">The namespace of the element and the child.</param>
    /// <param name="maxLength">The most bytes that the text may have.</param>
    /// <returns>The text, or <see langword="null"/> when the content is another; the reader did not move then.</returns>
    public string? TryReadTextOfOnlyChild(string localName, string namespaceUri, int maxLength)
    {
        if (_inner.TryReadTextOfOnlyChild(localName, namespaceUri, maxLength) is not { } text)
        {
            return null;
        }

        _popPending = true;
        return text;
    }

    /// <summary>Reads the element that the reader is on, with all its content, as XML of the processed view.</summary>
    /// <returns>The element as XML.</returns>
    /// <remarks>
    /// The framework reader accepts names that XML reserves (an element named <c>xmlns:x</c>) and the framework writer that makes the copy refuses them with an
    /// <see cref="ArgumentException"/>. Damaged input never escapes as such an exception: as for the content that markup compatibility keeps as raw XML, the copy ends in a
    /// <see cref="CorruptDocumentException"/> with PS0610 (spec 06 section 8.2 has no code of its own for the failure) that names the part, the line, the column and the element path.
    /// </remarks>
    /// <exception cref="CorruptDocumentException">The element uses a name or prefix that XML reserves.</exception>
    public override string ReadOuterXml()
    {
        DiagnosticLocation location = CurrentLocation();
        try
        {
            return base.ReadOuterXml();
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException)
        {
            const string Message = "The XML that is read from an element is not valid XML with namespaces: it uses a name or prefix that XML reserves, so the part was not read.";
            var code = DiagnosticCode.Parse("PS0610", CultureInfo.InvariantCulture);
            var diagnostic = new Diagnostic
            {
                Code = code,
                Severity = DiagnosticSeverity.Error,
                Category = DiagnosticCategory.SourceCorruption,
                Message = Message,
                Location = location,
            };
            _scope.Diagnostics.ReportAndThrow(diagnostic, new CorruptDocumentException(code, Message, location, exception));
            throw;
        }
    }

    /// <inheritdoc />
    public override void Close()
    {
        if (_closed)
        {
            return;
        }

        _closed = true;
        _inner.Close();
        _ownedStream?.Dispose();
    }

    /// <inheritdoc />
    public override string GetAttribute(int i)
    {
        return _inner.GetAttribute(i);
    }

    /// <inheritdoc />
    public override string? GetAttribute(string name)
    {
        return _inner.GetAttribute(name);
    }

    /// <inheritdoc />
    public override string? GetAttribute(string name, string? namespaceURI)
    {
        return _inner.GetAttribute(name, namespaceURI);
    }

    /// <inheritdoc />
    public override string? LookupNamespace(string prefix)
    {
        return _inner.LookupNamespace(prefix);
    }

    /// <inheritdoc />
    public override void MoveToAttribute(int i)
    {
        _inner.MoveToAttribute(i);
    }

    /// <inheritdoc />
    public override bool MoveToAttribute(string name)
    {
        return _inner.MoveToAttribute(name);
    }

    /// <inheritdoc />
    public override bool MoveToAttribute(string name, string? ns)
    {
        return _inner.MoveToAttribute(name, ns);
    }

    /// <inheritdoc />
    public override bool MoveToElement()
    {
        return _inner.MoveToElement();
    }

    /// <inheritdoc />
    public override bool MoveToFirstAttribute()
    {
        return _inner.MoveToFirstAttribute();
    }

    /// <inheritdoc />
    public override bool MoveToNextAttribute()
    {
        return _inner.MoveToNextAttribute();
    }

    /// <inheritdoc />
    public override bool ReadAttributeValue()
    {
        return _inner.ReadAttributeValue();
    }

    /// <inheritdoc />
    public override int ReadValueChunk(char[] buffer, int index, int count)
    {
        return _inner.ReadValueChunk(buffer, index, count);
    }

    /// <inheritdoc />
    public override void ResolveEntity()
    {
        _inner.ResolveEntity();
    }

    /// <summary>Gives the path to the next reader of this thread. Only who opened the reader and hands it to nobody may call this, as the last thing before it is disposed.</summary>
    internal void ReturnPath()
    {
        ElementPath.Return(Path);
    }

    /// <inheritdoc />
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _inner.Dispose();
            if (!_closed)
            {
                _closed = true;
                _ownedStream?.Dispose();
            }
        }

        base.Dispose(disposing);
    }

    // The path of the origin, followed by the path of this reader without its outermost elements, which the origin stands for.
    private string? AppendToOrigin(string? originPath, string path)
    {
        int start = 0;
        for (int i = 0; i < _originDepth; i++)
        {
            int separator = path.IndexOf('/', start);
            if (separator < 0)
            {
                return originPath;
            }

            start = separator + 1;
        }

        return originPath is null ? path[start..] : string.Concat(originPath, "/", path.AsSpan(start));
    }

    // Looks a name of the wrapped reader up in the load's table; the last name looked up is remembered by reference.
    private string Atomize(string name, ref string? lastIn, ref string? lastOut)
    {
        if (ReferenceEquals(name, lastIn))
        {
            return lastOut!;
        }

        if (name.Length == 0)
        {
            // The namespace of nearly every attribute; it must not push the namespace of the elements out.
            return string.Empty;
        }

        string atomized = _names.Table.Add(name);
        lastIn = name;
        lastOut = atomized;
        return atomized;
    }
}
