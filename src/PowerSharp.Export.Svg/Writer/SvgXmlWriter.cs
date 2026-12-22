// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Xml;
using PowerSharp.Export.Svg.Diagnostics;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Export.Svg.Writer;

/// <summary>
/// The XML writer of the SVG exporter (spec 29 FR-SVG-005, FR-SVG-018, FR-SVG-019): a thin wrapper over <see cref="XmlWriter"/> that fixes
/// everything that would otherwise depend on the machine or the caller, so that every SVG feature builds on the same bytes (FR-SVG-004).
/// </summary>
/// <remarks>
/// <para>
/// <b>Encoding and layout.</b> The output is UTF-8 without a byte order mark. Lines end in <c>LF</c> whatever the platform, and a line end
/// inside text is written as <c>LF</c> too. Nothing is indented: the writer adds no white space of its own, and elements follow each other
/// directly. A standalone file starts with <c>&lt;?xml version="1.0" encoding="UTF-8"?&gt;</c> followed by one <c>LF</c>; with the declaration
/// off (<c>ToSvgString</c>, an SVG that is inlined in HTML) the first byte is the <c>&lt;</c> of the root element. The declaration is
/// written by this class and not by <see cref="XmlWriter"/>, which would write <c>encoding="utf-8"</c> in lower case. There is no
/// <c>DOCTYPE</c>.
/// </para>
/// <para>
/// <b>Escaping.</b> Text and attribute values are escaped by the <see cref="XmlWriter"/>: <c>&amp;</c>, <c>&lt;</c> and <c>&gt;</c> everywhere,
/// <c>"</c> in attribute values (which are double-quoted, so <c>'</c> stays as it is), and a tab, a line end or a carriage return in an
/// attribute value as a character reference, so that the value reads back unchanged (XML 1.0 section 3.3.3). A carriage return in text
/// becomes <c>LF</c>.
/// </para>
/// <para>
/// <b>Invalid characters.</b> Characters that XML 1.0 does not allow (the controls other than tab, line feed and carriage return, lone
/// surrogates, and U+FFFE and U+FFFF) are removed from text and attribute values before they are written, and each removal reports
/// <c>PS2903</c> (info) with one de-duplication key, so the reporter folds the repeats into one diagnostic with a count. The names of elements and attributes are not repaired: a name that is not an XML name is a mistake
/// of the exporter, and <see cref="XmlWriter"/> refuses it with an <see cref="ArgumentException"/>.
/// </para>
/// <para>
/// <b>Numbers.</b> <see cref="Attribute(string, double)"/> writes a coordinate with <see cref="CoordinateDecimals"/> fractional digits and
/// <see cref="AttributeMatrix"/> writes the six entries of a matrix with six (<see cref="SvgNumberFormat"/>).
/// </para>
/// <para>
/// <b>Names.</b> A name with a prefix (<c>xlink:href</c>, <c>xml:lang</c>, <c>xmlns:xlink</c>) is written with that prefix; a prefix other than
/// <c>xml</c> and <c>xmlns</c> must be declared on an element above (<c>xmlns:xlink</c>), which the root writer of FR-SVG-010 does. The default namespace is
/// declared by <see cref="StartElement"/>; elements without a prefix then belong to it. An element without content is written <c>&lt;name /&gt;</c>,
/// with a space, as the <see cref="XmlWriter"/> of the runtime does.
/// </para>
/// <para>The writer is not thread-safe. <see cref="Finish"/> ends the document; <see cref="Dispose"/> releases the writer and leaves the stream open.</para>
/// </remarks>
internal sealed class SvgXmlWriter : IDisposable
{
    /// <summary>The text of the XML declaration of a standalone file, without the line end that follows it (FR-SVG-005).</summary>
    public const string Declaration = "<?xml version=\"1.0\" encoding=\"UTF-8\"?>";

    /// <summary>The largest number of coordinate decimals, 6 (spec 29 IR-SVG-002).</summary>
    public const int MaxCoordinateDecimals = 6;

    private const string XmlnsPrefix = "xmlns";

    private static readonly UTF8Encoding s_utf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: false);

    private readonly XmlWriter _xml;

    private readonly TextWriter _text;

    private readonly bool _ownsText;

    private readonly DiagnosticsReporter? _diagnostics;

    // The prefixes declared by xmlns:p attributes of the open elements, with the depth of the element that declared each.
    private readonly List<(string Prefix, int Depth)> _prefixes = [];

    private int _depth;

    private int _removedCharacters;

    private bool _disposed;

    /// <summary>Initializes a writer that writes UTF-8 to a stream. The stream may be non-seekable and is left open.</summary>
    /// <param name="output">The stream to write to.</param>
    /// <param name="writeDeclaration"><see langword="true"/> to start with the XML declaration of FR-SVG-005.</param>
    /// <param name="coordinateDecimals">The number of fractional digits of coordinates, 0 to 6 (FR-SVG-018).</param>
    /// <param name="diagnostics">The reporter of <c>PS2903</c>, or <see langword="null"/> to report nothing.</param>
    /// <exception cref="ArgumentNullException"><paramref name="output"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="output"/> cannot be written to.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="coordinateDecimals"/> is outside 0 to 6.</exception>
    public SvgXmlWriter(Stream output, bool writeDeclaration = true, int coordinateDecimals = 3, DiagnosticsReporter? diagnostics = null)
        : this(CreateStreamWriter(output), ownsText: true, writeDeclaration, coordinateDecimals, diagnostics)
    {
    }

    /// <summary>
    /// Initializes a writer that writes to a <see cref="TextWriter"/>, for <c>ToSvgString</c> and for tests. The encoding is the business of the
    /// writer, but its new line is not: line ends of the text are written as <c>LF</c> whatever <see cref="TextWriter.NewLine"/> says.
    /// </summary>
    /// <param name="output">The writer to write to; it is left open.</param>
    /// <param name="writeDeclaration"><see langword="true"/> to start with the XML declaration of FR-SVG-005.</param>
    /// <param name="coordinateDecimals">The number of fractional digits of coordinates, 0 to 6 (FR-SVG-018).</param>
    /// <param name="diagnostics">The reporter of <c>PS2903</c>, or <see langword="null"/> to report nothing.</param>
    /// <exception cref="ArgumentNullException"><paramref name="output"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="coordinateDecimals"/> is outside 0 to 6.</exception>
    public SvgXmlWriter(TextWriter output, bool writeDeclaration = true, int coordinateDecimals = 3, DiagnosticsReporter? diagnostics = null)
        : this(output, ownsText: false, writeDeclaration, coordinateDecimals, diagnostics)
    {
    }

    private SvgXmlWriter(TextWriter text, bool ownsText, bool writeDeclaration, int coordinateDecimals, DiagnosticsReporter? diagnostics)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (coordinateDecimals is < 0 or > MaxCoordinateDecimals)
        {
            if (ownsText)
            {
                text.Dispose();
            }

            throw new ArgumentOutOfRangeException(nameof(coordinateDecimals), "The number of coordinate decimals is 0 to 6.");
        }

        _text = text;
        _ownsText = ownsText;
        CoordinateDecimals = coordinateDecimals;
        _diagnostics = diagnostics;
        if (writeDeclaration)
        {
            text.Write(Declaration);
            text.Write('\n');
        }

        var settings = new XmlWriterSettings
        {
            ConformanceLevel = ConformanceLevel.Document,
            OmitXmlDeclaration = true,
            Indent = false,
            NewLineChars = "\n",
            NewLineHandling = NewLineHandling.Replace,
            NewLineOnAttributes = false,
            CheckCharacters = true,
            CloseOutput = false,
            Async = false,
        };
        _xml = XmlWriter.Create(text, settings);
    }

    /// <summary>Gets the number of fractional digits of coordinates.</summary>
    public int CoordinateDecimals { get; }

    /// <summary>Gets the number of elements that are open.</summary>
    public int Depth => _depth;

    /// <summary>Gets the number of characters that were removed because XML 1.0 does not allow them.</summary>
    public int RemovedCharacters => _removedCharacters;

    /// <summary>Gets the number of elements started.</summary>
    public int Elements { get; private set; }

    /// <summary>Gets the number of gradient elements started.</summary>
    public int Gradients { get; private set; }

    /// <summary>Gets the number of filter elements started.</summary>
    public int Filters { get; private set; }

    /// <summary>Removes the characters that XML 1.0 does not allow (section 2.2, production Char) from a text.</summary>
    /// <param name="text">The text.</param>
    /// <param name="removed">The number of UTF-16 code units that were removed.</param>
    /// <returns>The text itself when it holds none of them, otherwise a copy without them. A surrogate pair is kept; a lone surrogate is removed.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
    public static string RemoveInvalidCharacters(string text, out int removed)
    {
        ArgumentNullException.ThrowIfNull(text);
        int first = FindInvalid(text, 0);
        if (first < 0)
        {
            removed = 0;
            return text;
        }

        var result = new StringBuilder(text.Length);
        int copied = 0;
        int count = 0;
        for (int i = first; i >= 0; i = FindInvalid(text, copied))
        {
            _ = result.Append(text, copied, i - copied);
            copied = i + 1;
            count++;
        }

        _ = result.Append(text, copied, text.Length - copied);
        removed = count;
        return result.ToString();
    }

    /// <summary>Starts an element.</summary>
    /// <param name="name">The name of the element: <c>svg</c>, <c>rect</c>, …; a prefix is allowed when an element above declared it.</param>
    /// <param name="defaultNamespace">
    /// The namespace to declare as the default one on this element with an <c>xmlns</c> attribute (the writer writes it before the attributes
    /// that follow), or <see langword="null"/> to leave the namespace of the elements above unchanged. The root element sets the SVG namespace.
    /// </param>
    /// <returns>This writer.</returns>
    /// <exception cref="ArgumentException"><paramref name="name"/> is not an XML name, or <paramref name="defaultNamespace"/> is set for a name with a prefix.</exception>
    public SvgXmlWriter StartElement(string name, string? defaultNamespace = null)
    {
        ArgumentNullException.ThrowIfNull(name);
        Elements++;
        if (name is "linearGradient" or "radialGradient")
        {
            Gradients++;
        }
        else if (name is "filter")
        {
            Filters++;
        }

        int colon = name.IndexOf(':', StringComparison.Ordinal);
        if (colon >= 0)
        {
            if (defaultNamespace is not null)
            {
                throw new ArgumentException("A default namespace belongs to an element without a prefix.", nameof(defaultNamespace));
            }

            string prefix = name[..colon];
            RequireDeclared(prefix, nameof(name));
            _xml.WriteStartElement(prefix, name[(colon + 1)..], null);
        }
        else
        {
            _xml.WriteStartElement(null, name, defaultNamespace);
            if (defaultNamespace is not null)
            {
                // Written now, so that the declaration comes first among the attributes and not last, where the writer would put it.
                _xml.WriteAttributeString(XmlnsPrefix, defaultNamespace);
            }
        }

        _depth++;
        return this;
    }

    /// <summary>Writes an attribute with a text value, escaped; characters that XML 1.0 does not allow are removed.</summary>
    /// <param name="name">The name; <c>fill</c>, <c>xlink:href</c>, <c>xml:lang</c> or <c>xmlns:xlink</c>. The default namespace is declared by <see cref="StartElement"/>, not here.</param>
    /// <param name="value">The value.</param>
    /// <returns>This writer.</returns>
    /// <exception cref="ArgumentException"><paramref name="name"/> is not an XML name, is <c>xmlns</c>, or has a prefix that is not declared.</exception>
    /// <exception cref="InvalidOperationException">No element is open, or its start tag is complete.</exception>
    public SvgXmlWriter Attribute(string name, string value)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(value);
        int colon = name.IndexOf(':', StringComparison.Ordinal);
        if (colon < 0)
        {
            if (name == XmlnsPrefix)
            {
                throw new ArgumentException("The default namespace is declared with StartElement.", nameof(name));
            }

            _xml.WriteAttributeString(name, Sanitize(value));
            return this;
        }

        string prefix = name[..colon];
        string local = name[(colon + 1)..];
        if (prefix == XmlnsPrefix)
        {
            // A declaration of a prefix for the elements below; it stays in scope until this element ends.
            _xml.WriteAttributeString(XmlnsPrefix, local, null, Sanitize(value));
            _prefixes.Add((local, _depth));
        }
        else
        {
            if (prefix != "xml")
            {
                RequireDeclared(prefix, nameof(name));
            }

            _xml.WriteAttributeString(prefix, local, null, Sanitize(value));
        }

        return this;
    }

    /// <summary>Writes an attribute with a coordinate as value: <see cref="CoordinateDecimals"/> fractional digits (FR-SVG-018).</summary>
    /// <param name="name">The name of the attribute.</param>
    /// <param name="value">The value; finite.</param>
    /// <returns>This writer.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is not finite.</exception>
    public SvgXmlWriter Attribute(string name, double value)
    {
        return Attribute(name, SvgNumberFormat.Format(value, CoordinateDecimals));
    }

    /// <summary>Writes an attribute with an integer as value.</summary>
    /// <param name="name">The name of the attribute.</param>
    /// <param name="value">The value.</param>
    /// <returns>This writer.</returns>
    public SvgXmlWriter Attribute(string name, int value)
    {
        return Attribute(name, value.ToString(CultureInfo.InvariantCulture));
    }

    /// <summary>Writes an attribute that holds a matrix: <c>matrix(a b c d e f)</c> with six fractional digits per entry (FR-SVG-018, FR-SVG-022).</summary>
    /// <param name="name">The name of the attribute: <c>transform</c>, <c>gradientTransform</c> or <c>patternTransform</c>.</param>
    /// <param name="a">The entry a (x scale).</param>
    /// <param name="b">The entry b.</param>
    /// <param name="c">The entry c.</param>
    /// <param name="d">The entry d (y scale).</param>
    /// <param name="e">The entry e (x translation).</param>
    /// <param name="f">The entry f (y translation).</param>
    /// <returns>This writer.</returns>
    /// <exception cref="ArgumentOutOfRangeException">An entry is not finite.</exception>
    public SvgXmlWriter AttributeMatrix(string name, double a, double b, double c, double d, double e, double f)
    {
        return Attribute(name, SvgNumberFormat.FormatMatrix(a, b, c, d, e, f));
    }

    /// <summary>Writes text, escaped; characters that XML 1.0 does not allow are removed.</summary>
    /// <param name="text">The text.</param>
    /// <returns>This writer.</returns>
    /// <exception cref="InvalidOperationException">No element is open.</exception>
    public SvgXmlWriter Text(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        _xml.WriteString(Sanitize(text));
        return this;
    }

    /// <summary>Writes text as a CDATA section, for example a style sheet. The end mark of a section in the text is divided between two sections.</summary>
    /// <param name="text">The text.</param>
    /// <returns>This writer.</returns>
    public SvgXmlWriter CData(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        _xml.WriteCData(Sanitize(text));
        return this;
    }

    /// <summary>Ends the innermost open element. An element without content is written as <c>&lt;name/&gt;</c>.</summary>
    /// <returns>This writer.</returns>
    /// <exception cref="InvalidOperationException">No element is open.</exception>
    public SvgXmlWriter EndElement()
    {
        if (_depth == 0)
        {
            throw new InvalidOperationException("No element is open.");
        }

        _xml.WriteEndElement();
        while (_prefixes.Count > 0 && _prefixes[^1].Depth == _depth)
        {
            _prefixes.RemoveAt(_prefixes.Count - 1);
        }

        _depth--;
        return this;
    }

    /// <summary>Ends the document: all elements must be closed. Flushes the output.</summary>
    /// <exception cref="InvalidOperationException">An element is still open, or no element was written.</exception>
    public void Finish()
    {
        if (_depth != 0)
        {
            throw new InvalidOperationException("Elements are still open.");
        }

        _xml.WriteEndDocument();
        _xml.Flush();
        _text.Flush();
    }

    /// <summary>Releases the writer. Elements that are still open are not completed; call <see cref="Finish"/> for a complete document.</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _xml.Dispose();
        if (_ownsText)
        {
            _text.Dispose();
        }
    }

    // A prefix other than xml and xmlns must have been declared by an open element; the XmlWriter would write an undeclared one without a namespace.
    private void RequireDeclared(string prefix, string parameterName)
    {
        foreach ((string declared, _) in _prefixes)
        {
            if (declared == prefix)
            {
                return;
            }
        }

        throw new ArgumentException("The prefix '" + prefix + "' is not declared by an open element.", parameterName);
    }

    private static StreamWriter CreateStreamWriter(Stream output)
    {
        ArgumentNullException.ThrowIfNull(output);
        if (!output.CanWrite)
        {
            throw new ArgumentException("The stream cannot be written to.", nameof(output));
        }

        return new StreamWriter(output, s_utf8, bufferSize: 16 * 1024, leaveOpen: true) { NewLine = "\n" };
    }

    // The index of the first character at or after start that XML 1.0 does not allow, or -1.
    private static int FindInvalid(string text, int start)
    {
        for (int i = start; i < text.Length; i++)
        {
            char c = text[i];
            if (c >= 0x20 && c < 0xD800)
            {
                continue;
            }

            if (c is '\t' or '\n' or '\r' || (c >= 0xE000 && c <= 0xFFFD))
            {
                continue;
            }

            if (char.IsHighSurrogate(c) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
            {
                i++;
                continue;
            }

            return i;
        }

        return -1;
    }

    private string Sanitize(string text)
    {
        string clean = RemoveInvalidCharacters(text, out int removed);
        if (removed > 0)
        {
            _removedCharacters += removed;
            DiagnosticsReporter? reporter = _diagnostics;
            if (reporter is not null && reporter.IsEnabled(DiagnosticDescriptors.CharactersNotAllowedInXMLRemoved2))
            {
                reporter.Report(DiagnosticDescriptors.CharactersNotAllowedInXMLRemoved2, deduplicationKey: "xml-invalid-characters");
            }
        }

        return clean;
    }
}
