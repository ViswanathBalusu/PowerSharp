// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Import.Markdown.Syntax;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Import.Markdown.Parsing;

/// <summary>The result of the block phase: the block tree and the link reference definitions for the inline phase.</summary>
internal sealed class BlockParseResult
{
    internal BlockParseResult(DocumentNode document, LinkReferenceMap references)
    {
        Document = document;
        References = references;
    }

    /// <summary>
    /// Gets the document. Paragraphs, headings and table cells carry their source text in
    /// <see cref="InlineContentBlockNode.RawContent"/> and have no inline children yet, except the
    /// <see cref="TaskListMarkerNode"/> of a task list item. <see cref="MarkdownParser.Parse"/> runs the inline phase,
    /// which adds the inline children.
    /// </summary>
    public DocumentNode Document { get; }

    /// <summary>Gets the link reference definitions of the document, by normalized label.</summary>
    public LinkReferenceMap References { get; }
}

/// <summary>
/// The first phase of the CommonMark parsing strategy (appendix "A parsing strategy" of CommonMark 0.31.2): it reads
/// the source line by line, keeps a chain of open blocks, matches the container prefixes of each line (block quote
/// markers, list item indentation), opens new blocks, and adds the rest of the line to the open leaf block, or to
/// the open paragraph as a lazy continuation line. Closed blocks become the nodes of the tree, and the text of
/// paragraphs, headings and table cells is left in <see cref="InlineContentBlockNode.RawContent"/> for phase 2.
/// </summary>
/// <remarks>
/// <para>
/// GFM tables are recognized here too, as the specification of the GFM extension defines them at block level,
/// and task list markers are split off the first paragraph of a list item.
/// </para>
/// <para>
/// The parser never recurses; every loop over blocks walks parent and sibling links. Each line costs time linear
/// in its length plus the number of open containers (at most <see cref="MarkdownLimits.MaxBlockDepth"/>),
/// and each block is closed once, so the whole source is parsed in linear time. The one extra cost is a list
/// finalization, which visits each block of the list a bounded number of times.
/// </para>
/// <para>
/// Source positions: a block starts at its first marker or content character and ends at the last non-whitespace
/// character of the last non-blank line it contains. A line is blank when it holds only spaces and tabs.
/// </para>
/// </remarks>
internal sealed partial class BlockParser
{
    private const int CodeIndent = 4;

    private readonly MarkdownLimits _limits;
    private readonly DiagnosticsReporter _diagnostics;
    private readonly bool _math;
    private readonly LineReader _reader;
    private readonly string _text;
    private readonly LinkReferenceMap _references = new();
    private readonly BlockState _document;
    private readonly List<CellRange> _cells = [];

    private BlockState _tip;
    private BlockState _oldTip;
    private BlockState _lastMatched;
    private bool _allClosed;

    private int _lineNumber;
    private int _lineStart;
    private int _lineLength;
    private int _lineEndColumn;
    private bool _lineIsBlank;
    private int _lastLineNumber;
    private int _lastLineLength;

    private int _offset;
    private int _column;
    private int _nextNonspace;
    private int _nextNonspaceColumn;
    private int _breakScanLine;
    private char _breakScanChar;
    private int _breakScanFrom;
    private int _breakScanOther;
    private int _indent;
    private bool _indented;
    private bool _blank;
    private bool _partiallyConsumedTab;
    private int _mathScanEnd;
    private bool _mathScanFound;

    private BlockParser(string markdown, MarkdownLimits limits, DiagnosticsReporter diagnostics, bool math)
    {
        _math = math;
        _limits = limits;
        _diagnostics = diagnostics;
        _reader = new LineReader(markdown);
        _text = _reader.Text;
        _document = new BlockState(BlockKind.Document, null, 1, 1) { Node = new DocumentNode(SourceSpan.None) };
        _tip = _document;
        _oldTip = _document;
        _lastMatched = _document;
    }

    private enum BlockKind
    {
        Document,
        BlockQuote,
        List,
        Item,
        ThematicBreak,
        AtxHeading,
        SetextHeading,
        IndentedCode,
        FencedCode,
        Math,
        Html,
        Paragraph,
        Table,
    }

    /// <summary>Parses the block structure of a Markdown source.</summary>
    /// <param name="markdown">The source.</param>
    /// <param name="limits">The limits, or <see langword="null"/> for <see cref="MarkdownLimits.Default"/>.</param>
    /// <param name="diagnostics">The reporter that receives PS0511 before a limit exception is thrown, or <see langword="null"/> for a reporter of default options.</param>
    /// <param name="math">Whether formulas between two pairs of dollar signs are blocks, which CommonMark does not know.</param>
    /// <returns>The block tree and the link reference definitions.</returns>
    /// <exception cref="ResourceLimitExceededException">
    /// The source is longer than <see cref="MarkdownLimits.MaxInputLength"/>, or block containers nest deeper than
    /// <see cref="MarkdownLimits.MaxBlockDepth"/>.
    /// </exception>
    public static BlockParseResult Parse(string markdown, MarkdownLimits? limits = null, DiagnosticsReporter? diagnostics = null, bool math = false)
    {
        ArgumentNullException.ThrowIfNull(markdown);
        limits ??= MarkdownLimits.Default;
        diagnostics ??= DiagnosticsOptions.Default.CreateReporter();
        if (markdown.Length > limits.MaxInputLength)
        {
            diagnostics.ThrowLimitExceeded(new LimitId(MarkdownLimits.InputLengthLimitName), limits.MaxInputLength, markdown.Length);
        }

        return new BlockParser(markdown, limits, diagnostics, math).Run();
    }

    private static bool IsSpaceOrTab(char c)
    {
        return c is ' ' or '\t';
    }

    private static bool AcceptsLines(BlockKind kind)
    {
        return kind is BlockKind.Paragraph or BlockKind.IndentedCode or BlockKind.FencedCode or BlockKind.Math or BlockKind.Html;
    }

    private static bool IsContainer(BlockKind kind)
    {
        return kind is BlockKind.Document or BlockKind.BlockQuote or BlockKind.List or BlockKind.Item;
    }

    private static bool CanContain(BlockKind parent, BlockKind child)
    {
        return parent switch
        {
            BlockKind.Document or BlockKind.BlockQuote or BlockKind.Item => child != BlockKind.Item,
            BlockKind.List => child == BlockKind.Item,
            _ => false,
        };
    }

    private static bool IsMaybeSpecial(char c)
    {
        return c is '#' or '$' or '`' or '~' or '*' or '+' or '_' or '=' or '<' or '>' or '-' or '|' or ':' or (>= '0' and <= '9');
    }

    private BlockParseResult Run()
    {
        while (_reader.TryReadLine(out SourceLine line))
        {
            IncorporateLine(line);
        }

        while (!ReferenceEquals(_tip, _document))
        {
            Finalize(_tip);
        }

        Finalize(_document);
        _document.Node!.Span = _lastLineNumber > 0
            ? new SourceSpan(1, 1, _lastLineNumber, Math.Max(1, _lastLineLength))
            : SourceSpan.None;

        return new BlockParseResult((DocumentNode)_document.Node!, _references);
    }

    private char CharAt(int index)
    {
        return index >= 0 && index < _lineLength ? _text[_lineStart + index] : '\0';
    }

    private ReadOnlySpan<char> LineFrom(int index)
    {
        return index >= _lineLength ? default : _text.AsSpan(_lineStart + index, _lineLength - index);
    }

    private void FindNextNonspace()
    {
        // The next non-space character stays the same while the offset has not passed it, so the containers of a line that
        // consume part of a long indentation do not scan it again (cmark caches it the same way). Without this a document
        // that nests k lists by indentation costs time proportional to k cubed.
        if (_offset <= _nextNonspace)
        {
            _blank = _nextNonspace >= _lineLength;
            _indent = _nextNonspaceColumn - _column;
            _indented = _indent >= CodeIndent;
            return;
        }

        int i = _offset;
        int columns = _column;
        while (i < _lineLength)
        {
            char c = _text[_lineStart + i];
            if (c == ' ')
            {
                i++;
                columns++;
            }
            else if (c == '\t')
            {
                i++;
                columns += 4 - (columns & 3);
            }
            else
            {
                break;
            }
        }

        _blank = i >= _lineLength;
        _nextNonspace = i;
        _nextNonspaceColumn = columns;
        _indent = _nextNonspaceColumn - _column;
        _indented = _indent >= CodeIndent;
    }

    private void AdvanceNextNonspace()
    {
        _offset = _nextNonspace;
        _column = _nextNonspaceColumn;
        _partiallyConsumedTab = false;
    }

    private void AdvanceOffset(int count, bool columns)
    {
        while (count > 0 && _offset < _lineLength)
        {
            char c = _text[_lineStart + _offset];
            if (c == '\t')
            {
                int charsToTab = 4 - (_column & 3);
                if (columns)
                {
                    _partiallyConsumedTab = charsToTab > count;
                    int charsToAdvance = _partiallyConsumedTab ? count : charsToTab;
                    _column += charsToAdvance;
                    _offset += _partiallyConsumedTab ? 0 : 1;
                    count -= charsToAdvance;
                }
                else
                {
                    _partiallyConsumedTab = false;
                    _column += charsToTab;
                    _offset++;
                    count--;
                }
            }
            else
            {
                _partiallyConsumedTab = false;
                _offset++;
                _column++;
                count--;
            }
        }
    }

    private void ComputeLineEnd()
    {
        int end = _lineLength;
        while (end > 0 && IsSpaceOrTab(_text[_lineStart + end - 1]))
        {
            end--;
        }

        _lineEndColumn = end;
        _lineIsBlank = end == 0;
    }

    private void IncorporateLine(SourceLine line)
    {
        _lineNumber = line.Number;
        _lineStart = line.Start;
        _lineLength = line.Length;
        _lastLineNumber = _lineNumber;
        _lastLineLength = _lineLength;
        ComputeLineEnd();
        _offset = 0;
        _column = 0;
        _nextNonspace = -1;
        _blank = false;
        _partiallyConsumedTab = false;
        _oldTip = _tip;

        // For each open container, try to match its prefix on this line.
        BlockState container = _document;
        BlockState? lastChild;
        while ((lastChild = container.LastChild) is not null && lastChild.IsOpen)
        {
            container = lastChild;
            FindNextNonspace();
            int result = ContinueBlock(container);
            if (result == 2)
            {
                return;
            }

            if (result == 1)
            {
                container = container.Parent!;
                break;
            }
        }

        _allClosed = ReferenceEquals(container, _oldTip);
        _lastMatched = container;

        // Unless the last matched container is a code or HTML block, try to open new blocks.
        bool matchedLeaf = container.Kind != BlockKind.Paragraph && AcceptsLines(container.Kind);
        while (!matchedLeaf)
        {
            FindNextNonspace();
            if (!_indented && !IsMaybeSpecial(CharAt(_nextNonspace)))
            {
                AdvanceNextNonspace();
                break;
            }

            int started = TryBlockStarts(container);
            if (started == 0)
            {
                AdvanceNextNonspace();
                break;
            }

            container = _tip;
            if (started == 2)
            {
                matchedLeaf = true;
            }
        }

        // What remains at the offset is text for the appropriate block. A paragraph can take it as a lazy continuation.
        if (!_allClosed && !_blank && _tip.Kind == BlockKind.Paragraph)
        {
            AddLine();
        }
        else
        {
            CloseUnmatchedBlocks();
            if (_blank && container.LastChild is not null)
            {
                container.LastChild.LastLineBlank = true;
            }

            BlockKind kind = container.Kind;

            // Block quote lines are never blank (they start with >), and blank lines in fenced code or in an empty
            // list item do not count for the tightness of lists.
            bool lastLineBlank = _blank
                && !(kind == BlockKind.BlockQuote
                    || kind == BlockKind.FencedCode
                    || (kind == BlockKind.Item && container.FirstChild is null && container.StartLine == _lineNumber));
            for (BlockState? c = container; c is not null; c = c.Parent)
            {
                c.LastLineBlank = lastLineBlank;
            }

            if (AcceptsLines(kind))
            {
                AddLine();
                if (kind == BlockKind.Html && container.HtmlKind is >= 1 and <= 5
                    && HtmlBlockRules.MatchesEnd(container.HtmlKind, LineFrom(_offset)))
                {
                    TouchChain(container);
                    Finalize(container);
                }
            }
            else if (kind == BlockKind.Table && !_blank && _offset < _lineLength)
            {
                AddTableBodyRow(container);
            }
            else if (_offset < _lineLength && !_blank)
            {
                AdvanceNextNonspace();
                BlockState paragraph = AddChild(BlockKind.Paragraph, _offset);
                Attach(paragraph, new ParagraphNode(SourceSpan.None));
                AddLine();
            }
        }

        TouchChain(_tip);
    }

    private int ContinueBlock(BlockState block)
    {
        switch (block.Kind)
        {
            case BlockKind.BlockQuote:
                if (!_indented && CharAt(_nextNonspace) == '>')
                {
                    AdvanceNextNonspace();
                    AdvanceOffset(1, false);
                    if (IsSpaceOrTab(CharAt(_offset)))
                    {
                        AdvanceOffset(1, true);
                    }

                    return 0;
                }

                return 1;

            case BlockKind.Item:
                if (_blank)
                {
                    if (block.FirstChild is null)
                    {
                        return 1;
                    }

                    AdvanceNextNonspace();
                }
                else if (_indent >= block.MarkerOffset + block.Padding)
                {
                    AdvanceOffset(block.MarkerOffset + block.Padding, true);
                }
                else
                {
                    return 1;
                }

                return 0;

            case BlockKind.AtxHeading:
            case BlockKind.SetextHeading:
            case BlockKind.ThematicBreak:
                return 1;

            case BlockKind.IndentedCode:
                if (_indent >= CodeIndent)
                {
                    AdvanceOffset(CodeIndent, true);
                }
                else if (_blank)
                {
                    AdvanceNextNonspace();
                }
                else
                {
                    return 1;
                }

                return 0;

            case BlockKind.FencedCode:
                if (_indent <= 3 && CharAt(_nextNonspace) == block.FenceChar && IsClosingFence(block))
                {
                    TouchChain(block);
                    Finalize(block);
                    return 2;
                }

                // Skip the optional spaces of the fence offset.
                for (int i = block.FenceOffset; i > 0 && IsSpaceOrTab(CharAt(_offset)); i--)
                {
                    AdvanceOffset(1, true);
                }

                return 0;

            case BlockKind.Math:
                return ContinueMath(block);

            case BlockKind.Html:
                return _blank && block.HtmlKind is 6 or 7 ? 1 : 0;

            case BlockKind.Paragraph:
            case BlockKind.Table:
                return _blank ? 1 : 0;

            default:
                return 0;
        }
    }

    private bool IsClosingFence(BlockState fence)
    {
        int i = _nextNonspace;
        while (CharAt(i) == fence.FenceChar)
        {
            i++;
        }

        if (i - _nextNonspace < fence.FenceLength)
        {
            return false;
        }

        while (i < _lineLength && IsSpaceOrTab(CharAt(i)))
        {
            i++;
        }

        return i >= _lineLength;
    }

    /// <summary>
    /// Checks that a marker that was just recognized may open <paramref name="levels"/> container levels (a block quote
    /// one, a list item two when it also opens its list).
    /// </summary>
    /// <exception cref="ResourceLimitExceededException">The containers would nest deeper than <see cref="MarkdownLimits.MaxBlockDepth"/>.</exception>
    private void RequireContainerDepth(BlockState container, int levels)
    {
        int baseDepth = IsContainer(container.Kind) ? container.Depth : container.Parent!.Depth;
        if (baseDepth + levels > _limits.MaxBlockDepth)
        {
            _diagnostics.ThrowLimitExceeded(
                new LimitId(MarkdownLimits.BlockDepthLimitName),
                _limits.MaxBlockDepth,
                baseDepth + levels,
                new DiagnosticLocation(Line: _lineNumber, Column: _nextNonspace + 1));
        }
    }

    private void CloseUnmatchedBlocks()
    {
        if (_allClosed)
        {
            return;
        }

        while (!ReferenceEquals(_oldTip, _lastMatched))
        {
            BlockState parent = _oldTip.Parent!;
            Finalize(_oldTip);
            _oldTip = parent;
        }

        _allClosed = true;
    }

    private BlockState AddChild(BlockKind kind, int offset)
    {
        while (!CanContain(_tip.Kind, kind))
        {
            Finalize(_tip);
        }

        BlockState parent = _tip;
        BlockState state = new(kind, parent, _lineNumber, offset + 1)
        {
            Depth = parent.Depth + 1,
            EndLine = _lineNumber,
            EndColumn = Math.Max(_lineEndColumn, offset + 1),
            Prev = parent.LastChild,
        };
        if (state.Prev is not null)
        {
            state.Prev.Next = state;
        }
        else
        {
            parent.FirstChild = state;
        }

        parent.LastChild = state;
        _tip = state;
        return state;
    }

    private static void Attach(BlockState state, BlockNode node)
    {
        state.Node = node;
        MarkdownNode parentNode = state.Parent!.Node!;
        if (state.Kind == BlockKind.Item)
        {
            ((ListNode)parentNode).Append((ListItemNode)node);
        }
        else
        {
            ((ContainerBlockNode)parentNode).Append(node);
        }
    }

    private static void Unlink(BlockState state)
    {
        BlockState parent = state.Parent!;
        if (state.Prev is not null)
        {
            state.Prev.Next = state.Next;
        }
        else
        {
            parent.FirstChild = state.Next;
        }

        if (state.Next is not null)
        {
            state.Next.Prev = state.Prev;
        }
        else
        {
            parent.LastChild = state.Prev;
        }

        if (state.Node is BlockNode node && parent.Node is ContainerBlockNode container)
        {
            container.Remove(node);
        }
    }

    private void TouchChain(BlockState? state)
    {
        if (_lineIsBlank)
        {
            return;
        }

        for (; state is not null; state = state.Parent)
        {
            state.EndLine = _lineNumber;
            state.EndColumn = _lineEndColumn;
        }
    }

    private void AddLine()
    {
        BlockState tip = _tip;
        if (tip.Kind is BlockKind.FencedCode or BlockKind.Math && tip.StartLine == _lineNumber)
        {
            // The block kept the rest of the opening line, which is the info string of a fence, when it opened.
            return;
        }

        int extraSpaces = 0;
        if (_partiallyConsumedTab)
        {
            _offset++;
            extraSpaces = 4 - (_column & 3);
        }

        tip.Lines ??= [];
        tip.Lines.Add(new LineSlice(_lineNumber, _offset + 1, _lineStart + _offset, Math.Max(0, _lineLength - _offset), extraSpaces));
    }

    private void Finalize(BlockState block)
    {
        block.IsOpen = false;
        switch (block.Kind)
        {
            case BlockKind.Paragraph:
                FinalizeParagraph(block);
                break;
            case BlockKind.List:
                FinalizeList(block);
                break;
            case BlockKind.FencedCode:
            case BlockKind.IndentedCode:
            case BlockKind.Math:
            case BlockKind.Html:
                FinalizeCodeOrHtml(block);
                break;
            default:
                break;
        }

        ApplySpan(block);
        _tip = block.Parent ?? block;
    }

    private static void ApplySpan(BlockState block)
    {
        if (block.Node is null)
        {
            return;
        }

        int endLine = Math.Max(block.EndLine, block.StartLine);
        int endColumn = endLine == block.StartLine ? Math.Max(block.EndColumn, block.StartColumn) : Math.Max(block.EndColumn, 1);
        block.Node.Span = new SourceSpan(block.StartLine, block.StartColumn, endLine, endColumn);
    }

    private static void FinalizeList(BlockState list)
    {
        bool tight = true;
        for (BlockState? item = list.FirstChild; item is not null && tight; item = item.Next)
        {
            // A non-final item that ends with a blank line makes the list loose.
            if (EndsWithBlankLine(item) && item.Next is not null)
            {
                tight = false;
                break;
            }

            // So do blank lines between the children of an item.
            for (BlockState? child = item.FirstChild; child is not null; child = child.Next)
            {
                if (EndsWithBlankLine(child) && (item.Next is not null || child.Next is not null))
                {
                    tight = false;
                    break;
                }
            }
        }

        ((ListNode)list.Node!).IsTight = tight;
    }

    private static bool EndsWithBlankLine(BlockState block)
    {
        BlockState? current = block;
        while (current is not null)
        {
            if (current.LastLineBlank)
            {
                return true;
            }

            if (!current.LastLineChecked && current.Kind is BlockKind.List or BlockKind.Item)
            {
                current.LastLineChecked = true;
                current = current.LastChild;
            }
            else
            {
                current.LastLineChecked = true;
                break;
            }
        }

        return false;
    }

    /// <summary>The state of a block while the parser reads the source: the open block chain and what the node needs when it closes.</summary>
    private sealed class BlockState
    {
        public BlockState(BlockKind kind, BlockState? parent, int startLine, int startColumn)
        {
            Kind = kind;
            Parent = parent;
            StartLine = startLine;
            StartColumn = startColumn;
            EndLine = startLine;
            EndColumn = startColumn;
        }

        public BlockKind Kind { get; set; }

        public BlockState? Parent { get; }

        public BlockState? FirstChild { get; set; }

        public BlockState? LastChild { get; set; }

        public BlockState? Prev { get; set; }

        public BlockState? Next { get; set; }

        public MarkdownNode? Node { get; set; }

        public bool IsOpen { get; set; } = true;

        public bool LastLineBlank { get; set; }

        public bool LastLineChecked { get; set; }

        public int Depth { get; set; }

        public int StartLine { get; set; }

        public int StartColumn { get; set; }

        public int EndLine { get; set; }

        public int EndColumn { get; set; }

        /// <summary>The content lines of a leaf block that accepts lines.</summary>
        public List<LineSlice>? Lines { get; set; }

        public bool Ordered { get; set; }

        public char Marker { get; set; }

        public int Start { get; set; }

        public int MarkerOffset { get; set; }

        public int Padding { get; set; }

        public char FenceChar { get; set; }

        public int FenceLength { get; set; }

        public int FenceOffset { get; set; }

        public int HtmlKind { get; set; }

        public bool IsClosed { get; set; }

        public TableAlignment[]? Alignments { get; set; }
    }

    /// <summary>
    /// A line, or the rest of a line, that belongs to a leaf block: its source position and, when a tab was only
    /// partly consumed by a container prefix, the spaces that stand for the rest of the tab.
    /// </summary>
    /// <param name="Line">The 1-based source line.</param>
    /// <param name="Column">The 1-based column of the first character of the slice.</param>
    /// <param name="Start">The index of the first character in the source text.</param>
    /// <param name="Length">The number of characters.</param>
    /// <param name="ExtraSpaces">The number of spaces that precede the characters.</param>
    private readonly record struct LineSlice(int Line, int Column, int Start, int Length, int ExtraSpaces);

    /// <summary>The range of a table cell: the trimmed content <c>[Start, End)</c> and the start of the cell before trimming.</summary>
    private readonly record struct CellRange(int Start, int End, int RawStart);

    private readonly record struct ListMarker(bool Ordered, char Marker, int Start, int MarkerOffset, int Padding);
}
