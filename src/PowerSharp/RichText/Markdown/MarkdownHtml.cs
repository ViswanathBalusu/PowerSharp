// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Frozen;
using System.Collections.Generic;

namespace PowerSharp.RichText.Markdown;

/// <summary>Recognizes HTML and autolinks (CommonMark 0.31.2 sections 4.6, 6.5 and 6.6), only to keep them together as text.</summary>
internal static class MarkdownHtml
{
    private static readonly string[] s_rawTextTags = ["pre", "script", "style", "textarea"];

    private static readonly FrozenSet<string> s_blockTags = new[]
    {
        "address", "article", "aside", "base", "basefont", "blockquote", "body", "caption", "center", "col", "colgroup", "dd", "details", "dialog", "dir", "div", "dl", "dt",
        "fieldset", "figcaption", "figure", "footer", "form", "frame", "frameset", "h1", "h2", "h3", "h4", "h5", "h6", "head", "header", "hr", "html", "iframe", "legend", "li",
        "link", "main", "menu", "menuitem", "nav", "noframes", "ol", "optgroup", "option", "p", "param", "search", "section", "summary", "table", "tbody", "td", "tfoot", "th",
        "thead", "title", "tr", "track", "ul",
    }.ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>Tells whether a line starts an HTML block.</summary>
    /// <param name="line">The line from the <c>&lt;</c> on.</param>
    /// <param name="interruptsParagraph">Whether a paragraph is open, which a block of another complete tag cannot interrupt.</param>
    /// <param name="terminators">The texts one of which ends the block in its line; empty when a blank line does.</param>
    /// <returns><see langword="true"/> when it does.</returns>
    public static bool TryStartBlock(ReadOnlySpan<char> line, bool interruptsParagraph, out string[] terminators)
    {
        terminators = [];
        if (line.Length < 2 || line[0] != '<')
        {
            return false;
        }

        if (line.StartsWith("<!--", StringComparison.Ordinal))
        {
            terminators = ["-->"];
            return true;
        }

        if (line[1] == '?')
        {
            terminators = ["?>"];
            return true;
        }

        if (line.StartsWith("<![CDATA[", StringComparison.Ordinal))
        {
            terminators = ["]]>"];
            return true;
        }

        if (line[1] == '!')
        {
            terminators = [">"];
            return line.Length > 2 && char.IsAsciiLetter(line[2]);
        }

        bool isClosing = line[1] == '/';
        int start = isClosing ? 2 : 1;
        int end = start;
        while (end < line.Length && end - start < 16 && char.IsAsciiLetterOrDigit(line[end]))
        {
            end++;
        }

        string name = line[start..end].ToString();
        bool isDelimited = end == line.Length || line[end] is ' ' or '\t' or '>';
        if (!isClosing && isDelimited && Array.Exists(s_rawTextTags, tag => tag.Equals(name, StringComparison.OrdinalIgnoreCase)))
        {
            terminators = ["</pre>", "</script>", "</style>", "</textarea>"];
            return true;
        }

        if (s_blockTags.Contains(name) && (isDelimited || line[end..].StartsWith("/>", StringComparison.Ordinal)))
        {
            return true;
        }

        var searches = new Dictionary<string, int>(StringComparer.Ordinal);
        int length = interruptsParagraph ? 0 : ScanTag(line.ToString(), 0, line.Length, searches);
        return length > 0 && line[length..].Trim(" \t").IsEmpty;
    }

    /// <summary>Reads raw inline HTML: a tag, comment, processing instruction, declaration or CDATA section.</summary>
    /// <param name="text">The text.</param>
    /// <param name="start">The offset of the <c>&lt;</c>.</param>
    /// <param name="end">The end of the text.</param>
    /// <param name="searches">Where each terminator was found last, kept for the whole text so that no stretch is searched twice.</param>
    /// <returns>The offset behind it, or -1.</returns>
    public static int ScanInline(string text, int start, int end, Dictionary<string, int> searches)
    {
        ReadOnlySpan<char> rest = text.AsSpan(start, end - start);
        if (rest.StartsWith("<!-->", StringComparison.Ordinal))
        {
            return start + 5;
        }

        if (rest.StartsWith("<!--->", StringComparison.Ordinal))
        {
            return start + 6;
        }

        if (rest.StartsWith("<!--", StringComparison.Ordinal))
        {
            return Find(text, "-->", start + 4, end, searches);
        }

        if (rest.StartsWith("<?", StringComparison.Ordinal))
        {
            return Find(text, "?>", start + 2, end, searches);
        }

        if (rest.StartsWith("<![CDATA[", StringComparison.Ordinal))
        {
            return Find(text, "]]>", start + 9, end, searches);
        }

        return rest.Length > 2 && rest[1] == '!' && char.IsAsciiLetter(rest[2]) ? Find(text, ">", start + 3, end, searches) : ScanTag(text, start, end, searches);
    }

    /// <summary>Reads an autolink: an absolute URI or an e-mail address in angle brackets.</summary>
    /// <param name="text">The text.</param>
    /// <param name="start">The offset of the <c>&lt;</c>.</param>
    /// <param name="end">The end of the text.</param>
    /// <returns>The offset behind it, or -1.</returns>
    public static int ScanAutolink(string text, int start, int end)
    {
        int i = start + 1;
        if (i < end && char.IsAsciiLetter(text[i]))
        {
            int scheme = i;
            while (i < end && i - scheme < 33 && (char.IsAsciiLetterOrDigit(text[i]) || text[i] is '+' or '.' or '-'))
            {
                i++;
            }

            if (i < end && text[i] == ':' && i - scheme is >= 2 and <= 32)
            {
                int stop = text.AsSpan(i, end - i).IndexOfAnyInRange('\0', ' ');
                int close = text.AsSpan(i, end - i).IndexOfAny('<', '>');
                return close >= 0 && text[i + close] == '>' && (stop < 0 || stop > close) ? i + close + 1 : -1;
            }
        }

        // The local part is bounded by the characters it may hold; an address has at most 64 of them (RFC 5321), CommonMark sets no limit.
        i = start + 1;
        while (i < end && (char.IsAsciiLetterOrDigit(text[i]) || ".!#$%&'*+/=?^_`{|}~-".Contains(text[i], StringComparison.Ordinal)))
        {
            i++;
        }

        if (i == start + 1 || i >= end || text[i] != '@')
        {
            return -1;
        }

        while (true)
        {
            int label = ++i;
            while (i < end && (char.IsAsciiLetterOrDigit(text[i]) || text[i] == '-'))
            {
                i++;
            }

            if (i == label || i - label > 63 || text[label] == '-' || text[i - 1] == '-' || i >= end)
            {
                return -1;
            }

            if (text[i] != '.')
            {
                return text[i] == '>' ? i + 1 : -1;
            }
        }
    }

    private static int ScanTag(string text, int start, int end, Dictionary<string, int> searches)
    {
        int i = start + 1;
        bool isClosing = i < end && text[i] == '/';
        if (isClosing)
        {
            i++;
        }

        if (i >= end || !char.IsAsciiLetter(text[i]))
        {
            return -1;
        }

        while (i < end && (char.IsAsciiLetterOrDigit(text[i]) || text[i] == '-'))
        {
            i++;
        }

        while (true)
        {
            int space = i;
            i = SkipWhitespace(text, i, end);
            if (i >= end)
            {
                return -1;
            }

            if (text[i] == '>')
            {
                return i + 1;
            }

            if (isClosing)
            {
                return -1;
            }

            if (text[i] == '/')
            {
                return i + 1 < end && text[i + 1] == '>' ? i + 2 : -1;
            }

            if (i == space || !(char.IsAsciiLetter(text[i]) || text[i] is '_' or ':'))
            {
                return -1;
            }

            while (i < end && (char.IsAsciiLetterOrDigit(text[i]) || text[i] is '_' or ':' or '.' or '-'))
            {
                i++;
            }

            int equals = SkipWhitespace(text, i, end);
            if (equals >= end || text[equals] != '=')
            {
                continue;
            }

            i = SkipWhitespace(text, equals + 1, end);
            if (i >= end)
            {
                return -1;
            }

            if (text[i] is '"' or '\'')
            {
                i = Find(text, text[i] == '"' ? "\"" : "'", i + 1, end, searches);
                if (i < 0)
                {
                    return -1;
                }

                continue;
            }

            int value = i;
            while (i < end && text[i] is not (' ' or '\t' or '\n' or '"' or '\'' or '=' or '<' or '>' or '`'))
            {
                i++;
            }

            if (i == value)
            {
                return -1;
            }
        }
    }

    private static int SkipWhitespace(string text, int i, int end)
    {
        while (i < end && text[i] is ' ' or '\t' or '\n')
        {
            i++;
        }

        return i;
    }

    // Finds a terminator and returns the offset behind it. The last result answers every search that starts in front of it.
    private static int Find(string text, string terminator, int from, int end, Dictionary<string, int> searches)
    {
        if (!searches.TryGetValue(terminator, out int found) || (found >= 0 && found < from))
        {
            found = from > end ? -1 : text.IndexOf(terminator, from, end - from, StringComparison.Ordinal);
            searches[terminator] = found;
        }

        return found < 0 ? -1 : found + terminator.Length;
    }
}
