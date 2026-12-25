// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Text;
using PowerSharp.Import.Markdown.Syntax;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Import.Markdown.Parsing;

/// <summary>The optional inline syntax of GitHub Flavored Markdown that the inline parser recognizes.</summary>
[Flags]
internal enum InlineExtensions
{
    /// <summary>CommonMark 0.31.2 only.</summary>
    None = 0,

    /// <summary>GFM strikethrough: text between matching runs of one or two tildes.</summary>
    Strikethrough = 1,

    /// <summary>GFM extended autolinks: <c>www.</c> and <c>http(s)://</c> links and e-mail addresses without angle brackets.</summary>
    ExtendedAutolinks = 2,

    /// <summary>Formulas between <c>$$</c> that stand alone, which the block parser reads.</summary>
    MathBlocks = 4,

    /// <summary>Formulas between <c>$</c> in text.</summary>
    InlineMath = 8,

    /// <summary>Every extension of GFM.</summary>
    All = Strikethrough | ExtendedAutolinks,
}

/// <summary>The kinds of <see cref="InlineItem"/>.</summary>
internal enum InlineItemKind
{
    /// <summary>The root that collects the inlines of one block.</summary>
    Root,

    /// <summary>Text; adjacent text items become one <see cref="TextNode"/>.</summary>
    Text,

    /// <summary>A soft line break.</summary>
    SoftBreak,

    /// <summary>A hard line break.</summary>
    HardBreak,

    /// <summary>A code span.</summary>
    Code,

    /// <summary>A formula.</summary>
    Math,

    /// <summary>Raw inline HTML.</summary>
    Html,

    /// <summary>An autolink.</summary>
    Autolink,

    /// <summary>Emphasis.</summary>
    Emphasis,

    /// <summary>Strong emphasis.</summary>
    Strong,

    /// <summary>GFM strikethrough.</summary>
    Strikethrough,

    /// <summary>A link.</summary>
    Link,

    /// <summary>An image.</summary>
    Image,
}

/// <summary>
/// A node of the scratch tree the inline parser works on: a doubly linked tree, so that wrapping a run of siblings
/// into emphasis or a link costs time proportional to the run and unlinking a delimiter is constant time. The finished
/// tree is converted into <see cref="InlineNode"/> instances.
/// </summary>
internal sealed class InlineItem
{
    public InlineItem(InlineItemKind kind, int start, int end)
    {
        Kind = kind;
        Start = start;
        End = end;
    }

    /// <summary>Gets the kind.</summary>
    public InlineItemKind Kind { get; }

    /// <summary>Gets or sets the offset of the first source character in the inline text.</summary>
    public int Start { get; set; }

    /// <summary>Gets or sets the offset after the last source character.</summary>
    public int End { get; set; }

    /// <summary>Gets or sets the literal of text, code and HTML; <see langword="null"/> for text means the source characters <c>[Start, End)</c>.</summary>
    public string? Literal { get; set; }

    /// <summary>Gets or sets the destination of a link, image or autolink.</summary>
    public string? Destination { get; set; }

    /// <summary>Gets or sets the title of a link or image.</summary>
    public string? Title { get; set; }

    /// <summary>Gets or sets the kind of an autolink.</summary>
    public AutolinkKind AutolinkKind { get; set; }

    public InlineItem? Parent { get; private set; }

    public InlineItem? FirstChild { get; private set; }

    public InlineItem? LastChild { get; private set; }

    public InlineItem? Previous { get; private set; }

    public InlineItem? Next { get; private set; }

    /// <summary>Moves the items strictly between two siblings into an empty container.</summary>
    /// <param name="after">The sibling before the run.</param>
    /// <param name="before">The sibling after the run.</param>
    /// <param name="container">The new container, which has no children.</param>
    public static void MoveBetween(InlineItem after, InlineItem before, InlineItem container)
    {
        InlineItem? first = after.Next;
        if (first is null || ReferenceEquals(first, before))
        {
            return;
        }

        InlineItem last = before.Previous!;
        after.Next = before;
        before.Previous = after;
        first.Previous = null;
        last.Next = null;
        container.Adopt(first, last);
    }

    /// <summary>Moves every sibling after an item, to the end of the parent, into an empty container.</summary>
    /// <param name="after">The item; it keeps its place.</param>
    /// <param name="container">The new container, which has no children.</param>
    public static void MoveAfter(InlineItem after, InlineItem container)
    {
        InlineItem? first = after.Next;
        if (first is null)
        {
            return;
        }

        InlineItem parent = after.Parent!;
        InlineItem last = parent.LastChild!;
        after.Next = null;
        parent.LastChild = after;
        first.Previous = null;
        container.Adopt(first, last);
    }

    /// <summary>Adds a child after the last one.</summary>
    /// <param name="child">The child, which has no parent.</param>
    public void AppendChild(InlineItem child)
    {
        child.Parent = this;
        child.Previous = LastChild;
        child.Next = null;
        if (LastChild is null)
        {
            FirstChild = child;
        }
        else
        {
            LastChild.Next = child;
        }

        LastChild = child;
    }

    /// <summary>Inserts a sibling directly after this item.</summary>
    /// <param name="sibling">The new sibling, which has no parent.</param>
    public void InsertAfter(InlineItem sibling)
    {
        InlineItem parent = Parent!;
        sibling.Parent = parent;
        sibling.Previous = this;
        sibling.Next = Next;
        if (Next is null)
        {
            parent.LastChild = sibling;
        }
        else
        {
            Next.Previous = sibling;
        }

        Next = sibling;
    }

    /// <summary>Inserts a sibling directly before this item.</summary>
    /// <param name="sibling">The new sibling, which has no parent.</param>
    public void InsertBefore(InlineItem sibling)
    {
        InlineItem parent = Parent!;
        sibling.Parent = parent;
        sibling.Next = this;
        sibling.Previous = Previous;
        if (Previous is null)
        {
            parent.FirstChild = sibling;
        }
        else
        {
            Previous.Next = sibling;
        }

        Previous = sibling;
    }

    /// <summary>Removes the item from its parent.</summary>
    public void Unlink()
    {
        InlineItem? parent = Parent;
        if (parent is null)
        {
            return;
        }

        if (Previous is null)
        {
            parent.FirstChild = Next;
        }
        else
        {
            Previous.Next = Next;
        }

        if (Next is null)
        {
            parent.LastChild = Previous;
        }
        else
        {
            Next.Previous = Previous;
        }

        Parent = null;
        Previous = null;
        Next = null;
    }

    private void Adopt(InlineItem first, InlineItem last)
    {
        FirstChild = first;
        LastChild = last;
        for (InlineItem? item = first; item is not null; item = item.Next)
        {
            item.Parent = this;
        }
    }
}

/// <summary>
/// The second phase of the CommonMark parsing strategy (CommonMark 0.31.2, chapter 6 and the appendix "A parsing
/// strategy"): it reads the raw text of a paragraph, heading or table cell left to right and builds its inline tree
/// (code spans, emphasis with the delimiter-run algorithm, links and images, autolinks, raw HTML, escapes, entity
/// and numeric character references, line breaks, and GFM strikethrough when enabled).
/// </summary>
/// <remarks>
/// <para>
/// The parser never recurses. Every construct is recognized by a scan whose length is bounded, or whose result is
/// remembered so that the same stretch of text is not scanned again: closing backtick runs, the ends of HTML
/// comments, processing instructions, declarations, CDATA sections and quoted attribute values. Link destinations
/// nest at most 32 parentheses deep and link labels are at most 999 characters long, as the specification allows.
/// Together with the bounded delimiter search of <see cref="DelimiterStack"/>, inline parsing is linear in the length
/// of the text for the pathological inputs of the reference implementations (deep brackets, many unmatched
/// delimiters, long backtick runs, unclosed comments).
/// </para>
/// <para>
/// Every node gets the <see cref="SourceSpan"/> of the characters it was read from, mapped through
/// <see cref="RawInlineContent.TryGetPosition"/>. Adjacent text is merged into one <see cref="TextNode"/>.
/// </para>
/// </remarks>
internal sealed partial class InlineParser
{
    private const int MaxLinkLabelLength = 999;
    private const int MaxDestinationParentheses = 32;

    private const int SearchComment = 0;
    private const int SearchProcessingInstruction = 1;
    private const int SearchDeclaration = 2;
    private const int SearchCData = 3;
    private const int SearchDoubleQuote = 4;
    private const int SearchSingleQuote = 5;
    private const int SearchCount = 6;


    // The characters that may start a construct; text runs stop before them. 'w' and ':' start GFM extended
    // www and URL autolinks, '~' strikethrough.
    private static readonly SearchValues<char> s_special = SearchValues.Create("\n\\`*_[]!<&");
    private static readonly SearchValues<char> s_specialStrikethrough = SearchValues.Create("\n\\`*_[]!<&~");
    private static readonly SearchValues<char> s_specialAutolinks = SearchValues.Create("\n\\`*_[]!<&w:");
    private static readonly SearchValues<char> s_specialAll = SearchValues.Create("\n\\`*_[]!<&~w:");
    private static readonly SearchValues<char> s_specialMath = SearchValues.Create("\n\\`*_[]!<&~w:$");

    private readonly MarkdownLimits _limits;
    private readonly DiagnosticsReporter _diagnostics;
    private readonly RawInlineContent _raw;
    private readonly string _subject;
    private readonly LinkReferenceMap _references;
    private readonly bool _strikethrough;
    private readonly bool _extendedAutolinks;
    private readonly bool _math;
    private readonly SearchValues<char> _specialCharacters;
    private readonly DelimiterStack _stack = new();
    private readonly InlineItem _root;
    private readonly int _start;
    private readonly int _end;
    private readonly (int From, int Found)[] _searches = new (int, int)[SearchCount];

    private Dictionary<int, int>? _backtickRuns;
    private bool _backticksScanned;
    private int _pos;

    private InlineParser(
        RawInlineContent raw,
        LinkReferenceMap references,
        InlineExtensions extensions,
        MarkdownLimits limits,
        DiagnosticsReporter diagnostics)
    {
        _limits = limits;
        _diagnostics = diagnostics;
        _raw = raw;
        _subject = raw.Text;
        _references = references;
        _strikethrough = (extensions & InlineExtensions.Strikethrough) != 0;
        _extendedAutolinks = (extensions & InlineExtensions.ExtendedAutolinks) != 0;
        _math = (extensions & InlineExtensions.InlineMath) != 0;
        _specialCharacters = _math ? s_specialMath : SpecialCharacters(_strikethrough, _extendedAutolinks);

        int start = 0;
        int end = _subject.Length;
        while (start < end && IsTrimmable(_subject[start]))
        {
            start++;
        }

        while (end > start && IsTrimmable(_subject[end - 1]))
        {
            end--;
        }

        _start = start;
        _end = end;
        _pos = start;
        _root = new InlineItem(InlineItemKind.Root, start, end);
        for (int i = 0; i < SearchCount; i++)
        {
            _searches[i] = (-1, -1);
        }
    }

    /// <summary>Parses the inline content of every paragraph, heading and table cell of a document.</summary>
    /// <param name="document">The document the block parser built.</param>
    /// <param name="references">The link reference definitions of the document.</param>
    /// <param name="extensions">The GFM inline extensions to recognize.</param>
    /// <param name="limits">The limits, or <see langword="null"/> for <see cref="MarkdownLimits.Default"/>.</param>
    /// <param name="diagnostics">The reporter that receives PS0511 before a limit exception is thrown, or <see langword="null"/> for a reporter of default options.</param>
    /// <exception cref="ResourceLimitExceededException">Inline containers nest deeper than <see cref="MarkdownLimits.MaxInlineDepth"/>.</exception>
    public static void ParseDocument(
        DocumentNode document,
        LinkReferenceMap references,
        InlineExtensions extensions,
        MarkdownLimits? limits = null,
        DiagnosticsReporter? diagnostics = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(references);
        limits ??= MarkdownLimits.Default;
        diagnostics ??= DiagnosticsOptions.Default.CreateReporter();
        List<InlineContentBlockNode> blocks = [];
        foreach (MarkdownNode node in document.DescendantsAndSelf())
        {
            if (node is InlineContentBlockNode block)
            {
                blocks.Add(block);
            }
        }

        foreach (InlineContentBlockNode block in blocks)
        {
            Parse(block, references, extensions, limits, diagnostics);
        }
    }

    /// <summary>
    /// Parses the <see cref="InlineContentBlockNode.RawContent"/> of a block and appends the inline nodes after the
    /// children the block already has. A block without raw content is left as it is.
    /// </summary>
    /// <param name="block">The paragraph, heading or table cell.</param>
    /// <param name="references">The link reference definitions of the document.</param>
    /// <param name="extensions">The GFM inline extensions to recognize.</param>
    /// <param name="limits">The limits, or <see langword="null"/> for <see cref="MarkdownLimits.Default"/>.</param>
    /// <param name="diagnostics">The reporter that receives PS0511 before a limit exception is thrown, or <see langword="null"/> for a reporter of default options.</param>
    /// <exception cref="ResourceLimitExceededException">Inline containers nest deeper than <see cref="MarkdownLimits.MaxInlineDepth"/>.</exception>
    public static void Parse(
        InlineContentBlockNode block,
        LinkReferenceMap references,
        InlineExtensions extensions,
        MarkdownLimits? limits = null,
        DiagnosticsReporter? diagnostics = null)
    {
        ArgumentNullException.ThrowIfNull(block);
        ArgumentNullException.ThrowIfNull(references);
        RawInlineContent? raw = block.RawContent;
        if (raw is null || raw.IsEmpty)
        {
            return;
        }

        InlineParser parser = new(
            raw,
            references,
            extensions,
            limits ?? MarkdownLimits.Default,
            diagnostics ?? DiagnosticsOptions.Default.CreateReporter());
        parser.Run();
        parser.Build(block);
    }

    private static SearchValues<char> SpecialCharacters(bool strikethrough, bool extendedAutolinks)
    {
        return strikethrough
            ? extendedAutolinks ? s_specialAll : s_specialStrikethrough
            : extendedAutolinks ? s_specialAutolinks : s_special;
    }

    private static bool IsTrimmable(char c)
    {
        return c is ' ' or '\t' or '\n';
    }

    private static bool IsSpaceOrTab(char c)
    {
        return c is ' ' or '\t';
    }

    private static bool IsUnicodeWhitespace(Rune rune)
    {
        return rune.Value is '\t' or '\n' or '\f' or '\r'
            || Rune.GetUnicodeCategory(rune) == System.Globalization.UnicodeCategory.SpaceSeparator;
    }

    private static bool IsUnicodePunctuation(Rune rune)
    {
        switch (Rune.GetUnicodeCategory(rune))
        {
            case System.Globalization.UnicodeCategory.ConnectorPunctuation:
            case System.Globalization.UnicodeCategory.DashPunctuation:
            case System.Globalization.UnicodeCategory.OpenPunctuation:
            case System.Globalization.UnicodeCategory.ClosePunctuation:
            case System.Globalization.UnicodeCategory.InitialQuotePunctuation:
            case System.Globalization.UnicodeCategory.FinalQuotePunctuation:
            case System.Globalization.UnicodeCategory.OtherPunctuation:
            case System.Globalization.UnicodeCategory.MathSymbol:
            case System.Globalization.UnicodeCategory.CurrencySymbol:
            case System.Globalization.UnicodeCategory.ModifierSymbol:
            case System.Globalization.UnicodeCategory.OtherSymbol:
                return true;
            default:
                return false;
        }
    }

    private void Run()
    {
        while (_pos < _end)
        {
            char c = _subject[_pos];
            bool handled = c switch
            {
                '\n' => ParseNewline(),
                '\\' => ParseBackslash(),
                '`' => ParseBackticks(),
                '*' or '_' => HandleDelimiters(c),
                '~' when _strikethrough => HandleDelimiters(c),
                'w' when _extendedAutolinks => ParseExtendedWww() || ParseString(),
                ':' when _extendedAutolinks => ParseExtendedUrl() || ParseString(),
                '$' when _math => ParseMath(),
                '[' => ParseOpenBracket(),
                '!' => ParseBang(),
                ']' => ParseCloseBracket(),
                '<' => ParseAutolink() || ParseHtmlTag(),
                '&' => ParseEntity(),
                _ => ParseString(),
            };

            if (!handled)
            {
                AppendText(_pos, _pos + 1, null);
                _pos++;
            }
        }

        _stack.ProcessEmphasis(null);
        if (_extendedAutolinks)
        {
            LinkEmailAddresses();
        }
    }

    private InlineItem Append(InlineItemKind kind, int start, int end)
    {
        InlineItem item = new(kind, start, end);
        _root.AppendChild(item);
        return item;
    }

    private InlineItem AppendText(int start, int end, string? literal)
    {
        InlineItem item = Append(InlineItemKind.Text, start, end);
        item.Literal = literal;
        return item;
    }

    /// <summary>Text up to the next character that may start a construct. Trailing spaces before a line ending are dropped.</summary>
    private bool ParseString()
    {
        int start = _pos;
        int next = _subject.AsSpan(start + 1, _end - start - 1).IndexOfAny(_specialCharacters);
        int end = next < 0 ? _end : start + 1 + next;
        _pos = end;
        if (end < _end && _subject[end] == '\n')
        {
            while (end > start && IsSpaceOrTab(_subject[end - 1]))
            {
                end--;
            }
        }

        if (end > start)
        {
            AppendText(start, end, null);
        }

        return true;
    }

    /// <summary>A line ending: a hard break after two or more spaces, otherwise a soft break (section 6.7).</summary>
    private bool ParseNewline()
    {
        int newline = _pos;
        _pos++;
        if (newline - _start >= 2 && _subject[newline - 1] == ' ' && _subject[newline - 2] == ' ')
        {
            int start = newline - 2;
            while (start > _start && _subject[start - 1] == ' ')
            {
                start--;
            }

            Append(InlineItemKind.HardBreak, start, newline + 1);
        }
        else
        {
            Append(InlineItemKind.SoftBreak, newline, newline + 1);
        }

        SkipSpacesAndTabs();
        return true;
    }

    private void SkipSpacesAndTabs()
    {
        while (_pos < _end && IsSpaceOrTab(_subject[_pos]))
        {
            _pos++;
        }
    }

    /// <summary>A backslash: an escaped punctuation character, a hard break before a line ending, or a literal backslash (section 2.4).</summary>
    private bool ParseBackslash()
    {
        int start = _pos;
        _pos++;
        if (_pos < _end && _subject[_pos] == '\n')
        {
            _pos++;
            Append(InlineItemKind.HardBreak, start, _pos);
            SkipSpacesAndTabs();
        }
        else if (_pos < _end && CharacterReferences.IsEscapable(_subject[_pos]))
        {
            AppendText(start, _pos + 1, _subject.Substring(_pos, 1));
            _pos++;
        }
        else
        {
            AppendText(start, start + 1, null);
        }

        return true;
    }

    /// <summary>A code span (section 6.1), or the backtick string as text when no closing string of the same length follows.</summary>
    private bool ParseBackticks()
    {
        int start = _pos;
        int afterOpen = start;
        while (afterOpen < _end && _subject[afterOpen] == '`')
        {
            afterOpen++;
        }

        int ticks = afterOpen - start;
        _pos = afterOpen;
        _backtickRuns ??= [];

        // After one search reached the end of the text, the last run of each length is known: a missing length
        // fails at once.
        bool mayClose = !_backticksScanned || (_backtickRuns.TryGetValue(ticks, out int lastRun) && lastRun >= afterOpen);
        int i = afterOpen;
        while (mayClose)
        {
            int found = _subject.AsSpan(i, _end - i).IndexOf('`');
            if (found < 0)
            {
                break;
            }

            int runStart = i + found;
            int runEnd = runStart;
            while (runEnd < _end && _subject[runEnd] == '`')
            {
                runEnd++;
            }

            _backtickRuns[runEnd - runStart] = runStart;
            if (runEnd - runStart == ticks)
            {
                Append(InlineItemKind.Code, start, runEnd).Literal = CodeSpanContent(afterOpen, runStart);
                _pos = runEnd;
                return true;
            }

            i = runEnd;
        }

        if (mayClose)
        {
            _backticksScanned = true;
        }

        AppendText(start, afterOpen, null);
        return true;
    }

    /// <summary>
    /// A formula: a dollar sign with no white space behind it, up to the next one with no white space before it and no digit behind it, so that prices stay text. GitHub also has backticks inside the dollar signs.
    /// </summary>
    private bool ParseMath()
    {
        int start = _pos;
        int open = start + 1;
        if (open >= _end || _subject[open] == '$')
        {
            // Two or more dollar signs in text are text.
            while (open < _end && _subject[open] == '$')
            {
                open++;
            }

            AppendText(start, open, null);
            _pos = open;
            return true;
        }

        if (char.IsWhiteSpace(_subject[open]))
        {
            return false;
        }

        // Only the next dollar sign can close, so a text with many of them is read once.
        int close = open;
        while (close < _end && _subject[close] != '$')
        {
            close += _subject[close] == '\\' ? 2 : 1;
        }

        if (close >= _end || char.IsWhiteSpace(_subject[close - 1]) || (close + 1 < _end && (char.IsAsciiDigit(_subject[close + 1]) || _subject[close + 1] == '$')))
        {
            return false;
        }

        string literal = _subject[open..close].Replace('\n', ' ');
        if (literal.Length > 2 && literal[0] == '`' && literal[^1] == '`')
        {
            literal = literal.Trim('`');
        }

        Append(InlineItemKind.Math, start, close + 1).Literal = literal;
        _pos = close + 1;
        return true;
    }

    private string CodeSpanContent(int start, int end)
    {
        string content = _subject.Substring(start, end - start).Replace('\n', ' ');
        if (content.Length >= 2 && content[0] == ' ' && content[^1] == ' ' && content.AsSpan().ContainsAnyExcept(' '))
        {
            content = content[1..^1];
        }

        return content;
    }

    /// <summary>A run of <c>*</c>, <c>_</c> or <c>~</c>: text that goes on the delimiter stack when it can open or close (section 6.2).</summary>
    private bool HandleDelimiters(char c)
    {
        int start = _pos;
        int end = start;
        while (end < _end && _subject[end] == c)
        {
            end++;
        }

        int count = end - start;
        _pos = end;
        InlineItem node = AppendText(start, end, null);
        if (c == '~' && count > 2)
        {
            // GFM strikethrough uses runs of one or two tildes; a longer run is text.
            return true;
        }

        Rune before = start > _start ? RuneBefore(start) : new Rune('\n');
        Rune after = end < _end ? RuneAt(end) : new Rune('\n');
        bool afterIsWhitespace = IsUnicodeWhitespace(after);
        bool afterIsPunctuation = IsUnicodePunctuation(after);
        bool beforeIsWhitespace = IsUnicodeWhitespace(before);
        bool beforeIsPunctuation = IsUnicodePunctuation(before);
        bool leftFlanking = !afterIsWhitespace && (!afterIsPunctuation || beforeIsWhitespace || beforeIsPunctuation);
        bool rightFlanking = !beforeIsWhitespace && (!beforeIsPunctuation || afterIsWhitespace || afterIsPunctuation);
        bool canOpen;
        bool canClose;
        if (c == '_')
        {
            canOpen = leftFlanking && (!rightFlanking || beforeIsPunctuation);
            canClose = rightFlanking && (!leftFlanking || afterIsPunctuation);
        }
        else
        {
            canOpen = leftFlanking;
            canClose = rightFlanking;
        }

        if (canOpen || canClose)
        {
            _stack.Push(new Delimiter(c, count, canOpen, canClose, node));
        }

        return true;
    }

    private Rune RuneBefore(int index)
    {
        return Rune.DecodeLastFromUtf16(_subject.AsSpan(_start, index - _start), out Rune rune, out _) == OperationStatus.Done
            ? rune
            : Rune.ReplacementChar;
    }

    private Rune RuneAt(int index)
    {
        return Rune.DecodeFromUtf16(_subject.AsSpan(index, _end - index), out Rune rune, out _) == OperationStatus.Done
            ? rune
            : Rune.ReplacementChar;
    }

    private bool ParseOpenBracket()
    {
        int start = _pos;
        _pos++;
        InlineItem node = AppendText(start, _pos, null);
        _stack.PushBracket(node, _pos, isImage: false);
        return true;
    }

    private bool ParseBang()
    {
        int start = _pos;
        if (start + 1 < _end && _subject[start + 1] == '[')
        {
            _pos += 2;
            InlineItem node = AppendText(start, _pos, null);
            _stack.PushBracket(node, _pos, isImage: true);
            return true;
        }

        return false;
    }

    /// <summary>
    /// A <c>]</c>: closes the top bracket as an inline link or image, or a full, collapsed or shortcut reference,
    /// and processes the emphasis of the link text (sections 6.3 and 6.4, and the appendix "look for link or image").
    /// </summary>
    private bool ParseCloseBracket()
    {
        int closePos = _pos;
        _pos++;
        Bracket? opener = _stack.TopBracket;
        if (opener is null)
        {
            AppendText(closePos, _pos, null);
            return true;
        }

        if (!_stack.IsActive(opener))
        {
            AppendText(closePos, _pos, null);
            _stack.PopBracket();
            return true;
        }

        int afterBracket = _pos;
        bool matched = false;
        string? destination = null;
        string? title = null;

        // Inline link: ( destination title ).
        if (_pos < _end && _subject[_pos] == '(')
        {
            _pos++;
            SkipSpacesAndOneLineEnding();
            if (TryParseLinkDestination(out destination))
            {
                int afterDestination = _pos;
                SkipSpacesAndOneLineEnding();
                if (_pos > afterDestination && TryParseLinkTitle(out title))
                {
                    SkipSpacesAndOneLineEnding();
                }

                if (_pos < _end && _subject[_pos] == ')')
                {
                    _pos++;
                    matched = true;
                }
            }

            if (!matched)
            {
                _pos = afterBracket;
                destination = null;
                title = null;
            }
        }

        // Reference link: full [label], collapsed [] or shortcut.
        if (!matched)
        {
            int labelLength = ParseLinkLabel();
            int labelStart = -1;
            int labelEnd = -1;
            if (labelLength > 2)
            {
                labelStart = afterBracket + 1;
                labelEnd = afterBracket + labelLength - 1;
            }
            else if (!opener.BracketAfter && IsValidLabel(opener.LabelStart, closePos))
            {
                labelStart = opener.LabelStart;
                labelEnd = closePos;
            }

            if (labelLength == 0)
            {
                _pos = afterBracket;
            }

            if (labelStart >= 0
                && _references.TryGetDefinition(_subject.Substring(labelStart, labelEnd - labelStart), out LinkReferenceDefinitionNode definition))
            {
                destination = definition.Destination;
                title = definition.Title;
                matched = true;
            }
        }

        if (!matched)
        {
            _stack.PopBracket();
            _pos = afterBracket;
            AppendText(closePos, afterBracket, null);
            return true;
        }

        InlineItem link = new(opener.IsImage ? InlineItemKind.Image : InlineItemKind.Link, opener.Node.Start, _pos)
        {
            Destination = destination,
            Title = title,
        };
        InlineItem.MoveAfter(opener.Node, link);
        _root.AppendChild(link);
        _stack.ProcessEmphasis(opener.PreviousDelimiter);
        _stack.PopBracket();
        opener.Node.Unlink();
        if (!opener.IsImage)
        {
            // Links cannot contain links: the link openers before this one can no longer match.
            _stack.DeactivateLinkOpeners();
        }

        return true;
    }

    private void SkipSpacesAndOneLineEnding()
    {
        SkipSpacesAndTabs();
        if (_pos < _end && _subject[_pos] == '\n')
        {
            _pos++;
            SkipSpacesAndTabs();
        }
    }

    /// <summary>Reads a link label <c>[...]</c> at the position: at most 999 characters, no unescaped brackets.</summary>
    /// <returns>The length including both brackets, or 0 when there is none (the position is unchanged then).</returns>
    private int ParseLinkLabel()
    {
        int start = _pos;
        if (start >= _end || _subject[start] != '[')
        {
            return 0;
        }

        int i = start + 1;
        int limit = Math.Min(_end, i + MaxLinkLabelLength);
        while (i < limit)
        {
            char c = _subject[i];
            if (c == '\\' && i + 1 < _end)
            {
                i += 2;
            }
            else if (c == '[')
            {
                return 0;
            }
            else if (c == ']')
            {
                _pos = i + 1;
                return i + 1 - start;
            }
            else
            {
                i++;
            }
        }

        if (i == limit && i < _end && _subject[i] == ']' && i - start - 1 <= MaxLinkLabelLength)
        {
            _pos = i + 1;
            return i + 1 - start;
        }

        return 0;
    }

    /// <summary>Tells whether the link text of a collapsed or shortcut reference can be a label.</summary>
    private bool IsValidLabel(int start, int end)
    {
        if (end - start > MaxLinkLabelLength)
        {
            return false;
        }

        for (int i = start; i < end; i++)
        {
            char c = _subject[i];
            if (c == '\\' && i + 1 < end)
            {
                i++;
            }
            else if (c is '[' or ']')
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Reads a link destination: <c>&lt;...&gt;</c>, or a run without spaces and controls with balanced parentheses.</summary>
    private bool TryParseLinkDestination(out string? destination)
    {
        destination = null;
        int start = _pos;
        if (start >= _end)
        {
            return false;
        }

        if (_subject[start] == '<')
        {
            int j = start + 1;
            while (j < _end)
            {
                char c = _subject[j];
                if (c == '\\' && j + 1 < _end && _subject[j + 1] != '\n')
                {
                    j += 2;
                }
                else if (c is '<' or '\n')
                {
                    return false;
                }
                else if (c == '>')
                {
                    destination = CharacterReferences.Resolve(_subject.Substring(start + 1, j - start - 1));
                    _pos = j + 1;
                    return true;
                }
                else
                {
                    j++;
                }
            }

            return false;
        }

        int k = start;
        int depth = 0;
        while (k < _end)
        {
            char c = _subject[k];
            if (c == '\\' && k + 1 < _end && CharacterReferences.IsEscapable(_subject[k + 1]))
            {
                k += 2;
            }
            else if (c == '(')
            {
                depth++;
                if (depth > MaxDestinationParentheses)
                {
                    return false;
                }

                k++;
            }
            else if (c == ')')
            {
                if (depth == 0)
                {
                    break;
                }

                depth--;
                k++;
            }
            else if (c <= ' ' || c == '\u007F')
            {
                break;
            }
            else
            {
                k++;
            }
        }

        if (depth != 0 || (k == start && (k >= _end || _subject[k] != ')')))
        {
            return false;
        }

        destination = CharacterReferences.Resolve(_subject.Substring(start, k - start));
        _pos = k;
        return true;
    }

    /// <summary>Reads a link title in double quotes, single quotes or parentheses.</summary>
    private bool TryParseLinkTitle(out string? title)
    {
        title = null;
        int start = _pos;
        if (start >= _end)
        {
            return false;
        }

        char open = _subject[start];
        char close = open switch
        {
            '"' => '"',
            '\'' => '\'',
            '(' => ')',
            _ => '\0',
        };
        if (close == '\0')
        {
            return false;
        }

        int j = start + 1;
        while (j < _end)
        {
            char c = _subject[j];
            if (c == '\\' && j + 1 < _end)
            {
                j += 2;
            }
            else if (c == close)
            {
                title = CharacterReferences.Resolve(_subject.Substring(start + 1, j - start - 1));
                _pos = j + 1;
                return true;
            }
            else if (open == '(' && c == '(')
            {
                return false;
            }
            else
            {
                j++;
            }
        }

        return false;
    }

    /// <summary>A URI autolink or an e-mail autolink in angle brackets (section 6.5).</summary>
    private bool ParseAutolink()
    {
        int start = _pos;
        int end = ScanUriAutolink(start + 1);
        bool email = false;
        if (end < 0)
        {
            end = ScanEmailAutolink(start + 1);
            email = true;
        }

        if (end < 0)
        {
            return false;
        }

        string text = _subject.Substring(start + 1, end - start - 2);
        InlineItem item = Append(InlineItemKind.Autolink, start, end);
        item.AutolinkKind = email ? AutolinkKind.Email : AutolinkKind.Uri;
        item.Destination = email ? "mailto:" + text : text;
        item.Literal = text;
        _pos = end;
        return true;
    }

    /// <summary>Scans <c>scheme:rest&gt;</c>; returns the offset after the <c>&gt;</c> or -1.</summary>
    private int ScanUriAutolink(int i)
    {
        int schemeStart = i;
        if (i >= _end || !char.IsAsciiLetter(_subject[i]))
        {
            return -1;
        }

        i++;
        while (i < _end && i - schemeStart <= 32 && (char.IsAsciiLetterOrDigit(_subject[i]) || _subject[i] is '+' or '.' or '-'))
        {
            i++;
        }

        int schemeLength = i - schemeStart;
        if (schemeLength is < 2 or > 32 || i >= _end || _subject[i] != ':')
        {
            return -1;
        }

        i++;
        while (i < _end)
        {
            char c = _subject[i];
            if (c == '>')
            {
                return i + 1;
            }

            if (c is '<' or <= ' ' or '\u007F')
            {
                return -1;
            }

            i++;
        }

        return -1;
    }

    /// <summary>Scans <c>local@domain&gt;</c> as the specification's e-mail address pattern; returns the offset after the <c>&gt;</c> or -1.</summary>
    private int ScanEmailAutolink(int i)
    {
        int localStart = i;
        while (i < _end && (char.IsAsciiLetterOrDigit(_subject[i]) || ".!#$%&'*+/=?^_`{|}~-".Contains(_subject[i], StringComparison.Ordinal)))
        {
            i++;
        }

        if (i == localStart || i >= _end || _subject[i] != '@')
        {
            return -1;
        }

        i++;
        while (true)
        {
            // A label: a letter or digit, then up to 61 letters, digits or hyphens, ending with a letter or digit.
            int labelStart = i;
            if (i >= _end || !char.IsAsciiLetterOrDigit(_subject[i]))
            {
                return -1;
            }

            while (i < _end && i - labelStart < 63 && (char.IsAsciiLetterOrDigit(_subject[i]) || _subject[i] == '-'))
            {
                i++;
            }

            if (_subject[i - 1] == '-')
            {
                return -1;
            }

            if (i < _end && _subject[i] == '.')
            {
                i++;
                continue;
            }

            return i < _end && _subject[i] == '>' ? i + 1 : -1;
        }
    }

    /// <summary>Raw HTML (section 6.6): an open tag, a closing tag, a comment, a processing instruction, a declaration or a CDATA section.</summary>
    private bool ParseHtmlTag()
    {
        int start = _pos;
        int i = start + 1;
        if (i >= _end)
        {
            return false;
        }

        char c = _subject[i];
        int end;
        if (char.IsAsciiLetter(c))
        {
            end = ScanOpenTag(i);
        }
        else if (c == '/')
        {
            end = ScanClosingTag(i + 1);
        }
        else if (c == '?')
        {
            end = FindEnd(SearchProcessingInstruction, "?>", i + 1);
        }
        else if (c == '!')
        {
            end = ScanMarkupDeclaration(i + 1);
        }
        else
        {
            end = -1;
        }

        if (end < 0)
        {
            return false;
        }

        Append(InlineItemKind.Html, start, end).Literal = _subject.Substring(start, end - start);
        _pos = end;
        return true;
    }

    private int ScanOpenTag(int i)
    {
        int j = ScanTagName(i);
        while (true)
        {
            int afterSpace = SkipHtmlWhitespace(j);
            if (afterSpace == j || afterSpace >= _end || !IsAttributeNameStart(_subject[afterSpace]))
            {
                j = afterSpace;
                break;
            }

            j = afterSpace + 1;
            while (j < _end && IsAttributeNameCharacter(_subject[j]))
            {
                j++;
            }

            int k = SkipHtmlWhitespace(j);
            if (k < _end && _subject[k] == '=')
            {
                int valueEnd = ScanAttributeValue(SkipHtmlWhitespace(k + 1));
                if (valueEnd < 0)
                {
                    return -1;
                }

                j = valueEnd;
            }
        }

        if (j < _end && _subject[j] == '/')
        {
            j++;
        }

        return j < _end && _subject[j] == '>' ? j + 1 : -1;
    }

    private int ScanClosingTag(int i)
    {
        if (i >= _end || !char.IsAsciiLetter(_subject[i]))
        {
            return -1;
        }

        int j = SkipHtmlWhitespace(ScanTagName(i));
        return j < _end && _subject[j] == '>' ? j + 1 : -1;
    }

    private int ScanTagName(int i)
    {
        int j = i + 1;
        while (j < _end && (char.IsAsciiLetterOrDigit(_subject[j]) || _subject[j] == '-'))
        {
            j++;
        }

        return j;
    }

    private int ScanAttributeValue(int k)
    {
        if (k >= _end)
        {
            return -1;
        }

        char c = _subject[k];
        if (c == '"')
        {
            return FindEnd(SearchDoubleQuote, "\"", k + 1);
        }

        if (c == '\'')
        {
            return FindEnd(SearchSingleQuote, "'", k + 1);
        }

        int j = k;
        while (j < _end && _subject[j] > ' ' && _subject[j] is not ('"' or '\'' or '=' or '<' or '>' or '`'))
        {
            j++;
        }

        return j > k ? j : -1;
    }

    /// <summary>After <c>&lt;!</c>: a comment, a CDATA section or a declaration.</summary>
    private int ScanMarkupDeclaration(int i)
    {
        ReadOnlySpan<char> rest = _subject.AsSpan(i, _end - i);
        if (rest.StartsWith("--", StringComparison.Ordinal))
        {
            // <!-->, <!---> and <!-- ... --> (0.31.2).
            int k = i + 2;
            if (k < _end && _subject[k] == '>')
            {
                return k + 1;
            }

            if (k + 1 < _end && _subject[k] == '-' && _subject[k + 1] == '>')
            {
                return k + 2;
            }

            return FindEnd(SearchComment, "-->", k);
        }

        if (rest.StartsWith("[CDATA[", StringComparison.Ordinal))
        {
            return FindEnd(SearchCData, "]]>", i + 7);
        }

        if (i < _end && char.IsAsciiLetter(_subject[i]))
        {
            return FindEnd(SearchDeclaration, ">", i + 1);
        }

        return -1;
    }

    private int SkipHtmlWhitespace(int i)
    {
        // Spaces, tabs and line endings; a paragraph has no blank line, so this is at most one line ending.
        while (i < _end && IsTrimmable(_subject[i]))
        {
            i++;
        }

        return i;
    }

    private static bool IsAttributeNameStart(char c)
    {
        return char.IsAsciiLetter(c) || c is '_' or ':';
    }

    private static bool IsAttributeNameCharacter(char c)
    {
        return char.IsAsciiLetterOrDigit(c) || c is '_' or '.' or ':' or '-';
    }

    /// <summary>
    /// Finds the first occurrence of a terminator at or after an offset and returns the offset after it, or -1.
    /// The last search of each kind is remembered: a later search that starts inside the stretch already covered
    /// reuses its answer, so unterminated comments and the like are scanned once, not once per opener.
    /// </summary>
    private int FindEnd(int kind, string terminator, int from)
    {
        if (from > _end)
        {
            return -1;
        }

        (int searchedFrom, int found) = _searches[kind];
        if (searchedFrom < 0 || from < searchedFrom || (found >= 0 && found < from))
        {
            int index = _subject.AsSpan(from, _end - from).IndexOf(terminator, StringComparison.Ordinal);
            found = index < 0 ? -1 : from + index;
            _searches[kind] = (from, found);
        }

        return found < 0 ? -1 : found + terminator.Length;
    }

    /// <summary>An entity or numeric character reference (section 2.5); an <c>&amp;</c> that starts none is text.</summary>
    private bool ParseEntity()
    {
        int start = _pos;
        if (!CharacterReferences.TryReadReference(_subject, start, out string resolved, out int length) || start + length > _end)
        {
            return false;
        }

        AppendText(start, start + length, resolved);
        _pos = start + length;
        return true;
    }

    /// <summary>Converts the scratch tree into inline nodes, appended to the block, without recursion.</summary>
    /// <exception cref="ResourceLimitExceededException">Containers nest deeper than <see cref="MarkdownLimits.MaxInlineDepth"/>.</exception>
    private void Build(InlineContentBlockNode block)
    {
        Stack<(InlineItem? Cursor, MarkdownNode Node)> frames = new();
        frames.Push((_root.FirstChild, block));
        StringBuilder? text = null;
        int depth = 0;
        while (frames.Count > 0)
        {
            (InlineItem? item, MarkdownNode parent) = frames.Pop();
            if (item is null)
            {
                if (frames.Count > 0)
                {
                    AppendTo(frames.Peek().Node, (InlineNode)parent);
                    depth--;
                }

                continue;
            }

            if (item.Kind == InlineItemKind.Text)
            {
                InlineItem last = item;
                string literal;
                if (last.Next is { Kind: InlineItemKind.Text })
                {
                    text ??= new StringBuilder();
                    text.Clear();
                    AppendLiteral(text, item);
                    while (last.Next is { Kind: InlineItemKind.Text } next)
                    {
                        last = next;
                        AppendLiteral(text, last);
                    }

                    literal = text.ToString();
                }
                else
                {
                    literal = item.Literal ?? _subject.Substring(item.Start, item.End - item.Start);
                }

                frames.Push((last.Next, parent));
                if (literal.Length > 0)
                {
                    AppendTo(parent, new TextNode(SpanOf(item.Start, last.End), literal));
                }

                continue;
            }

            frames.Push((item.Next, parent));
            SourceSpan span = SpanOf(item.Start, item.End);
            switch (item.Kind)
            {
                case InlineItemKind.SoftBreak:
                    AppendTo(parent, new SoftBreakNode(span));
                    break;
                case InlineItemKind.HardBreak:
                    AppendTo(parent, new HardBreakNode(span));
                    break;
                case InlineItemKind.Code:
                    AppendTo(parent, new CodeSpanNode(span, item.Literal!));
                    break;
                case InlineItemKind.Math:
                    AppendTo(parent, new MathSpanNode(span, item.Literal!));
                    break;
                case InlineItemKind.Html:
                    AppendTo(parent, new RawHtmlNode(span, item.Literal!));
                    break;
                case InlineItemKind.Autolink:
                    AppendTo(parent, new AutolinkNode(span, item.AutolinkKind, item.Destination!, item.Literal!));
                    break;
                default:
                    // A container: its children first, then it is attached to the parent (see the null cursor above),
                    // so attaching never walks a long chain of ancestors.
                    depth++;
                    if (depth > _limits.MaxInlineDepth)
                    {
                        _diagnostics.ThrowLimitExceeded(
                            new LimitId(MarkdownLimits.InlineDepthLimitName),
                            _limits.MaxInlineDepth,
                            depth,
                            span.IsNone ? null : new DiagnosticLocation(Line: span.StartLine, Column: span.StartColumn));
                    }

                    InlineContainerNode container = item.Kind switch
                    {
                        InlineItemKind.Emphasis => new EmphasisNode(span),
                        InlineItemKind.Strong => new StrongNode(span),
                        InlineItemKind.Strikethrough => new StrikethroughNode(span),
                        InlineItemKind.Link => new LinkNode(span, item.Destination!, item.Title),
                        _ => new ImageNode(span, item.Destination!, item.Title),
                    };
                    frames.Push((item.FirstChild, container));
                    break;
            }
        }
    }

    private void AppendLiteral(StringBuilder builder, InlineItem item)
    {
        if (item.Literal is not null)
        {
            builder.Append(item.Literal);
        }
        else
        {
            builder.Append(_subject, item.Start, item.End - item.Start);
        }
    }

    private static void AppendTo(MarkdownNode parent, InlineNode child)
    {
        if (parent is InlineContainerNode container)
        {
            container.Append(child);
        }
        else
        {
            ((InlineContentBlockNode)parent).Append(child);
        }
    }

    private SourceSpan SpanOf(int start, int end)
    {
        if (!_raw.TryGetPosition(start, out int startLine, out int startColumn))
        {
            return SourceSpan.None;
        }

        int last = end > start ? end - 1 : start;
        if (!_raw.TryGetPosition(last, out int endLine, out int endColumn)
            || endLine < startLine
            || (endLine == startLine && endColumn < startColumn))
        {
            endLine = startLine;
            endColumn = startColumn;
        }

        return new SourceSpan(startLine, startColumn, endLine, endColumn);
    }
}
