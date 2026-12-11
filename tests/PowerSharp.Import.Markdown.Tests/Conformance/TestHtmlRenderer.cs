// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Import.Markdown.Syntax;

namespace PowerSharp.Import.Markdown.Tests.Conformance;

/// <summary>
/// A test-only HTML renderer for the syntax tree, written to produce the HTML of the CommonMark specification
/// examples byte for byte (the output conventions of the reference implementations: a line ending after each block
/// tag, <c>&lt;br /&gt;</c>, attribute escaping, percent-encoded link destinations) and the GFM table, strikethrough
/// and task-list output. It walks the tree without recursion, so deep trees from pathological inputs render too.
/// </summary>
internal static class TestHtmlRenderer
{
    // Characters that stay unencoded in a URL besides ASCII letters and digits (the "mdurl" encoder default that
    // the reference implementations use).
    private const string UrlSafe = ";/?:@&=+$,-_.!~*'()#";

    public static string Render(MarkdownNode root)
    {
        Writer writer = new();
        Stack<(MarkdownNode Node, bool Entering)> pending = new();
        pending.Push((root, true));
        while (pending.Count > 0)
        {
            (MarkdownNode node, bool entering) = pending.Pop();
            if (entering)
            {
                pending.Push((node, false));
                for (int i = node.Children.Count - 1; i >= 0; i--)
                {
                    pending.Push((node.Children[i], true));
                }
            }

            RenderNode(writer, node, entering);
        }

        return writer.ToString();
    }

    private static void RenderNode(Writer w, MarkdownNode node, bool entering)
    {
        if (!entering && node is TextNode or SoftBreakNode or HardBreakNode or CodeSpanNode or RawHtmlNode or AutolinkNode or TaskListMarkerNode)
        {
            return;
        }

        switch (node)
        {
            case DocumentNode:
            case LinkReferenceDefinitionNode:
                break;
            case ParagraphNode paragraph:
                if (paragraph.Parent is ListItemNode { Parent: ListNode { IsTight: true } })
                {
                    break;
                }

                if (entering)
                {
                    w.Cr();
                    w.Tag("<p>");
                }
                else
                {
                    w.Tag("</p>");
                    w.Cr();
                }

                break;
            case HeadingNode heading:
                if (entering)
                {
                    w.Cr();
                    w.Tag(string.Create(CultureInfo.InvariantCulture, $"<h{heading.Level}>"));
                }
                else
                {
                    w.Tag(string.Create(CultureInfo.InvariantCulture, $"</h{heading.Level}>"));
                    w.Cr();
                }

                break;
            case ThematicBreakNode:
                if (entering)
                {
                    w.Cr();
                    w.Tag("<hr />");
                    w.Cr();
                }

                break;
            case BlockQuoteNode:
                w.Cr();
                w.Tag(entering ? "<blockquote>" : "</blockquote>");
                w.Cr();
                break;
            case ListNode list:
                w.Cr();
                if (entering)
                {
                    w.Tag(list.Kind == ListKind.Bullet
                        ? "<ul>"
                        : list.StartNumber == 1 ? "<ol>" : string.Create(CultureInfo.InvariantCulture, $"<ol start=\"{list.StartNumber}\">"));
                }
                else
                {
                    w.Tag(list.Kind == ListKind.Bullet ? "</ul>" : "</ol>");
                }

                w.Cr();
                break;
            case ListItemNode:
                if (entering)
                {
                    w.Tag("<li>");
                }
                else
                {
                    w.Tag("</li>");
                    w.Cr();
                }

                break;
            case CodeBlockNode code:
                if (entering)
                {
                    string language = code is FencedCodeBlockNode fenced ? fenced.Language : string.Empty;
                    w.Cr();
                    w.Tag(language.Length == 0 ? "<pre><code>" : $"<pre><code class=\"language-{Escape(language)}\">");
                    w.Text(code.Literal);
                    w.Tag("</code></pre>");
                    w.Cr();
                }

                break;
            case HtmlBlockNode html:
                if (entering)
                {
                    w.Cr();
                    w.Raw(html.Literal);
                    w.Cr();
                }

                break;
            case TableNode table:
                if (entering)
                {
                    w.Cr();
                    w.Tag("<table>");
                    w.Cr();
                }
                else
                {
                    if (table.Children.Count > 1)
                    {
                        w.Tag("</tbody>");
                        w.Cr();
                    }

                    w.Tag("</table>");
                    w.Cr();
                }

                break;
            case TableRowNode row:
                if (entering)
                {
                    if (row.IsHeader)
                    {
                        w.Tag("<thead>");
                        w.Cr();
                    }
                    else if (row.Parent!.Children[0] is TableRowNode { IsHeader: true } && ReferenceEquals(row.Parent.Children[1], row))
                    {
                        w.Tag("<tbody>");
                        w.Cr();
                    }

                    w.Tag("<tr>");
                    w.Cr();
                }
                else
                {
                    w.Tag("</tr>");
                    w.Cr();
                    if (row.IsHeader)
                    {
                        w.Tag("</thead>");
                        w.Cr();
                    }
                }

                break;
            case TableCellNode cell:
                string cellTag = cell.Parent is TableRowNode { IsHeader: true } ? "th" : "td";
                if (entering)
                {
                    string align = cell.Alignment switch
                    {
                        TableAlignment.Left => " align=\"left\"",
                        TableAlignment.Center => " align=\"center\"",
                        TableAlignment.Right => " align=\"right\"",
                        _ => string.Empty,
                    };
                    w.Tag($"<{cellTag}{align}>");
                }
                else
                {
                    w.Tag($"</{cellTag}>");
                    w.Cr();
                }

                break;
            case TextNode text:
                w.Text(text.Literal);
                break;
            case SoftBreakNode:
                w.Raw("\n");
                break;
            case HardBreakNode:
                w.Tag("<br />");
                w.Raw("\n");
                break;
            case CodeSpanNode codeSpan:
                w.Tag("<code>");
                w.Text(codeSpan.Literal);
                w.Tag("</code>");
                break;
            case RawHtmlNode rawHtml:
                if (w.InAltText)
                {
                    w.Text(rawHtml.Literal);
                }
                else
                {
                    w.Raw(rawHtml.Literal);
                }

                break;
            case EmphasisNode:
                w.Tag(entering ? "<em>" : "</em>");
                break;
            case StrongNode:
                w.Tag(entering ? "<strong>" : "</strong>");
                break;
            case StrikethroughNode:
                w.Tag(entering ? "<del>" : "</del>");
                break;
            case LinkNode link:
                if (entering)
                {
                    w.Tag($"<a href=\"{Escape(NormalizeUrl(link.Destination))}\"{TitleAttribute(link.Title)}>");
                }
                else
                {
                    w.Tag("</a>");
                }

                break;
            case ImageNode image:
                if (entering)
                {
                    // An image inside an image description contributes only its own description text.
                    w.Tag($"<img src=\"{Escape(NormalizeUrl(image.Destination))}\" alt=\"");
                    w.AltDepth++;
                }
                else
                {
                    w.AltDepth--;
                    w.Tag($"\"{TitleAttribute(image.Title)} />");
                }

                break;
            case AutolinkNode autolink:
                w.Tag($"<a href=\"{Escape(NormalizeUrl(autolink.Destination))}\">");
                w.Text(autolink.Text);
                w.Tag("</a>");
                break;
            case TaskListMarkerNode task:
                w.Tag(task.IsChecked ? "<input checked=\"\" disabled=\"\" type=\"checkbox\"> " : "<input disabled=\"\" type=\"checkbox\"> ");
                break;
            default:
                throw new InvalidOperationException($"The test renderer does not know {node.GetType().Name}.");
        }
    }

    private static string TitleAttribute(string? title)
    {
        return string.IsNullOrEmpty(title) ? string.Empty : $" title=\"{Escape(title)}\"";
    }

    public static string Escape(string text)
    {
        StringBuilder builder = new(text.Length);
        foreach (char c in text)
        {
            builder.Append(c switch
            {
                '&' => "&amp;",
                '<' => "&lt;",
                '>' => "&gt;",
                '"' => "&quot;",
                _ => c.ToString(),
            });
        }

        return builder.ToString();
    }

    /// <summary>Percent-encodes a URL as the reference implementations do: existing <c>%XX</c> escapes stay, unsafe characters are UTF-8 encoded.</summary>
    public static string NormalizeUrl(string url)
    {
        StringBuilder builder = new(url.Length);
        for (int i = 0; i < url.Length; i++)
        {
            char c = url[i];
            if (c == '%' && i + 2 < url.Length && char.IsAsciiHexDigit(url[i + 1]) && char.IsAsciiHexDigit(url[i + 2]))
            {
                builder.Append(url, i, 3);
                i += 2;
            }
            else if (char.IsAsciiLetterOrDigit(c) || UrlSafe.Contains(c, StringComparison.Ordinal))
            {
                builder.Append(c);
            }
            else
            {
                string scalar;
                if (char.IsHighSurrogate(c) && i + 1 < url.Length && char.IsLowSurrogate(url[i + 1]))
                {
                    scalar = url.Substring(i, 2);
                    i++;
                }
                else
                {
                    scalar = char.IsSurrogate(c) ? "\uFFFD" : c.ToString();
                }

                foreach (byte b in Encoding.UTF8.GetBytes(scalar))
                {
                    builder.Append('%').Append(b.ToString("X2", CultureInfo.InvariantCulture));
                }
            }
        }

        return builder.ToString();
    }

    private sealed class Writer
    {
        private readonly StringBuilder _builder = new();

        public int AltDepth { get; set; }

        public bool InAltText => AltDepth > 0;

        public void Tag(string tag)
        {
            if (AltDepth == 0)
            {
                _builder.Append(tag);
            }
        }

        public void Text(string text)
        {
            _builder.Append(Escape(text));
        }

        public void Raw(string text)
        {
            _builder.Append(text);
        }

        public void Cr()
        {
            if (_builder.Length > 0 && _builder[^1] != '\n')
            {
                _builder.Append('\n');
            }
        }

        public override string ToString()
        {
            return _builder.ToString();
        }
    }
}
