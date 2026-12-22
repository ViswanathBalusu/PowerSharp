// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace PowerSharp.RichText.Markdown;

/// <summary>
/// Reads the Markdown subset of spec 11 section 6.6.5: paragraphs, nested bullet and ordered lists, strong emphasis, emphasis, strikethrough, code spans,
/// inline links and hard line breaks, by the rules of CommonMark 0.31.2 (strikethrough by GFM, between two tildes on each side).
/// </summary>
/// <remarks>
/// <para>
/// Everything else stays in the text as it was written, with a warning: a line of a heading or block quote is a paragraph that starts with its
/// marker and whose text is still read for emphasis and links; each line of a code block, HTML block or table is a paragraph of plain text.
/// </para>
/// <para>
/// Any text is valid input. The time is linear in its length, up to the factor <see cref="MaxListDepth"/> for lines in nested lists, and nothing recurses.
/// </para>
/// </remarks>
internal sealed class MarkdownSubsetParser
{
    /// <summary>The most levels of nested lists; the marker of a deeper item stays text. Text has nine levels, so no list of use comes near it.</summary>
    internal const int MaxListDepth = 32;

    private const int CodeIndent = 4;

    private readonly string[] _lines;
    private readonly List<MarkdownBlock> _blocks = [];
    private readonly List<MarkdownWarning> _warnings = [];
    private readonly List<Container> _containers = [new Container(0, null)];
    private readonly StringBuilder _paragraph = new();
    private MarkdownBlock? _paragraphBlock;
    private int _paragraphLine;
    private Leaf _leaf;
    private char _fence;
    private int _fenceLength;
    private string[] _terminators = [];

    private MarkdownSubsetParser(string markdown)
    {
        _lines = markdown.Replace('\0', '\uFFFD').ReplaceLineEndings("\n").Split('\n');
    }

    private enum Leaf
    {
        None,
        Paragraph,
        IndentedCode,
        Fence,
        Html,
        Table,
    }

    /// <summary>Parses Markdown.</summary>
    /// <param name="markdown">The text.</param>
    /// <returns>The blocks and warnings.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="markdown"/> is <see langword="null"/>.</exception>
    public static MarkdownSubset Parse(string markdown)
    {
        ArgumentNullException.ThrowIfNull(markdown);
        var parser = new MarkdownSubsetParser(markdown);
        for (int i = 0; i < parser._lines.Length; i++)
        {
            parser.ReadLine(i);
        }

        parser.CloseLeaf();
        return new MarkdownSubset(parser._blocks, parser._warnings);
    }

    private static bool IsThematicBreak(ReadOnlySpan<char> text)
    {
        char marker = text[0];
        return marker is '*' or '-' or '_' && !text.ContainsAnyExcept(marker, ' ', '\t') && text.Count(marker) >= 3;
    }

    private static bool IsSetextUnderline(ReadOnlySpan<char> text)
    {
        ReadOnlySpan<char> trimmed = text.TrimEnd(" \t");
        return trimmed[0] is '=' or '-' && !trimmed.ContainsAnyExcept(trimmed[0]);
    }

    private static bool IsAtxHeading(ReadOnlySpan<char> text)
    {
        int level = text.IndexOfAnyExcept('#');
        return level < 0 ? text.Length <= 6 : level is >= 1 and <= 6 && text[level] is ' ' or '\t';
    }

    private static int CountRun(ReadOnlySpan<char> text, char c)
    {
        int length = text.IndexOfAnyExcept(c);
        return length < 0 ? text.Length : length;
    }

    // A definition stands at the start of a paragraph; its label has at most 999 characters.
    private static bool IsLinkDefinition(string text)
    {
        for (int i = 1; text[0] == '[' && i < text.Length && i <= 1000 && text[i] != '['; i++)
        {
            if (text[i] == ']')
            {
                return i + 1 < text.Length && text[i + 1] == ':' && !text.AsSpan(1, i - 1).IsWhiteSpace();
            }

            if (text[i] == '\\')
            {
                i++;
            }
        }

        return false;
    }

    private static int CountCells(ReadOnlySpan<char> row)
    {
        ReadOnlySpan<char> cells = row.Trim(" \t");
        cells = cells.StartsWith("|", StringComparison.Ordinal) ? cells[1..] : cells;
        cells = cells.EndsWith("|", StringComparison.Ordinal) && !cells.EndsWith("\\|", StringComparison.Ordinal) ? cells[..^1] : cells;
        int count = 1;
        for (int i = 0; i < cells.Length; i++)
        {
            if (cells[i] == '\\')
            {
                i++;
            }
            else if (cells[i] == '|')
            {
                count++;
            }
        }

        return count;
    }

    private static bool IsDelimiterRow(ReadOnlySpan<char> row)
    {
        ReadOnlySpan<char> cells = row.Trim(" \t");
        if (!cells.Contains('|') || !cells.Contains('-') || cells.ContainsAnyExcept("|-: \t"))
        {
            return false;
        }

        cells = cells[0] == '|' ? cells[1..] : cells;
        cells = cells.EndsWith("|", StringComparison.Ordinal) ? cells[..^1] : cells;
        foreach (Range range in cells.Split('|'))
        {
            ReadOnlySpan<char> cell = cells[range].Trim(" \t");
            cell = cell.StartsWith(":", StringComparison.Ordinal) ? cell[1..] : cell;
            cell = cell.EndsWith(":", StringComparison.Ordinal) ? cell[..^1] : cell;
            if (cell.IsEmpty || cell.ContainsAnyExcept('-'))
            {
                return false;
            }
        }

        return true;
    }

    private void ReadLine(int index)
    {
        var cursor = new Cursor(_lines[index]);
        int line = index + 1;

        // The items that the line continues: it is blank, or indented as far as their content.
        int matched = 1;
        for (; matched < _containers.Count; matched++)
        {
            Container item = _containers[matched];
            if (cursor.IsBlank ? !item.HasContent : !cursor.TrySkip(item.Width))
            {
                break;
            }
        }

        bool isInside = matched == _containers.Count;
        if (_leaf is Leaf.Fence or Leaf.Html or Leaf.Table && isInside && ContinueLiteral(cursor))
        {
            return;
        }

        if (cursor.IsBlank)
        {
            if (_leaf == Leaf.Paragraph)
            {
                CloseLeaf();
            }

            Leave(matched);
            return;
        }

        bool hasParagraph = _leaf == Leaf.Paragraph;
        while (!cursor.IsBlank)
        {
            if (cursor.Indent >= CodeIndent)
            {
                if (hasParagraph)
                {
                    break;
                }

                bool continues = _leaf == Leaf.IndentedCode && isInside;
                Begin(matched);
                if (!continues)
                {
                    Warn(MarkdownConstruct.CodeBlock, line);
                }

                AddLiteral(cursor.Rest);
                _leaf = Leaf.IndentedCode;
                return;
            }

            int indent = cursor.Indent;
            string literal = cursor.Rest;
            _ = cursor.TrySkip(indent);
            string text = cursor.Rest;
            bool interrupts = hasParagraph && isInside;
            if (TryReadOther(text, literal, index, matched, interrupts))
            {
                return;
            }

            if (!TryStartItem(ref cursor, text, indent, line, matched, interrupts))
            {
                break;
            }

            matched++;
            isInside = true;
            hasParagraph = false;
        }

        if (cursor.IsBlank)
        {
            return;
        }

        _ = cursor.TrySkip(cursor.Indent);
        if (hasParagraph)
        {
            // Also a line that is indented less than the item: a lazy continuation.
            _ = _paragraph.Append('\n').Append(cursor.Rest);
            return;
        }

        StartParagraph(cursor.Rest, line, matched);
    }

    // The blocks outside the subset.
    private bool TryReadOther(string text, string literal, int index, int matched, bool interrupts)
    {
        int line = index + 1;
        if (text[0] == '>')
        {
            StartParagraph(text, line, matched);
            Warn(MarkdownConstruct.BlockQuote, line);
            return true;
        }

        if (IsAtxHeading(text))
        {
            StartParagraph(text, line, matched);
            CloseLeaf();
            Warn(MarkdownConstruct.Heading, line);
            return true;
        }

        if (text[0] is '`' or '~' && CountRun(text, text[0]) is >= 3 and int length && (text[0] == '~' || !text.AsSpan(length).Contains('`')))
        {
            Begin(matched);
            AddLiteral(literal);
            Warn(MarkdownConstruct.CodeBlock, line);
            (_leaf, _fence, _fenceLength) = (Leaf.Fence, text[0], length);
            return true;
        }

        if (MarkdownHtml.TryStartBlock(text, interrupts || (_leaf == Leaf.Paragraph), out string[] terminators))
        {
            Begin(matched);
            AddLiteral(literal);
            Warn(MarkdownConstruct.Html, line);
            _terminators = terminators;
            _leaf = Array.Exists(terminators, terminator => text.Contains(terminator, StringComparison.OrdinalIgnoreCase)) ? Leaf.None : Leaf.Html;
            return true;
        }

        if (interrupts && IsSetextUnderline(text))
        {
            Begin(matched);
            AddLiteral(literal);
            Warn(MarkdownConstruct.Heading, line);
            return true;
        }

        if (IsThematicBreak(text))
        {
            Begin(matched);
            AddLiteral(literal);
            Warn(MarkdownConstruct.ThematicBreak, line);
            return true;
        }

        if (text.Contains('|', StringComparison.Ordinal) && index + 1 < _lines.Length && IsDelimiterRow(_lines[index + 1]) && CountCells(text) == CountCells(_lines[index + 1]))
        {
            Begin(matched);
            AddLiteral(literal);
            Warn(MarkdownConstruct.Table, line);
            _leaf = Leaf.Table;
            return true;
        }

        return false;
    }

    private bool TryStartItem(ref Cursor cursor, string text, int indent, int line, int matched, bool interrupts)
    {
        int length = 1;
        int number = 0;
        if (char.IsAsciiDigit(text[0]))
        {
            int digits = text.AsSpan().IndexOfAnyExceptInRange('0', '9');
            if (digits is < 1 or > 9 || text[digits] is not ('.' or ')'))
            {
                return false;
            }

            number = int.Parse(text.AsSpan(0, digits), NumberStyles.None, CultureInfo.InvariantCulture);
            length = digits + 1;
        }
        else if (text[0] is not ('-' or '+' or '*'))
        {
            return false;
        }

        bool isEmpty = text.AsSpan(length).Trim(" \t").IsEmpty;
        if (!isEmpty && text[length] is not (' ' or '\t'))
        {
            return false;
        }

        // Only an item with text, and an ordered one only with number 1, can interrupt a paragraph.
        if (interrupts && (isEmpty || (length > 1 && number != 1)))
        {
            return false;
        }

        if (matched > MaxListDepth)
        {
            Warn(MarkdownConstruct.DeepListItem, line);
            return false;
        }

        cursor.SkipCharacters(length);
        int padding = isEmpty || cursor.Indent > CodeIndent ? 1 : cursor.Indent;
        _ = isEmpty || cursor.TrySkip(padding);

        CloseLeaf();
        Leave(matched);
        Container parent = _containers[^1];
        char marker = text[length - 1];
        bool startsList = parent.ListMarker != marker;
        if (startsList)
        {
            (parent.ListMarker, parent.FirstNumber) = (marker, number);
        }

        parent.HasContent = true;
        var block = new MarkdownBlock(length > 1 ? MarkdownBlockKind.OrderedItem : MarkdownBlockKind.BulletItem, matched - 1, startsList, parent.FirstNumber);
        _blocks.Add(block);
        _containers.Add(new Container(indent + length + padding, block));
        ReadOnlySpan<char> content = cursor.Rest;
        if (content.Length > 3 && content[0] == '[' && content[1] is ' ' or 'x' or 'X' && content[2] == ']' && content[3] is ' ' or '\t')
        {
            Warn(MarkdownConstruct.TaskListItem, line);
        }

        return true;
    }

    // A further line of a block whose lines are text; false when the line ends the block and belongs to what follows.
    private bool ContinueLiteral(Cursor cursor)
    {
        string text = cursor.Rest;
        switch (_leaf)
        {
            case Leaf.Fence:
                AddLiteral(text);
                string trimmed = text.Trim(' ', '\t');
                if (cursor.Indent < CodeIndent && trimmed.Length >= _fenceLength && !trimmed.AsSpan().ContainsAnyExcept(_fence))
                {
                    _leaf = Leaf.None;
                }

                return true;
            case Leaf.Html when !cursor.IsBlank || _terminators.Length > 0:
                AddLiteral(text);
                if (Array.Exists(_terminators, terminator => text.Contains(terminator, StringComparison.OrdinalIgnoreCase)))
                {
                    _leaf = Leaf.None;
                }

                return true;
            case Leaf.Table when text.Contains('|', StringComparison.Ordinal):
                AddLiteral(text);
                return true;
            default:
                _leaf = Leaf.None;
                return false;
        }
    }

    private void Warn(MarkdownConstruct construct, int line)
    {
        _warnings.Add(new MarkdownWarning(construct, line));
    }

    private void StartParagraph(string text, int line, int matched)
    {
        Begin(matched);
        _paragraphBlock = NewBlock();
        _paragraphLine = line;
        _ = _paragraph.Append(text);
        _leaf = Leaf.Paragraph;
    }

    private void AddLiteral(string text)
    {
        MarkdownBlock block = NewBlock();
        if (text.Length > 0)
        {
            block.Inlines = [new MarkdownInline(MarkdownInlineKind.Text, text, MarkdownStyles.None, null)];
        }
    }

    // The first paragraph of an item is the item itself.
    private MarkdownBlock NewBlock()
    {
        Container container = _containers[^1];
        bool isFirst = !container.HasContent;
        container.HasContent = true;
        container.ListMarker = '\0';
        if (isFirst && container.Item is { } item)
        {
            return item;
        }

        MarkdownBlock block = container.Item is null
            ? new MarkdownBlock(MarkdownBlockKind.Paragraph, 0)
            : new MarkdownBlock(MarkdownBlockKind.ItemParagraph, container.Item.Depth);
        _blocks.Add(block);
        return block;
    }

    private void Begin(int matched)
    {
        CloseLeaf();
        Leave(matched);
    }

    private void Leave(int matched)
    {
        if (matched < _containers.Count)
        {
            _containers.RemoveRange(matched, _containers.Count - matched);
        }
    }

    private void CloseLeaf()
    {
        if (_leaf == Leaf.Paragraph)
        {
            string text = _paragraph.ToString();
            if (IsLinkDefinition(text))
            {
                Warn(MarkdownConstruct.LinkReferenceDefinition, _paragraphLine);
            }

            _paragraphBlock!.Inlines = MarkdownInlineReader.Read(text, _paragraphLine, _warnings);
            _ = _paragraph.Clear();
        }

        _leaf = Leaf.None;
    }

    // The document or a list item.
    private sealed class Container(int width, MarkdownBlock? item)
    {
        public int Width { get; } = width;

        public MarkdownBlock? Item { get; } = item;

        public bool HasContent { get; set; }

        // The list that a further item would continue, by the last character of its marker; U+0000 for none.
        public char ListMarker { get; set; }

        public int FirstNumber { get; set; }
    }

    // A place in a line that counts columns, with tab stops of 4.
    private struct Cursor
    {
        private readonly string _text;
        private int _position;
        private int _column;
        private int _tabRest;

        public Cursor(string text)
        {
            _text = text;
            Measure();
        }

        /// <summary>Gets the columns of white space in front of the next character.</summary>
        public int Indent { get; private set; }

        public bool IsBlank { get; private set; }

        public readonly string Rest => new string(' ', _tabRest) + _text[_position..];

        public bool TrySkip(int columns)
        {
            if (Indent < columns)
            {
                return false;
            }

            for (int left = columns; left > 0;)
            {
                if (_tabRest == 0)
                {
                    _tabRest = _text[_position] == '\t' ? 4 - (_column % 4) : 1;
                    _position++;
                }

                int step = Math.Min(left, _tabRest);
                _tabRest -= step;
                _column += step;
                left -= step;
            }

            Measure();
            return true;
        }

        public void SkipCharacters(int count)
        {
            _position += count;
            _column += count;
            Measure();
        }

        private void Measure()
        {
            int column = _column + _tabRest;
            int i = _position;
            for (; i < _text.Length && _text[i] is ' ' or '\t'; i++)
            {
                column += _text[i] == '\t' ? 4 - (column % 4) : 1;
            }

            Indent = column - _column;
            IsBlank = i == _text.Length;
        }
    }
}
