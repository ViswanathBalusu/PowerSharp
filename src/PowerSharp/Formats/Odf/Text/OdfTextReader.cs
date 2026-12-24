// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Xml;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Odf.Styles;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.RichText;

namespace PowerSharp.Formats.Odf.Text;

/// <summary>
/// The seam through which the mappers of paragraph properties, text properties, hyperlinks and fields (T23.08.03 to T23.08.05) take part in the read of
/// text without <see cref="OdfTextReader"/> knowing them. Every member has a default that does nothing, so the reader works without an extension and
/// then declares no formatting.
/// </summary>
internal interface IOdfTextExtension
{
    /// <summary>Declares the paragraph properties that the style names of a paragraph resolve to, on a paragraph that has no items yet.</summary>
    /// <param name="paragraph">The paragraph.</param>
    /// <param name="refs">The style names the paragraph used.</param>
    void FormatParagraph(Paragraph paragraph, in OdfParagraphStyleRefs refs)
    {
    }

    /// <summary>
    /// Declares the run properties of a run, a line break or the end of an empty paragraph: what the style of the paragraph and the styles of the
    /// enclosing spans resolve to.
    /// </summary>
    /// <param name="target">The run properties to declare on.</param>
    /// <param name="paragraph">The style names of the paragraph.</param>
    /// <param name="spans">The style names of the enclosing spans, outermost first; empty when the text is directly in the paragraph.</param>
    void FormatRun(RunProperties target, in OdfParagraphStyleRefs paragraph, IReadOnlyList<OdfSpanStyleRefs> spans)
    {
    }

    /// <summary>
    /// Gives the extension the first look at an inline element that <see cref="OdfTextReader"/> does not map itself: a link (<c>text:a</c>), a field,
    /// or an element of another namespace.
    /// </summary>
    /// <param name="reader">The reader, on the start tag of the element.</param>
    /// <param name="sink">Where the extension puts what it makes of the element.</param>
    /// <returns>
    /// <see langword="true"/> when the extension consumed the element and left the reader on the node after it (as <see cref="XmlReader.Skip"/> does);
    /// <see langword="false"/> to leave the element, with the reader where it was, to the reader.
    /// </returns>
    bool TryReadInline(XmlReader reader, OdfInlineSink sink)
    {
        return false;
    }

    /// <summary>Called when a text body starts (<see cref="OdfTextReader.CreateBody"/>): what the model numbers per text body starts again.</summary>
    void BeginTextBody()
    {
    }

    /// <summary>
    /// Called for every paragraph in document order, after <see cref="FormatParagraph"/>: tells the extension where the paragraph is in the lists of its body,
    /// for bullets, numbering and indents of lists (T23.08.02).
    /// </summary>
    /// <param name="paragraph">The paragraph, complete, with its level.</param>
    /// <param name="refs">The style names the paragraph used.</param>
    /// <param name="list">Where the paragraph is in the lists of its body, or <see langword="null"/> when it is in none.</param>
    void FormatParagraphList(Paragraph paragraph, in OdfParagraphStyleRefs refs, OdfListPosition? list)
    {
    }
}

/// <summary>What an <see cref="IOdfTextExtension"/> may do with the inline element it is given: add items at the position, or read the content of the element as text.</summary>
internal sealed class OdfInlineSink
{
    private readonly OdfTextReader _owner;
    private readonly OdfTextReader.ParagraphState _state;
    private readonly OdfTextReader.SpanContext _context;

    internal OdfInlineSink(OdfTextReader owner, OdfTextReader.ParagraphState state, OdfTextReader.SpanContext context)
    {
        _owner = owner;
        _state = state;
        _context = context;
    }

    /// <summary>Gets the style names of the paragraph that holds the element.</summary>
    public OdfParagraphStyleRefs Paragraph => _state.Refs;

    /// <summary>Gets the style names of the spans around the element, outermost first.</summary>
    public IReadOnlyList<OdfSpanStyleRefs> Spans => _context.Spans;

    /// <summary>Gets the paragraph that the element is in; its items come when it ends.</summary>
    public Paragraph Target => _state.Paragraph;

    /// <summary>Gets the number of characters of the paragraph in front of the element.</summary>
    public int TextLength => _state.TextLength;

    /// <summary>Adds an item at the current position. White-space processing treats it as an element between the characters before and after it.</summary>
    /// <param name="item">The detached item.</param>
    /// <exception cref="ArgumentNullException"><paramref name="item"/> is <see langword="null"/>.</exception>
    public void Add(InlineItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        _state.AddBarrier(item);
    }

    /// <summary>Gets where the reader is, for diagnostics.</summary>
    /// <param name="reader">The reader.</param>
    /// <returns>The location, or <see langword="null"/> when nothing is known.</returns>
    public DiagnosticLocation? Locate(XmlReader reader)
    {
        return _owner.Locate(reader);
    }

    /// <summary>Keeps the attributes of the element the reader is on that the extension does not take as preserved attributes of the paragraph (FR-ODP-033).</summary>
    /// <param name="reader">The reader, on the element. It is not moved.</param>
    /// <param name="isMapped">Tells for the attribute the reader is on whether the extension consumes it, or <see langword="null"/> when it consumes none.</param>
    /// <exception cref="ArgumentNullException"><paramref name="reader"/> is <see langword="null"/>.</exception>
    public void PreserveAttributes(XmlReader reader, Func<XmlReader, bool>? isMapped)
    {
        ArgumentNullException.ThrowIfNull(reader);
        _ = _owner.CaptureAttributes(reader, _state.Paragraph, isMapped);
    }

    /// <summary>Keeps the element the reader is on as a preserved inline item, without adding it to the paragraph.</summary>
    /// <param name="reader">The reader, on the start tag of the element. It ends on the node after the element.</param>
    /// <returns>The item, detached.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="reader"/> is <see langword="null"/>.</exception>
    public PreservedInline PreserveElement(XmlReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);
        return _owner.PreserveInline(reader);
    }

    /// <summary>Applies to run properties what an enclosing <see cref="ReadContent"/> decorates the runs of its content with (the link of a <c>text:a</c>), for an item the extension makes itself.</summary>
    /// <param name="properties">The run properties of the item.</param>
    /// <exception cref="ArgumentNullException"><paramref name="properties"/> is <see langword="null"/>.</exception>
    public void Decorate(RunProperties properties)
    {
        ArgumentNullException.ThrowIfNull(properties);
        _context.Decorate?.Invoke(properties);
    }

    /// <summary>Counts text that the extension adds against the text limit of the body (PS0511).</summary>
    /// <param name="length">The number of UTF-16 units.</param>
    /// <param name="location">Where the text is, or <see langword="null"/>.</param>
    public void CountText(long length, DiagnosticLocation? location)
    {
        _state.CountText(length, location);
    }

    /// <summary>
    /// Reads the content of the element that the reader is on as paragraph content, in place: its text, spans, spaces, tabs and breaks join the
    /// characters around it and take part in the same white-space processing, as in <c>text:a</c>.
    /// </summary>
    /// <param name="reader">The reader, on the start tag of the element. It ends on the node after the element.</param>
    /// <param name="decorate">Called with the run properties of every run and break the content makes, after their formatting is declared, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="reader"/> is <see langword="null"/>.</exception>
    public void ReadContent(XmlReader reader, Action<RunProperties>? decorate = null)
    {
        ArgumentNullException.ThrowIfNull(reader);
        _owner.ReadInlineContent(reader, _state, decorate is null ? _context : _context.WithDecorate(decorate));
    }
}

/// <summary>
/// Reads ODF text content (<c>text:p</c>, <c>text:h</c>, <c>text:list</c> and what a paragraph holds) into the text model (spec 23 section 4.9,
/// FR-ODP-190, FR-ODP-191, FR-ODP-193, FR-ODP-207).
/// </summary>
/// <remarks>
/// <para>
/// <b>Text bodies.</b> <see cref="ReadTextBody"/> reads the element that holds the text of a shape (<c>draw:text-box</c>, or a shape that has text
/// children); a caller that has other children of its own (a custom shape with geometry) reads the children itself and gives the text ones to an
/// <see cref="OdfTextBodyBuilder"/> from <see cref="CreateBody"/>. Every <c>text:p</c> and <c>text:h</c> becomes a <see cref="Paragraph"/>; a heading
/// has no heading semantics in the model, its <c>text:outline-level</c> stays as a preserved attribute. The paragraphs of <c>text:list</c>,
/// <c>text:list-item</c> and <c>text:list-header</c> are read in order with the nesting depth as the level (0 to 8; a deeper nesting is clamped
/// with PS2326, and the nesting is bounded by <see cref="OdpLimits.MaxListNestingDepth"/>); bullets, numbering and the attributes of the list elements are
/// the work of T23.08.02. <c>text:soft-page-break</c> is ignored. Any other child of the body is kept as a preserved element at its position
/// (FR-ODP-033).
/// </para>
/// <para>
/// <b>White space (ODF 1.4 part 3 section 6.1.2).</b> The content of a paragraph is processed as the standard's algorithm does: spans, links and
/// <c>text:meta</c> give up their wrapper and their character data joins the rest (ruby keeps its <c>text:ruby-base</c>); tabs, carriage returns and
/// line feeds in character data become spaces; spaces at the start and the end of the paragraph are removed; a run of spaces becomes one space; then
/// <c>text:s</c> (<c>text:c</c> spaces, 1 when absent), <c>text:tab</c> and <c>text:line-break</c> are what they stand for. They are elements: a
/// space next to one of them is kept and a space at the start or the end of the paragraph that follows or precedes one is not "leading" or "trailing".
/// The marks that the standard's permitted variation removes (bookmarks, reference and index marks, change marks) and the ruby text do not interrupt
/// a run of spaces; every other element that the model does not turn into text (a note, a field without an extension, a frame) does, as a
/// <c>text:s</c> with a count of 0 would. U+000B, U+2028 and U+2029 in character data become line breaks, a character that XML 1.0 forbids becomes
/// U+FFFD with PS1103.
/// </para>
/// <para>
/// <b>Items.</b> The characters of one span (or of the paragraph outside spans) become <see cref="Run"/>s, split where the text limit of a run
/// requires it; a tab is U+0009 in the text of the run, <c>text:line-break</c> a <see cref="LineBreak"/>. Bookmarks (<c>text:bookmark</c>,
/// <c>-start</c>, <c>-end</c> and the other marks), <c>text:note</c> with its citation and body, the <c>text:ruby-text</c> of a ruby and every
/// element that nothing maps are kept as <see cref="PreservedInline"/> items at their position (FR-ODP-193); the ruby base text stays text and PS2325
/// is reported once. The <c>text:ruby</c> wrapper's own attributes are not kept. The attributes of <c>text:meta</c>, of <c>text:a</c> and of a
/// span that the reader does not map are kept as preserved attributes of the paragraph, except the style names, which belong to the node they name:
/// a span's <c>text:style-name</c> and <c>text:class-names</c> are recorded on its runs (<see cref="StyleNameMemory"/>; with nested spans the
/// innermost), the paragraph's on the paragraph, and those of a link or <c>text:meta</c> are dropped with PS2325.
/// </para>
/// <para>
/// <b>Formatting.</b> The reader declares no formatting itself: <see cref="IOdfTextExtension.FormatParagraph"/> and
/// <see cref="IOdfTextExtension.FormatRun"/> are called for each paragraph, run and line break with the style names that apply. A paragraph without
/// text keeps what its styles say as its end-of-paragraph properties (<see cref="Paragraph.EndProperties"/>, FR-ODP-207): the extension formats it with
/// the paragraph's style and the spans of the last empty span in it, and the span's style name is recorded on it.
/// </para>
/// <para>
/// <b>Position.</b> Every read method takes the reader on the start tag of an element and leaves it on the node after the element, as
/// <see cref="OdfPreservationCapture.CaptureElement"/> does. The text of a body counts against <see cref="Primitives.Limits.ResourceLimits.MaxTextLength"/>
/// (PS0511). A reader serves one part and one thread.
/// </para>
/// </remarks>
internal sealed class OdfTextReader
{
    private const string StyleName = "style-name";
    private const string ClassNames = "class-names";
    private const string CondStyleName = "cond-style-name";
    internal const int MaxParagraphLevel = 8;

    private static readonly HashSet<string> s_marks = new(StringComparer.Ordinal)
    {
        "bookmark",
        "bookmark-start",
        "bookmark-end",
        "reference-mark",
        "reference-mark-start",
        "reference-mark-end",
        "alphabetical-index-mark",
        "alphabetical-index-mark-start",
        "alphabetical-index-mark-end",
        "toc-mark",
        "toc-mark-start",
        "toc-mark-end",
        "user-index-mark",
        "user-index-mark-start",
        "user-index-mark-end",
        "change",
        "change-start",
        "change-end",
    };

    private readonly OperationScope _scope;
    private readonly OdfLoadReportBuilder _losses;
    private readonly OdfStyleSource _source;
    private readonly OdfPreservationCapture _capture;
    private readonly StyleNameMemory _names;
    private readonly string? _partName;
    private readonly IOdfTextExtension? _extension;
    private readonly OdpLimits _limits;
    private readonly Paragraph _inlineHolder = new();

    /// <summary>Gets or sets where paragraphs are registered by their <c>xml:id</c> or <c>text:id</c>, which animations refer to, or <see langword="null"/>.</summary>
    public OdfIdTable<Paragraph>? ParagraphIds { get; set; }

    /// <summary>Initializes a reader for one part.</summary>
    /// <param name="scope">The operation scope: limits, diagnostics, cancellation.</param>
    /// <param name="source">The file that is read: automatic style names are scoped to it.</param>
    /// <param name="capture">The preservation of the part (FR-ODP-033).</param>
    /// <param name="names">The memory of style names of the part (FR-ODP-058).</param>
    /// <param name="partName">The part name that diagnostics name, or <see langword="null"/>.</param>
    /// <param name="extension">The mappers of formatting, links and fields, or <see langword="null"/> for none.</param>
    /// <param name="losses">Where approximations are reported, or <see langword="null"/> for the diagnostics of the scope alone.</param>
    /// <exception cref="ArgumentNullException"><paramref name="scope"/>, <paramref name="capture"/> or <paramref name="names"/> is <see langword="null"/>.</exception>
    public OdfTextReader(
        OperationScope scope,
        OdfStyleSource source,
        OdfPreservationCapture capture,
        StyleNameMemory names,
        string? partName = null,
        IOdfTextExtension? extension = null,
        OdfLoadReportBuilder? losses = null)
    {
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(capture);
        ArgumentNullException.ThrowIfNull(names);
        _scope = scope;
        _losses = losses ?? new OdfLoadReportBuilder(scope, enabled: false);
        _source = source;
        _capture = capture;
        _names = names;
        _partName = partName;
        _extension = extension;
        _limits = OdpLimits.From(scope.Limits);
    }

    /// <summary>Tells whether the element the reader is on is one that <see cref="OdfTextBodyBuilder.TryReadChild"/> reads: <c>text:p</c>, <c>text:h</c>, <c>text:list</c> or <c>text:soft-page-break</c>.</summary>
    /// <param name="reader">The reader.</param>
    /// <returns><see langword="true"/> for text content of a body.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="reader"/> is <see langword="null"/>.</exception>
    public static bool IsTextContent(XmlReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);
        if (reader.NodeType != XmlNodeType.Element || OdfNamespaces.Identify(reader.NamespaceURI) != OdfNamespace.Text)
        {
            return false;
        }

        return reader.LocalName is "p" or "h" or "list" or "soft-page-break";
    }

    /// <summary>Starts a text body that the caller fills child by child.</summary>
    /// <returns>The builder.</returns>
    public OdfTextBodyBuilder CreateBody()
    {
        _extension?.BeginTextBody();
        return new OdfTextBodyBuilder(this);
    }

    /// <summary>Reads the element that holds the text of a shape as a text body (FR-ODP-190).</summary>
    /// <param name="reader">The reader, on the start tag of the element. It ends on the node after the element.</param>
    /// <returns>The body, detached and not layout-dirty, with at least one paragraph.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="reader"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The reader is not on an element.</exception>
    /// <exception cref="ResourceLimitExceededException">A limit of the text or of the preserved content is exceeded.</exception>
    public TextBody ReadTextBody(XmlReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);
        RequireElement(reader);
        OdfTextBodyBuilder body = CreateBody();
        bool empty = reader.IsEmptyElement;
        int depth = reader.Depth;
        _ = reader.Read();
        if (empty)
        {
            return body.Complete();
        }

        while (!reader.EOF && !(reader.NodeType == XmlNodeType.EndElement && reader.Depth == depth))
        {
            if (reader.NodeType != XmlNodeType.Element)
            {
                _ = reader.Read();
            }
            else if (!body.TryReadChild(reader))
            {
                body.PreserveChild(reader);
            }
        }

        if (!reader.EOF)
        {
            _ = reader.Read();
        }

        return body.Complete();
    }

    /// <summary>Reads a <c>text:p</c> or <c>text:h</c> as a paragraph (FR-ODP-191).</summary>
    /// <param name="reader">The reader, on the start tag of the element. It ends on the node after the element.</param>
    /// <returns>The detached paragraph.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="reader"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The reader is not on a <c>text:p</c> or <c>text:h</c>.</exception>
    /// <exception cref="ResourceLimitExceededException">A limit of the text or of the preserved content is exceeded.</exception>
    public Paragraph ReadParagraph(XmlReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);
        if (!IsParagraph(reader))
        {
            throw new ArgumentException("The reader must be on a text:p or text:h element.", nameof(reader));
        }

        return ReadParagraphElement(reader, 0, new TextCounter(this), null);
    }

    private static void RequireElement(XmlReader reader)
    {
        if (reader.NodeType != XmlNodeType.Element)
        {
            throw new ArgumentException("The reader must be on the start tag of an element.", nameof(reader));
        }
    }

    private static bool IsParagraph(XmlReader reader)
    {
        return reader.NodeType == XmlNodeType.Element
            && OdfNamespaces.Identify(reader.NamespaceURI) == OdfNamespace.Text
            && reader.LocalName is "p" or "h";
    }

    private static bool IsStyleNameAttribute(XmlReader reader)
    {
        return OdfNamespaces.Identify(reader.NamespaceURI) == OdfNamespace.Text && reader.LocalName is StyleName or ClassNames or CondStyleName;
    }

    private static bool IsIdAttribute(XmlReader reader)
    {
        return reader.LocalName == "id" && (OdfNamespaces.Identify(reader.NamespaceURI) is OdfNamespace.Xml or OdfNamespace.Text);
    }

    private static bool IsCharacterInvalid(char c)
    {
        return c < ' ' || c is '\uFFFE' or '\uFFFF';
    }

    internal DiagnosticLocation? Locate(XmlReader reader)
    {
        if (reader is IXmlLineInfo info && info.HasLineInfo())
        {
            return new DiagnosticLocation(PartName: _partName, Line: info.LineNumber, Column: info.LinePosition);
        }

        return _partName is null ? null : new DiagnosticLocation(PartName: _partName);
    }

    internal Paragraph ReadParagraphElement(XmlReader reader, int level, TextCounter counter, OdfListPosition? list)
    {
        _scope.Cancellation.ThrowIfCancellationRequested();
        DiagnosticLocation? location = Locate(reader);
        var refs = new OdfParagraphStyleRefs(
            OdfNamespaces.GetAttribute(reader, OdfNamespace.Text, StyleName),
            OdfNamespaces.GetAttribute(reader, OdfNamespace.Text, ClassNames),
            OdfNamespaces.GetAttribute(reader, OdfNamespace.Text, CondStyleName),
            _source,
            location);
        var paragraph = new Paragraph();
        if ((OdfNamespaces.GetAttribute(reader, OdfNamespace.Xml, "id") ?? OdfNamespaces.GetAttribute(reader, OdfNamespace.Text, "id")) is { Length: > 0 } id)
        {
            _ = ParagraphIds?.Register(OdfIdKind.XmlId, id, paragraph, location);
        }

        _ = _names.RecordParagraph(paragraph, refs);

        // The ID that the animations of the page use is given anew on save; preserved as well, it would be there twice.
        _ = _capture.CaptureAttributes(reader, paragraph, ParagraphIds is null ? static r => IsStyleNameAttribute(r) : static r => IsStyleNameAttribute(r) || IsIdAttribute(r));
        if (level > 0)
        {
            paragraph.Level = level;
        }

        var state = new ParagraphState(this, paragraph, refs, counter);
        ReadInlineContent(reader, state, state.Root);
        state.Complete();
        _extension?.FormatParagraph(paragraph, in refs);
        _extension?.FormatParagraphList(paragraph, in refs, list);
        return paragraph;
    }

    // Reads the children of the element the reader is on as paragraph content; the reader ends on the node after the element.
    internal void ReadInlineContent(XmlReader reader, ParagraphState state, SpanContext context)
    {
        bool empty = reader.IsEmptyElement;
        int depth = reader.Depth;
        _ = reader.Read();
        if (empty)
        {
            return;
        }

        while (!reader.EOF && !(reader.NodeType == XmlNodeType.EndElement && reader.Depth == depth))
        {
            switch (reader.NodeType)
            {
                case XmlNodeType.Text:
                case XmlNodeType.CDATA:
                case XmlNodeType.Whitespace:
                case XmlNodeType.SignificantWhitespace:
                    state.AddCharacters(reader.Value, context, Locate(reader));
                    _ = reader.Read();
                    break;
                case XmlNodeType.Element:
                    ReadInlineElement(reader, state, context);
                    break;
                default:
                    _ = reader.Read();
                    break;
            }
        }

        if (!reader.EOF)
        {
            _ = reader.Read();
        }
    }

    private void ReadInlineElement(XmlReader reader, ParagraphState state, SpanContext context)
    {
        if (OdfNamespaces.Identify(reader.NamespaceURI) == OdfNamespace.Text)
        {
            string name = reader.LocalName;
            switch (name)
            {
                case "span":
                    ReadSpan(reader, state, context);
                    return;
                case "s":
                    state.AddSpaces(ReadSpaceCount(reader), context, Locate(reader));
                    reader.Skip();
                    return;
                case "tab":
                    state.AddCharacters("\t", context, Locate(reader), tab: true);
                    reader.Skip();
                    return;
                case "line-break":
                    state.AddBreak(context);
                    reader.Skip();
                    return;
                case "soft-page-break":
                    reader.Skip();
                    return;
                case "ruby":
                    ReadRuby(reader, state, context);
                    return;
                case "note":
                    state.AddBarrier(PreserveInline(reader));
                    return;
                default:
                    if (s_marks.Contains(name))
                    {
                        state.AddMark(PreserveInline(reader));
                        return;
                    }

                    break;
            }
        }

        if (_extension is not null && _extension.TryReadInline(reader, new OdfInlineSink(this, state, context)))
        {
            return;
        }

        if (OdfNamespaces.IsElement(reader, OdfNamespace.Text, "meta") || OdfNamespaces.IsElement(reader, OdfNamespace.Text, "a"))
        {
            ReadTransparent(reader, state, context);
            return;
        }

        state.AddBarrier(PreserveInline(reader));
    }

    // text:meta and text:a without an extension: the content is paragraph text, the attributes that are not style names stay as preserved attributes of the paragraph.
    private void ReadTransparent(XmlReader reader, ParagraphState state, SpanContext context)
    {
        if (OdfNamespaces.GetAttribute(reader, OdfNamespace.Text, StyleName) is not null
            || OdfNamespaces.GetAttribute(reader, OdfNamespace.Text, ClassNames) is not null
            || OdfNamespaces.GetAttribute(reader, OdfNamespace.Text, CondStyleName) is not null)
        {
            _losses.Report(DiagnosticDescriptors.TextPictureOrFieldFeatureApproximated, Locate(reader), deduplicationKey: "odf.text.wrapperStyle");
        }

        _ = _capture.CaptureAttributes(reader, state.Paragraph, static r => IsStyleNameAttribute(r));
        ReadInlineContent(reader, state, context);
    }

    private void ReadSpan(XmlReader reader, ParagraphState state, SpanContext context)
    {
        var refs = new OdfSpanStyleRefs(OdfNamespaces.GetAttribute(reader, OdfNamespace.Text, StyleName), _source, Locate(reader));
        SpanContext inner = context.WithSpan(refs, OdfNamespaces.GetAttribute(reader, OdfNamespace.Text, ClassNames));
        state.LastSpan = inner;
        _ = _capture.CaptureAttributes(reader, state.Paragraph, static r => IsStyleNameAttribute(r));
        ReadInlineContent(reader, state, inner);
    }

    // The base text of a ruby is text; the ruby text is kept as a preserved item that does not take part in white-space processing.
    private void ReadRuby(XmlReader reader, ParagraphState state, SpanContext context)
    {
        _losses.Report(DiagnosticDescriptors.TextPictureOrFieldFeatureApproximated, Locate(reader), deduplicationKey: "odf.text.ruby");
        bool empty = reader.IsEmptyElement;
        int depth = reader.Depth;
        _ = reader.Read();
        if (empty)
        {
            return;
        }

        while (!reader.EOF && !(reader.NodeType == XmlNodeType.EndElement && reader.Depth == depth))
        {
            if (reader.NodeType != XmlNodeType.Element)
            {
                _ = reader.Read();
            }
            else if (OdfNamespaces.IsElement(reader, OdfNamespace.Text, "ruby-base"))
            {
                ReadInlineContent(reader, state, context);
            }
            else
            {
                state.AddMark(PreserveInline(reader));
            }
        }

        if (!reader.EOF)
        {
            _ = reader.Read();
        }
    }

    private int ReadSpaceCount(XmlReader reader)
    {
        string? text = OdfNamespaces.GetAttribute(reader, OdfNamespace.Text, "c");
        if (text is null)
        {
            return 1;
        }

        if (!int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out int count))
        {
            if (text.Length > 0 && text.AsSpan().IndexOfAnyExceptInRange('0', '9') < 0)
            {
                // A number too large for an int: the limit on the length of the text reports it.
                return int.MaxValue;
            }

            // Not a non-negative integer: the attribute is ignored.
            _scope.Diagnostics.Report(DiagnosticDescriptors.InvalidAttributeValueIgnored, Locate(reader), deduplicationKey: "text:c");
            return 1;
        }

        return count;
    }

    // Keeps the element the reader is on as a preserved inline item; the reader ends on the node after it.
    internal PreservedInline PreserveInline(XmlReader reader)
    {
        _capture.CaptureElement(reader, _inlineHolder, PreservedAnchor.BeforeChild(0));
        PreservedPayload payload = _inlineHolder.Preserved[_inlineHolder.Preserved.Count - 1];
        _ = _inlineHolder.Preserved.Remove(payload);
        return new PreservedInline(payload);
    }

    // Keeps the attributes of the element the reader is on that the mapping does not take as preserved attributes of the node (for the extensions).
    internal int CaptureAttributes(XmlReader reader, ModelNode target, Func<XmlReader, bool>? isMapped)
    {
        return _capture.CaptureAttributes(reader, target, isMapped);
    }

    internal void RequireParagraphRoom(int count)
    {
        TextLimits.Require(_scope.Diagnostics, TextLimits.ParagraphsPerBodyId, TextLimits.MaxParagraphsPerBody, count);
    }

    internal void RequireListDepth(XmlReader reader, int depth)
    {
        _limits.RequireListDepth(_scope.Diagnostics, depth, Locate(reader));
    }

    internal void ReportListLevel(XmlReader reader)
    {
        _losses.Report(DiagnosticDescriptors.ListLevelOrNumberingApproximated, Locate(reader), deduplicationKey: "odf.list.depth");
    }

    // Keeps the element the reader is on as a preserved element of a text body, in front of the paragraph at the given position.
    internal void CaptureForBody(XmlReader reader, ModelNode holder, int paragraphIndex)
    {
        _capture.CaptureElement(reader, holder, PreservedAnchor.BeforeChild(paragraphIndex));
    }

    /// <summary>The running length of the text of one body, against <see cref="ResourceLimits.MaxTextLength"/>.</summary>
    internal sealed class TextCounter
    {
        private readonly OdfTextReader _owner;
        private long _total;

        public TextCounter(OdfTextReader owner)
        {
            _owner = owner;
        }

        public void Add(long length, DiagnosticLocation? location)
        {
            long max = _owner._scope.Limits.MaxTextLength;
            _total = length > long.MaxValue - _total ? long.MaxValue : _total + length;
            if (_total > max)
            {
                _owner._scope.Diagnostics.ThrowLimitExceeded(LimitIds.MaxTextLength, max, _total, location);
            }
        }
    }

    /// <summary>The spans around a position of a paragraph: what the formatting of a run depends on.</summary>
    internal sealed class SpanContext
    {
        private readonly List<OdfSpanStyleRefs> _spans;

        private SpanContext(List<OdfSpanStyleRefs> spans, string? classNames, Action<RunProperties>? decorate)
        {
            _spans = spans;
            ClassNames = classNames;
            Decorate = decorate;
        }

        public static SpanContext Empty => new([], null, null);

        public IReadOnlyList<OdfSpanStyleRefs> Spans => _spans;

        public string? ClassNames { get; }

        public Action<RunProperties>? Decorate { get; }

        public bool HasSpan => _spans.Count > 0;

        public OdfSpanStyleRefs Innermost => _spans[^1];

        public SpanContext WithSpan(OdfSpanStyleRefs refs, string? classNames)
        {
            var spans = new List<OdfSpanStyleRefs>(_spans.Count + 1);
            spans.AddRange(_spans);
            spans.Add(refs);
            return new SpanContext(spans, classNames, Decorate);
        }

        public SpanContext WithDecorate(Action<RunProperties> decorate)
        {
            Action<RunProperties>? outer = Decorate;
            Action<RunProperties> combined = outer is null
                ? decorate
                : properties =>
                {
                    outer(properties);
                    decorate(properties);
                };
            return new SpanContext(_spans, ClassNames, combined);
        }
    }

    /// <summary>
    /// The content of one paragraph as it is read: applies the white-space processing of the standard as the characters come and collects the items.
    /// </summary>
    internal sealed class ParagraphState
    {
        private readonly OdfTextReader _owner;
        private readonly TextCounter _counter;
        private readonly List<InlineItem> _items = [];
        private readonly StringBuilder _run = new();
        private readonly List<InlineItem> _pendingMarks = [];
        private SpanContext? _runContext;
        private SpanContext? _pendingContext;
        private bool _pending;
        private bool _atStart = true;
        private bool _hasContent;

        public ParagraphState(OdfTextReader owner, Paragraph paragraph, OdfParagraphStyleRefs refs, TextCounter counter)
        {
            _owner = owner;
            Paragraph = paragraph;
            Refs = refs;
            _counter = counter;
            Root = SpanContext.Empty;
        }

        public Paragraph Paragraph { get; }

        public OdfParagraphStyleRefs Refs { get; }

        public SpanContext Root { get; }

        public SpanContext? LastSpan { get; set; }

        /// <summary>Gets the number of characters read so far.</summary>
        public int TextLength
        {
            get
            {
                int length = _run.Length + (_pending ? 1 : 0);
                foreach (InlineItem item in _items)
                {
                    length += item is Run run ? run.Text.Length : 0;
                }

                return length;
            }
        }

        /// <summary>Adds character data (or a tab, which is exempt from the collapsing of white space).</summary>
        public void AddCharacters(string text, SpanContext context, DiagnosticLocation? location, bool tab = false)
        {
            _counter.Add(text.Length, location);
            if (tab)
            {
                FlushPending();
                _atStart = false;
                Append(context, text);
                return;
            }

            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                switch (c)
                {
                    case ' ':
                    case '\t':
                    case '\n':
                    case '\r':
                        AddSpaceCharacter(context);
                        break;
                    case '\u000B':
                    case '\u2028':
                    case '\u2029':
                        AddBreak(context);
                        break;
                    default:
                        if (char.IsHighSurrogate(c) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
                        {
                            AddLiteral(text.Substring(i, 2), context);
                            i++;
                        }
                        else if (char.IsSurrogate(c) || IsCharacterInvalid(c))
                        {
                            _owner._scope.Diagnostics.Report(DiagnosticDescriptors.InvalidDuplicateChoiceOrOut, location, deduplicationKey: "odf.text.invalidCharacter");
                            AddLiteral("\uFFFD", context);
                        }
                        else
                        {
                            AddLiteral(c.ToString(), context);
                        }

                        break;
                }
            }
        }

        /// <summary>Counts text that an extension adds against the limit of the body.</summary>
        public void CountText(long length, DiagnosticLocation? location)
        {
            _counter.Add(length, location);
        }

        /// <summary>Adds the spaces of a <c>text:s</c>.</summary>
        public void AddSpaces(int count, SpanContext context, DiagnosticLocation? location)
        {
            _counter.Add(count, location);
            FlushPending();
            _atStart = false;
            const int Chunk = 4096;
            long left = count;
            while (left > 0)
            {
                int take = (int)Math.Min(left, Chunk);
                Append(context, new string(' ', take));
                left -= take;
            }
        }

        public void AddBreak(SpanContext context)
        {
            FlushPending();
            _atStart = false;
            FlushRun();
            var lineBreak = new LineBreak();
            Format(lineBreak, lineBreak.Properties, context);
            _items.Add(lineBreak);
            _hasContent = true;
        }

        /// <summary>Adds an item that is an element between the characters around it.</summary>
        public void AddBarrier(InlineItem item)
        {
            FlushPending();
            _atStart = false;
            FlushRun();
            _items.Add(item);
            _hasContent = true;
        }

        /// <summary>Adds an item that white-space processing does not see.</summary>
        public void AddMark(InlineItem item)
        {
            if (_pending)
            {
                _pendingMarks.Add(item);
                return;
            }

            FlushRun();
            _items.Add(item);
        }

        /// <summary>Ends the paragraph: removes the trailing space, attaches the items and keeps the end properties of an empty paragraph.</summary>
        public void Complete()
        {
            _pending = false;
            FlushRun();
            foreach (InlineItem mark in _pendingMarks)
            {
                _items.Add(mark);
            }

            _pendingMarks.Clear();
            foreach (InlineItem item in _items)
            {
                Paragraph.InsertItem(Paragraph.Items.Count, item);
            }

            if (!_hasContent)
            {
                SpanContext context = LastSpan ?? Root;
                if (context.HasSpan)
                {
                    _ = _owner._names.RecordSpan(Paragraph.EndProperties, context.Innermost);
                }

                _owner._extension?.FormatRun(Paragraph.EndProperties, Refs, context.Spans);
            }
        }

        private void AddSpaceCharacter(SpanContext context)
        {
            // Leading spaces and the spaces of a run after the first are removed; the first space waits to see whether a character or an element follows.
            if (_atStart || _pending)
            {
                return;
            }

            _pending = true;
            _pendingContext = context;
        }

        private void AddLiteral(string text, SpanContext context)
        {
            FlushPending();
            _atStart = false;
            Append(context, text);
        }

        private void FlushPending()
        {
            if (!_pending)
            {
                return;
            }

            _pending = false;
            Append(_pendingContext!, " ");
            if (_pendingMarks.Count > 0)
            {
                FlushRun();
                foreach (InlineItem mark in _pendingMarks)
                {
                    _items.Add(mark);
                }

                _pendingMarks.Clear();
            }
        }

        private void Append(SpanContext context, string text)
        {
            if (_run.Length > 0 && !ReferenceEquals(_runContext, context))
            {
                FlushRun();
            }

            _runContext = context;
            int position = 0;
            while (position < text.Length)
            {
                int room = TextLimits.MaxRunLength - _run.Length;
                int take = Math.Min(room, text.Length - position);
                if (take > 0 && take < text.Length - position && char.IsHighSurrogate(text[position + take - 1]))
                {
                    take--;
                }

                if (take <= 0)
                {
                    FlushRun();
                    _runContext = context;
                    continue;
                }

                _ = _run.Append(text, position, take);
                position += take;
            }
        }

        private void FlushRun()
        {
            if (_run.Length == 0)
            {
                return;
            }

            var run = new Run(_run.ToString());
            _ = _run.Clear();
            Format(run, run.Properties, _runContext!);
            _items.Add(run);
            _hasContent = true;
        }

        private void Format(InlineItem item, RunProperties properties, SpanContext context)
        {
            if (context.HasSpan)
            {
                _ = _owner._names.RecordSpan(item, context.Innermost);
                _ = _owner._names.Record(item, OdfNamespace.Text, ClassNames, context.ClassNames);
            }

            _owner._extension?.FormatRun(properties, Refs, context.Spans);
            context.Decorate?.Invoke(properties);
        }
    }

}

/// <summary>Builds a <see cref="TextBody"/> from the text children of a shape one at a time (<see cref="OdfTextReader.CreateBody"/>).</summary>
internal sealed class OdfTextBodyBuilder
{
    private readonly OdfTextReader _owner;
    private readonly OdfTextReader.TextCounter _counter;
    private readonly List<Paragraph> _paragraphs = [];
    private readonly Paragraph _holder = new();
    private readonly List<OdfListFrame> _frames = [];
    private ListItemState? _item;
    private bool _levelReported;

    internal OdfTextBodyBuilder(OdfTextReader owner)
    {
        _owner = owner;
        _counter = new OdfTextReader.TextCounter(owner);
    }

    /// <summary>Reads the element the reader is on if it is text content (<c>text:p</c>, <c>text:h</c>, <c>text:list</c>, <c>text:soft-page-break</c>).</summary>
    /// <param name="reader">The reader, on an element.</param>
    /// <returns><see langword="true"/> when the element was read and the reader is on the node after it; <see langword="false"/> when it is not text content and the reader has not moved.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="reader"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The reader is not on an element.</exception>
    public bool TryReadChild(XmlReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);
        if (reader.NodeType != XmlNodeType.Element)
        {
            throw new ArgumentException("The reader must be on the start tag of an element.", nameof(reader));
        }

        if (!OdfTextReader.IsTextContent(reader))
        {
            return false;
        }

        switch (reader.LocalName)
        {
            case "soft-page-break":
                reader.Skip();
                break;
            case "list":
                ReadList(reader, 1);
                break;
            default:
                AddParagraph(reader, 0, null);
                break;
        }

        return true;
    }

    /// <summary>Keeps the element the reader is on, which is not text content, as a preserved element of the body at its position (FR-ODP-033).</summary>
    /// <param name="reader">The reader, on an element. It ends on the node after the element.</param>
    /// <exception cref="ArgumentNullException"><paramref name="reader"/> is <see langword="null"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">The element does not fit in the preserved bytes of the part.</exception>
    public void PreserveChild(XmlReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);
        _owner.CaptureForBody(reader, _holder, _paragraphs.Count);
    }

    /// <summary>Completes the body.</summary>
    /// <returns>The body, detached and not layout-dirty; an empty one has the one empty paragraph that every body has.</returns>
    public TextBody Complete()
    {
        var body = new TextBody();
        if (_paragraphs.Count > 0)
        {
            // The first paragraph takes the place of the empty one that a new body has before the others come in.
            _ = body.AddParagraph(_paragraphs[0]);
            body.RemoveParagraphAt(0);
            for (int i = 1; i < _paragraphs.Count; i++)
            {
                _ = body.AddParagraph(_paragraphs[i]);
            }
        }

        if (_holder.PreservedOrNull is { Count: > 0 } payloads)
        {
            foreach (PreservedPayload payload in payloads.SnapshotPayloads())
            {
                body.Preserved.Add(payload);
            }
        }

        body.MarkLayoutClean();
        return body;
    }

    private void AddParagraph(XmlReader reader, int level, OdfListPosition? list)
    {
        _owner.RequireParagraphRoom(_paragraphs.Count + 1);
        _paragraphs.Add(_owner.ReadParagraphElement(reader, level, _counter, list));
    }

    private void ReadList(XmlReader reader, int depth)
    {
        _owner.RequireListDepth(reader, depth);
        _frames.Add(new OdfListFrame(
            depth,
            OdfNamespaces.GetAttribute(reader, OdfNamespace.Text, "style-name"),
            OdfNamespaces.GetAttribute(reader, OdfNamespace.Text, "continue-numbering"),
            OdfNamespaces.GetAttribute(reader, OdfNamespace.Text, "continue-list"),
            reader.GetAttribute("id", OdfNamespaces.XmlUri)));
        ListItemState? outerItem = _item;
        _item = null;
        bool empty = reader.IsEmptyElement;
        int elementDepth = reader.Depth;
        _ = reader.Read();
        if (empty)
        {
            _frames.RemoveAt(_frames.Count - 1);
            _item = outerItem;
            return;
        }

        while (!reader.EOF && !(reader.NodeType == XmlNodeType.EndElement && reader.Depth == elementDepth))
        {
            if (reader.NodeType != XmlNodeType.Element)
            {
                _ = reader.Read();
            }
            else if (OdfNamespaces.IsElement(reader, OdfNamespace.Text, "list-item") || OdfNamespaces.IsElement(reader, OdfNamespace.Text, "list-header"))
            {
                ReadListItem(reader, depth);
            }
            else if (!TryReadItemChild(reader, depth))
            {
                PreserveChild(reader);
            }
        }

        if (!reader.EOF)
        {
            _ = reader.Read();
        }

        _frames.RemoveAt(_frames.Count - 1);
        _item = outerItem;
    }

    private void ReadListItem(XmlReader reader, int depth)
    {
        ListItemState? outerItem = _item;
        _item = new ListItemState(
            OdfNamespaces.IsElement(reader, OdfNamespace.Text, "list-header"),
            OdfNamespaces.GetAttribute(reader, OdfNamespace.Text, "start-value"),
            OdfNamespaces.GetAttribute(reader, OdfNamespace.Text, "style-override"));
        bool empty = reader.IsEmptyElement;
        int elementDepth = reader.Depth;
        _ = reader.Read();
        if (empty)
        {
            _item = outerItem;
            return;
        }

        while (!reader.EOF && !(reader.NodeType == XmlNodeType.EndElement && reader.Depth == elementDepth))
        {
            if (reader.NodeType != XmlNodeType.Element)
            {
                _ = reader.Read();
            }
            else if (!TryReadItemChild(reader, depth))
            {
                PreserveChild(reader);
            }
        }

        if (!reader.EOF)
        {
            _ = reader.Read();
        }

        _item = outerItem;
    }

    // Where a paragraph is in the lists around it, for the mapper of lists (T23.08.02); the paragraph that is first in its list item has the label.
    private OdfListPosition MakeListPosition()
    {
        ListItemState item = _item ??= new ListItemState(false, null, null);
        bool first = !item.ParagraphSeen;
        item.ParagraphSeen = true;
        return new OdfListPosition([.. _frames], item.IsHeader, item.StartValue, item.StyleOverride, first);
    }

    private sealed class ListItemState
    {
        public ListItemState(bool isHeader, string? startValue, string? styleOverride)
        {
            IsHeader = isHeader;
            StartValue = startValue;
            StyleOverride = styleOverride;
        }

        public bool IsHeader { get; }

        public string? StartValue { get; }

        public string? StyleOverride { get; }

        public bool ParagraphSeen { get; set; }
    }

    // A paragraph of a list at this depth, a list nested in it, or a soft page break.
    private bool TryReadItemChild(XmlReader reader, int depth)
    {
        if (!OdfTextReader.IsTextContent(reader))
        {
            return false;
        }

        switch (reader.LocalName)
        {
            case "soft-page-break":
                reader.Skip();
                break;
            case "list":
                ReadList(reader, depth + 1);
                break;
            default:
                int level = depth - 1;
                if (level > OdfTextReader.MaxParagraphLevel)
                {
                    if (!_levelReported)
                    {
                        _levelReported = true;
                        _owner.ReportListLevel(reader);
                    }

                    level = OdfTextReader.MaxParagraphLevel;
                }

                AddParagraph(reader, level, MakeListPosition());
                break;
        }

        return true;
    }
}
