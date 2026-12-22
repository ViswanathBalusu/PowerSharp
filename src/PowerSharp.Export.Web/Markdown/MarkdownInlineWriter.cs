// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using PowerSharp.Equations;
using PowerSharp.Export.Web.Diagnostics;
using PowerSharp.Export.Web.Html;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Export.Web;

// A stretch of text of one look. A segment with a formula has no text.
internal sealed record MarkdownSegment(string Text)
{
    public bool IsBold { get; init; }

    public bool IsItalic { get; init; }

    public bool IsStruck { get; init; }

    public bool IsUnderlined { get; init; }

    // 1 for superscript, -1 for subscript.
    public int Script { get; init; }

    public bool IsCode { get; init; }

    public string? Url { get; init; }

    public string? Title { get; init; }

    public MathItem? Math { get; init; }
}

// Writes the segments of a paragraph as lines of inline Markdown (FR-WEB-237).
internal sealed partial class MarkdownInlineWriter(MarkdownFeatureSet features, bool isGruber, DiagnosticsReporter? reporter)
{
    public MarkdownFeatureSet Features { get; } = features;

    // A line for each stretch between two line breaks of the text.
    public IReadOnlyList<string> Write(IReadOnlyList<MarkdownSegment> segments, bool isCell = false)
    {
        var lines = new List<string>();
        var line = new List<MarkdownSegment>();
        foreach (MarkdownSegment segment in segments)
        {
            string[] parts = segment.Text.ReplaceLineEndings("\n").Replace('\v', '\n').Split('\n');
            for (int i = 0; i < parts.Length; i++)
            {
                if (i != 0)
                {
                    lines.Add(WriteLine(line, isCell));
                    line.Clear();
                }

                string text = Clean(parts[i]);
                if (text.Length == 0 && segment.Math is null)
                {
                    continue;
                }

                if (line.Count > 0 && segment.Math is null && line[^1] with { Text = text } == segment with { Text = text })
                {
                    line[^1] = line[^1] with { Text = line[^1].Text + text };
                }
                else
                {
                    line.Add(segment with { Text = text });
                }
            }
        }

        lines.Add(WriteLine(line, isCell));
        _ = lines.RemoveAll(static text => text.Length == 0);
        return lines;
    }

    private static string Clean(string text)
    {
        var clean = new StringBuilder(text.Length);
        foreach (Rune rune in text.EnumerateRunes())
        {
            _ = Rune.IsControl(rune) || rune.Value is 0x2028 or 0x2029 ? clean.Append(' ') : clean.Append(rune.ToString());
        }

        return clean.ToString();
    }

    private string WriteLine(List<MarkdownSegment> segments, bool isCell)
    {
        var output = new StringBuilder();
        for (int i = 0; i < segments.Count;)
        {
            MarkdownSegment first = segments[i];
            int end = i + 1;
            while (end < segments.Count && first.Url is not null && segments[end].Url == first.Url)
            {
                end++;
            }

            string? url = first.Url is null ? null : UrlPolicy.Filter(first.Url, UrlUse.Link, reporter);
            if (url is null)
            {
                for (; i < end; i++)
                {
                    WriteSegment(output, segments[i], Next(segments, i + 1), isCell, isLink: false);
                }

                continue;
            }

            if (end == i + 1 && IsPlain(first) && string.Equals(first.Text, first.Url, StringComparison.Ordinal) && AutoLink().Match(first.Text) is { Success: true } match && match.Length == first.Text.Length)
            {
                _ = output.Append('<').Append(first.Text).Append('>');
                i = end;
                continue;
            }

            var inner = new StringBuilder();
            for (; i < end; i++)
            {
                WriteSegment(inner, segments[i], Next(segments, i + 1), isCell, isLink: true);
            }

            _ = output.Append('[').Append(inner).Append("](").Append(EncodeDestination(url));
            if (!string.IsNullOrWhiteSpace(first.Title))
            {
                string title = HtmlExportSession.OneLine(first.Title).Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal);
                _ = output.Append(" \"").Append(isCell ? title.Replace("|", "\\|", StringComparison.Ordinal) : title).Append('"');
            }

            _ = output.Append(')');
        }

        return output.ToString().Trim(' ');
    }

    private static char Next(List<MarkdownSegment> segments, int index)
    {
        return index < segments.Count && segments[index].Text.Length != 0 ? segments[index].Text[0] : ' ';
    }

    private static bool IsPlain(MarkdownSegment segment)
    {
        return segment is { IsBold: false, IsItalic: false, IsStruck: false, IsUnderlined: false, IsCode: false, Script: 0, Math: null };
    }

    private void WriteSegment(StringBuilder output, MarkdownSegment segment, char next, bool isCell, bool isLink)
    {
        if (segment.Math is { } math)
        {
            string formula = MarkdownMathWriter.Write(math, Features.Math, math.IsDisplay && output.Length == 0);
            _ = output.Append(isCell ? formula.ReplaceLineEndings(" ").Replace("|", "\\|", StringComparison.Ordinal) : formula);
            return;
        }

        // Delimiters do not work around spaces, so those stay outside.
        string text = segment.Text;
        string core = text.Trim(' ');
        if (core.Length == 0)
        {
            _ = output.Append(text);
            return;
        }

        string before = text[..(text.Length - text.TrimStart(' ').Length)];
        string after = text[text.TrimEnd(' ').Length..];
        _ = output.Append(before);
        char previous = output.Length == 0 ? ' ' : output[^1];
        char following = after.Length == 0 ? next : ' ';

        string body;
        if (segment.IsCode)
        {
            body = MarkdownMathWriter.CodeSpan(core);
            body = isCell ? body.Replace("|", "\\|", StringComparison.Ordinal) : body;
        }
        else
        {
            body = isLink ? MarkdownEscaper.Escape(core, Features, isGruber, isCell: isCell) : EscapeAndLink(core, isCell);
        }

        if (segment.Script != 0)
        {
            string tag = segment.Script > 0 ? "sup" : "sub";
            if (Features.Superscript == SuperscriptSyntax.Html)
            {
                body = "<" + tag + ">" + body + "</" + tag + ">";
            }
            else if (Features.Superscript == SuperscriptSyntax.Caret && !core.Contains(' ', StringComparison.Ordinal))
            {
                string mark = segment.Script > 0 ? "^" : "~";
                body = mark + body + mark;
            }
            else
            {
                Report();
            }
        }

        // A delimiter run beside punctuation inside and a letter outside does not open or close, and two runs that touch read as one.
        bool isTight = previous is '*' or '~' || (char.IsLetterOrDigit(previous) && !char.IsLetterOrDigit(core[0]))
            || (char.IsLetterOrDigit(following) && !char.IsLetterOrDigit(core[^1]));
        if (segment.IsItalic || segment.IsBold)
        {
            string marks = segment.IsBold ? segment.IsItalic ? "***" : "**" : "*";
            if (!isTight)
            {
                body = marks + body + marks;
            }
            else if (Features.InlineHtml)
            {
                body = segment.IsItalic ? "<em>" + body + "</em>" : body;
                body = segment.IsBold ? "<strong>" + body + "</strong>" : body;
            }
            else
            {
                body = marks + body + marks;
            }
        }

        if (segment.IsStruck)
        {
            if (Features.Strikethrough && !(isTight && Features.InlineHtml))
            {
                body = "~~" + body + "~~";
            }
            else if (Features.InlineHtml)
            {
                body = "<del>" + body + "</del>";
            }
            else
            {
                Report();
            }
        }

        if (segment.IsUnderlined)
        {
            if (Features.InlineHtml)
            {
                body = "<u>" + body + "</u>";
            }
            else
            {
                Report();
            }
        }

        _ = output.Append(body).Append(after);
    }

    // Addresses in the text become autolinks: backslashes inside them would be a part of the address for some readers.
    private string EscapeAndLink(string text, bool isCell)
    {
        var escaped = new StringBuilder(text.Length + 8);
        int start = 0;
        foreach (Match match in AutoLink().Matches(text))
        {
            string address = match.Value.TrimEnd('.', ',', ';', ':', '!', '?', ')', '\'', '"');
            if (UrlPolicy.Filter(address, UrlUse.Link, reporter: null) is null || (isCell && address.Contains('|', StringComparison.Ordinal)))
            {
                continue;
            }

            _ = escaped.Append(MarkdownEscaper.Escape(text[start..match.Index], Features, isGruber, isCell: isCell)).Append('<').Append(address).Append('>');
            start = match.Index + address.Length;
        }

        return escaped.Append(MarkdownEscaper.Escape(text[start..], Features, isGruber, isCell: isCell)).ToString();
    }

    private void Report()
    {
        reporter?.Report(DiagnosticDescriptors.MarkdownFlavorCannotExpressConstruct);
    }

    // The characters that would end a destination are written as %XX.
    public static string EncodeDestination(string link)
    {
        var encoded = new StringBuilder(link.Length);
        foreach (char c in link)
        {
            _ = c <= ' ' || c is '\u007F' or '(' or ')' or '<' or '>' or '\\' or '|' or '"' or '\u0085' or '\u2028' or '\u2029'
                ? encoded.Append(Uri.EscapeDataString(c.ToString(CultureInfo.InvariantCulture)))
                : encoded.Append(c);
        }

        return encoded.ToString();
    }

    [GeneratedRegex(@"https?://[^\s<>]+", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex AutoLink();
}
