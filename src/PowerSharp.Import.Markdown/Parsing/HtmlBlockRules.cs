// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Frozen;

namespace PowerSharp.Import.Markdown.Parsing;

/// <summary>The start and end conditions of HTML blocks (CommonMark 0.31.2, section 4.6).</summary>
internal static class HtmlBlockRules
{
    private static readonly FrozenSet<string> s_blockTagNames = FrozenSet.ToFrozenSet(
        [
            "address", "article", "aside", "base", "basefont", "blockquote", "body", "caption", "center", "col",
            "colgroup", "dd", "details", "dialog", "dir", "div", "dl", "dt", "fieldset", "figcaption", "figure",
            "footer", "form", "frame", "frameset", "h1", "h2", "h3", "h4", "h5", "h6", "head", "header", "hr", "html",
            "iframe", "legend", "li", "link", "main", "menu", "menuitem", "nav", "noframes", "ol", "optgroup",
            "option", "p", "param", "search", "section", "summary", "table", "tbody", "td", "tfoot", "th", "thead",
            "title", "tr", "track", "ul",
        ],
        StringComparer.OrdinalIgnoreCase);

    private static readonly FrozenSet<string> s_rawTextNames = FrozenSet.ToFrozenSet(
        ["script", "pre", "style", "textarea"],
        StringComparer.OrdinalIgnoreCase);

    /// <summary>Finds the start condition that a line opens.</summary>
    /// <param name="line">The line from its first non-space character, which is the <c>&lt;</c>.</param>
    /// <param name="allowCompleteTag">Whether condition 7 may apply; it cannot interrupt a paragraph.</param>
    /// <returns>The condition number 1 to 7, or 0 when the line does not start an HTML block.</returns>
    public static int MatchStart(ReadOnlySpan<char> line, bool allowCompleteTag)
    {
        if (line.Length < 2 || line[0] != '<')
        {
            return 0;
        }

        // Condition 1: <script, <pre, <style or <textarea followed by a space, a tab, > or the end of the line.
        int nameEnd = 1;
        while (nameEnd < line.Length && char.IsAsciiLetter(line[nameEnd]))
        {
            nameEnd++;
        }

        if (nameEnd > 1 && s_rawTextNames.GetAlternateLookup<ReadOnlySpan<char>>().Contains(line[1..nameEnd])
            && (nameEnd == line.Length || line[nameEnd] is ' ' or '\t' or '>'))
        {
            return 1;
        }

        if (line.StartsWith("<!--", StringComparison.Ordinal))
        {
            return 2;
        }

        if (line[1] == '?')
        {
            return 3;
        }

        if (line[1] == '!')
        {
            if (line.StartsWith("<![CDATA[", StringComparison.Ordinal))
            {
                return 5;
            }

            if (line.Length > 2 && char.IsAsciiLetter(line[2]))
            {
                return 4;
            }
        }

        // Condition 6: a block-level tag name, opening or closing.
        int nameStart = line[1] == '/' ? 2 : 1;
        int alnumEnd = nameStart;
        while (alnumEnd < line.Length && char.IsAsciiLetterOrDigit(line[alnumEnd]))
        {
            alnumEnd++;
        }

        if (alnumEnd > nameStart
            && s_blockTagNames.GetAlternateLookup<ReadOnlySpan<char>>().Contains(line[nameStart..alnumEnd])
            && (alnumEnd == line.Length || line[alnumEnd] is ' ' or '\t' or '>' || line[alnumEnd..].StartsWith("/>", StringComparison.Ordinal)))
        {
            return 6;
        }

        // Condition 7: a complete open or closing tag alone on the line.
        if (allowCompleteTag && TryScanCompleteTag(line, out int end, out ReadOnlySpan<char> tagName)
            && !s_rawTextNames.GetAlternateLookup<ReadOnlySpan<char>>().Contains(tagName))
        {
            int rest = end;
            while (rest < line.Length && line[rest] is ' ' or '\t')
            {
                rest++;
            }

            if (rest == line.Length)
            {
                return 7;
            }
        }

        return 0;
    }

    /// <summary>Tells whether a line ends the HTML block of a start condition 1 to 5.</summary>
    /// <param name="kind">The condition number.</param>
    /// <param name="line">The part of the line from the offset where the block content starts.</param>
    /// <returns><see langword="true"/> when the line contains the end condition.</returns>
    public static bool MatchesEnd(int kind, ReadOnlySpan<char> line)
    {
        switch (kind)
        {
            case 1:
                return line.Contains("</script>", StringComparison.OrdinalIgnoreCase)
                    || line.Contains("</pre>", StringComparison.OrdinalIgnoreCase)
                    || line.Contains("</style>", StringComparison.OrdinalIgnoreCase)
                    || line.Contains("</textarea>", StringComparison.OrdinalIgnoreCase);
            case 2:
                return line.Contains("-->", StringComparison.Ordinal);
            case 3:
                return line.Contains("?>", StringComparison.Ordinal);
            case 4:
                return line.Contains('>');
            case 5:
                return line.Contains("]]>", StringComparison.Ordinal);
            default:
                return false;
        }
    }

    /// <summary>
    /// Scans a complete open tag or closing tag (section 6.6) that starts at the first character of the text. Both
    /// are confined to the text, which is one line here.
    /// </summary>
    /// <param name="text">The text, starting with <c>&lt;</c>.</param>
    /// <param name="end">The offset after the closing <c>&gt;</c>.</param>
    /// <param name="tagName">The tag name.</param>
    /// <returns><see langword="true"/> when a complete tag starts the text.</returns>
    public static bool TryScanCompleteTag(ReadOnlySpan<char> text, out int end, out ReadOnlySpan<char> tagName)
    {
        end = 0;
        tagName = default;
        if (text.Length < 3 || text[0] != '<')
        {
            return false;
        }

        bool closing = text[1] == '/';
        int i = closing ? 2 : 1;
        int nameStart = i;
        if (i >= text.Length || !char.IsAsciiLetter(text[i]))
        {
            return false;
        }

        while (i < text.Length && (char.IsAsciiLetterOrDigit(text[i]) || text[i] == '-'))
        {
            i++;
        }

        tagName = text[nameStart..i];
        if (closing)
        {
            i = SkipWhitespace(text, i);
            if (i < text.Length && text[i] == '>')
            {
                end = i + 1;
                return true;
            }

            return false;
        }

        while (true)
        {
            int afterSpace = SkipWhitespace(text, i);
            if (afterSpace >= text.Length)
            {
                return false;
            }

            char c = text[afterSpace];
            if (c == '>')
            {
                end = afterSpace + 1;
                return true;
            }

            if (c == '/')
            {
                if (afterSpace + 1 < text.Length && text[afterSpace + 1] == '>')
                {
                    end = afterSpace + 2;
                    return true;
                }

                return false;
            }

            if (afterSpace == i || !IsAttributeNameStart(c))
            {
                return false;
            }

            i = afterSpace + 1;
            while (i < text.Length && IsAttributeNameChar(text[i]))
            {
                i++;
            }

            int afterName = SkipWhitespace(text, i);
            if (afterName < text.Length && text[afterName] == '=')
            {
                int valueStart = SkipWhitespace(text, afterName + 1);
                if (valueStart >= text.Length)
                {
                    return false;
                }

                char v = text[valueStart];
                if (v is '"' or '\'')
                {
                    int close = text[(valueStart + 1)..].IndexOf(v);
                    if (close < 0)
                    {
                        return false;
                    }

                    i = valueStart + 1 + close + 1;
                }
                else
                {
                    int k = valueStart;
                    while (k < text.Length && text[k] is not (' ' or '\t' or '"' or '\'' or '=' or '<' or '>' or '`'))
                    {
                        k++;
                    }

                    if (k == valueStart)
                    {
                        return false;
                    }

                    i = k;
                }
            }
        }
    }

    private static int SkipWhitespace(ReadOnlySpan<char> text, int i)
    {
        while (i < text.Length && text[i] is ' ' or '\t' or '\n' or '\r')
        {
            i++;
        }

        return i;
    }

    private static bool IsAttributeNameStart(char c)
    {
        return char.IsAsciiLetter(c) || c is '_' or ':';
    }

    private static bool IsAttributeNameChar(char c)
    {
        return char.IsAsciiLetterOrDigit(c) || c is '_' or '.' or ':' or '-';
    }
}
