// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace PowerSharp.AgentInterface.Builder;

/// <summary>What a paragraph of the Markdown subset is.</summary>
internal enum MarkdownKind
{
    /// <summary>Text without a bullet.</summary>
    Paragraph,

    /// <summary>An item of a bulleted list.</summary>
    Bullet,

    /// <summary>An item of a numbered list.</summary>
    Number,
}

/// <summary>Text with one formatting.</summary>
internal readonly record struct MarkdownSpan(string Text, bool Bold = false, bool Italic = false, bool Code = false, string? Url = null);

/// <summary>A paragraph with its list level from 0 to 8, and its number in a numbered list.</summary>
internal sealed record MarkdownParagraph(MarkdownKind Kind, int Level, int Number, IReadOnlyList<MarkdownSpan> Spans)
{
    /// <summary>Gets the text without formatting.</summary>
    internal string Text => string.Concat(Spans.Select(static span => span.Text));

    /// <summary>Cuts the paragraph in two; the white space around the cut goes.</summary>
    internal (MarkdownParagraph Head, MarkdownParagraph Tail) Cut(int position)
    {
        var head = new List<MarkdownSpan>();
        var tail = new List<MarkdownSpan>();
        int start = 0;
        foreach (MarkdownSpan span in Spans)
        {
            int cut = Math.Clamp(position - start, 0, span.Text.Length);
            if (cut > 0)
            {
                head.Add(span with { Text = span.Text[..cut] });
            }

            string rest = tail.Count == 0 ? span.Text[cut..].TrimStart() : span.Text[cut..];
            if (rest.Length > 0)
            {
                tail.Add(span with { Text = rest });
            }

            start += span.Text.Length;
        }

        if (head.Count > 0)
        {
            head[^1] = head[^1] with { Text = head[^1].Text.TrimEnd() };
        }

        return (this with { Spans = head }, this with { Spans = tail });
    }
}

/// <summary>Reads the Markdown subset of outlines (FR-AIX-180).</summary>
/// <remarks>
/// <para>
/// <b>Blocks:</b> an empty line ends a paragraph, and the lines of a paragraph are joined with a space. A line that starts with <c>-</c>, <c>*</c> or <c>+</c>
/// and a space is a bullet, and one that starts with a number, <c>.</c> or <c>)</c> and a space is a numbered item. An item that is indented by at least two
/// spaces more than the one above is one level deeper; a tab counts as four spaces.
/// </para>
/// <para>
/// <b>Text:</b> <c>**bold**</c>, <c>__bold__</c>, <c>*italic*</c>, <c>_italic_</c>, <c>***both***</c>, <c>`code`</c> and <c>[text](url)</c> with an http, https or
/// mailto address of at most 2,048 characters. An underscore inside a word is no mark. Everything else stays as it is written: headings, quotes, tables, pictures, HTML and backslashes.
/// </para>
/// </remarks>
internal static class MarkdownSubset
{
    /// <summary>The deepest level that a paragraph of a slide can have.</summary>
    internal const int MaxLevel = 8;

    /// <summary>The most characters of the address of a link; a link with a longer one stays as it is written.</summary>
    internal const int MaxAddressLength = 2_048;

    private const int MaxNesting = 16;
    private const int TabWidth = 4;

    /// <summary>Reads a text with paragraphs and lists.</summary>
    internal static List<MarkdownParagraph> Read(string text)
    {
        var result = new List<MarkdownParagraph>();
        var indents = new List<int>();
        var lines = new List<string>();
        (MarkdownKind Kind, int Level, int Number) open = default;
        foreach (string line in Clean(text).Split('\n'))
        {
            string trimmed = line.Trim();
            if (trimmed.Length == 0)
            {
                Close();
                continue;
            }

            int indent = Indent(line);
            if (Marker(trimmed, out int number) is int length and > 0)
            {
                Close();
                while (indents.Count > 0 && indent < indents[^1])
                {
                    indents.RemoveAt(indents.Count - 1);
                }

                if (indents.Count == 0 || indent >= indents[^1] + 2)
                {
                    indents.Add(indent);
                }

                open = (number >= 0 ? MarkdownKind.Number : MarkdownKind.Bullet, Math.Min(indents.Count - 1, MaxLevel), Math.Max(number, 0));
                lines.Add(trimmed[length..].TrimStart());
                continue;
            }

            if (lines.Count == 0)
            {
                if (indent == 0)
                {
                    indents.Clear();
                }

                open = default;
            }

            lines.Add(trimmed);
        }

        Close();
        return result;

        void Close()
        {
            if (lines.Count > 0)
            {
                result.Add(new MarkdownParagraph(open.Kind, open.Level, open.Number, ReadInline(string.Join(' ', lines))));
                lines.Clear();
            }
        }
    }

    /// <summary>Reads the marks inside a line. A line break becomes a space.</summary>
    internal static List<MarkdownSpan> ReadInline(string text)
    {
        return new Inline(Clean(text).Replace('\n', ' ')).Read();
    }

    /// <summary>Makes the line ends one character and takes out characters that a presentation cannot hold.</summary>
    internal static string Clean(string text)
    {
        string lines = text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Replace('\v', '\n');
        if (lines.All(static c => (c >= ' ' && !char.IsSurrogate(c) && c < '\uFFFE') || c is '\n' or '\t'))
        {
            return lines;
        }

        var kept = new System.Text.StringBuilder(lines.Length);
        foreach (System.Text.Rune rune in lines.EnumerateRunes())
        {
            // An unpaired surrogate comes as U+FFFD.
            if (rune.Value >= ' ' ? rune.Value is not (0xFFFE or 0xFFFF) : rune.Value is '\n' or '\t')
            {
                _ = kept.Append(rune.ToString());
            }
        }

        return kept.ToString();
    }

    private static int Indent(string line)
    {
        int width = 0;
        foreach (char c in line)
        {
            if (c is not (' ' or '\t'))
            {
                break;
            }

            width += c == '\t' ? TabWidth : 1;
        }

        return width;
    }

    // The length of the list mark with its space, or 0; the number is -1 for a bullet.
    private static int Marker(string line, out int number)
    {
        number = -1;
        if (line.Length > 2 && line[0] is '-' or '*' or '+')
        {
            return line.Length > 2 && line[1] is ' ' or '\t' ? 2 : 0;
        }

        int digits = 0;
        while (digits < line.Length && digits < 5 && char.IsAsciiDigit(line[digits]))
        {
            digits++;
        }

        if (digits is 0 or 5 || line.Length < digits + 3 || line[digits] is not ('.' or ')') || line[digits + 1] is not (' ' or '\t'))
        {
            return 0;
        }

        number = int.Parse(line.AsSpan(0, digits), CultureInfo.InvariantCulture);
        return digits + 2;
    }

    private sealed class Inline(string text)
    {
        private readonly List<MarkdownSpan> _spans = [];
        private readonly int[] _brackets = MatchBrackets(text);

        // Marks that have no end before a position, so that a text full of open marks is not searched again and again.
        private readonly HashSet<(char Mark, int Length, int End)> _unclosed = [];

        internal List<MarkdownSpan> Read()
        {
            Read(0, text.Length, default, 0);
            return _spans;
        }

        private void Read(int start, int end, MarkdownSpan style, int depth)
        {
            int literal = start;
            int i = start;
            while (i < end)
            {
                char c = text[i];
                int next = c switch
                {
                    '`' => Code(i, end, style, literal),
                    '[' when depth < MaxNesting && style.Url is null => Link(i, end, style, depth, literal),
                    '*' or '_' when depth < MaxNesting => Emphasis(i, end, style, depth, literal),
                    _ => 0,
                };
                if (next > 0)
                {
                    literal = i = next;
                }
                else
                {
                    i += c is '`' or '*' or '_' ? Run(i, end) : 1;
                }
            }

            Add(literal, end, style);
        }

        private int Code(int i, int end, MarkdownSpan style, int literal)
        {
            int close = CodeEnd(i, end);
            if (close == 0)
            {
                return 0;
            }

            int marks = Run(i, end);
            Add(literal, i, style);
            Add(i + marks, close - marks, style with { Code = true });
            return close;
        }

        private int Link(int i, int end, MarkdownSpan style, int depth, int literal)
        {
            int label = _brackets[i];
            if (label <= i + 1 || label + 1 >= end || text[label + 1] != '(' || (i > 0 && text[i - 1] == '!'))
            {
                return 0;
            }

            // The search is bounded: many open links in a row would each go through all of the text that follows.
            int close = text.IndexOf(')', label + 2, Math.Min(end - label - 2, MaxAddressLength + 1));
            string url = close < 0 ? string.Empty : text[(label + 2)..close];
            if (url.Any(char.IsWhiteSpace) || !Uri.TryCreate(url, UriKind.Absolute, out Uri? address) || (address.Scheme != Uri.UriSchemeHttp && address.Scheme != Uri.UriSchemeHttps && address.Scheme != Uri.UriSchemeMailto))
            {
                return 0;
            }

            Add(literal, i, style);
            Read(i + 1, label, style with { Url = url }, depth + 1);
            return close + 1;
        }

        private int Emphasis(int i, int end, MarkdownSpan style, int depth, int literal)
        {
            char mark = text[i];
            int marks = Run(i, end);
            int inside = i + marks;
            if (marks > 3 || inside >= end || char.IsWhiteSpace(text[inside]) || (mark == '_' && i > 0 && char.IsLetterOrDigit(text[i - 1])))
            {
                return 0;
            }

            int close = Closer(mark, marks, inside, end);
            if (close == 0)
            {
                return 0;
            }

            Add(literal, i, style);
            Read(inside, close, style with { Bold = style.Bold || marks >= 2, Italic = style.Italic || marks != 2 }, depth + 1);
            return close + marks;
        }

        // Where the closing marks start, or 0.
        private int Closer(char mark, int marks, int from, int end)
        {
            if (_unclosed.Contains((mark, marks, end)))
            {
                return 0;
            }

            int i = from;
            while (i < end)
            {
                char c = text[i];
                if (c == '`' && CodeEnd(i, end) is int code and > 0)
                {
                    i = code;
                    continue;
                }

                if (c != mark)
                {
                    i++;
                    continue;
                }

                int run = Run(i, end);
                if ((run == marks || run == 3) && i > from && !char.IsWhiteSpace(text[i - 1]) && (mark != '_' || i + run >= text.Length || !char.IsLetterOrDigit(text[i + run])))
                {
                    return i + run - marks;
                }

                i += run;
            }

            _ = _unclosed.Add((mark, marks, end));
            return 0;
        }

        // Where the code that starts here ends, after its marks, or 0.
        private int CodeEnd(int i, int end)
        {
            int marks = Run(i, end);
            if (_unclosed.Contains(('`', marks, end)))
            {
                return 0;
            }

            int k = i + marks;
            while (k < end)
            {
                if (text[k] != '`')
                {
                    k++;
                    continue;
                }

                int run = Run(k, end);
                k += run;
                if (run == marks)
                {
                    return k;
                }
            }

            _ = _unclosed.Add(('`', marks, end));
            return 0;
        }

        private int Run(int i, int end)
        {
            int k = i;
            while (k < end && text[k] == text[i])
            {
                k++;
            }

            return k - i;
        }

        private void Add(int start, int end, MarkdownSpan style)
        {
            if (end <= start)
            {
                return;
            }

            string part = text[start..end];
            if (_spans.Count > 0 && _spans[^1] with { Text = string.Empty } == style with { Text = string.Empty })
            {
                _spans[^1] = _spans[^1] with { Text = _spans[^1].Text + part };
            }
            else
            {
                _spans.Add(style with { Text = part });
            }
        }

        private static int[] MatchBrackets(string text)
        {
            int[] match = new int[text.Length];
            var open = new Stack<int>();
            for (int i = 0; i < text.Length; i++)
            {
                if (text[i] == '[')
                {
                    open.Push(i);
                }
                else if (text[i] == ']' && open.TryPop(out int start))
                {
                    match[start] = i;
                }
            }

            return match;
        }
    }
}
