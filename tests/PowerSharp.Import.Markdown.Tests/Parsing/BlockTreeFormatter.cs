// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Import.Markdown.Syntax;

namespace PowerSharp.Import.Markdown.Tests.Parsing;

/// <summary>
/// Writes a syntax tree as indented text, one line per node, so a test states the expected tree shape as a string.
/// Paragraph, heading and table cell text is the raw inline content the block phase leaves for the inline phase;
/// the inline nodes of the inline phase follow as children.
/// </summary>
internal static class BlockTreeFormatter
{
    public static string Format(MarkdownNode root, bool includeSpans = false)
    {
        StringBuilder builder = new();
        Stack<(MarkdownNode Node, int Depth)> pending = new();
        pending.Push((root, 0));
        while (pending.Count > 0)
        {
            (MarkdownNode node, int depth) = pending.Pop();
            if (builder.Length > 0)
            {
                builder.Append('\n');
            }

            builder.Append(' ', depth * 2).Append(Describe(node));
            if (includeSpans)
            {
                builder.Append(" @").Append(node.Span.ToString());
            }

            for (int i = node.Children.Count - 1; i >= 0; i--)
            {
                pending.Push((node.Children[i], depth + 1));
            }
        }

        return builder.ToString();
    }

    public static string Quote(string text)
    {
        StringBuilder builder = new(text.Length + 2);
        builder.Append('"');
        foreach (char c in text)
        {
            switch (c)
            {
                case '\n':
                    builder.Append("\\n");
                    break;
                case '\r':
                    builder.Append("\\r");
                    break;
                case '\t':
                    builder.Append("\\t");
                    break;
                case '"':
                    builder.Append("\\\"");
                    break;
                case '\\':
                    builder.Append("\\\\");
                    break;
                default:
                    if (c < ' ' || c == '\u007F')
                    {
                        builder.Append("\\u").Append(((int)c).ToString("X4", CultureInfo.InvariantCulture));
                    }
                    else
                    {
                        builder.Append(c);
                    }

                    break;
            }
        }

        return builder.Append('"').ToString();
    }

    private static string Describe(MarkdownNode node)
    {
        switch (node)
        {
            case DocumentNode:
                return "document";
            case BlockQuoteNode:
                return "block_quote";
            case ListNode list:
                return list.Kind == ListKind.Bullet
                    ? $"bullet_list {list.Marker} {(list.IsTight ? "tight" : "loose")}"
                    : string.Create(CultureInfo.InvariantCulture, $"ordered_list start={list.StartNumber} {list.Marker} {(list.IsTight ? "tight" : "loose")}");
            case ListItemNode:
                return "item";
            case ThematicBreakNode:
                return "thematic_break";
            case AtxHeadingNode atx:
                return string.Create(CultureInfo.InvariantCulture, $"atx_heading {atx.Level} {RawText(atx)}");
            case SetextHeadingNode setext:
                return string.Create(CultureInfo.InvariantCulture, $"setext_heading {setext.Level} {RawText(setext)}");
            case IndentedCodeBlockNode indented:
                return $"indented_code {Quote(indented.Literal)}";
            case FencedCodeBlockNode fenced:
                return fenced.Info.Length == 0
                    ? $"fenced_code {fenced.FenceCharacter}{fenced.FenceLength} {Quote(fenced.Literal)}"
                    : $"fenced_code {fenced.FenceCharacter}{fenced.FenceLength} info={Quote(fenced.Info)} {Quote(fenced.Literal)}";
            case HtmlBlockNode html:
                return string.Create(CultureInfo.InvariantCulture, $"html_block {(int)html.Kind} {Quote(html.Literal)}");
            case LinkReferenceDefinitionNode definition:
                return definition.Title is null
                    ? $"link_definition label={Quote(definition.Label)} {Quote(definition.Destination)}"
                    : $"link_definition label={Quote(definition.Label)} {Quote(definition.Destination)} title={Quote(definition.Title)}";
            case ParagraphNode paragraph:
                return $"paragraph {RawText(paragraph)}";
            case TaskListMarkerNode task:
                return task.IsChecked ? "task_marker checked" : "task_marker unchecked";
            case TableNode table:
                return "table " + string.Join(',', table.ColumnAlignments.Select(a => a.ToString().ToLowerInvariant()));
            case TableRowNode row:
                return row.IsHeader ? "table_row header" : "table_row";
            case TableCellNode cell:
                return $"table_cell {RawText(cell)}";
            case TextNode text:
                return $"text {Quote(text.Literal)}";
            case CodeSpanNode code:
                return $"code {Quote(code.Literal)}";
            case EmphasisNode:
                return "emph";
            case StrongNode:
                return "strong";
            case StrikethroughNode:
                return "strikethrough";
            case LinkNode link:
                return link.Title is null ? $"link {Quote(link.Destination)}" : $"link {Quote(link.Destination)} title={Quote(link.Title)}";
            case ImageNode image:
                return image.Title is null ? $"image {Quote(image.Destination)}" : $"image {Quote(image.Destination)} title={Quote(image.Title)}";
            case AutolinkNode autolink:
                return $"autolink {autolink.Kind.ToString().ToLowerInvariant()} {Quote(autolink.Destination)} {Quote(autolink.Text)}";
            case RawHtmlNode html:
                return $"html_inline {Quote(html.Literal)}";
            case SoftBreakNode:
                return "softbreak";
            case HardBreakNode:
                return "hardbreak";
            default:
                return node.GetType().Name;
        }
    }

    private static string RawText(InlineContentBlockNode node)
    {
        return Quote(node.RawContent?.Text ?? "<no raw content>");
    }
}
