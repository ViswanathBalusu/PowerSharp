// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Import.Markdown.Syntax;

namespace PowerSharp.Import.Markdown.Parsing;

internal sealed partial class BlockParser
{
    /// <summary>
    /// Tries the block start rules in the order of the reference implementation, then the GFM table start.
    /// </summary>
    /// <returns>0 when no rule matched, 1 when a container opened (the line may hold more), 2 when a leaf opened.</returns>
    private int TryBlockStarts(BlockState container)
    {
        if (TryStartBlockQuote(container))
        {
            return 1;
        }

        if (TryStartAtxHeading() || TryStartFencedCode() || TryStartMath() || TryStartHtmlBlock(container) || TryStartSetextHeading(container) || TryStartThematicBreak())
        {
            return 2;
        }

        if (TryStartListItem(container))
        {
            return 1;
        }

        if (TryStartIndentedCode() || TryStartTable(container))
        {
            return 2;
        }

        return 0;
    }

    private bool TryStartBlockQuote(BlockState container)
    {
        if (_indented || CharAt(_nextNonspace) != '>')
        {
            return false;
        }

        RequireContainerDepth(container, 1);

        int markerOffset = _nextNonspace;
        AdvanceNextNonspace();
        AdvanceOffset(1, false);
        if (IsSpaceOrTab(CharAt(_offset)))
        {
            AdvanceOffset(1, true);
        }

        CloseUnmatchedBlocks();
        BlockState quote = AddChild(BlockKind.BlockQuote, markerOffset);
        Attach(quote, new BlockQuoteNode(SourceSpan.None));
        return true;
    }

    private bool TryStartAtxHeading()
    {
        if (_indented || CharAt(_nextNonspace) != '#')
        {
            return false;
        }

        int level = 0;
        while (CharAt(_nextNonspace + level) == '#')
        {
            level++;
        }

        char after = CharAt(_nextNonspace + level);
        if (level > 6 || (after != '\0' && !IsSpaceOrTab(after)))
        {
            return false;
        }

        int markerOffset = _nextNonspace;
        AdvanceNextNonspace();
        AdvanceOffset(level, false);
        CloseUnmatchedBlocks();
        BlockState heading = AddChild(BlockKind.AtxHeading, markerOffset);
        AtxHeadingNode node = new(SourceSpan.None, level);
        Attach(heading, node);

        // The content is what lies between the marker and the optional closing sequence of # characters.
        int contentStart = markerOffset + level;
        while (contentStart < _lineLength && IsSpaceOrTab(CharAt(contentStart)))
        {
            contentStart++;
        }

        int contentEnd = _lineEndColumn;
        if (contentEnd < contentStart)
        {
            contentEnd = contentStart;
        }

        int hashes = contentEnd;
        while (hashes > contentStart && CharAt(hashes - 1) == '#')
        {
            hashes--;
        }

        if (hashes < contentEnd && (hashes == contentStart || IsSpaceOrTab(CharAt(hashes - 1))))
        {
            contentEnd = hashes;
            while (contentEnd > contentStart && IsSpaceOrTab(CharAt(contentEnd - 1)))
            {
                contentEnd--;
            }
        }

        node.RawContent = CurrentLineRaw(contentStart, contentEnd);
        AdvanceOffset(_lineLength - _offset, false);
        return true;
    }

    private bool TryStartFencedCode()
    {
        char fence = CharAt(_nextNonspace);
        if (_indented || (fence != '`' && fence != '~'))
        {
            return false;
        }

        int length = 0;
        while (CharAt(_nextNonspace + length) == fence)
        {
            length++;
        }

        if (length < 3)
        {
            return false;
        }

        int infoStart = _nextNonspace + length;
        if (fence == '`' && LineFrom(infoStart).Contains('`'))
        {
            return false;
        }

        CloseUnmatchedBlocks();
        BlockState block = AddChild(BlockKind.FencedCode, _nextNonspace);
        block.FenceChar = fence;
        block.FenceLength = length;
        block.FenceOffset = _indent;
        string info = CharacterReferences.Resolve(LineFrom(infoStart).Trim(" \t").ToString());
        Attach(block, new FencedCodeBlockNode(SourceSpan.None, fence, length, info));
        AdvanceNextNonspace();
        AdvanceOffset(_lineLength - _offset, false);
        return true;
    }

    private bool TryStartHtmlBlock(BlockState container)
    {
        if (_indented || CharAt(_nextNonspace) != '<')
        {
            return false;
        }

        bool allowCompleteTag = container.Kind != BlockKind.Paragraph
            && !(!_allClosed && !_blank && _tip.Kind == BlockKind.Paragraph);
        int kind = HtmlBlockRules.MatchStart(LineFrom(_nextNonspace), allowCompleteTag);
        if (kind == 0)
        {
            return false;
        }

        // The rest of the line is not consumed: leading white space is part of the HTML.
        CloseUnmatchedBlocks();
        BlockState block = AddChild(BlockKind.Html, _offset);
        block.HtmlKind = kind;
        Attach(block, new HtmlBlockNode(SourceSpan.None, (HtmlBlockKind)kind));
        return true;
    }

    private bool TryStartSetextHeading(BlockState container)
    {
        char c = CharAt(_nextNonspace);
        if (_indented || container.Kind != BlockKind.Paragraph || (c != '=' && c != '-'))
        {
            return false;
        }

        int i = _nextNonspace;
        while (CharAt(i) == c)
        {
            i++;
        }

        while (i < _lineLength && IsSpaceOrTab(CharAt(i)))
        {
            i++;
        }

        if (i < _lineLength)
        {
            return false;
        }

        CloseUnmatchedBlocks();

        // Definitions at the start of the paragraph are not part of the heading.
        ExtractDefinitions(container);
        if (container.Lines!.Count == 0)
        {
            return false;
        }

        int level = c == '=' ? 1 : 2;
        SetextHeadingNode heading = new(SourceSpan.None, level);
        heading.RawContent = BuildRaw(container.Lines, trimEnd: true);
        var parent = (ContainerBlockNode)container.Parent!.Node!;
        parent.Remove((BlockNode)container.Node!);
        parent.Append(heading);
        container.Node = heading;
        container.Kind = BlockKind.SetextHeading;
        container.Lines = null;
        _tip = container;
        AdvanceOffset(_lineLength - _offset, false);
        return true;
    }

    private bool TryStartThematicBreak()
    {
        char c = CharAt(_nextNonspace);
        if (_indented || (c != '*' && c != '_' && c != '-'))
        {
            return false;
        }

        if (!RestIsThematicBreak(c))
        {
            return false;
        }

        CloseUnmatchedBlocks();
        BlockState rule = AddChild(BlockKind.ThematicBreak, _nextNonspace);
        Attach(rule, new ThematicBreakNode(SourceSpan.None));
        AdvanceOffset(_lineLength - _offset, false);
        return true;
    }

    /// <summary>
    /// Tells whether the rest of the line, from the next non-space character, holds only <paramref name="c"/>, spaces and tabs, and at
    /// least three <paramref name="c"/>. The position of the first other character is remembered for the line, so that a line of
    /// many list markers (<c>- - - - x</c>) is scanned once and not once per marker.
    /// </summary>
    private bool RestIsThematicBreak(char c)
    {
        int other;
        if (_breakScanLine == _lineNumber && _breakScanChar == c && _nextNonspace >= _breakScanFrom && _nextNonspace <= _breakScanOther)
        {
            other = _breakScanOther;
        }
        else
        {
            other = _nextNonspace;
            while (other < _lineLength && (CharAt(other) == c || IsSpaceOrTab(CharAt(other))))
            {
                other++;
            }

            _breakScanLine = _lineNumber;
            _breakScanChar = c;
            _breakScanFrom = _nextNonspace;
            _breakScanOther = other;
        }

        if (other < _lineLength)
        {
            return false;
        }

        int count = 0;
        for (int i = _nextNonspace; i < _lineLength && count < 3; i++)
        {
            if (CharAt(i) == c)
            {
                count++;
            }
        }

        return count >= 3;
    }

    private bool TryStartListItem(BlockState container)
    {
        if (_indented && container.Kind != BlockKind.List)
        {
            return false;
        }

        if (!TryParseListMarker(container, out ListMarker marker))
        {
            return false;
        }

        RequireContainerDepth(container, container.Kind == BlockKind.List ? 1 : 2);
        CloseUnmatchedBlocks();

        // Add the list if the item does not continue the one that is open.
        if (_tip.Kind != BlockKind.List || _tip.Ordered != marker.Ordered || _tip.Marker != marker.Marker)
        {
            BlockState list = AddChild(BlockKind.List, _nextNonspace);
            list.Ordered = marker.Ordered;
            list.Marker = marker.Marker;
            list.Start = marker.Start;
            Attach(list, marker.Ordered
                ? ListNode.CreateOrdered(SourceSpan.None, marker.Marker, marker.Start)
                : ListNode.CreateBullet(SourceSpan.None, marker.Marker));
        }

        BlockState item = AddChild(BlockKind.Item, _nextNonspace);
        item.MarkerOffset = marker.MarkerOffset;
        item.Padding = marker.Padding;
        Attach(item, new ListItemNode(SourceSpan.None));
        return true;
    }

    private bool TryParseListMarker(BlockState container, out ListMarker marker)
    {
        marker = default;
        if (_indent >= CodeIndent)
        {
            return false;
        }

        ReadOnlySpan<char> rest = LineFrom(_nextNonspace);
        bool ordered;
        char markerChar;
        int start = 0;
        int markerLength;
        if (rest.Length > 0 && rest[0] is '*' or '+' or '-')
        {
            ordered = false;
            markerChar = rest[0];
            markerLength = 1;
        }
        else
        {
            int digits = 0;
            while (digits < rest.Length && digits < 10 && char.IsAsciiDigit(rest[digits]))
            {
                digits++;
            }

            if (digits is 0 or > 9 || digits >= rest.Length || rest[digits] is not ('.' or ')'))
            {
                return false;
            }

            start = int.Parse(rest[..digits], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture);

            // An ordered list can interrupt a paragraph only when it starts with 1.
            if (container.Kind == BlockKind.Paragraph && start != 1)
            {
                return false;
            }

            ordered = true;
            markerChar = rest[digits];
            markerLength = digits + 1;
        }

        // The marker needs a space, a tab or the end of the line after it.
        if (markerLength < rest.Length && !IsSpaceOrTab(rest[markerLength]))
        {
            return false;
        }

        // An item that interrupts a paragraph cannot be empty.
        if (container.Kind == BlockKind.Paragraph && IsBlankText(rest[markerLength..]))
        {
            return false;
        }

        // The marker matches: work out how far the content of the item is indented.
        int markerOffset = _indent;
        AdvanceNextNonspace();
        AdvanceOffset(markerLength, true);
        int spacesStartColumn = _column;
        int spacesStartOffset = _offset;
        do
        {
            AdvanceOffset(1, true);
        }
        while (_column - spacesStartColumn < 5 && IsSpaceOrTab(CharAt(_offset)));

        bool blankItem = _offset >= _lineLength;
        int spacesAfterMarker = _column - spacesStartColumn;
        int padding;
        if (spacesAfterMarker >= 5 || spacesAfterMarker < 1 || blankItem)
        {
            padding = markerLength + 1;
            _column = spacesStartColumn;
            _offset = spacesStartOffset;
            if (IsSpaceOrTab(CharAt(_offset)))
            {
                AdvanceOffset(1, true);
            }
        }
        else
        {
            padding = markerLength + spacesAfterMarker;
        }

        marker = new ListMarker(ordered, markerChar, start, markerOffset, padding);
        return true;
    }

    private static bool IsBlankText(ReadOnlySpan<char> text)
    {
        foreach (char c in text)
        {
            if (c is not (' ' or '\t' or '\f' or '\v' or '\r' or '\n'))
            {
                return false;
            }
        }

        return true;
    }

    private bool TryStartIndentedCode()
    {
        if (!_indented || _tip.Kind == BlockKind.Paragraph || _blank)
        {
            return false;
        }

        AdvanceOffset(CodeIndent, true);
        CloseUnmatchedBlocks();
        BlockState code = AddChild(BlockKind.IndentedCode, _offset);
        Attach(code, new IndentedCodeBlockNode(SourceSpan.None));
        return true;
    }

    private RawInlineContent CurrentLineRaw(int start, int end)
    {
        if (end <= start)
        {
            return RawInlineContent.Empty;
        }

        return new RawInlineContent(
            _text.Substring(_lineStart + start, end - start),
            [new RawSegment(0, end - start, _lineNumber, start + 1)]);
    }
}
