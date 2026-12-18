// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using PowerSharp.Formats;
using PowerSharp.Import.Html.Diagnostics;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Import.Html;

/// <summary>The insertion modes of WHATWG HTML 13.2.4.1 that the subset of spec 31 section 6.12 implements.</summary>
internal enum HtmlInsertionMode
{
    /// <summary>"initial".</summary>
    Initial = 0,

    /// <summary>"before html".</summary>
    BeforeHtml = 1,

    /// <summary>"before head".</summary>
    BeforeHead = 2,

    /// <summary>"in head".</summary>
    InHead = 3,

    /// <summary>"in head noscript" (scripting is disabled).</summary>
    InHeadNoscript = 4,

    /// <summary>"after head".</summary>
    AfterHead = 5,

    /// <summary>"in body".</summary>
    InBody = 6,

    /// <summary>"text": the content of an RCDATA or RAWTEXT element.</summary>
    Text = 7,

    /// <summary>"in table"; "in table text" is folded into it.</summary>
    InTable = 8,

    /// <summary>"in caption".</summary>
    InCaption = 9,

    /// <summary>"in column group".</summary>
    InColumnGroup = 10,

    /// <summary>"in table body".</summary>
    InTableBody = 11,

    /// <summary>"in row".</summary>
    InRow = 12,

    /// <summary>"in cell".</summary>
    InCell = 13,

    /// <summary>"after body".</summary>
    AfterBody = 14,

    /// <summary>"after after body".</summary>
    AfterAfterBody = 15,
}

/// <summary>The document that <see cref="HtmlTreeBuilder.Build"/> returns: the tree and what the builder left out.</summary>
internal sealed class HtmlDocument
{
    internal HtmlDocument(HtmlNode root, HtmlNode html, HtmlNode head, HtmlNode body, IReadOnlyList<string> ignoredElements, bool nestingLimited, int parseErrorCount)
    {
        Root = root;
        Html = html;
        Head = head;
        Body = body;
        IgnoredElements = ignoredElements;
        NestingLimited = nestingLimited;
        ParseErrorCount = parseErrorCount;
    }

    /// <summary>Gets the document node.</summary>
    public HtmlNode Root { get; }

    /// <summary>Gets the <c>html</c> element, explicit or implied.</summary>
    public HtmlNode Html { get; }

    /// <summary>Gets the <c>head</c> element, explicit or implied.</summary>
    public HtmlNode Head { get; }

    /// <summary>Gets the <c>body</c> element, explicit or implied.</summary>
    public HtmlNode Body { get; }

    /// <summary>Gets the names of the elements whose subtrees were skipped (foreign content, forms, embedded content, templates, framesets), ordinal order; each was reported once as PS3130.</summary>
    public IReadOnlyList<string> IgnoredElements { get; }

    /// <summary>Gets a value indicating whether elements were flattened because of <see cref="HtmlImportLimits.MaxNestingDepth"/> or the reconstruction bound (PS3137).</summary>
    public bool NestingLimited { get; }

    /// <summary>Gets the number of parse errors that the tokenizer found; the tree builder recovers without counting its own.</summary>
    public int ParseErrorCount { get; }
}

/// <summary>
/// The tree construction stage of WHATWG HTML 13.2.6, in the subset of spec 31 section 6.12 (FR-IMP-346, FR-IMP-347, FR-IMP-348, FR-IMP-350): it reads the tokens
/// of <see cref="HtmlTokenizer"/> and builds a tree of <see cref="HtmlNode"/>s that the HTML importer converts to paragraphs and slides.
/// </summary>
/// <remarks>
/// <para>
/// Implemented as the standard says: implied <c>html</c>, <c>head</c> and <c>body</c>; implied end tags (<c>p</c>, <c>li</c>, <c>dt</c>, <c>dd</c>, <c>option</c>,
/// ruby, table rows and cells); implied <c>tbody</c>, <c>tr</c> and <c>colgroup</c>; end tags without a matching element in scope ignored; void elements popped at
/// once; <c>&lt;/br&gt;</c> read as <c>&lt;br&gt;</c> and <c>&lt;/p&gt;</c> without an open <c>p</c> read as an empty paragraph; the list of active formatting
/// elements for <c>a</c>, <c>b</c>, <c>big</c>, <c>code</c>, <c>em</c>, <c>font</c>, <c>i</c>, <c>s</c>, <c>small</c>, <c>strike</c>, <c>strong</c>,
/// <c>tt</c> and <c>u</c> with markers and the three-per-family clause, reconstructed after block boundaries. Scripting is disabled, the document is never in quirks
/// mode, and the parser is not a fragment parser.
/// </para>
/// <para>
/// Simplified: a misnested formatting end tag closes its element in stack order (the elements above it are popped and those that are formatting elements are
/// reconstructed later) instead of running the adoption agency algorithm. Elements that only belong in the head (<c>base</c>, <c>link</c>, <c>meta</c>,
/// <c>title</c>, <c>style</c>, <c>script</c> and the like) are routed to the head wherever they appear. Text in a table outside its cells goes into a paragraph
/// inserted before the table (one per run of such text); elements found there are foster-parented before the table as the standard says.
/// </para>
/// <para>
/// Skipped with their subtrees and reported once per element name with PS3130: <c>svg</c> and <c>math</c> (FR-IMP-348; the start tags that break out of foreign
/// content end it as the standard says), <c>select</c>, <c>form</c>, <c>button</c>, <c>object</c>, <c>iframe</c>, <c>frameset</c>, <c>video</c> and <c>template</c>;
/// <c>input</c> and <c>embed</c> are dropped. Processing instructions are ignored (spec 31 open question 19). Comments are kept.
/// </para>
/// <para>
/// Limits: an element whose nesting level (<see cref="HtmlNode.Level"/>) would exceed <see cref="HtmlImportLimits.MaxNestingDepth"/> is not created; its content
/// goes into the nearest kept ancestor and PS3137 is reported once (FR-IMP-350). A table is kept only when its cells fit under the limit. The stack of open
/// elements therefore stays within a small multiple of the limit, so every scope check is bounded. Reconstructed formatting elements, the only elements that do not
/// come from a token of their own, are bounded by the length of the input. Attributes merged from repeated <c>html</c> and <c>body</c> tags are bounded by
/// <see cref="HtmlImportLimits.MaxAttributesPerElement"/>. Nothing recurses on the input.
/// </para>
/// </remarks>
internal sealed class HtmlTreeBuilder
{
    // The most times one token is reprocessed; the standard's transitions settle within a few, so this only stops a defect from looping.
    private const int MaxReprocessing = 64;

    private static readonly FrozenSet<string> s_formatting = FrozenSet.Create(
        StringComparer.Ordinal, "a", "b", "big", "code", "em", "font", "i", "s", "small", "strike", "strong", "tt", "u");

    private static readonly FrozenSet<string> s_special = FrozenSet.Create(
        StringComparer.Ordinal,
        "address", "applet", "area", "article", "aside", "base", "basefont", "bgsound", "blockquote", "body", "br", "button", "caption", "center", "col",
        "colgroup", "dd", "details", "dir", "div", "dl", "dt", "embed", "fieldset", "figcaption", "figure", "footer", "form", "frame", "frameset", "h1", "h2",
        "h3", "h4", "h5", "h6", "head", "header", "hgroup", "hr", "html", "iframe", "img", "input", "keygen", "li", "link", "listing", "main", "marquee", "menu",
        "meta", "nav", "noembed", "noframes", "noscript", "object", "ol", "p", "param", "plaintext", "pre", "script", "search", "section", "select", "source",
        "style", "summary", "table", "tbody", "td", "template", "textarea", "tfoot", "th", "thead", "title", "tr", "track", "ul", "wbr", "xmp");

    private static readonly FrozenSet<string> s_scope = FrozenSet.Create(
        StringComparer.Ordinal, "applet", "caption", "html", "table", "td", "th", "marquee", "object", "select", "template");

    private static readonly FrozenSet<string> s_listItemScope = FrozenSet.Create(
        StringComparer.Ordinal, "applet", "caption", "html", "table", "td", "th", "marquee", "object", "select", "template", "ol", "ul");

    private static readonly FrozenSet<string> s_buttonScope = FrozenSet.Create(
        StringComparer.Ordinal, "applet", "caption", "html", "table", "td", "th", "marquee", "object", "select", "template", "button");

    private static readonly FrozenSet<string> s_tableScope = FrozenSet.Create(StringComparer.Ordinal, "html", "table", "template");

    private static readonly FrozenSet<string> s_impliedEnd = FrozenSet.Create(
        StringComparer.Ordinal, "dd", "dt", "li", "optgroup", "option", "p", "rb", "rp", "rt", "rtc");

    private static readonly FrozenSet<string> s_headOnly = FrozenSet.Create(
        StringComparer.Ordinal, "base", "basefont", "bgsound", "link", "meta", "noframes", "script", "style", "title");

    private static readonly FrozenSet<string> s_blockStart = FrozenSet.Create(
        StringComparer.Ordinal,
        "address", "article", "aside", "blockquote", "center", "details", "dialog", "dir", "div", "dl", "fieldset", "figcaption", "figure", "footer", "header",
        "hgroup", "main", "menu", "nav", "ol", "p", "search", "section", "summary", "ul");

    private static readonly FrozenSet<string> s_blockEnd = FrozenSet.Create(
        StringComparer.Ordinal,
        "address", "article", "aside", "blockquote", "button", "center", "details", "dialog", "dir", "div", "dl", "fieldset", "figcaption", "figure", "footer",
        "header", "hgroup", "listing", "main", "menu", "nav", "ol", "pre", "search", "section", "select", "summary", "ul");

    private static readonly FrozenSet<string> s_headings = FrozenSet.Create(StringComparer.Ordinal, "h1", "h2", "h3", "h4", "h5", "h6");

    // Elements whose content spec 31 section 6.12 skips with the subtree; input and embed are void and only dropped.
    private static readonly FrozenSet<string> s_skipped = FrozenSet.Create(
        StringComparer.Ordinal, "select", "form", "button", "object", "iframe", "frameset", "video", "template");

    private static readonly FrozenSet<string> s_void = FrozenSet.Create(
        StringComparer.Ordinal,
        "area", "base", "basefont", "bgsound", "br", "col", "embed", "frame", "hr", "image", "img", "input", "keygen", "link", "meta", "param", "source", "track",
        "wbr");

    // The start tags that end foreign content (13.2.6.5); font only with color, face or size.
    private static readonly FrozenSet<string> s_breakout = FrozenSet.Create(
        StringComparer.Ordinal,
        "b", "big", "blockquote", "body", "br", "center", "code", "dd", "div", "dl", "dt", "em", "embed", "h1", "h2", "h3", "h4", "h5", "h6", "head", "hr", "i",
        "img", "li", "listing", "menu", "meta", "nobr", "ol", "p", "pre", "ruby", "s", "small", "span", "strong", "strike", "sub", "sup", "table", "tt", "u", "ul",
        "var");

    private static readonly FrozenSet<string> s_tableContext = FrozenSet.Create(StringComparer.Ordinal, "table", "tbody", "tfoot", "thead", "tr");

    private static readonly FrozenSet<string> s_cellBreakers = FrozenSet.Create(
        StringComparer.Ordinal, "caption", "col", "colgroup", "tbody", "td", "tfoot", "th", "thead", "tr");

    private static readonly FrozenSet<string> s_tableBodyContext = FrozenSet.Create(StringComparer.Ordinal, "tbody", "tfoot", "thead", "template", "html");

    private static readonly FrozenSet<string> s_rowContext = FrozenSet.Create(StringComparer.Ordinal, "tr", "template", "html");

    private readonly LimitGuard _guard;
    private readonly ImportDiagnosticAggregator? _diagnostics;
    private readonly int _maxLevel;
    private readonly int _maxAttributes;
    private readonly ImportLimit _depthLimit;
    private readonly ImportLimit _attributeLimit;
    private readonly ImportLimit _reconstructionLimit;
    private readonly HtmlNode _document;
    private readonly List<HtmlNode> _stack = [];
    private readonly List<FormattingEntry> _formatting = [];
    private readonly List<SkipEntry> _skip = [];
    private readonly SortedSet<string> _ignored = new(StringComparer.Ordinal);

    private HtmlNode? _html;
    private HtmlNode? _head;
    private HtmlNode? _body;
    private HtmlInsertionMode _mode;
    private HtmlInsertionMode _originalMode;
    private HtmlNode? _textElement;
    private bool _fosterParenting;
    private bool _skipNewline;
    private long _reconstructed;
    private bool _depthReported;
    private bool _reconstructionReported;
    private bool _attributesReported;
    private HtmlTokenizerState? _nextState;

    private HtmlTreeBuilder(HtmlImportLimits limits, LimitGuard guard, ImportDiagnosticAggregator? diagnostics, int inputLength)
    {
        _guard = guard;
        _diagnostics = diagnostics;
        _maxLevel = limits.MaxNestingDepth;
        _maxAttributes = limits.MaxAttributesPerElement;
        _depthLimit = limits[HtmlLimitKind.MaxNestingDepth];
        _attributeLimit = limits[HtmlLimitKind.MaxAttributesPerElement];
        _reconstructionLimit = new ImportLimit(new LimitId("HtmlImportLimits.MaxNestingDepth.ReconstructedElements"), inputLength, LimitAction.Clamp, _depthLimit.Report);
        _document = HtmlNode.CreateDocument();
        _mode = HtmlInsertionMode.Initial;
    }

    // The adjusted current node is a foreign element: the tokenizer then reads CDATA sections.
    private bool InForeignContent => _skip.Count > 0 && _skip[^1].Namespace != SkipNamespace.Html;

    private HtmlNode CurrentNode => _stack[^1];

    /// <summary>Tokenizes and builds the tree of a whole document.</summary>
    /// <param name="input">The decoded characters of the document.</param>
    /// <param name="limits">The limits of the import: <c>MaxInputChars</c>, <c>MaxAttributesPerElement</c> and <c>MaxNestingDepth</c> apply here.</param>
    /// <param name="guard">The guard that checks the limits, reports PS3137 and looks at the cancellation signals.</param>
    /// <param name="diagnostics">The aggregator of the import that receives PS3130, or <see langword="null"/> to report nothing.</param>
    /// <param name="errors">A list that receives the tokenizer's parse errors, or <see langword="null"/> to only count them.</param>
    /// <returns>The document.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="limits"/> or <paramref name="guard"/> is <see langword="null"/>.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The input has more characters than <c>MaxInputChars</c>.</exception>
    /// <exception cref="OperationCanceledException">The caller's token is cancelled.</exception>
    public static HtmlDocument Build(
        ReadOnlySpan<char> input,
        HtmlImportLimits limits,
        LimitGuard guard,
        ImportDiagnosticAggregator? diagnostics = null,
        List<HtmlParseErrorEntry>? errors = null)
    {
        ArgumentNullException.ThrowIfNull(limits);
        ArgumentNullException.ThrowIfNull(guard);
        var tokenizer = new HtmlTokenizer(input, limits, guard, errors) { SwitchesContentStates = false };
        var builder = new HtmlTreeBuilder(limits, guard, diagnostics, input.Length);
        while (true)
        {
            HtmlToken token = tokenizer.Next();
            builder.Process(token);
            if (builder._nextState is { } state)
            {
                tokenizer.State = state;
                builder._nextState = null;
            }

            tokenizer.InForeignContent = builder.InForeignContent;
            if (token.Kind == HtmlTokenKind.EndOfFile)
            {
                break;
            }
        }

        return builder.Finish(tokenizer.ParseErrorCount);
    }

    private static bool IsWhitespace(char c)
    {
        return c is '\t' or '\n' or '\f' or '\r' or ' ';
    }

    private static int LeadingWhitespace(string text)
    {
        int i = 0;
        while (i < text.Length && IsWhitespace(text[i]))
        {
            i++;
        }

        return i;
    }

    // The tokenizer state that a start tag of an element switches to (FR-IMP-345), applied by the tree builder to elements it handles as HTML.
    private static HtmlTokenizerState? ContentStateOf(string name)
    {
        return name switch
        {
            "title" or "textarea" => HtmlTokenizerState.Rcdata,
            "style" or "xmp" or "iframe" or "noembed" or "noframes" or "script" => HtmlTokenizerState.Rawtext,
            "plaintext" => HtmlTokenizerState.Plaintext,
            _ => null,
        };
    }

    private static bool IsBreakout(HtmlToken token)
    {
        string name = token.Name!;
        return s_breakout.Contains(name)
            || (name == "font" && (token.GetAttribute("color") is not null || token.GetAttribute("face") is not null || token.GetAttribute("size") is not null));
    }

    // MathML text integration points and HTML integration points (13.2.4.2): their content is HTML.
    private static bool IsIntegrationPoint(SkipNamespace ns, HtmlToken token)
    {
        string name = token.Name!;
        if (ns == SkipNamespace.Svg)
        {
            return name is "foreignobject" or "desc" or "title";
        }

        if (name is "mi" or "mo" or "mn" or "ms" or "mtext")
        {
            return true;
        }

        return name == "annotation-xml"
            && token.GetAttribute("encoding") is { } encoding
            && (encoding.Equals("text/html", StringComparison.OrdinalIgnoreCase) || encoding.Equals("application/xhtml+xml", StringComparison.OrdinalIgnoreCase));
    }

    private static HtmlAttribute[] AttributesOf(HtmlToken token)
    {
        return token.Attributes is HtmlAttribute[] array ? array : [.. token.Attributes];
    }

    private HtmlDocument Finish(int parseErrorCount)
    {
        HtmlNode html = _html ?? CreateHtml([]);
        HtmlNode head = _head ?? AttachStructural(html, "head");
        HtmlNode body = _body ?? AttachStructural(html, "body");
        foreach (HtmlNode node in _stack)
        {
            node.IsOpen = false;
        }

        _stack.Clear();
        return new HtmlDocument(_document, html, head, body, [.. _ignored], _depthReported || _reconstructionReported, parseErrorCount);
    }

    private static HtmlNode AttachStructural(HtmlNode parent, string name)
    {
        var node = HtmlNode.CreateElement(name, [], 0);
        parent.Insert(node, null);
        return node;
    }

    // ------------------------------------------------------------------ dispatch

    private void Process(HtmlToken token)
    {
        bool skipNewline = _skipNewline;
        _skipNewline = false;
        switch (token.Kind)
        {
            case HtmlTokenKind.Character:
                if (_skip.Count > 0)
                {
                    return;
                }

                string text = token.Data;
                if (skipNewline && text.Length > 0 && text[0] == '\n')
                {
                    text = text[1..];
                }

                if (text.Contains('\0', StringComparison.Ordinal))
                {
                    text = text.Replace("\0", string.Empty, StringComparison.Ordinal);
                }

                ProcessText(text);
                return;
            case HtmlTokenKind.ProcessingInstruction:
                return;
            default:
                for (int round = 0; round < MaxReprocessing; round++)
                {
                    bool reprocess = _skip.Count > 0 ? SkipToken(token) : Dispatch(token);
                    if (!reprocess)
                    {
                        return;
                    }
                }

                return;
        }
    }

    private void ProcessText(string text)
    {
        for (int round = 0; round < MaxReprocessing && text.Length > 0; round++)
        {
            string? rest = _mode switch
            {
                HtmlInsertionMode.Initial => TextBeforeContent(text, HtmlInsertionMode.Initial),
                HtmlInsertionMode.BeforeHtml => TextBeforeContent(text, HtmlInsertionMode.BeforeHtml),
                HtmlInsertionMode.BeforeHead => TextBeforeContent(text, HtmlInsertionMode.BeforeHead),
                HtmlInsertionMode.InHead => TextInHead(text),
                HtmlInsertionMode.InHeadNoscript => TextInHeadNoscript(text),
                HtmlInsertionMode.AfterHead => TextAfterHead(text),
                HtmlInsertionMode.Text => InsertTextAndStop(text),
                HtmlInsertionMode.InTable or HtmlInsertionMode.InTableBody or HtmlInsertionMode.InRow => TextInTable(text),
                HtmlInsertionMode.InColumnGroup => TextInColumnGroup(text),
                HtmlInsertionMode.AfterBody or HtmlInsertionMode.AfterAfterBody => TextAfterBody(text),
                _ => TextInBody(text),
            };
            if (rest is null)
            {
                return;
            }

            text = rest;
        }
    }

    private bool Dispatch(HtmlToken token)
    {
        return _mode switch
        {
            HtmlInsertionMode.Initial => Initial(token),
            HtmlInsertionMode.BeforeHtml => BeforeHtml(token),
            HtmlInsertionMode.BeforeHead => BeforeHead(token),
            HtmlInsertionMode.InHead => InHead(token),
            HtmlInsertionMode.InHeadNoscript => InHeadNoscript(token),
            HtmlInsertionMode.AfterHead => AfterHead(token),
            HtmlInsertionMode.Text => InText(token),
            HtmlInsertionMode.InTable => InTable(token),
            HtmlInsertionMode.InCaption => InCaption(token),
            HtmlInsertionMode.InColumnGroup => InColumnGroup(token),
            HtmlInsertionMode.InTableBody => InTableBody(token),
            HtmlInsertionMode.InRow => InRow(token),
            HtmlInsertionMode.InCell => InCell(token),
            HtmlInsertionMode.AfterBody => AfterBody(token),
            HtmlInsertionMode.AfterAfterBody => AfterAfterBody(token),
            _ => InBody(token),
        };
    }

    // ------------------------------------------------------------------ character tokens

    // initial, before html and before head: whitespace is ignored; other text implies the next element and is reprocessed.
    private string? TextBeforeContent(string text, HtmlInsertionMode mode)
    {
        int ws = LeadingWhitespace(text);
        if (ws == text.Length)
        {
            return null;
        }

        switch (mode)
        {
            case HtmlInsertionMode.Initial:
                _mode = HtmlInsertionMode.BeforeHtml;
                break;
            case HtmlInsertionMode.BeforeHtml:
                CreateHtml([]);
                _mode = HtmlInsertionMode.BeforeHead;
                break;
            default:
                InsertHead([]);
                _mode = HtmlInsertionMode.InHead;
                break;
        }

        return text[ws..];
    }

    private string? TextInHead(string text)
    {
        int ws = LeadingWhitespace(text);
        InsertText(text.AsSpan(0, ws));
        if (ws == text.Length)
        {
            return null;
        }

        Pop();
        _mode = HtmlInsertionMode.AfterHead;
        return text[ws..];
    }

    private string? TextInHeadNoscript(string text)
    {
        int ws = LeadingWhitespace(text);
        InsertText(text.AsSpan(0, ws));
        if (ws == text.Length)
        {
            return null;
        }

        Pop();
        _mode = HtmlInsertionMode.InHead;
        return text[ws..];
    }

    private string? TextAfterHead(string text)
    {
        int ws = LeadingWhitespace(text);
        InsertText(text.AsSpan(0, ws));
        if (ws == text.Length)
        {
            return null;
        }

        InsertBody([]);
        _mode = HtmlInsertionMode.InBody;
        return text[ws..];
    }

    private string? InsertTextAndStop(string text)
    {
        InsertText(text);
        return null;
    }

    private string? TextInBody(string text)
    {
        ReconstructFormatting();
        InsertText(text);
        return null;
    }

    // after body and after after body: whitespace is handled by the "in body" rules; other text switches back to "in body" (trailing content goes to the body).
    private string? TextAfterBody(string text)
    {
        int ws = LeadingWhitespace(text);
        if (ws > 0)
        {
            TextInBody(text[..ws]);
        }

        if (ws == text.Length)
        {
            return null;
        }

        _mode = HtmlInsertionMode.InBody;
        return text[ws..];
    }

    // "in table" and "in table text": whitespace stays in the table; other text goes into a paragraph before the table (section 6.12).
    private string? TextInTable(string text)
    {
        if (!s_tableContext.Contains(CurrentNode.Name!))
        {
            _fosterParenting = true;
            TextInBody(text);
            _fosterParenting = false;
            return null;
        }

        if (LeadingWhitespace(text) == text.Length)
        {
            InsertText(text);
        }
        else
        {
            FosterText(text);
        }

        return null;
    }

    private string? TextInColumnGroup(string text)
    {
        int ws = LeadingWhitespace(text);
        InsertText(text.AsSpan(0, ws));
        if (ws == text.Length || !CurrentNode.IsElement("colgroup"))
        {
            return null;
        }

        Pop();
        _mode = HtmlInsertionMode.InTable;
        return text[ws..];
    }

    // ------------------------------------------------------------------ insertion modes before the body

    private bool Initial(HtmlToken token)
    {
        switch (token.Kind)
        {
            case HtmlTokenKind.Comment:
                _document.Insert(HtmlNode.CreateComment(token.Data, 0), null);
                return false;
            case HtmlTokenKind.Doctype:
                // Discarded (FR-IMP-342); the document is never in quirks mode.
                _mode = HtmlInsertionMode.BeforeHtml;
                return false;
            default:
                _mode = HtmlInsertionMode.BeforeHtml;
                return true;
        }
    }

    private bool BeforeHtml(HtmlToken token)
    {
        switch (token.Kind)
        {
            case HtmlTokenKind.Doctype:
                return false;
            case HtmlTokenKind.Comment:
                _document.Insert(HtmlNode.CreateComment(token.Data, 0), null);
                return false;
            case HtmlTokenKind.StartTag when token.Name == "html":
                CreateHtml(AttributesOf(token));
                _mode = HtmlInsertionMode.BeforeHead;
                return false;
            case HtmlTokenKind.EndTag when token.Name is not ("head" or "body" or "html" or "br"):
                return false;
            default:
                CreateHtml([]);
                _mode = HtmlInsertionMode.BeforeHead;
                return true;
        }
    }

    private bool BeforeHead(HtmlToken token)
    {
        switch (token.Kind)
        {
            case HtmlTokenKind.Comment:
                InsertComment(token.Data);
                return false;
            case HtmlTokenKind.Doctype:
                return false;
            case HtmlTokenKind.StartTag when token.Name == "html":
                return InBody(token);
            case HtmlTokenKind.StartTag when token.Name == "head":
                InsertHead(AttributesOf(token));
                _mode = HtmlInsertionMode.InHead;
                return false;
            case HtmlTokenKind.EndTag when token.Name is not ("head" or "body" or "html" or "br"):
                return false;
            default:
                InsertHead([]);
                _mode = HtmlInsertionMode.InHead;
                return true;
        }
    }

    private bool InHead(HtmlToken token)
    {
        string? name = token.Name;
        switch (token.Kind)
        {
            case HtmlTokenKind.Comment:
                InsertComment(token.Data);
                return false;
            case HtmlTokenKind.Doctype:
                return false;
            case HtmlTokenKind.StartTag:
                switch (name)
                {
                    case "html":
                        return InBody(token);
                    case "base" or "basefont" or "bgsound" or "link" or "meta":
                        InsertVoid(token);
                        return false;
                    case "title":
                        GenericTextElement(token, HtmlTokenizerState.Rcdata);
                        return false;
                    case "noscript":
                        if (InsertElement(token) is not null)
                        {
                            _mode = HtmlInsertionMode.InHeadNoscript;
                        }

                        return false;
                    case "noframes" or "style" or "script":
                        GenericTextElement(token, HtmlTokenizerState.Rawtext);
                        return false;
                    case "template":
                        BeginSkip(token);
                        return false;
                    case "head":
                        return false;
                }

                break;
            case HtmlTokenKind.EndTag:
                switch (name)
                {
                    case "head":
                        Pop();
                        _mode = HtmlInsertionMode.AfterHead;
                        return false;
                    case "body" or "html" or "br":
                        break;
                    default:
                        return false;
                }

                break;
        }

        Pop();
        _mode = HtmlInsertionMode.AfterHead;
        return true;
    }

    private bool InHeadNoscript(HtmlToken token)
    {
        string? name = token.Name;
        switch (token.Kind)
        {
            case HtmlTokenKind.Doctype:
                return false;
            case HtmlTokenKind.Comment:
                return InHead(token);
            case HtmlTokenKind.StartTag:
                switch (name)
                {
                    case "html":
                        return InBody(token);
                    case "basefont" or "bgsound" or "link" or "meta" or "noframes" or "style":
                        return InHead(token);
                    case "head" or "noscript":
                        return false;
                }

                break;
            case HtmlTokenKind.EndTag:
                if (name == "noscript")
                {
                    Pop();
                    _mode = HtmlInsertionMode.InHead;
                    return false;
                }

                if (name != "br")
                {
                    return false;
                }

                break;
        }

        Pop();
        _mode = HtmlInsertionMode.InHead;
        return true;
    }

    private bool AfterHead(HtmlToken token)
    {
        string? name = token.Name;
        switch (token.Kind)
        {
            case HtmlTokenKind.Comment:
                InsertComment(token.Data);
                return false;
            case HtmlTokenKind.Doctype:
                return false;
            case HtmlTokenKind.StartTag:
                switch (name)
                {
                    case "html":
                        return InBody(token);
                    case "body":
                        InsertBody(AttributesOf(token));
                        _mode = HtmlInsertionMode.InBody;
                        return false;
                    case "frameset" or "template":
                        BeginSkip(token);
                        return false;
                    case "head":
                        return false;
                }

                if (s_headOnly.Contains(name!))
                {
                    RouteToHead(token);
                    return false;
                }

                break;
            case HtmlTokenKind.EndTag when name is not ("body" or "html" or "br"):
                return false;
        }

        InsertBody([]);
        _mode = HtmlInsertionMode.InBody;
        return true;
    }

    // "text": the content of an RCDATA or RAWTEXT element arrives as character tokens; any end tag closes the element.
    private bool InText(HtmlToken token)
    {
        if (token.Kind is not (HtmlTokenKind.EndTag or HtmlTokenKind.EndOfFile))
        {
            return false;
        }

        if (_textElement is not null && _stack.Count > 0 && ReferenceEquals(CurrentNode, _textElement))
        {
            Pop();
        }

        _textElement = null;
        _mode = _originalMode;
        return token.Kind == HtmlTokenKind.EndOfFile;
    }

    // ------------------------------------------------------------------ in body

    private bool InBody(HtmlToken token)
    {
        switch (token.Kind)
        {
            case HtmlTokenKind.Comment:
                InsertComment(token.Data);
                return false;
            case HtmlTokenKind.StartTag:
                return BodyStartTag(token);
            case HtmlTokenKind.EndTag:
                return BodyEndTag(token);
            default:
                // DOCTYPE: ignored. End of file: stop parsing.
                return false;
        }
    }

    private bool BodyStartTag(HtmlToken token)
    {
        string name = token.Name!;
        if (s_headOnly.Contains(name))
        {
            RouteToHead(token);
            return false;
        }

        if (s_blockStart.Contains(name))
        {
            ClosePInButtonScope();
            InsertElement(token);
            return false;
        }

        if (s_formatting.Contains(name))
        {
            if (name == "a")
            {
                CloseExistingAnchor();
            }

            ReconstructFormatting();
            InsertFormatting(token);
            return false;
        }

        if (s_skipped.Contains(name))
        {
            BeginSkip(token);
            return false;
        }

        switch (name)
        {
            case "html":
                MergeAttributes(_html!, token);
                return false;
            case "body":
                if (_stack.Count >= 2 && _stack[1].IsElement("body"))
                {
                    MergeAttributes(_stack[1], token);
                }

                return false;
            case "h1" or "h2" or "h3" or "h4" or "h5" or "h6":
                ClosePInButtonScope();
                if (s_headings.Contains(CurrentNode.Name!))
                {
                    Pop();
                }

                InsertElement(token);
                return false;
            case "pre" or "listing":
                ClosePInButtonScope();
                InsertElement(token);
                _skipNewline = true;
                return false;
            case "li":
                CloseListItem(static node => node.IsElement("li"));
                InsertElement(token);
                return false;
            case "dd" or "dt":
                CloseListItem(static node => node.IsElement("dd") || node.IsElement("dt"));
                InsertElement(token);
                return false;
            case "plaintext":
                ClosePInButtonScope();
                InsertElement(token);
                _nextState = HtmlTokenizerState.Plaintext;
                return false;
            case "applet" or "marquee":
                ReconstructFormatting();
                if (InsertElement(token) is not null)
                {
                    _formatting.Add(FormattingEntry.Marker);
                }

                return false;
            case "table":
                ClosePInButtonScope();
                if (InsertTable(token) is not null)
                {
                    _mode = HtmlInsertionMode.InTable;
                }

                return false;
            case "area" or "br" or "img" or "keygen" or "wbr":
                ReconstructFormatting();
                InsertVoid(token);
                return false;
            case "image":
                ReconstructFormatting();
                InsertVoid("img", AttributesOf(token));
                return false;
            case "embed" or "input":
                ReportIgnored(name);
                return false;
            case "param" or "source" or "track":
                InsertVoid(token);
                return false;
            case "hr":
                ClosePInButtonScope();
                InsertVoid(token);
                return false;
            case "textarea":
                GenericTextElement(token, HtmlTokenizerState.Rcdata);
                _skipNewline = true;
                return false;
            case "xmp":
                ClosePInButtonScope();
                ReconstructFormatting();
                GenericTextElement(token, HtmlTokenizerState.Rawtext);
                return false;
            case "noembed":
                GenericTextElement(token, HtmlTokenizerState.Rawtext);
                return false;
            case "option" or "optgroup":
                if (CurrentNode.IsElement("option"))
                {
                    Pop();
                }

                ReconstructFormatting();
                InsertElement(token);
                return false;
            case "rb" or "rtc":
                if (InScope("ruby", s_scope))
                {
                    GenerateImpliedEndTags(null);
                }

                InsertElement(token);
                return false;
            case "rp" or "rt":
                if (InScope("ruby", s_scope))
                {
                    GenerateImpliedEndTags("rtc");
                }

                InsertElement(token);
                return false;
            case "math" or "svg":
                BeginForeign(token);
                return false;
            case "caption" or "col" or "colgroup" or "frame" or "head" or "tbody" or "td" or "tfoot" or "th" or "thead" or "tr":
                return false;
            default:
                // Any other start tag, unknown elements and noscript (scripting disabled) included: an ordinary element.
                ReconstructFormatting();
                InsertElement(token);
                return false;
        }
    }

    private bool BodyEndTag(HtmlToken token)
    {
        string name = token.Name!;
        if (s_blockEnd.Contains(name))
        {
            if (InScope(name, s_scope))
            {
                GenerateImpliedEndTags(null);
                PopUntil(name);
            }

            return false;
        }

        if (s_formatting.Contains(name))
        {
            CloseFormattingElement(name);
            return false;
        }

        switch (name)
        {
            case "template" or "form":
                return false;
            case "body":
                if (InScope("body", s_scope))
                {
                    _mode = HtmlInsertionMode.AfterBody;
                }

                return false;
            case "html":
                if (!InScope("body", s_scope))
                {
                    return false;
                }

                _mode = HtmlInsertionMode.AfterBody;
                return true;
            case "p":
                if (!InScope("p", s_buttonScope) && InsertElement("p", []) is null)
                {
                    return false;
                }

                CloseP();
                return false;
            case "li":
                if (InScope("li", s_listItemScope))
                {
                    GenerateImpliedEndTags("li");
                    PopUntil("li");
                }

                return false;
            case "dd" or "dt":
                if (InScope(name, s_scope))
                {
                    GenerateImpliedEndTags(name);
                    PopUntil(name);
                }

                return false;
            case "h1" or "h2" or "h3" or "h4" or "h5" or "h6":
                if (HeadingInScope())
                {
                    GenerateImpliedEndTags(null);
                    while (_stack.Count > 1 && !s_headings.Contains(Pop().Name!))
                    {
                    }
                }

                return false;
            case "applet" or "marquee" or "object":
                if (InScope(name, s_scope))
                {
                    GenerateImpliedEndTags(null);
                    PopUntil(name);
                    ClearFormattingToMarker();
                }

                return false;
            case "br":
                ReconstructFormatting();
                InsertVoid("br", []);
                return false;
            default:
                AnyOtherEndTag(name);
                return false;
        }
    }

    private void AnyOtherEndTag(string name)
    {
        for (int i = _stack.Count - 1; i > 0; i--)
        {
            HtmlNode node = _stack[i];
            if (node.IsElement(name))
            {
                GenerateImpliedEndTags(name);
                while (_stack.Count > i)
                {
                    Pop();
                }

                return;
            }

            if (s_special.Contains(node.Name!))
            {
                return;
            }
        }
    }

    // The li, dd and dt start tags close an open item of their kind, unless a special element other than address, div and p is in between.
    private void CloseListItem(Func<HtmlNode, bool> isItem)
    {
        for (int i = _stack.Count - 1; i > 0; i--)
        {
            HtmlNode node = _stack[i];
            if (isItem(node))
            {
                GenerateImpliedEndTags(node.Name);
                while (_stack.Count > i)
                {
                    Pop();
                }

                break;
            }

            if (s_special.Contains(node.Name!) && node.Name is not ("address" or "div" or "p"))
            {
                break;
            }
        }

        ClosePInButtonScope();
    }

    private void ClosePInButtonScope()
    {
        if (InScope("p", s_buttonScope))
        {
            CloseP();
        }
    }

    private void CloseP()
    {
        GenerateImpliedEndTags("p");
        PopUntil("p");
    }

    // ------------------------------------------------------------------ active formatting elements

    private void InsertFormatting(HtmlToken token)
    {
        HtmlNode? element = InsertElement(token);
        if (element is null)
        {
            return;
        }

        var entry = new FormattingEntry(element, token);
        int start = LastMarkerIndex() + 1;
        int same = 0;
        int earliest = -1;
        for (int i = _formatting.Count - 1; i >= start; i--)
        {
            if (_formatting[i].SameFamily(entry))
            {
                same++;
                earliest = i;
            }
        }

        // The three-per-family clause ("Noah's Ark").
        if (same >= 3)
        {
            _formatting.RemoveAt(earliest);
        }

        // A bound of our own: no more entries after the last marker than elements may nest.
        if (_formatting.Count - start >= _maxLevel)
        {
            _formatting.RemoveAt(start);
        }

        _formatting.Add(entry);
    }

    private int LastMarkerIndex()
    {
        for (int i = _formatting.Count - 1; i >= 0; i--)
        {
            if (_formatting[i].IsMarker)
            {
                return i;
            }
        }

        return -1;
    }

    private int FindFormatting(string name)
    {
        for (int i = _formatting.Count - 1; i >= 0; i--)
        {
            FormattingEntry entry = _formatting[i];
            if (entry.IsMarker)
            {
                return -1;
            }

            if (entry.Element!.IsElement(name))
            {
                return i;
            }
        }

        return -1;
    }

    private bool InFormattingList(HtmlNode element)
    {
        foreach (FormattingEntry entry in _formatting)
        {
            if (ReferenceEquals(entry.Element, element))
            {
                return true;
            }
        }

        return false;
    }

    // "Reconstruct the active formatting elements" (13.2.4.3). An entry that cannot be created (nesting limit or reconstruction bound) is dropped with the ones after it.
    private void ReconstructFormatting()
    {
        if (_formatting.Count == 0)
        {
            return;
        }

        FormattingEntry last = _formatting[^1];
        if (last.IsMarker || last.Element!.IsOpen)
        {
            return;
        }

        int index = _formatting.Count - 1;
        while (index > 0)
        {
            FormattingEntry previous = _formatting[index - 1];
            if (previous.IsMarker || previous.Element!.IsOpen)
            {
                break;
            }

            index--;
        }

        for (; index < _formatting.Count; index++)
        {
            FormattingEntry entry = _formatting[index];
            HtmlNode? element = null;
            if (_reconstructed < _reconstructionLimit.Value)
            {
                element = InsertElement(entry.Token.Name!, AttributesOf(entry.Token));
            }
            else if (!_reconstructionReported)
            {
                _reconstructionReported = true;
                _guard.Check(_reconstructionLimit, _reconstructed + 1);
            }

            if (element is null)
            {
                _formatting.RemoveRange(index, _formatting.Count - index);
                return;
            }

            _reconstructed++;
            _formatting[index] = entry.WithElement(element);
        }
    }

    private void ClearFormattingToMarker()
    {
        while (_formatting.Count > 0)
        {
            FormattingEntry entry = _formatting[^1];
            _formatting.RemoveAt(_formatting.Count - 1);
            if (entry.IsMarker)
            {
                return;
            }
        }
    }

    // A formatting end tag, in place of the adoption agency algorithm (FR-IMP-346): the element is closed in stack order; formatting elements above it stay in
    // the list and are reconstructed before the next text.
    private void CloseFormattingElement(string name)
    {
        HtmlNode current = CurrentNode;
        if (current.IsElement(name) && !InFormattingList(current))
        {
            Pop();
            return;
        }

        int index = FindFormatting(name);
        if (index < 0)
        {
            AnyOtherEndTag(name);
            return;
        }

        HtmlNode element = _formatting[index].Element!;
        if (!element.IsOpen)
        {
            _formatting.RemoveAt(index);
            return;
        }

        if (!InScope(element))
        {
            return;
        }

        while (_stack.Count > 1 && !ReferenceEquals(Pop(), element))
        {
        }

        _formatting.RemoveAt(index);
    }

    // An a start tag while an a is in the list after the last marker: the old one is closed and removed.
    private void CloseExistingAnchor()
    {
        int index = FindFormatting("a");
        if (index < 0)
        {
            return;
        }

        HtmlNode existing = _formatting[index].Element!;
        CloseFormattingElement("a");
        for (int i = _formatting.Count - 1; i >= 0; i--)
        {
            if (ReferenceEquals(_formatting[i].Element, existing))
            {
                _formatting.RemoveAt(i);
            }
        }

        RemoveFromStack(existing);
    }

    // ------------------------------------------------------------------ tables

    private bool InTable(HtmlToken token)
    {
        string? name = token.Name;
        switch (token.Kind)
        {
            case HtmlTokenKind.Comment:
                InsertComment(token.Data);
                return false;
            case HtmlTokenKind.Doctype:
                return false;
            case HtmlTokenKind.EndOfFile:
                return InBody(token);
            case HtmlTokenKind.StartTag:
                switch (name)
                {
                    case "caption":
                        ClearStackBackTo(s_tableScope);
                        _formatting.Add(FormattingEntry.Marker);
                        InsertStructural(name, AttributesOf(token));
                        _mode = HtmlInsertionMode.InCaption;
                        return false;
                    case "colgroup":
                        ClearStackBackTo(s_tableScope);
                        InsertStructural(name, AttributesOf(token));
                        _mode = HtmlInsertionMode.InColumnGroup;
                        return false;
                    case "col":
                        ClearStackBackTo(s_tableScope);
                        InsertStructural("colgroup", []);
                        _mode = HtmlInsertionMode.InColumnGroup;
                        return true;
                    case "tbody" or "tfoot" or "thead":
                        ClearStackBackTo(s_tableScope);
                        InsertStructural(name, AttributesOf(token));
                        _mode = HtmlInsertionMode.InTableBody;
                        return false;
                    case "td" or "th" or "tr":
                        ClearStackBackTo(s_tableScope);
                        InsertStructural("tbody", []);
                        _mode = HtmlInsertionMode.InTableBody;
                        return true;
                    case "table":
                        if (!InScope("table", s_tableScope))
                        {
                            return false;
                        }

                        PopUntil("table");
                        ResetInsertionMode();
                        return true;
                    case "style" or "script":
                        RouteToHead(token);
                        return false;
                    case "template":
                        BeginSkip(token);
                        return false;
                    case "input" or "form":
                        ReportIgnored(name);
                        return false;
                }

                break;
            case HtmlTokenKind.EndTag:
                switch (name)
                {
                    case "table":
                        if (InScope("table", s_tableScope))
                        {
                            PopUntil("table");
                            ResetInsertionMode();
                        }

                        return false;
                    case "body" or "caption" or "col" or "colgroup" or "html" or "tbody" or "td" or "tfoot" or "th" or "thead" or "tr" or "template":
                        return false;
                }

                break;
        }

        _fosterParenting = true;
        bool reprocess = InBody(token);
        _fosterParenting = false;
        return reprocess;
    }

    private bool InCaption(HtmlToken token)
    {
        string? name = token.Name;
        bool closes = (token.Kind == HtmlTokenKind.EndTag && name is "caption" or "table")
            || (token.Kind == HtmlTokenKind.StartTag && s_cellBreakers.Contains(name!));
        if (closes)
        {
            if (!InScope("caption", s_tableScope))
            {
                return false;
            }

            GenerateImpliedEndTags(null);
            PopUntil("caption");
            ClearFormattingToMarker();
            _mode = HtmlInsertionMode.InTable;
            return name != "caption";
        }

        if (token.Kind == HtmlTokenKind.EndTag && name is "body" or "col" or "colgroup" or "html" or "tbody" or "td" or "tfoot" or "th" or "thead" or "tr")
        {
            return false;
        }

        return InBody(token);
    }

    private bool InColumnGroup(HtmlToken token)
    {
        string? name = token.Name;
        switch (token.Kind)
        {
            case HtmlTokenKind.Comment:
                InsertComment(token.Data);
                return false;
            case HtmlTokenKind.Doctype:
                return false;
            case HtmlTokenKind.EndOfFile:
                return InBody(token);
            case HtmlTokenKind.StartTag when name == "html":
                return InBody(token);
            case HtmlTokenKind.StartTag when name == "col":
                InsertStructural("col", AttributesOf(token));
                Pop();
                return false;
            case HtmlTokenKind.StartTag when name == "template":
                BeginSkip(token);
                return false;
            case HtmlTokenKind.EndTag when name == "colgroup":
                if (CurrentNode.IsElement("colgroup"))
                {
                    Pop();
                    _mode = HtmlInsertionMode.InTable;
                }

                return false;
            case HtmlTokenKind.EndTag when name is "col" or "template":
                return false;
        }

        if (!CurrentNode.IsElement("colgroup"))
        {
            return false;
        }

        Pop();
        _mode = HtmlInsertionMode.InTable;
        return true;
    }

    private bool InTableBody(HtmlToken token)
    {
        string? name = token.Name;
        if (token.Kind == HtmlTokenKind.StartTag)
        {
            switch (name)
            {
                case "tr":
                    ClearStackBackTo(s_tableBodyContext);
                    InsertStructural("tr", AttributesOf(token));
                    _mode = HtmlInsertionMode.InRow;
                    return false;
                case "th" or "td":
                    ClearStackBackTo(s_tableBodyContext);
                    InsertStructural("tr", []);
                    _mode = HtmlInsertionMode.InRow;
                    return true;
                case "caption" or "col" or "colgroup" or "tbody" or "tfoot" or "thead":
                    return LeaveTableBody();
            }
        }
        else if (token.Kind == HtmlTokenKind.EndTag)
        {
            switch (name)
            {
                case "tbody" or "tfoot" or "thead":
                    if (InScope(name, s_tableScope))
                    {
                        ClearStackBackTo(s_tableBodyContext);
                        Pop();
                        _mode = HtmlInsertionMode.InTable;
                    }

                    return false;
                case "table":
                    return LeaveTableBody();
                case "body" or "caption" or "col" or "colgroup" or "html" or "td" or "th" or "tr":
                    return false;
            }
        }

        return InTable(token);
    }

    private bool LeaveTableBody()
    {
        if (!InScope("tbody", s_tableScope) && !InScope("thead", s_tableScope) && !InScope("tfoot", s_tableScope))
        {
            return false;
        }

        ClearStackBackTo(s_tableBodyContext);
        Pop();
        _mode = HtmlInsertionMode.InTable;
        return true;
    }

    private bool InRow(HtmlToken token)
    {
        string? name = token.Name;
        if (token.Kind == HtmlTokenKind.StartTag)
        {
            switch (name)
            {
                case "th" or "td":
                    ClearStackBackTo(s_rowContext);
                    InsertStructural(name, AttributesOf(token));
                    _mode = HtmlInsertionMode.InCell;
                    _formatting.Add(FormattingEntry.Marker);
                    return false;
                case "caption" or "col" or "colgroup" or "tbody" or "tfoot" or "thead" or "tr":
                    return LeaveRow(true);
            }
        }
        else if (token.Kind == HtmlTokenKind.EndTag)
        {
            switch (name)
            {
                case "tr":
                    return LeaveRow(false);
                case "table":
                    return LeaveRow(true);
                case "tbody" or "tfoot" or "thead":
                    return InScope(name, s_tableScope) && LeaveRow(true);
                case "body" or "caption" or "col" or "colgroup" or "html" or "td" or "th":
                    return false;
            }
        }

        return InTable(token);
    }

    private bool LeaveRow(bool reprocess)
    {
        if (!InScope("tr", s_tableScope))
        {
            return false;
        }

        ClearStackBackTo(s_rowContext);
        Pop();
        _mode = HtmlInsertionMode.InTableBody;
        return reprocess;
    }

    private bool InCell(HtmlToken token)
    {
        string? name = token.Name;
        if (token.Kind == HtmlTokenKind.EndTag)
        {
            switch (name)
            {
                case "td" or "th":
                    if (InScope(name, s_tableScope))
                    {
                        GenerateImpliedEndTags(null);
                        PopUntil(name);
                        ClearFormattingToMarker();
                        _mode = HtmlInsertionMode.InRow;
                    }

                    return false;
                case "body" or "caption" or "col" or "colgroup" or "html":
                    return false;
                case "table" or "tbody" or "tfoot" or "thead" or "tr":
                    if (!InScope(name, s_tableScope))
                    {
                        return false;
                    }

                    CloseCell();
                    return true;
            }
        }
        else if (token.Kind == HtmlTokenKind.StartTag && s_cellBreakers.Contains(name!))
        {
            if (!InScope("td", s_tableScope) && !InScope("th", s_tableScope))
            {
                return false;
            }

            CloseCell();
            return true;
        }

        return InBody(token);
    }

    private void CloseCell()
    {
        GenerateImpliedEndTags(null);
        while (_stack.Count > 1 && Pop().Name is not ("td" or "th"))
        {
        }

        ClearFormattingToMarker();
        _mode = HtmlInsertionMode.InRow;
    }

    private void ClearStackBackTo(FrozenSet<string> names)
    {
        while (_stack.Count > 1 && !names.Contains(CurrentNode.Name!))
        {
            Pop();
        }
    }

    // "Reset the insertion mode appropriately" (13.2.4.1) without the select, template and frameset cases, which are skipped.
    private void ResetInsertionMode()
    {
        for (int i = _stack.Count - 1; i >= 0; i--)
        {
            HtmlNode node = _stack[i];
            bool last = i == 0;
            HtmlInsertionMode? mode = node.Name switch
            {
                "td" or "th" when !last => HtmlInsertionMode.InCell,
                "tr" => HtmlInsertionMode.InRow,
                "tbody" or "thead" or "tfoot" => HtmlInsertionMode.InTableBody,
                "caption" => HtmlInsertionMode.InCaption,
                "colgroup" => HtmlInsertionMode.InColumnGroup,
                "table" => HtmlInsertionMode.InTable,
                "head" when !last => HtmlInsertionMode.InHead,
                "body" => HtmlInsertionMode.InBody,
                "html" => _head is null ? HtmlInsertionMode.BeforeHead : HtmlInsertionMode.AfterHead,
                _ => null,
            };
            if (mode is { } found)
            {
                _mode = found;
                return;
            }
        }

        _mode = HtmlInsertionMode.InBody;
    }

    private bool AfterBody(HtmlToken token)
    {
        switch (token.Kind)
        {
            case HtmlTokenKind.Comment:
                _html!.Insert(HtmlNode.CreateComment(token.Data, 0), null);
                return false;
            case HtmlTokenKind.Doctype or HtmlTokenKind.EndOfFile:
                return false;
            case HtmlTokenKind.StartTag when token.Name == "html":
                return InBody(token);
            case HtmlTokenKind.EndTag when token.Name == "html":
                _mode = HtmlInsertionMode.AfterAfterBody;
                return false;
            default:
                // Trailing content is appended to the body (section 6.12).
                _mode = HtmlInsertionMode.InBody;
                return true;
        }
    }

    private bool AfterAfterBody(HtmlToken token)
    {
        switch (token.Kind)
        {
            case HtmlTokenKind.Comment:
                _document.Insert(HtmlNode.CreateComment(token.Data, 0), null);
                return false;
            case HtmlTokenKind.Doctype or HtmlTokenKind.EndOfFile:
                return false;
            case HtmlTokenKind.StartTag when token.Name == "html":
                return InBody(token);
            default:
                _mode = HtmlInsertionMode.InBody;
                return true;
        }
    }

    // ------------------------------------------------------------------ skipped subtrees

    private void BeginSkip(HtmlToken token)
    {
        string name = token.Name!;
        ReportIgnored(name);
        _skip.Add(new SkipEntry(name, SkipNamespace.Html, true));
        if (ContentStateOf(name) is { } state)
        {
            _nextState = state;
        }
    }

    // svg and math are skipped with their subtrees (FR-IMP-348).
    private void BeginForeign(HtmlToken token)
    {
        ReportIgnored(token.Name!);
        if (!token.SelfClosing)
        {
            _skip.Add(new SkipEntry(token.Name!, token.Name == "svg" ? SkipNamespace.Svg : SkipNamespace.MathML, false));
        }
    }

    // A token inside a skipped subtree. The subtree is tracked as a stack of names (with the namespace and whether the content is HTML) only to find where it
    // ends; nothing is inserted. Returns true when the subtree ended and the token must be processed by the insertion mode.
    private bool SkipToken(HtmlToken token)
    {
        SkipEntry top = _skip[^1];
        string? name = token.Name;
        switch (token.Kind)
        {
            case HtmlTokenKind.EndOfFile:
                _skip.Clear();
                return true;
            case HtmlTokenKind.StartTag:
                if (!top.HtmlContent && IsBreakout(token))
                {
                    PopForeign();
                    return true;
                }

                if (top.HtmlContent)
                {
                    if (name is "svg" or "math")
                    {
                        if (!token.SelfClosing)
                        {
                            PushSkip(new SkipEntry(name, name == "svg" ? SkipNamespace.Svg : SkipNamespace.MathML, false));
                        }
                    }
                    else if (!s_void.Contains(name!))
                    {
                        PushSkip(new SkipEntry(name!, SkipNamespace.Html, true));
                        if (ContentStateOf(name!) is { } state)
                        {
                            _nextState = state;
                        }
                    }
                }
                else if (!token.SelfClosing)
                {
                    PushSkip(new SkipEntry(name!, top.Namespace, IsIntegrationPoint(top.Namespace, token)));
                }

                return false;
            case HtmlTokenKind.EndTag:
                return SkipEndTag(name!, top);
            default:
                return false;
        }
    }

    private bool SkipEndTag(string name, SkipEntry top)
    {
        int i = _skip.Count - 1;
        if (top.Namespace != SkipNamespace.Html)
        {
            if (name is "p" or "br")
            {
                PopForeign();
                if (_skip.Count == 0)
                {
                    return true;
                }
            }
            else
            {
                for (; i >= 0 && _skip[i].Namespace != SkipNamespace.Html; i--)
                {
                    if (_skip[i].Name == name)
                    {
                        _skip.RemoveRange(i, _skip.Count - i);
                        return false;
                    }
                }
            }
        }

        for (i = _skip.Count - 1; i >= 0; i--)
        {
            if (_skip[i].Name == name)
            {
                _skip.RemoveRange(i, _skip.Count - i);
                return false;
            }
        }

        // An end tag that matches nothing in the subtree: when it closes an open element outside it, it ends the subtree (the subtree root is inside that element).
        if (_skip[0].Name is not ("select" or "object" or "template") && InScope(name, s_scope))
        {
            _skip.Clear();
            return true;
        }

        return false;
    }

    // Pops foreign elements until the current one takes HTML content (an integration point or an HTML element) or the subtree ends.
    private void PopForeign()
    {
        while (_skip.Count > 0 && !_skip[^1].HtmlContent)
        {
            _skip.RemoveAt(_skip.Count - 1);
        }
    }

    private void PushSkip(SkipEntry entry)
    {
        // Within the nesting limit only; deeper elements are not tracked, so their end tags may close an outer element of the same name early.
        if (_skip.Count < _maxLevel)
        {
            _skip.Add(entry);
        }
    }

    private void ReportIgnored(string name)
    {
        if (_ignored.Add(name))
        {
            _diagnostics?.Report(DiagnosticDescriptors.HtmlElementIgnored, [new KeyValuePair<string, string>("element", name)]);
        }
    }

    // ------------------------------------------------------------------ the stack of open elements

    private void Push(HtmlNode node)
    {
        node.IsOpen = true;
        _stack.Add(node);
    }

    // Pops the current node; the html element is never popped.
    private HtmlNode Pop()
    {
        HtmlNode node = _stack[^1];
        if (_stack.Count > 1)
        {
            _stack.RemoveAt(_stack.Count - 1);
            node.IsOpen = false;
        }

        return node;
    }

    private void PopUntil(string name)
    {
        while (_stack.Count > 1 && !Pop().IsElement(name))
        {
        }
    }

    private void RemoveFromStack(HtmlNode node)
    {
        int index = _stack.LastIndexOf(node);
        if (index > 0)
        {
            _stack.RemoveAt(index);
            node.IsOpen = false;
        }
    }

    private void GenerateImpliedEndTags(string? except)
    {
        while (_stack.Count > 1 && CurrentNode.Name is { } name && s_impliedEnd.Contains(name) && name != except)
        {
            Pop();
        }
    }

    private bool InScope(string name, FrozenSet<string> boundaries)
    {
        for (int i = _stack.Count - 1; i >= 0; i--)
        {
            string current = _stack[i].Name!;
            if (current == name)
            {
                return true;
            }

            if (boundaries.Contains(current))
            {
                return false;
            }
        }

        return false;
    }

    private bool InScope(HtmlNode element)
    {
        for (int i = _stack.Count - 1; i >= 0; i--)
        {
            HtmlNode node = _stack[i];
            if (ReferenceEquals(node, element))
            {
                return true;
            }

            if (s_scope.Contains(node.Name!))
            {
                return false;
            }
        }

        return false;
    }

    private bool HeadingInScope()
    {
        for (int i = _stack.Count - 1; i >= 0; i--)
        {
            string current = _stack[i].Name!;
            if (s_headings.Contains(current))
            {
                return true;
            }

            if (s_scope.Contains(current))
            {
                return false;
            }
        }

        return false;
    }

    // ------------------------------------------------------------------ inserting nodes

    private HtmlNode CreateHtml(HtmlAttribute[] attributes)
    {
        var html = HtmlNode.CreateElement("html", attributes, 0);
        _document.Insert(html, null);
        Push(html);
        _html = html;
        return html;
    }

    private void InsertHead(HtmlAttribute[] attributes)
    {
        _head = InsertStructural("head", attributes);
    }

    private void InsertBody(HtmlAttribute[] attributes)
    {
        _body = InsertStructural("body", attributes);
    }

    // The head-only elements are processed by the "in head" rules with the head element as the current node, wherever they appear (FR-IMP-346).
    private void RouteToHead(HtmlToken token)
    {
        HtmlNode head = _head!;
        Push(head);
        bool foster = _fosterParenting;
        _fosterParenting = false;
        InHead(token);
        _fosterParenting = foster;
        RemoveFromStack(head);
    }

    private void GenericTextElement(HtmlToken token, HtmlTokenizerState state)
    {
        _textElement = InsertElement(token);
        _nextState = state;
        _originalMode = _mode;
        _mode = HtmlInsertionMode.Text;
    }

    private void MergeAttributes(HtmlNode element, HtmlToken token)
    {
        if (!element.MergeAttributes(token.Attributes, _maxAttributes) && !_attributesReported)
        {
            _attributesReported = true;
            _guard.Check(_attributeLimit, (long)_maxAttributes + 1);
        }
    }

    private HtmlNode? InsertElement(HtmlToken token)
    {
        return InsertElement(token.Name!, AttributesOf(token));
    }

    private void InsertVoid(HtmlToken token)
    {
        InsertVoid(token.Name!, AttributesOf(token));
    }

    private void InsertVoid(string name, HtmlAttribute[] attributes)
    {
        if (InsertElement(name, attributes) is not null)
        {
            Pop();
        }
    }

    // "Insert an HTML element", with the nesting limit (FR-IMP-350): an element that would be nested too deeply is not created, so its content goes into the
    // current node; the caller then acts as if the start tag had not been seen.
    private HtmlNode? InsertElement(string name, HtmlAttribute[] attributes)
    {
        (HtmlNode parent, HtmlNode? before) = AppropriatePlace();
        int level = parent.Level + 1;
        if (level > _maxLevel)
        {
            ReportFlattened(level);
            return null;
        }

        return Attach(parent, before, name, attributes, level);
    }

    // A table is kept only when its cells fit under the nesting limit; then its rows, cells, captions and column groups need no check.
    private HtmlNode? InsertTable(HtmlToken token)
    {
        (HtmlNode parent, HtmlNode? before) = AppropriatePlace();
        int level = parent.Level + 1;
        if (level + 3 > _maxLevel)
        {
            ReportFlattened(level + 3);
            return null;
        }

        return Attach(parent, before, "table", AttributesOf(token), level);
    }

    // html, head, body and the elements inside a kept table: always created.
    private HtmlNode InsertStructural(string name, HtmlAttribute[] attributes)
    {
        (HtmlNode parent, HtmlNode? before) = AppropriatePlace();
        int level = name is "head" or "body" ? 0 : parent.Level + 1;
        return Attach(parent, before, name, attributes, level);
    }

    private HtmlNode Attach(HtmlNode parent, HtmlNode? before, string name, HtmlAttribute[] attributes, int level)
    {
        var node = HtmlNode.CreateElement(name, attributes, level);
        parent.Insert(node, before);
        Push(node);
        return node;
    }

    private void ReportFlattened(long observed)
    {
        if (!_depthReported)
        {
            _depthReported = true;
            _guard.Check(_depthLimit, observed);
        }
    }

    private void InsertText(ReadOnlySpan<char> text)
    {
        if (text.IsEmpty)
        {
            return;
        }

        (HtmlNode parent, HtmlNode? before) = AppropriatePlace();
        parent.InsertText(text, before);
    }

    private void InsertComment(string data)
    {
        (HtmlNode parent, HtmlNode? before) = AppropriatePlace();
        parent.Insert(HtmlNode.CreateComment(data, parent.Level), before);
    }

    // "The appropriate place for inserting a node" (13.2.6.1), with foster parenting: before the last table when the target is a table part.
    private (HtmlNode Parent, HtmlNode? Before) AppropriatePlace()
    {
        HtmlNode target = CurrentNode;
        if (!_fosterParenting || !s_tableContext.Contains(target.Name!))
        {
            return (target, null);
        }

        int index = LastTableIndex();
        if (index <= 0)
        {
            return (target, null);
        }

        HtmlNode table = _stack[index];
        return table.Parent is { } parent ? (parent, table) : (_stack[index - 1], null);
    }

    private int LastTableIndex()
    {
        for (int i = _stack.Count - 1; i >= 0; i--)
        {
            if (_stack[i].IsElement("table"))
            {
                return i;
            }
        }

        return -1;
    }

    // Text in a table outside its cells goes into a paragraph just before the table; consecutive runs share it (section 6.12).
    private void FosterText(string text)
    {
        int index = LastTableIndex();
        HtmlNode? parent = index > 0 ? _stack[index].Parent : null;
        if (parent is null)
        {
            InsertText(text);
            return;
        }

        HtmlNode table = _stack[index];
        if (parent.ChildBefore(table) is { IsFosterParagraph: true } paragraph)
        {
            paragraph.InsertText(text, null);
            return;
        }

        var created = HtmlNode.CreateElement("p", [], table.Level, fosterParagraph: true);
        parent.Insert(created, table);
        created.InsertText(text, null);
    }

    private enum SkipNamespace
    {
        Html = 0,
        Svg = 1,
        MathML = 2,
    }

    private readonly record struct SkipEntry(string Name, SkipNamespace Namespace, bool HtmlContent);

    // An entry of the list of active formatting elements: an element and the token it was created for, or a marker.
    private sealed class FormattingEntry
    {
        internal static readonly FormattingEntry Marker = new();

        private readonly HtmlAttribute[] _sortedAttributes;

        internal FormattingEntry(HtmlNode element, HtmlToken token)
        {
            Element = element;
            Token = token;
            _sortedAttributes = [.. token.Attributes];
            Array.Sort(_sortedAttributes, static (x, y) => string.CompareOrdinal(x.Name, y.Name));
        }

        private FormattingEntry(HtmlNode element, HtmlToken token, HtmlAttribute[] sortedAttributes)
        {
            Element = element;
            Token = token;
            _sortedAttributes = sortedAttributes;
        }

        private FormattingEntry()
        {
            Token = HtmlToken.EndOfFile;
            _sortedAttributes = [];
        }

        internal HtmlNode? Element { get; }

        internal HtmlToken Token { get; }

        internal bool IsMarker => Element is null;

        // The entry for an element created again for the same token (reconstruction).
        internal FormattingEntry WithElement(HtmlNode element)
        {
            return new FormattingEntry(element, Token, _sortedAttributes);
        }

        // Same tag name and the same attributes as tokens, in any order (13.2.4.3).
        internal bool SameFamily(FormattingEntry other)
        {
            return !IsMarker
                && !other.IsMarker
                && string.Equals(Element!.Name, other.Element!.Name, StringComparison.Ordinal)
                && _sortedAttributes.AsSpan().SequenceEqual(other._sortedAttributes);
        }
    }
}
