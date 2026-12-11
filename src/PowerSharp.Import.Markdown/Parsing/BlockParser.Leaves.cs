// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text;
using PowerSharp.Import.Markdown.Syntax;

namespace PowerSharp.Import.Markdown.Parsing;

internal sealed partial class BlockParser
{
    private void FinalizeParagraph(BlockState paragraph)
    {
        bool hadDefinitions = ExtractDefinitions(paragraph);
        if (paragraph.Lines is null || paragraph.Lines.Count == 0)
        {
            // Nothing but link reference definitions: they stay in the tree, the paragraph does not.
            Unlink(paragraph);
            return;
        }

        var node = (ParagraphNode)paragraph.Node!;
        RawInlineContent raw = BuildRaw(paragraph.Lines, trimEnd: true);
        if (!hadDefinitions && paragraph.Parent!.Kind == BlockKind.Item && paragraph.Prev is null)
        {
            raw = SplitTaskListMarker(node, raw);
        }

        node.RawContent = raw;
    }

    /// <summary>
    /// Reads link reference definitions from the start of a paragraph, adds them to the tree before the paragraph
    /// and to the reference map, and removes their lines from the paragraph.
    /// </summary>
    private bool ExtractDefinitions(BlockState paragraph)
    {
        List<LineSlice>? lines = paragraph.Lines;
        if (lines is null || lines.Count == 0 || lines[0].Length == 0 || _text[lines[0].Start] != '[')
        {
            return false;
        }

        RawInlineContent raw = BuildRaw(lines, trimEnd: false);
        string text = raw.Text;
        var parent = (ContainerBlockNode)paragraph.Parent!.Node!;
        var paragraphNode = (BlockNode)paragraph.Node!;
        int position = 0;
        while (position < text.Length && text[position] == '['
            && LinkReferenceDefinitionParser.TryParse(text, position, out ParsedLinkReferenceDefinition parsed))
        {
            raw.TryGetPosition(position, out int startLine, out int startColumn);
            raw.TryGetPosition(parsed.DefinitionEnd - 1, out int endLine, out int endColumn);
            LinkReferenceDefinitionNode node = new(
                new SourceSpan(startLine, startColumn, endLine, endColumn),
                parsed.Label,
                parsed.Destination,
                parsed.Title);
            InsertBefore(parent, paragraphNode, node);
            _references.TryAdd(parsed.Label, node);
            position = parsed.NextStart;
        }

        if (position == 0)
        {
            return false;
        }

        // A definition always ends at the end of a line, so whole lines are consumed.
        int consumed = 0;
        foreach (RawSegment segment in raw.Segments)
        {
            if (segment.TextOffset >= position)
            {
                break;
            }

            consumed++;
        }

        lines.RemoveRange(0, consumed);
        if (lines.Count > 0)
        {
            // What remains of the paragraph starts after the definitions.
            paragraph.StartLine = lines[0].Line;
            paragraph.StartColumn = lines[0].Column;
        }

        return true;
    }

    private static void InsertBefore(ContainerBlockNode parent, BlockNode reference, BlockNode node)
    {
        IReadOnlyList<MarkdownNode> children = parent.Children;
        int index = children.Count - 1;
        if (index < 0 || !ReferenceEquals(children[index], reference))
        {
            index = -1;
            for (int i = 0; i < children.Count; i++)
            {
                if (ReferenceEquals(children[i], reference))
                {
                    index = i;
                    break;
                }
            }
        }

        parent.Insert(Math.Max(index, 0), node);
    }

    /// <summary>Joins the lines of a paragraph or heading with line feeds and records where each line came from.</summary>
    private RawInlineContent BuildRaw(List<LineSlice> lines, bool trimEnd)
    {
        if (lines.Count == 1)
        {
            LineSlice only = lines[0];
            int length = only.Length;
            if (trimEnd)
            {
                length = TrimmedLength(only);
            }

            return length == 0
                ? RawInlineContent.Empty
                : new RawInlineContent(_text.Substring(only.Start, length), [new RawSegment(0, length, only.Line, only.Column)]);
        }

        StringBuilder builder = new();
        List<RawSegment> segments = new(lines.Count);
        for (int i = 0; i < lines.Count; i++)
        {
            LineSlice slice = lines[i];
            int length = trimEnd && i == lines.Count - 1 ? TrimmedLength(slice) : slice.Length;
            if (i > 0)
            {
                builder.Append('\n');
            }

            segments.Add(new RawSegment(builder.Length, length, slice.Line, slice.Column));
            builder.Append(_text, slice.Start, length);
        }

        return new RawInlineContent(builder.ToString(), segments);
    }

    private int TrimmedLength(LineSlice slice)
    {
        int length = slice.Length;
        while (length > 0 && IsSpaceOrTab(_text[slice.Start + length - 1]))
        {
            length--;
        }

        return length;
    }

    /// <summary>
    /// GFM task list items: when the first paragraph of a list item starts with <c>[ ]</c>, <c>[x]</c> or
    /// <c>[X]</c> followed by white space, the marker becomes the first child of the paragraph and leaves the raw text.
    /// </summary>
    private static RawInlineContent SplitTaskListMarker(ParagraphNode paragraph, RawInlineContent raw)
    {
        string text = raw.Text;
        if (text.Length < 5 || text[0] != '[' || text[2] != ']' || text[1] is not (' ' or 'x' or 'X') || !IsSpaceOrTab(text[3]))
        {
            return raw;
        }

        int next = 3;
        while (next < text.Length && IsSpaceOrTab(text[next]))
        {
            next++;
        }

        if (next >= text.Length || text[next] == '\n')
        {
            return raw;
        }

        if (!raw.TryGetPosition(0, out int line, out int column))
        {
            return raw;
        }

        paragraph.Append(new TaskListMarkerNode(new SourceSpan(line, column, line, column + 2), text[1] != ' '));
        return raw.Slice(next, text.Length - next);
    }

    private void FinalizeCodeOrHtml(BlockState block)
    {
        List<LineSlice> lines = block.Lines ??= [];
        int count = lines.Count;
        if (block.Kind != BlockKind.FencedCode)
        {
            // Trailing blank lines are not part of an indented code block or an HTML block.
            while (count > 0 && IsBlankSlice(lines[count - 1]))
            {
                count--;
            }
        }

        StringBuilder builder = new();
        for (int i = 0; i < count; i++)
        {
            LineSlice slice = lines[i];
            builder.Append(' ', slice.ExtraSpaces).Append(_text, slice.Start, slice.Length);
            if (block.Kind != BlockKind.Html || i < count - 1)
            {
                builder.Append('\n');
            }
        }

        string literal = builder.ToString();
        switch (block.Node)
        {
            case CodeBlockNode code:
                code.Literal = literal;
                break;
            case HtmlBlockNode html:
                html.Literal = literal;
                break;
            default:
                break;
        }

        block.Lines = null;
    }

    private bool IsBlankSlice(LineSlice slice)
    {
        for (int i = 0; i < slice.Length; i++)
        {
            if (!IsSpaceOrTab(_text[slice.Start + i]))
            {
                return false;
            }
        }

        return true;
    }
}
