// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using PowerSharp.RichText.Markdown;

namespace PowerSharp.RichText
{
    /// <summary>Writing the text of a body as Markdown (spec 11 section 6.6.5, FR-TXT-252).</summary>
    public sealed partial class TextBody
    {
        /// <summary>
        /// Writes the body in the Markdown subset that <see cref="SetMarkdown"/> reads: paragraphs, hard line breaks, list items for paragraphs with an
        /// effective bullet or number, and the declared bold, italic, strikethrough, code font and URL hyperlinks of the text. Markdown metacharacters of
        /// the text are escaped and the list markers are stable, so <c>SetMarkdown(ToMarkdown())</c> leaves the text and that formatting unchanged. A level
        /// that no list item encloses is not expressible and is written as level 0; other formatting and links to slides are not written. Reading changes nothing.
        /// </summary>
        /// <param name="options">The options, or <see langword="null"/> for <see cref="MarkdownTextOptions.Default"/>.</param>
        /// <returns>The Markdown, with <c>\n</c> line ends and none at the end; empty for a body of one empty paragraph.</returns>
        /// <exception cref="ArgumentException">The options are invalid.</exception>
        public string ToMarkdown(MarkdownTextOptions? options = null)
        {
            options ??= MarkdownTextOptions.Default;
            options.Validate();
            return MarkdownTextWriter.Write(this, options);
        }
    }
}

namespace PowerSharp.RichText.Markdown
{
    /// <summary>The inverse of <see cref="MarkdownTextMapper"/> (spec 11 section 6.6.5).</summary>
    internal static class MarkdownTextWriter
    {
        // What an empty link makes: a paragraph or line without text, which blank lines and markers alone cannot say.
        private const string Nothing = "[]()";
        private const string Escaped = "\\`*_[]<&~|";

        /// <summary>Writes a body.</summary>
        /// <param name="body">The body.</param>
        /// <param name="options">Valid options.</param>
        /// <returns>The Markdown.</returns>
        internal static string Write(TextBody body, MarkdownTextOptions options)
        {
            IReadOnlyList<Paragraph> paragraphs = body.Paragraphs;
            if (paragraphs.Count == 1 && paragraphs[0].Items.Count == 0 && paragraphs[0].GetEffectiveBullet().Kind == BulletKind.None)
            {
                return string.Empty;
            }

            var output = new StringBuilder();
            var lists = new List<ListState>();
            bool afterItem = false;
            foreach (Paragraph paragraph in paragraphs)
            {
                EffectiveBullet bullet = paragraph.GetEffectiveBullet();
                int level = paragraph.Level;
                List<string> lines = Lines(paragraph, options);
                string indent;
                string marker = string.Empty;
                bool blank;
                if (bullet.Kind == BulletKind.None)
                {
                    // A further paragraph of the item at its level, else a paragraph outside lists.
                    if (level > 0 && lists.Count > level)
                    {
                        lists.RemoveRange(level + 1, lists.Count - level - 1);
                        indent = new string(' ', lists[level].ContentColumn);
                    }
                    else
                    {
                        lists.Clear();
                        indent = string.Empty;
                    }

                    blank = true;
                    afterItem = false;
                }
                else
                {
                    bool ordered = bullet.Kind == BulletKind.AutoNumber;
                    int depth = Math.Min(level, lists.Count);
                    int previousDepth = lists.Count - 1;
                    if (lists.Count > depth + 1)
                    {
                        lists.RemoveRange(depth + 1, lists.Count - depth - 1);
                    }

                    int column = depth == 0 ? 0 : lists[depth - 1].ContentColumn;
                    ListState? previous = lists.Count > depth ? lists[depth] : null;
                    bool continues = previous is not null && previous.Ordered == ordered && (!ordered || previous.StartAt == bullet.StartAt);
                    char delimiter = !ordered ? '-' : continues ? previous!.Delimiter : previous is { Ordered: true, Delimiter: '.' } ? ')' : '.';
                    int number = !ordered ? 0 : continues ? previous!.Next : bullet.StartAt;
                    marker = ordered ? number.ToString(CultureInfo.InvariantCulture) + delimiter : "-";

                    // A nested list that does not start at 1 cannot interrupt the text of the item above it.
                    blank = !afterItem || (ordered && number != 1 && depth > previousDepth);
                    var state = new ListState(ordered, bullet.StartAt, number + 1, delimiter, column + marker.Length + 1);
                    if (previous is null)
                    {
                        lists.Add(state);
                    }
                    else
                    {
                        lists[depth] = state;
                    }

                    indent = new string(' ', column);
                    marker += " ";
                    afterItem = true;
                }

                if (output.Length > 0)
                {
                    output.Append(blank ? "\n\n" : "\n");
                }

                output.Append(indent).Append(marker).Append(lines[0]);
                string continuation = indent + new string(' ', marker.Length);
                for (int i = 1; i < lines.Count; i++)
                {
                    output.Append("\\\n").Append(continuation).Append(lines[i]);
                }
            }

            return output.ToString();
        }

        // The lines of a paragraph, one for each line break and one more.
        private static List<string> Lines(Paragraph paragraph, MarkdownTextOptions options)
        {
            var lines = new List<List<Segment>> { new() };
            var text = new StringBuilder();
            foreach (InlineItem item in paragraph.Items)
            {
                if (item is LineBreak)
                {
                    lines.Add([]);
                    continue;
                }

                if (item is PreservedInline)
                {
                    continue;
                }

                text.Clear();
                item.AppendAgentText(text);
                if (text.Length == 0)
                {
                    continue;
                }

                RunProperties? properties = RunSplitter.PropertiesOf(item);
                MarkdownStyles styles = StylesOf(properties, options);
                MarkdownLink? link = LinkOf(properties?.ClickHyperlink);
                string value = text.ToString().ReplaceLineEndings(" ");
                List<Segment> line = lines[^1];
                // The LaTeX of an equation is Markdown math: it is written as it is, without escapes.
                bool raw = item is Equations.MathItem;
                if (line.Count > 0 && !raw && !line[^1].Raw && line[^1].Styles == styles && line[^1].Link == link)
                {
                    line[^1] = line[^1] with { Text = line[^1].Text + value };
                }
                else
                {
                    line.Add(new Segment(value, styles, link, raw));
                }
            }

            var result = new List<string>(lines.Count);
            for (int i = 0; i < lines.Count; i++)
            {
                List<Segment> line = lines[i];
                result.Add(line.Count > 0 ? Line(line) : i > 0 && i == lines.Count - 1 || lines.Count == 1 ? Nothing : string.Empty);
            }

            return result;
        }

        private static MarkdownStyles StylesOf(RunProperties? properties, MarkdownTextOptions options)
        {
            MarkdownStyles styles = MarkdownStyles.None;
            if (properties is null)
            {
                return styles;
            }

            styles |= properties.Bold == true ? MarkdownStyles.Strong : MarkdownStyles.None;
            styles |= properties.Italic == true ? MarkdownStyles.Emphasis : MarkdownStyles.None;
            styles |= properties.Strike is TextStrike.Single or TextStrike.Double ? MarkdownStyles.Strikethrough : MarkdownStyles.None;
            styles |= string.Equals(properties.Latin?.Typeface, options.CodeFont, StringComparison.Ordinal) ? MarkdownStyles.Code : MarkdownStyles.None;
            return styles;
        }

        private static MarkdownLink? LinkOf(Hyperlink? link)
        {
            return link is { ActionType: HyperlinkActionType.Url, Url: { Length: > 0 } url } && !HyperlinkUrl.HasUnsafeScheme(url)
                ? new MarkdownLink(url, link.Tooltip)
                : null;
        }

        private static string Line(List<Segment> segments)
        {
            var output = new StringBuilder();
            for (int from = 0; from < segments.Count;)
            {
                MarkdownLink? link = segments[from].Link;
                int to = from + 1;
                while (to < segments.Count && segments[to].Link == link)
                {
                    to++;
                }

                bool atStart = from == 0;
                string content = Styled(segments.GetRange(from, to - from), atStart && link is null, to == segments.Count && link is null, atStart);
                if (link is null)
                {
                    // An exclamation mark in front of a link would make an image of it.
                    if (to < segments.Count && content.EndsWith('!') && !content.EndsWith("\\!", StringComparison.Ordinal))
                    {
                        content = content[..^1] + "\\!";
                    }

                    output.Append(content);
                }
                else
                {
                    output.Append('[').Append(content).Append("](").Append(Destination(link.Destination)).Append(Title(link.Title)).Append(')');
                }

                from = to;
            }

            return output.ToString();
        }

        // Text of one link or none: delimiters open and close around the text, and every style closes at the end.
        private static string Styled(List<Segment> segments, bool startsLine, bool endsLine, bool firstOfLine)
        {
            var tokens = new List<Token>();
            var open = new List<MarkdownStyles>();
            for (int i = 0; i < segments.Count; i++)
            {
                MarkdownStyles styles = segments[i].Styles & ~MarkdownStyles.Code;
                int keep = 0;
                while (keep < open.Count && (styles & open[keep]) != 0)
                {
                    keep++;
                }

                Close(tokens, open, keep);
                var opening = new List<(MarkdownStyles Style, int Span)>();
                foreach (MarkdownStyles style in new[] { MarkdownStyles.Strong, MarkdownStyles.Emphasis, MarkdownStyles.Strikethrough })
                {
                    if ((styles & style) != 0 && !open.Contains(style))
                    {
                        int span = 1;
                        while (i + span < segments.Count && (segments[i + span].Styles & style) != 0)
                        {
                            span++;
                        }

                        opening.Add((style, span));
                    }
                }

                // The style that lasts longest is opened first, so that it stays open around the others.
                foreach ((MarkdownStyles style, _) in opening.OrderByDescending(static o => o.Span))
                {
                    open.Add(style);
                    tokens.Add(new Token(Delimiter(style), TokenKind.Open));
                }

                tokens.Add(new Token(segments[i].Text, segments[i].Raw ? TokenKind.Raw : (segments[i].Styles & MarkdownStyles.Code) != 0 ? TokenKind.Code : TokenKind.Text));
            }

            Close(tokens, open, 0);
            EncodeAroundDelimiters(tokens);
            var output = new StringBuilder();
            for (int i = 0; i < tokens.Count; i++)
            {
                Token token = tokens[i];
                switch (token.Kind)
                {
                    case TokenKind.Code:
                        AppendCode(output, token.Value);
                        break;
                    case TokenKind.Text:
                        AppendText(output, token, atLineStart: startsLine && i == 0, atStart: firstOfLine && startsLine && i == 0, atEnd: endsLine && i == tokens.Count - 1);
                        break;
                    default:
                        output.Append(token.Value);
                        break;
                }
            }

            return output.ToString();
        }

        private static void Close(List<Token> tokens, List<MarkdownStyles> open, int keep)
        {
            for (int i = open.Count - 1; i >= keep; i--)
            {
                tokens.Add(new Token(Delimiter(open[i]), TokenKind.Close));
                open.RemoveAt(i);
            }
        }

        private static string Delimiter(MarkdownStyles style)
        {
            return style switch
            {
                MarkdownStyles.Strong => "**",
                MarkdownStyles.Emphasis => "_",
                _ => "~~",
            };
        }

        // A delimiter run opens or closes only between the right characters (CommonMark 6.2). A character reference is punctuation in the source,
        // so white space inside a style and a letter outside it are written as references where the run would not count otherwise.
        private static void EncodeAroundDelimiters(List<Token> tokens)
        {
            for (int first = 0; first < tokens.Count; first++)
            {
                if (tokens[first].Kind is not (TokenKind.Open or TokenKind.Close))
                {
                    continue;
                }

                int end = first;
                while (end < tokens.Count && tokens[end].Kind is TokenKind.Open or TokenKind.Close)
                {
                    end++;
                }

                int closers = 0;
                while (first + closers < end && tokens[first + closers].Kind == TokenKind.Close)
                {
                    closers++;
                }

                int openers = end - first - closers;
                Token? left = first > 0 ? tokens[first - 1] : null;
                Token? right = end < tokens.Count ? tokens[end] : null;
                if (closers > 0 && left is { Kind: TokenKind.Text } && IsWhiteSpace(Rune.GetRuneAt(left.Value, LastRune(left.Value))))
                {
                    left.EncodeLast = true;
                }

                if (openers > 0 && right is { Kind: TokenKind.Text } && IsWhiteSpace(Rune.GetRuneAt(right.Value, 0)))
                {
                    right.EncodeFirst = true;
                }

                if (closers > 0 && openers == 0 && right is { Kind: TokenKind.Text } && IsLetterLike(Rune.GetRuneAt(right.Value, 0))
                    && (closers > 1 || tokens[first].Value == "_" || IsPunctuationSide(left, atEnd: true)))
                {
                    right.EncodeFirst = true;
                }

                if (openers > 0 && closers == 0 && left is { Kind: TokenKind.Text } && IsLetterLike(Rune.GetRuneAt(left.Value, LastRune(left.Value)))
                    && (openers > 1 || tokens[first].Value == "_" || IsPunctuationSide(right, atEnd: false)))
                {
                    left.EncodeLast = true;
                }

                first = end - 1;
            }
        }

        private static bool IsPunctuationSide(Token? token, bool atEnd)
        {
            if (token is not { Kind: TokenKind.Text })
            {
                return true;
            }

            var rune = Rune.GetRuneAt(token.Value, atEnd ? LastRune(token.Value) : 0);
            return !IsLetterLike(rune) || (atEnd ? token.EncodeLast : token.EncodeFirst);
        }

        private static int LastRune(string text)
        {
            return text.Length - (text.Length > 1 && char.IsLowSurrogate(text[^1]) && char.IsHighSurrogate(text[^2]) ? 2 : 1);
        }

        private static bool IsWhiteSpace(Rune rune)
        {
            return rune.Value is '\t' or '\n' or '\f' or '\r' || Rune.GetUnicodeCategory(rune) == UnicodeCategory.SpaceSeparator;
        }

        private static bool IsLetterLike(Rune rune)
        {
            return !IsWhiteSpace(rune) && !Rune.IsPunctuation(rune) && !Rune.IsSymbol(rune);
        }

        private static void AppendText(StringBuilder output, Token token, bool atLineStart, bool atStart, bool atEnd)
        {
            string text = token.Value;
            int leading = 0;
            int trailing = text.Length;
            if (atStart)
            {
                while (leading < text.Length && text[leading] is ' ' or '\t')
                {
                    leading++;
                }
            }

            if (atEnd)
            {
                while (trailing > leading && text[trailing - 1] is ' ' or '\t')
                {
                    trailing--;
                }
            }

            int marker = atLineStart && leading == 0 ? LineMarker(text) : -1;
            for (int i = 0; i < text.Length;)
            {
                _ = Rune.DecodeFromUtf16(text.AsSpan(i), out Rune rune, out int length);
                if (i < leading || i >= trailing || (i == 0 && token.EncodeFirst) || (i + length == text.Length && token.EncodeLast))
                {
                    output.Append("&#").Append(rune.Value.ToString(CultureInfo.InvariantCulture)).Append(';');
                }
                else
                {
                    if (i == marker || (length == 1 && Escaped.Contains(text[i], StringComparison.Ordinal)))
                    {
                        output.Append('\\');
                    }

                    output.Append(text, i, length);
                }

                i += length;
            }
        }

        // The place of the character that would start a heading, quote, list or underline at the start of a line, or -1.
        private static int LineMarker(string text)
        {
            if (text[0] is '#' or '>' or '-' or '+' or '=')
            {
                return 0;
            }

            int digits = 0;
            while (digits < text.Length && char.IsAsciiDigit(text[digits]))
            {
                digits++;
            }

            return digits > 0 && digits < text.Length && text[digits] is '.' or ')' ? digits : -1;
        }

        private static void AppendCode(StringBuilder output, string code)
        {
            int longest = 0;
            for (int i = 0, run = 0; i < code.Length; i++)
            {
                run = code[i] == '`' ? run + 1 : 0;
                longest = Math.Max(longest, run);
            }

            bool pad = code.StartsWith('`') || code.EndsWith('`') || (code.StartsWith(' ') && code.EndsWith(' ') && code.AsSpan().ContainsAnyExcept(' '));
            output.Append('`', longest + 1).Append(pad ? " " : string.Empty).Append(code).Append(pad ? " " : string.Empty).Append('`', longest + 1);
        }

        private static string Destination(string url)
        {
            bool angled = url.AsSpan().IndexOfAny(' ', '<', '>') >= 0 || url.Any(char.IsControl);
            var output = new StringBuilder(url.Length + 2);
            if (angled)
            {
                output.Append('<');
            }

            foreach (char c in url)
            {
                if (char.IsControl(c))
                {
                    output.Append("&#").Append(((int)c).ToString(CultureInfo.InvariantCulture)).Append(';');
                    continue;
                }

                if (c is '\\' or '&' || (angled ? c is '<' or '>' : c is '(' or ')'))
                {
                    output.Append('\\');
                }

                output.Append(c);
            }

            return angled ? output.Append('>').ToString() : output.ToString();
        }

        private static string Title(string? title)
        {
            if (string.IsNullOrEmpty(title))
            {
                return string.Empty;
            }

            var output = new StringBuilder(" \"");
            foreach (char c in title)
            {
                if (char.IsControl(c))
                {
                    output.Append("&#").Append(((int)c).ToString(CultureInfo.InvariantCulture)).Append(';');
                    continue;
                }

                if (c is '\\' or '"' or '&')
                {
                    output.Append('\\');
                }

                output.Append(c);
            }

            return output.Append('"').ToString();
        }

        private enum TokenKind
        {
            Text,
            Code,
            Raw,
            Open,
            Close,
        }

        private sealed record Token(string Value, TokenKind Kind)
        {
            public bool EncodeFirst { get; set; }

            public bool EncodeLast { get; set; }
        }

        private readonly record struct Segment(string Text, MarkdownStyles Styles, MarkdownLink? Link, bool Raw);

        private sealed record ListState(bool Ordered, int StartAt, int Next, char Delimiter, int ContentColumn);
    }
}
