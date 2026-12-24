// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Text;

namespace PowerSharp.Export.Web;

/// <summary>Keeps text of the deck from being read as syntax of a flavor (FR-WEB-238).</summary>
/// <remarks>
/// <para>
/// <b>Inside a line</b> the marks of emphasis, code, links and of the constructs that the flavor adds (formulas, superscripts, attribute lists, macros, citations)
/// get a backslash, and <c>&lt;</c> and <c>&amp;</c> are entities where the flavor reads HTML. Elsewhere those two are kept, except where they would start an autolink
/// or a character reference of CommonMark. <b>At the start of a line</b> the marks of blocks are escaped too: headings, quotes, lists, rules, underlines of headings,
/// fences, rows of tables, definitions and line blocks.
/// </para>
/// <para>A flavor of Markdown 1.0.1 has a backslash for a few marks only; the others are character references there. The work is linear in the length of the text.</para>
/// </remarks>
internal sealed class MarkdownEscaper
{
    private const char NoBreakSpace = '\u00A0';
    private const int MaxSchemeLength = 32;
    private const int MaxAddressName = 64;
    private const int MaxReferenceLength = 32;

    private readonly MarkdownFlavor _flavor;
    private readonly bool _isPandoc;
    private readonly bool _readsTitleEscapes;
    private readonly bool _writesNoBreakEntities;

    // The ASCII characters that get a backslash wherever they are.
    private readonly bool[] _marks = new bool[128];

    public MarkdownEscaper(MarkdownFeatureSet features, MarkdownFlavor flavor = MarkdownFlavor.Default, RepeatedSpaceHandling spaces = RepeatedSpaceHandling.None)
    {
        ArgumentNullException.ThrowIfNull(features);
        Features = features;
        Spaces = spaces;
        IsGruber = MarkdownFlavors.IsGruber(flavor);
        _flavor = flavor;
        _isPandoc = flavor is MarkdownFlavor.Pandoc or MarkdownFlavor.ScholarlyMarkdown;
        _readsTitleEscapes = !IsGruber && flavor is not (MarkdownFlavor.Kramdown or MarkdownFlavor.Maruku or MarkdownFlavor.Haroopad or MarkdownFlavor.IaWriter or MarkdownFlavor.Taiga);
        _writesNoBreakEntities = spaces != RepeatedSpaceHandling.None && features.InlineHtml;

        Mark("\\`*_[]");
        bool hasCarets = features.Superscript == SuperscriptSyntax.Caret;
        if (hasCarets || (features.Strikethrough && !IsGruber))
        {
            Mark("~");
        }

        if (hasCarets)
        {
            Mark("^");
        }

        if (features.Math is MathSyntax.Dollar or MathSyntax.DoubleDollar or MathSyntax.DollarBacktick)
        {
            Mark("$");
        }

        switch (flavor)
        {
            // Attribute lists, which can hold an event handler, the macros of XWiki and the insertions of GitLab.
            case MarkdownFlavor.Pandoc or MarkdownFlavor.ScholarlyMarkdown or MarkdownFlavor.Maruku or MarkdownFlavor.MarkdownExtra or MarkdownFlavor.MultiMarkdown
                or MarkdownFlavor.Markua or MarkdownFlavor.XWiki or MarkdownFlavor.GitLab:
                Mark("{}");
                break;
            // Every line with a vertical bar is a row of a table for kramdown.
            case MarkdownFlavor.Kramdown:
                Mark("{}|");
                break;
            // Highlights and superscripts.
            case MarkdownFlavor.Ghost or MarkdownFlavor.IaWriter:
                Mark("=^");
                break;
            default:
                break;
        }
    }

    public MarkdownFeatureSet Features { get; }

    public RepeatedSpaceHandling Spaces { get; }

    /// <summary>Gets a value indicating whether the flavor is of Markdown 1.0.1, which has fewer backslash escapes.</summary>
    public bool IsGruber { get; }

    // Text inside a line. A heading also escapes a last '#', and a table cell every vertical bar.
    public string Escape(string text, bool isHeading = false, bool isCell = false)
    {
        var escaped = new StringBuilder(text.Length + 8);
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            switch (c)
            {
                case '\\' when Features.Math == MathSyntax.BackslashParen:
                    // Two backslashes before a parenthesis start a formula as well as one does.
                    _ = escaped.Append("&#92;");
                    break;
                case '<' when Features.InlineHtml:
                    _ = escaped.Append("&lt;");
                    break;
                case '&' when Features.InlineHtml:
                    _ = escaped.Append("&amp;");
                    break;
                case '<' when _flavor != MarkdownFlavor.Taiga && StartsAutolink(text, i + 1):
                case '&' when _flavor != MarkdownFlavor.Taiga && StartsReference(text, i + 1):
                case '@' when _isPandoc && (i == 0 || !char.IsLetterOrDigit(text[i - 1])):
                    _ = escaped.Append('\\').Append(c);
                    break;
                case '|' when isCell:
                    _ = escaped.Append("\\|");
                    break;
                case '#' when isHeading && i == text.Length - 1:
                    // A last # could be read as the closing sequence of the heading.
                    _ = escaped.Append(IsGruber ? "&#35;" : "\\#");
                    break;
                case NoBreakSpace when _writesNoBreakEntities:
                    _ = escaped.Append("&nbsp;");
                    break;
                default:
                    _ = c < _marks.Length && _marks[c] ? escaped.Append('\\').Append(c) : escaped.Append(c);
                    break;
            }
        }

        return escaped.ToString();
    }

    // What starts a block when it is the first thing of a line. The line is already inline Markdown.
    public string EscapeLineStart(string line)
    {
        if (line.Length == 0)
        {
            return line;
        }

        bool isAlone = line.Length == 1 || line[1] is ' ' or '\t';
        switch (line[0])
        {
            case '#':
                return "\\" + line;
            case '>':
                return IsGruber ? "&gt;" + line[1..] : "\\" + line;
            case '=':
                return IsGruber ? "&#61;" + line[1..] : "\\" + line;
            case '+' when isAlone:
            case '-' when isAlone || line.StartsWith("---", StringComparison.Ordinal) || line.AsSpan().IndexOfAnyExcept("-:| \t") < 0:
            case '|' when Features.Tables:
            case ':' when Features.Tables && (isAlone || line[1] is ':' or '-'):
            // The row below the header of a table, which readers with more extensions than the flavor would take for one.
            case '|' or ':' when !IsGruber && line.Contains('-', StringComparison.Ordinal) && line.AsSpan().IndexOfAnyExcept("-:| \t") < 0:
                return "\\" + line;
            case '~' when line.StartsWith("~~~", StringComparison.Ordinal):
                return IsGruber ? "&#126;" + line[1..] : "\\" + line;
            case '^' when _flavor == MarkdownFlavor.Kramdown && line.AsSpan(1).Trim(' ').IsEmpty:
                return "&#94;" + line[1..];
            // The asides and blurbs of Markua: A>, W> and the like.
            case >= 'A' and <= 'Z' when _flavor == MarkdownFlavor.Markua && line.Length > 1 && line[1] == '>':
                return line.Insert(1, "\\");
            default:
                return EscapeListMarker(line);
        }
    }

    // The title of a link, with its quotes. The readers that know backslashes in a title read what is between the quotes as text; the others end it at a quote before a
    // parenthesis, and some look for links and pictures in it, so for them the marks are character references.
    public string QuoteTitle(string title, bool isCell)
    {
        if (!_readsTitleEscapes)
        {
            return "\"" + EscapeAttribute(title) + "\"";
        }

        StringBuilder quoted = new StringBuilder(title.Length + 8).Append('"');
        for (int i = 0; i < title.Length; i++)
        {
            char c = title[i];
            bool isEscaped = c is '"' or '\\' || (c == '|' && isCell) || (c == '&' && StartsReference(title, i + 1));
            _ = isEscaped ? quoted.Append('\\').Append(c) : quoted.Append(c);
        }

        return quoted.Append('"').ToString();
    }

    // The value of an attribute of an HTML tag in the text. Some readers look for Markdown in a tag before they see that it is one.
    public static string EscapeAttribute(string value)
    {
        var escaped = new StringBuilder(value.Length + 8);
        foreach (char c in value)
        {
            _ = c switch
            {
                '&' => escaped.Append("&amp;"),
                '<' => escaped.Append("&lt;"),
                '>' => escaped.Append("&gt;"),
                '"' => escaped.Append("&quot;"),
                '\'' or '`' or '[' or ']' or '(' or ')' or '\\' or '$' or '|' or '{' or '}' => escaped.Append(CultureInfo.InvariantCulture, $"&#{(int)c};"),
                _ => escaped.Append(c),
            };
        }

        return escaped.ToString();
    }

    // 1. and 1), and for Pandoc also (1), a. and iv).
    private string EscapeListMarker(string line)
    {
        int start = _isPandoc && line[0] == '(' ? 1 : 0;
        int end = start;
        while (end < line.Length && char.IsAsciiDigit(line[end]))
        {
            end++;
        }

        if (end == start && _isPandoc && start < line.Length && char.IsAsciiLetter(line[start]))
        {
            end++;
            while (end < line.Length && "ivxlcdmIVXLCDM".Contains(line[end], StringComparison.Ordinal))
            {
                end++;
            }
        }

        bool isMarker = end > start && end < line.Length && line[end] is '.' or ')' && (end + 1 == line.Length || line[end + 1] is ' ' or '\t');
        return isMarker ? line.Insert(end, "\\") : line;
    }

    // <scheme: and <name@ are links of CommonMark without a tag being allowed.
    private static bool StartsAutolink(string text, int start)
    {
        if (start < text.Length && char.IsAsciiLetter(text[start]))
        {
            int i = start + 1;
            while (i < text.Length && i - start < MaxSchemeLength && (char.IsAsciiLetterOrDigit(text[i]) || text[i] is '+' or '.' or '-'))
            {
                i++;
            }

            if (i < text.Length && text[i] == ':')
            {
                return true;
            }
        }

        for (int i = start; i < text.Length && i - start <= MaxAddressName; i++)
        {
            if (text[i] == '@')
            {
                return i > start;
            }

            if (text[i] is <= ' ' or '<' or '>' or >= '\u007F')
            {
                return false;
            }
        }

        // A longer name is taken for an address without looking on, so that many < cost no more than the text.
        return start + MaxAddressName < text.Length;
    }

    // Whether &name; or &#number; begins before the position.
    public static bool StartsReference(string text, int start)
    {
        for (int i = start; i < text.Length && i - start < MaxReferenceLength; i++)
        {
            if (text[i] == ';')
            {
                return i > start;
            }

            if (!char.IsAsciiLetterOrDigit(text[i]) && !(i == start && text[i] == '#'))
            {
                return false;
            }
        }

        return false;
    }

    private void Mark(string characters)
    {
        foreach (char c in characters)
        {
            _marks[c] = true;
        }
    }
}
