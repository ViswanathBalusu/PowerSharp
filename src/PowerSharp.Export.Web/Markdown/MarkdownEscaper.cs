// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Text;

namespace PowerSharp.Export.Web;

// Keeps text from being read as syntax (FR-WEB-238).
internal static class MarkdownEscaper
{
    // One line of text. A heading also escapes a last '#', and a table cell every vertical bar.
    public static string Escape(string text, MarkdownFeatureSet features, bool isGruber, bool isHeading = false, bool isCell = false)
    {
        var escaped = new StringBuilder(text.Length + 8);
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            switch (c)
            {
                case '\\' or '`' or '*' or '_' or '[' or ']':
                    _ = escaped.Append('\\').Append(c);
                    break;
                case '~' when !isGruber && (features.Strikethrough || features.Superscript == SuperscriptSyntax.Caret):
                case '^' when !isGruber && features.Superscript == SuperscriptSyntax.Caret:
                case '$' when !isGruber && features.Math is MathSyntax.Dollar or MathSyntax.DoubleDollar or MathSyntax.DollarBacktick:
                    _ = escaped.Append('\\').Append(c);
                    break;
                // Entities where the flavor reads HTML; elsewhere the characters mean themselves.
                case '<' when features.InlineHtml || isGruber:
                    _ = escaped.Append("&lt;");
                    break;
                case '&' when features.InlineHtml || isGruber:
                    _ = escaped.Append("&amp;");
                    break;
                case '|' when isCell:
                    _ = escaped.Append(isGruber ? "&#124;" : "\\|");
                    break;
                case '#' when isHeading && i == text.Length - 1:
                    // A last # could be read as the closing sequence of the heading.
                    _ = escaped.Append("\\#");
                    break;
                default:
                    _ = escaped.Append(c);
                    break;
            }
        }

        return escaped.ToString();
    }

    // What starts a block when it is the first thing of a line: headings, quotes, lists, rules and fences. The line is already inline Markdown.
    public static string EscapeLineStart(string line, bool isGruber)
    {
        if (line.Length == 0)
        {
            return line;
        }

        switch (line[0])
        {
            case '#':
                return "\\" + line;
            case '>':
                return isGruber ? "&gt;" + line[1..] : "\\" + line;
            case '=':
                return isGruber ? "&#61;" + line[1..] : "\\" + line;
            case '-' or '+' when line.Length == 1 || line[1] is ' ' or '\t' || line.StartsWith("---", StringComparison.Ordinal):
                return "\\" + line;
            case '~' when !isGruber && line.StartsWith("~~~", StringComparison.Ordinal):
                return "\\" + line;
            default:
                break;
        }

        int digits = 0;
        while (digits < line.Length && char.IsAsciiDigit(line[digits]))
        {
            digits++;
        }

        bool isMarker = digits is > 0 and <= 9 && digits < line.Length && line[digits] is '.' or ')'
            && (digits + 1 == line.Length || line[digits + 1] is ' ' or '\t');
        return isMarker ? line.Insert(digits, "\\") : line;
    }
}
