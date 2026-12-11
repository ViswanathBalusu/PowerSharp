// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Threading;
using System.Xml;
using PowerSharp.Imaging.Diagnostics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Primitives.IO;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Progress;

namespace PowerSharp.Imaging.Svg;

/// <summary>
/// Loads an SVG or SVGZ document into an <see cref="SvgElement"/> tree (spec 14 section 4.21, FR-IMG-500, FR-IMG-501, FR-IMG-523,
/// FR-IMG-525, FR-IMG-703, FR-IMG-705).
/// </summary>
/// <remarks>
/// <para>
/// The bytes are checked against <c>MaxInputBytes</c>; gzip data is inflated through <see cref="DecompressionMonitorStream"/> (entry size
/// and compression ratio of chapter 05) and a <see cref="LimitedReadStream"/> of <c>MaxXmlPartBytes</c>, which is the document size limit
/// of FR-IMG-500; plain data is checked against the same limit. The document is parsed by an <see cref="XmlReader"/> with
/// <see cref="DtdProcessing.Parse"/>, no resolver and <see cref="XmlReaderSettings.MaxCharactersFromEntities"/> set to the entity limit,
/// and read in one pass without recursion: the tree is built with an explicit parent pointer, so nesting is bounded by
/// <c>MaxSvgDepth</c> and never by the stack (FR-IMG-703).
/// </para>
/// <para>
/// The framework reports an XML error and the exceeded entity limit alike as <see cref="XmlException"/> without a code. A failure is the
/// entity limit when its message begins like the message of a probe document that is known to exceed it, compared up to the first digit
/// (the position that the framework appends); the probe runs only on the error path and on the same thread, so it speaks the same
/// language. When the language has digits that are not ASCII, or the framework changes its text, an entity bomb is reported as damaged
/// data (PS1402) instead of PS1416; it is stopped by the same limit either way.
/// </para>
/// </remarks>
internal sealed class SvgLoader
{
    private const int InitialBufferBytes = 64 * 1024;

    // The number of nodes between two looks at cancellation (FR-IMG-704).
    private const int CheckpointInterval = 256;

    private readonly DiagnosticsReporter _reporter;
    private readonly ResourceBudget _budget;
    private readonly SvgLimits _limits;
    private readonly StringBuilder _pendingText = new();
    private readonly List<SvgAttribute> _scratchAttributes = [];
    private readonly Dictionary<string, SvgElement> _ids = new(StringComparer.Ordinal);
    private CancellationCheckpoint _checkpoint;
    private SvgElement? _root;
    private SvgElement? _current;
    private int _elementCount;
    private bool _rootHasNamespace = true;
    private bool _isPartial;
    private bool _wasCompressed;

    private SvgLoader(SvgLoadOptions options, DiagnosticsReporter reporter, ResourceBudget budget)
    {
        _reporter = reporter;
        _budget = budget;
        _limits = new SvgLimits(options.Limits, reporter);
        _checkpoint = budget.CreateCheckpoint(CheckpointInterval);
    }

    private static DiagnosticLocation Location { get; } = new(PartName: nameof(ImageFormat.Svg));

    /// <summary>Loads a document; see <see cref="SvgDocument.Load"/>.</summary>
    /// <param name="data">The bytes of the document.</param>
    /// <param name="options">The options.</param>
    /// <param name="ct">The token of the caller.</param>
    /// <returns>The document.</returns>
    internal static SvgDocument Load(ReadOnlySpan<byte> data, SvgLoadOptions options, CancellationToken ct)
    {
        return Load(data, options, options.Limits.ToResourceLimits(), ct);
    }

    /// <summary>Loads a document under explicit operation limits, which the tests use to lower the limits of chapter 05 that <see cref="ImageLimits"/> has no member for.</summary>
    /// <param name="data">The bytes of the document.</param>
    /// <param name="options">The options.</param>
    /// <param name="resourceLimits">The operation limits: the document size (<c>MaxXmlPartBytes</c>), the input size and the decompression limits.</param>
    /// <param name="ct">The token of the caller.</param>
    /// <returns>The document.</returns>
    internal static SvgDocument Load(ReadOnlySpan<byte> data, SvgLoadOptions options, ResourceLimits resourceLimits, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var reporter = new DiagnosticsReporter(options.Diagnostics ?? DiagnosticsSinks.Null);
        using var budget = new ResourceBudget(resourceLimits, reporter, ct);
        try
        {
            return new SvgLoader(options, reporter, budget).Run(data);
        }
        finally
        {
            reporter.Complete();
        }
    }

    private static XmlReaderSettings CreateSettings(long maxCharactersFromEntities)
    {
        // PS-XML-DTD-PARSE: FR-IMG-500 needs the internal entities of Illustrator and Inkscape files; with no resolver nothing external is
        // fetched, and the characters that entities may produce are limited.
        return new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Parse,
            XmlResolver = null,
            MaxCharactersFromEntities = maxCharactersFromEntities,
            MaxCharactersInDocument = 0,
            CheckCharacters = true,
            IgnoreWhitespace = false,
            IgnoreComments = true,
            IgnoreProcessingInstructions = true,
            ConformanceLevel = ConformanceLevel.Document,
            ValidationType = ValidationType.None,
            CloseInput = false,
            Async = false,
        };
    }

    private static bool IsGzip(ReadOnlySpan<byte> data)
    {
        return data.Length >= 3 && data[0] == 0x1F && data[1] == 0x8B && data[2] == 8;
    }

    private static bool IsXmlWhitespaceOnly(string text)
    {
        return text.AsSpan().IndexOfAnyExcept(" \t\r\n") < 0;
    }

    private SvgDocument Run(ReadOnlySpan<byte> data)
    {
        if (data.IsEmpty)
        {
            Fail("The data is empty.", null, null);
        }

        long maxInput = _budget.Limits.MaxInputBytes;
        if (data.Length > maxInput)
        {
            _limits.Refuse(LimitIds.MaxInputBytes, maxInput, data.Length, Location);
        }

        _wasCompressed = IsGzip(data);
        (RentedBuffer<byte> buffer, int length) = _wasCompressed ? Inflate(data) : CopyPlain(data);
        using (buffer)
        {
            using var stream = new MemoryStream(buffer.Array, 0, length, writable: false);
            return Parse(stream);
        }
    }

    private (RentedBuffer<byte> Buffer, int Length) CopyPlain(ReadOnlySpan<byte> data)
    {
        long maxDocument = _budget.Limits.MaxXmlPartBytes;
        if (data.Length > maxDocument)
        {
            _limits.Refuse(LimitIds.MaxXmlPartBytes, maxDocument, data.Length, Location);
        }

        RentedBuffer<byte> copy = _budget.Buffers.Rent<byte>(data.Length);
        data.CopyTo(copy.Span);
        return (copy, data.Length);
    }

    /// <summary>Inflates an SVGZ document under the decompression limits and the document size limit (FR-IMG-500).</summary>
    private (RentedBuffer<byte> Buffer, int Length) Inflate(ReadOnlySpan<byte> data)
    {
        using RentedBuffer<byte> source = _budget.Buffers.Rent<byte>(data.Length);
        data.CopyTo(source.Span);
        using var memory = new MemoryStream(source.Array, 0, data.Length, writable: false);
        using var counting = new CountingStream(memory, leaveOpen: true);
        using var gzip = new GZipStream(counting, CompressionMode.Decompress, leaveOpen: true);
        using var monitor = new DecompressionMonitorStream(gzip, counting, _budget, declaredSize: null, Location, leaveOpen: true);
        using var limited = new LimitedReadStream(monitor, _budget, LimitIds.MaxXmlPartBytes, Location, leaveOpen: true);

        RentedBuffer<byte> buffer = _budget.Buffers.Rent<byte>(Math.Min(InitialBufferBytes, Math.Max(data.Length * 4, 1024)));
        int length = 0;
        bool damaged = false;
        try
        {
            while (true)
            {
                _checkpoint.Tick();
                if (length == buffer.Length)
                {
                    buffer = Grow(buffer, length);
                }

                int read;
                try
                {
                    read = limited.Read(buffer.Span[length..]);
                }
                catch (InvalidDataException)
                {
                    // A corrupt or truncated stream keeps what it produced (FR-IMG-193); the XML reader then decides what is usable.
                    damaged = true;
                    break;
                }

                if (read == 0)
                {
                    break;
                }

                length += read;
            }
        }
        catch
        {
            buffer.Dispose();
            throw;
        }

        if (length == 0)
        {
            buffer.Dispose();
            Fail("The compressed data holds no document.", null, null);
        }

        if (damaged)
        {
            ReportDamaged(null);
        }

        return (buffer, length);
    }

    private RentedBuffer<byte> Grow(RentedBuffer<byte> buffer, int length)
    {
        if (length >= Array.MaxLength)
        {
            _limits.Refuse(LimitIds.MaxXmlPartBytes, Array.MaxLength, (long)length + 1, Location);
        }

        int size = (int)Math.Min((long)buffer.Length * 2, Array.MaxLength);
        RentedBuffer<byte> larger = _budget.Buffers.Rent<byte>(size);
        buffer.Span[..length].CopyTo(larger.Span);
        buffer.Dispose();
        return larger;
    }

    private SvgDocument Parse(Stream stream)
    {
        try
        {
            using var reader = XmlReader.Create(stream, CreateSettings(_limits.MaxEntityCharacters));
            ReadNodes(reader);
        }
        catch (XmlException exception)
        {
            HandleXmlError(exception);
        }

        FlushText();
        return Finish();
    }

    private void ReadNodes(XmlReader reader)
    {
        while (reader.Read())
        {
            _checkpoint.Tick();
            switch (reader.NodeType)
            {
                case XmlNodeType.Element:
                    if (OpenElement(reader) == ElementOutcome.Stop)
                    {
                        _isPartial = true;
                        return;
                    }

                    break;
                case XmlNodeType.EndElement:
                    FlushText();
                    _current = _current?.Parent;
                    break;
                case XmlNodeType.Text or XmlNodeType.CDATA or XmlNodeType.SignificantWhitespace:
                    AppendText(reader.Value);
                    break;
                case XmlNodeType.Whitespace:
                    if (_current is { IsInTextContent: true })
                    {
                        AppendText(reader.Value);
                    }

                    break;
                default:
                    break;
            }

            // The root element is complete: what follows it (comments, trailing whitespace) does not matter.
            if (_root is not null && _current is null)
            {
                return;
            }
        }
    }
    private SvgDocument Finish()
    {
        if (_root is null)
        {
            Fail("The document has no root element.", null, null);
        }

        return new SvgDocument(_root, _ids, _elementCount, _wasCompressed, _rootHasNamespace, _isPartial);
    }

    private ElementOutcome OpenElement(XmlReader reader)
    {
        FlushText();
        string name = reader.LocalName;
        string namespaceUri = reader.NamespaceURI;
        if (_root is null)
        {
            AcceptRoot(reader, name, namespaceUri);
        }
        else if (!IsSvgNamespace(namespaceUri))
        {
            // FR-IMG-501: an element of another namespace is ignored with its subtree.
            SkipSubtree(reader);
            return ElementOutcome.Skipped;
        }
        else if (SvgNames.IsDroppedElement(name))
        {
            SkipSubtree(reader);
            return ElementOutcome.Skipped;
        }
        else if (string.Equals(name, SvgNames.ForeignObject, StringComparison.Ordinal))
        {
            ReportFeatureIgnored(reader, SvgNames.ForeignObject);
            SkipSubtree(reader);
            return ElementOutcome.Skipped;
        }

        int depth = (_current?.Depth ?? 0) + 1;
        if (depth > _limits.MaxDepth)
        {
            _limits.Exceeded(SvgLimits.DepthId, _limits.MaxDepth, depth, LocationAt(reader));
            _isPartial = true;
            SkipSubtree(reader);
            return ElementOutcome.Skipped;
        }

        if (_elementCount >= _limits.MaxElements)
        {
            _limits.Exceeded(LimitIds.MaxSvgElements, _limits.MaxElements, (long)_elementCount + 1, LocationAt(reader));
            return ElementOutcome.Stop;
        }

        bool isEmpty = reader.IsEmptyElement;
        SvgAttribute[] attributes = ReadAttributes(reader);
        bool inText = (_current?.IsInTextContent ?? false) || string.Equals(name, SvgNames.Text, StringComparison.Ordinal);
        var element = new SvgElement(name, attributes, _current, inText);
        _elementCount++;
        if (_current is null)
        {
            _root = element;
        }
        else
        {
            _current.Append(element);
        }

        if (element.Id is { Length: > 0 } id)
        {
            // The first element with an identifier owns it.
            _ids.TryAdd(id, element);
        }

        if (!isEmpty)
        {
            _current = element;
        }

        return ElementOutcome.Opened;
    }

    private void AcceptRoot(XmlReader reader, string name, string namespaceUri)
    {
        if (!string.Equals(name, SvgNames.Svg, StringComparison.Ordinal))
        {
            Fail("The root element is not an svg element.", null, LocationAt(reader));
        }

        if (string.Equals(namespaceUri, SvgNames.SvgNamespace, StringComparison.Ordinal))
        {
            return;
        }

        if (namespaceUri.Length != 0)
        {
            Fail("The root svg element is in a namespace other than the SVG namespace.", null, LocationAt(reader));
        }

        // FR-IMG-501: a root svg without a namespace is accepted; its descendants without a namespace are SVG elements too.
        _rootHasNamespace = false;
        ReportFeatureIgnored(reader, "namespace");
    }

    private bool IsSvgNamespace(string namespaceUri)
    {
        return string.Equals(namespaceUri, SvgNames.SvgNamespace, StringComparison.Ordinal)
            || (!_rootHasNamespace && namespaceUri.Length == 0);
    }

    private void ReportFeatureIgnored(XmlReader reader, string key)
    {
        if (_reporter.IsEnabled(DiagnosticDescriptors.SvgFeatureIgnored))
        {
            _reporter.Report(DiagnosticDescriptors.SvgFeatureIgnored, LocationAt(reader), deduplicationKey: key);
        }
    }

    private SvgAttribute[] ReadAttributes(XmlReader reader)
    {
        if (!reader.HasAttributes)
        {
            return [];
        }

        _scratchAttributes.Clear();
        string? xlinkHref = null;
        bool hasHref = false;
        if (reader.MoveToFirstAttribute())
        {
            do
            {
                string namespaceUri = reader.NamespaceURI;
                string name = reader.LocalName;
                if (namespaceUri.Length == 0)
                {
                    if (SvgNames.IsEventAttribute(name))
                    {
                        continue;
                    }

                    hasHref |= string.Equals(name, SvgNames.Href, StringComparison.Ordinal);
                    _scratchAttributes.Add(new SvgAttribute(name, reader.Value));
                }
                else if (string.Equals(namespaceUri, SvgNames.XlinkNamespace, StringComparison.Ordinal))
                {
                    if (string.Equals(name, SvgNames.Href, StringComparison.Ordinal))
                    {
                        xlinkHref = reader.Value;
                    }
                }
                else if (string.Equals(namespaceUri, SvgNames.XmlNamespace, StringComparison.Ordinal))
                {
                    string? stored = name switch
                    {
                        "space" => SvgNames.XmlSpace,
                        "lang" => SvgNames.XmlLang,
                        "base" => SvgNames.XmlBase,
                        _ => null,
                    };
                    if (stored is not null)
                    {
                        _scratchAttributes.Add(new SvgAttribute(stored, reader.Value));
                    }
                }

                // Declarations (xmlns) and attributes of foreign namespaces are not kept.
            }
            while (reader.MoveToNextAttribute());
            reader.MoveToElement();
        }

        if (xlinkHref is not null && !hasHref)
        {
            // FR-IMG-525: href without a namespace wins; xlink:href stands in for it when it is missing.
            _scratchAttributes.Add(new SvgAttribute(SvgNames.Href, xlinkHref));
        }

        return _scratchAttributes.Count == 0 ? [] : [.. _scratchAttributes];
    }

    private void SkipSubtree(XmlReader reader)
    {
        if (reader.IsEmptyElement)
        {
            return;
        }

        int depth = reader.Depth;
        while (reader.Read())
        {
            _checkpoint.Tick();
            if (reader.NodeType == XmlNodeType.EndElement && reader.Depth == depth)
            {
                return;
            }
        }
    }

    private void AppendText(string text)
    {
        if (_current is not null && text.Length > 0)
        {
            _pendingText.Append(text);
        }
    }

    private void FlushText()
    {
        if (_pendingText.Length == 0)
        {
            return;
        }

        string text = _pendingText.ToString();
        _pendingText.Clear();
        if (_current is { } owner && (owner.IsInTextContent || !IsXmlWhitespaceOnly(text)))
        {
            owner.Append(new SvgText(owner, text));
        }
    }

    private void HandleXmlError(XmlException exception)
    {
        DiagnosticLocation? location = exception.LineNumber > 0
            ? new DiagnosticLocation(PartName: Location.PartName, Line: exception.LineNumber, Column: exception.LinePosition > 0 ? exception.LinePosition : null)
            : Location;
        if (IsEntityLimit(exception))
        {
            // A document whose root start tag is not complete has nothing to keep.
            _limits.Exceeded(SvgLimits.EntityCharactersId, _limits.MaxEntityCharacters, _limits.MaxEntityCharacters + 1, location, mustFail: _root is null);
            _isPartial = true;
            return;
        }

        if (_root is null)
        {
            Fail("The XML is not well formed.", exception, location);
        }

        _isPartial = true;
        ReportDamaged(location);
    }

    private void ReportDamaged(DiagnosticLocation? location)
    {
        if (_reporter.IsEnabled(DiagnosticDescriptors.ImageDataCorrupt))
        {
            _reporter.Report(DiagnosticDescriptors.ImageDataCorrupt, location ?? Location, deduplicationKey: nameof(ImageFormat.Svg));
        }
    }

    private static bool IsEntityLimit(XmlException exception)
    {
        string reference = EntityLimitProbeMessage();
        return reference.Length > 0 && Stem(exception.Message).SequenceEqual(Stem(reference));
    }

    private static ReadOnlySpan<char> Stem(string message)
    {
        int digit = message.AsSpan().IndexOfAnyInRange('0', '9');
        return digit < 0 ? message : message.AsSpan(0, digit);
    }

    // The message that the framework gives, in the language of the current thread, for a document that exceeds MaxCharactersFromEntities.
    private static string EntityLimitProbeMessage()
    {
        using var text = new StringReader("<!DOCTYPE a [<!ENTITY e \"xx\">]><a>&e;</a>");
        using var reader = XmlReader.Create(text, CreateSettings(1));
        try
        {
            while (reader.Read())
            {
            }
        }
        catch (XmlException exception)
        {
            return exception.Message;
        }

        return string.Empty;
    }

    private static DiagnosticLocation LocationAt(XmlReader reader)
    {
        return reader is IXmlLineInfo info && info.HasLineInfo()
            ? new DiagnosticLocation(PartName: Location.PartName, Line: info.LineNumber, Column: info.LinePosition)
            : Location;
    }

    /// <summary>Reports PS1402 and throws <see cref="ImageDecodeException"/> for data that has no usable root element (FR-IMG-193, RR-IMG-013).</summary>
    [DoesNotReturn]
    private void Fail(string reason, Exception? inner, DiagnosticLocation? location)
    {
        DiagnosticDescriptor descriptor = DiagnosticDescriptors.ImageDataCorrupt;
        string text = location is { Line: { } line, Column: { } column }
            ? string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{reason} (line {line}, column {column})")
            : reason;
        _reporter.ReportAndThrow(
            descriptor,
            new ImageDecodeException(descriptor.Code, ImageFormat.Svg, text, offset: null, inner),
            location ?? Location);
    }

    private enum ElementOutcome
    {
        Opened,
        Skipped,
        Stop,
    }
}
