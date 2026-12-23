// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Text;
using PowerSharp.Import.Markdown.Syntax;

namespace PowerSharp.Import.Markdown.Mapping;

/// <summary>
/// Maps inline content to the Markdown subset of <c>DeckOutline</c> (spec 40 FR-ENH-063): strong, emphasis, code and web and mail links. The subset has no
/// strikethrough and no escapes, so struck text stays as plain text. Images and raw HTML give no text here.
/// </summary>
internal static class InlineMapper
{
    /// <summary>Returns the text with the marks of the subset.</summary>
    public static string Markdown(MarkdownNode node)
    {
        var text = new StringBuilder();
        Append(text, node, marks: true);
        return text.ToString().Trim();
    }

    /// <summary>Returns the text alone, for titles, table cells and alternative texts, which the builder takes as written.</summary>
    public static string Plain(MarkdownNode node)
    {
        var text = new StringBuilder();
        Append(text, node, marks: false);
        return text.ToString().Trim();
    }

    /// <summary>Returns code between backticks that its content does not end.</summary>
    public static string Code(string code)
    {
        int longest = 0;
        int run = 0;
        foreach (char c in code)
        {
            run = c == '`' ? run + 1 : 0;
            longest = Math.Max(longest, run);
        }

        string fence = new('`', longest + 1);
        return fence + code + fence;
    }

    private static void Append(StringBuilder text, MarkdownNode node, bool marks)
    {
        foreach (MarkdownNode child in node.Children)
        {
            switch (child)
            {
                case TextNode leaf:
                    _ = text.Append(leaf.Literal);
                    break;
                case CodeSpanNode code:
                    _ = text.Append(marks ? Code(code.Literal) : code.Literal);
                    break;
                case SoftBreakNode or HardBreakNode:
                    _ = text.Append(' ');
                    break;
                case EmphasisNode:
                    Wrap(text, child, marks ? "*" : string.Empty, marks);
                    break;
                case StrongNode:
                    Wrap(text, child, marks ? "**" : string.Empty, marks);
                    break;
                case LinkNode link when marks && IsWebAddress(link.Destination):
                    _ = text.Append('[');
                    Append(text, link, marks);
                    _ = text.Append("](").Append(link.Destination).Append(')');
                    break;
                case AutolinkNode auto:
                    _ = marks && IsWebAddress(auto.Destination) ? text.Append('[').Append(auto.Text).Append("](").Append(auto.Destination).Append(')') : text.Append(auto.Text);
                    break;
                case ImageNode or RawHtmlNode or TaskListMarkerNode:
                    break;
                default:
                    Append(text, child, marks);
                    break;
            }
        }
    }

    private static void Wrap(StringBuilder text, MarkdownNode node, string mark, bool marks)
    {
        _ = text.Append(mark);
        Append(text, node, marks);
        _ = text.Append(mark);
    }

    private static bool IsWebAddress(string url)
    {
        return Uri.TryCreate(url, UriKind.Absolute, out Uri? address) && (address.Scheme == Uri.UriSchemeHttp || address.Scheme == Uri.UriSchemeHttps || address.Scheme == Uri.UriSchemeMailto)
            && url.AsSpan().IndexOfAny(' ', ')') < 0;
    }
}
