// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Linq;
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
internal sealed partial class MarkdownInlineWriter(MarkdownEscaper escaper, DiagnosticsReporter? reporter, Action? cannotWrite = null)
{
    private const char NoBreakSpace = '\u00A0';

    public MarkdownFeatureSet Features => escaper.Features;

    // A line for each stretch between two line breaks of the text. A paragraph that can hold blocks writes a formula that is all of it as a fenced block where the flavor has those.
    public IReadOnlyList<string> Write(IReadOnlyList<MarkdownSegment> segments, bool isCell = false, bool canHoldBlocks = false)
    {
        if (canHoldBlocks && segments is [{ Math: { IsDisplay: true } display }] && Features.Math == MathSyntax.DollarBacktick)
        {
            return [MarkdownMathWriter.Write(display, Features.Math, isDisplay: true)];
        }

        return [.. SplitLines(segments).Select(line => WriteLine(line, isCell)).Where(static text => text.Length != 0)];
    }

    // The same for a cell of an HTML table, in which nothing is read as Markdown.
    public IReadOnlyList<string> WriteHtml(IReadOnlyList<MarkdownSegment> segments)
    {
        return [.. SplitLines(segments).Select(WriteHtmlLine).Where(static text => text.Length != 0)];
    }

    // Text without any formatting, as one line.
    public string WriteText(string text, bool isCell = false)
    {
        return escaper.Escape(MarkdownTextPostProcessor.HandleSpaces(MarkdownWriter.FoldToLine(text), escaper.Spaces), isCell: isCell);
    }

    private List<List<MarkdownSegment>> SplitLines(IReadOnlyList<MarkdownSegment> segments)
    {
        var lines = new List<List<MarkdownSegment>>();
        var line = new List<MarkdownSegment>();

        // Neighbours of one look are one segment; their text is gathered, so that many short runs cost no more than one long one.
        MarkdownSegment? look = null;
        var text = new StringBuilder();
        foreach (MarkdownSegment segment in segments)
        {
            string[] parts = segment.Text.ReplaceLineEndings("\n").Replace('\v', '\n').Split('\n');
            for (int i = 0; i < parts.Length; i++)
            {
                if (i != 0)
                {
                    EndSegment();
                    EndLine();
                }

                if (segment.Math is not null)
                {
                    EndSegment();
                    line.Add(segment);
                    continue;
                }

                if (parts[i].Length == 0)
                {
                    continue;
                }

                MarkdownSegment next = segment with { Text = string.Empty };
                if (look != next)
                {
                    EndSegment();
                    look = next;
                }

                AppendClean(text, parts[i]);
            }
        }

        EndSegment();
        EndLine();
        return lines;

        void EndSegment()
        {
            if (look is not null)
            {
                line.Add(look with { Text = text.ToString() });
                _ = text.Clear();
                look = null;
            }
        }

        void EndLine()
        {
            lines.Add(HandleSpaces(line));
            line.Clear();
        }
    }

    // The spaces at the end of a line are not seen and are dropped; the others are repeated as the options say.
    private List<MarkdownSegment> HandleSpaces(List<MarkdownSegment> line)
    {
        int count = line.Count;
        string last = string.Empty;
        while (count > 0 && line[count - 1].Math is null && (last = line[count - 1].Text.TrimEnd(' ')).Length == 0)
        {
            count--;
        }

        var handled = new List<MarkdownSegment>(count);
        int spaces = 0;
        for (int i = 0; i < count; i++)
        {
            if (line[i].Math is not null)
            {
                spaces = 0;
                handled.Add(line[i]);
                continue;
            }

            handled.Add(line[i] with { Text = MarkdownTextPostProcessor.HandleSpaces(i == count - 1 ? last : line[i].Text, escaper.Spaces, ref spaces) });
        }

        return handled;
    }

    // Control characters and line separators are spaces, and a surrogate without its partner is U+FFFD.
    private static void AppendClean(StringBuilder clean, string text)
    {
        Span<char> buffer = stackalloc char[2];
        foreach (Rune rune in text.EnumerateRunes())
        {
            if (Rune.IsControl(rune) || rune.Value is 0x2028 or 0x2029)
            {
                _ = clean.Append(' ');
            }
            else
            {
                _ = clean.Append(buffer[..rune.EncodeToUtf16(buffer)]);
            }
        }
    }

    private string WriteLine(List<MarkdownSegment> segments, bool isCell)
    {
        var output = new StringBuilder();
        for (int i = 0; i < segments.Count;)
        {
            MarkdownSegment first = segments[i];
            int end = EndOfLink(segments, i);
            string? url = first.Url is null ? null : UrlPolicy.Filter(first.Url, UrlUse.Link, reporter);
            if (url is null)
            {
                for (; i < end; i++)
                {
                    WriteSegment(output, segments[i], Next(segments, i + 1), isCell, isLink: false);
                }

                continue;
            }

            if (end == i + 1 && IsPlain(first) && string.Equals(first.Text, first.Url, StringComparison.Ordinal) && IsAddress(first.Text) && !(isCell && first.Text.Contains('|', StringComparison.Ordinal)))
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
                _ = output.Append(' ').Append(escaper.QuoteTitle(HtmlExportSession.OneLine(first.Title), isCell));
            }

            _ = output.Append(')');
        }

        return output.ToString().Trim(' ');
    }

    private string WriteHtmlLine(List<MarkdownSegment> segments)
    {
        var output = new StringBuilder();
        for (int i = 0; i < segments.Count;)
        {
            MarkdownSegment first = segments[i];
            int end = EndOfLink(segments, i);
            string? url = first.Url is null ? null : UrlPolicy.Filter(first.Url, UrlUse.Link, reporter);
            if (url is not null)
            {
                _ = output.Append("<a href=\"");
                HtmlEscaper.AppendUrl(output, url);
                _ = output.Append('"');
                if (!string.IsNullOrWhiteSpace(first.Title))
                {
                    _ = output.Append(" title=\"").Append(HtmlEscaper.EscapeAttribute(HtmlExportSession.OneLine(first.Title))).Append('"');
                }

                _ = output.Append('>');
            }

            for (; i < end; i++)
            {
                WriteHtmlSegment(output, segments[i]);
            }

            _ = url is null ? output : output.Append("</a>");
        }

        return output.ToString().Trim(' ');
    }

    private static void WriteHtmlSegment(StringBuilder output, MarkdownSegment segment)
    {
        string? script = segment.Script == 0 ? null : segment.Script > 0 ? "sup" : "sub";
        (bool IsUsed, string? Tag)[] tags =
        [
            (segment.IsUnderlined, "u"), (segment.IsStruck, "del"), (segment.IsBold, "strong"), (segment.IsItalic, "em"),
            (script is not null, script), (segment.IsCode || segment.Math is not null, "code"),
        ];
        foreach ((bool isUsed, string? tag) in tags)
        {
            _ = isUsed ? output.Append('<').Append(tag).Append('>') : output;
        }

        HtmlEscaper.AppendText(output, segment.Math is { } math ? math.ToUnicodeMath().ReplaceLineEndings(" ") : segment.Text);
        for (int i = tags.Length - 1; i >= 0; i--)
        {
            _ = tags[i].IsUsed ? output.Append("</").Append(tags[i].Tag).Append('>') : output;
        }
    }

    // The segments with the address of the first are one link.
    private static int EndOfLink(List<MarkdownSegment> segments, int start)
    {
        int end = start + 1;
        while (end < segments.Count && segments[start].Url is not null && segments[end].Url == segments[start].Url)
        {
            end++;
        }

        return end;
    }

    private static Rune Next(List<MarkdownSegment> segments, int index)
    {
        return index < segments.Count && Rune.DecodeFromUtf16(segments[index].Text, out Rune rune, out _) == OperationStatus.Done ? rune : new Rune(' ');
    }

    private static Rune Last(StringBuilder output)
    {
        if (output.Length == 0)
        {
            return new Rune(' ');
        }

        char last = output[^1];
        return char.IsLowSurrogate(last) && output.Length > 1 && char.IsHighSurrogate(output[^2]) ? new Rune(output[^2], last) : Rune.TryCreate(last, out Rune rune) ? rune : Rune.ReplacementChar;
    }

    private static bool IsPlain(MarkdownSegment segment)
    {
        return segment is { IsBold: false, IsItalic: false, IsStruck: false, IsUnderlined: false, IsCode: false, Script: 0, Math: null };
    }

    private void WriteSegment(StringBuilder output, MarkdownSegment segment, Rune next, bool isCell, bool isLink)
    {
        if (segment.Math is { } math)
        {
            _ = output.Append(MarkdownMathWriter.WriteInline(math, escaper, isAlone: output.Length == 0, isCell));
            return;
        }

        // Delimiters do not work around spaces, so those stay outside.
        string text = segment.Text;
        string core = text.Trim();
        if (core.Length == 0)
        {
            _ = output.Append(escaper.Escape(text));
            return;
        }

        int start = text.Length - text.TrimStart().Length;
        string after = text[(start + core.Length)..];
        _ = output.Append(escaper.Escape(text[..start]));
        Rune previous = Last(output);
        Rune following = after.Length == 0 ? next : new Rune(' ');
        string body = segment.IsCode ? Code(core, isCell)
            : isLink ? escaper.Escape(core, isCell: isCell)
            : EscapeAndLink(core, isCell);
        if (segment.Script != 0)
        {
            string tag = segment.Script > 0 ? "sup" : "sub";
            if (Features.Superscript == SuperscriptSyntax.Html)
            {
                body = "<" + tag + ">" + body + "</" + tag + ">";
            }
            else if (Features.Superscript == SuperscriptSyntax.Caret && !core.AsSpan().ContainsAny(' ', NoBreakSpace))
            {
                string mark = segment.Script > 0 ? "^" : "~";
                body = mark + body + mark;
            }
            else
            {
                Report(segment.Script > 0 ? "superscript" : "subscript");
            }
        }

        // A delimiter run beside punctuation inside and a letter outside does not open or close, and two runs that touch read as one.
        _ = Rune.DecodeFromUtf16(core, out Rune opening, out _);
        _ = Rune.DecodeLastFromUtf16(core, out Rune closing, out _);
        bool isTight = previous.Value is '*' or '~' || (IsWordCharacter(previous) && !Rune.IsLetterOrDigit(opening)) || (IsWordCharacter(following) && !Rune.IsLetterOrDigit(closing));
        if (segment.IsItalic || segment.IsBold)
        {
            string marks = segment.IsBold ? segment.IsItalic ? "***" : "**" : "*";
            if (isTight && Features.InlineHtml)
            {
                body = segment.IsItalic ? "<em>" + body + "</em>" : body;
                body = segment.IsBold ? "<strong>" + body + "</strong>" : body;
            }
            else
            {
                body = marks + body + marks;
                if (isTight)
                {
                    cannotWrite?.Invoke();
                }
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
                Report("strikethrough");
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
                Report("underline");
            }
        }

        _ = output.Append(body).Append(escaper.Escape(after));
    }

    // CommonMark tells white space, punctuation with symbols, and everything else apart.
    private static bool IsWordCharacter(Rune rune)
    {
        return !Rune.IsWhiteSpace(rune) && !Rune.IsPunctuation(rune) && !Rune.IsSymbol(rune);
    }

    // Whether a vertical bar in a code span ends the cell, and whether a backslash before it is seen, differs between the flavors.
    private string Code(string text, bool isCell)
    {
        return isCell && Features.InlineHtml && text.Contains('|', StringComparison.Ordinal)
            ? "<code>" + escaper.Escape(text, isCell: true) + "</code>"
            : isCell ? MarkdownMathWriter.CodeSpan(text).Replace("|", "\\|", StringComparison.Ordinal)
            : MarkdownMathWriter.CodeSpan(text);
    }

    // Addresses in the text become autolinks: backslashes inside them would be a part of the address for some readers.
    private string EscapeAndLink(string text, bool isCell)
    {
        var escaped = new StringBuilder(text.Length + 8);
        int start = 0;
        foreach (Match match in AutoLink().Matches(text))
        {
            string address = match.Value.TrimEnd('.', ',', ';', ':', '!', '?', ')', '\'', '"');
            if (!IsAddress(address) || (isCell && address.Contains('|', StringComparison.Ordinal)) || UrlPolicy.Filter(address, UrlUse.Link, reporter: null) is null)
            {
                continue;
            }

            _ = escaped.Append(escaper.Escape(text[start..match.Index], isCell: isCell)).Append('<').Append(address).Append('>');
            start = match.Index + address.Length;
        }

        return escaped.Append(escaper.Escape(text[start..], isCell: isCell)).ToString();
    }

    // Between < and > stand only characters that no reader takes for something else: a quote or a bracket would make some see the attributes of a tag, or a link in it.
    private static bool IsAddress(string text)
    {
        if (!text.StartsWith("http://", StringComparison.OrdinalIgnoreCase) && !text.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        foreach (Rune rune in text.EnumerateRunes())
        {
            if (rune.IsAscii ? !Rune.IsLetterOrDigit(rune) && !"-._~:/?#@!&()*+,;=%".Contains((char)rune.Value, StringComparison.Ordinal) : !Rune.IsLetterOrDigit(rune))
            {
                return false;
            }
        }

        return true;
    }

    private void Report(string construct)
    {
        if (cannotWrite is not null)
        {
            cannotWrite();
            return;
        }

        reporter?.Report(DiagnosticDescriptors.MarkdownFlavorCannotExpressConstruct, arguments: [new KeyValuePair<string, string>("construct", construct)]);
    }

    // The characters that would end a destination, or start something else for some readers, are written as %XX, and a character reference in it is kept from being decoded.
    public static string EncodeDestination(string link, bool isAttribute = false)
    {
        var encoded = new StringBuilder(link.Length);
        for (int i = 0; i < link.Length; i++)
        {
            char c = link[i];
            if (c == '&' && !isAttribute && MarkdownEscaper.StartsReference(link, i + 1))
            {
                _ = encoded.Append("&amp;");
            }
            else if (char.IsSurrogatePair(link, i))
            {
                _ = encoded.Append(c).Append(link[++i]);
            }
            else
            {
                _ = char.IsWhiteSpace(c) || char.IsControl(c) || char.IsSurrogate(c) || "()<>\\|\"`{}".Contains(c, StringComparison.Ordinal)
                    ? encoded.Append(Uri.EscapeDataString(char.IsSurrogate(c) ? "\uFFFD" : c.ToString()))
                    : encoded.Append(c);
            }
        }

        return encoded.ToString();
    }

    [GeneratedRegex(@"https?://[^\s<>]+", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex AutoLink();
}
