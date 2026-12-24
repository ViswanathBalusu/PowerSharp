// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Text;
using PowerSharp.Equations;

namespace PowerSharp.Export.Web;

// Formulas and picture sizes in the syntax of a flavor (FR-WEB-240, FR-WEB-241).
internal static class MarkdownMathWriter
{
    // A formula in a line of text.
    public static string WriteInline(MathItem math, MarkdownEscaper escaper, bool isAlone, bool isCell)
    {
        MathSyntax syntax = escaper.Features.Math;
        string formula = Write(math, syntax, math.IsDisplay && isAlone && !isCell && syntax != MathSyntax.DollarBacktick);

        // A bar makes a table of the line for kramdown, whose formulas know no backslash before it.
        return syntax == MathSyntax.DoubleDollar ? formula.Replace("|", "\\vert ", StringComparison.Ordinal)
            : isCell ? formula.Replace("|", "\\|", StringComparison.Ordinal)
            : formula;
    }

    public static string Write(MathItem math, MathSyntax syntax, bool isDisplay)
    {
        if (syntax == MathSyntax.None)
        {
            return CodeSpan(math.ToUnicodeMath().ReplaceLineEndings(" "));
        }

        // A line break would end the paragraph in the middle of the formula.
        string latex = math.ToLatex().ReplaceLineEndings(" ").Trim();
        return syntax switch
        {
            // Two delimiters with nothing between them would start a formula that goes on in the text.
            _ when latex.Length == 0 => string.Empty,
            MathSyntax.Dollar => isDisplay ? "$$" + WithoutTags(latex) + "$$" : "$" + WithoutTags(latex) + "$",
            MathSyntax.DoubleDollar => "$$" + WithoutTags(latex) + "$$",
            MathSyntax.BackslashParen => isDisplay ? "\\[" + WithoutTags(latex) + "\\]" : "\\(" + WithoutTags(latex) + "\\)",
            _ => isDisplay ? Fence(latex) : "$" + CodeSpan(latex) + "$",
        };
    }

    // The fence is one backtick longer than the longest run inside (spec 30 section 6.12).
    public static string CodeSpan(string text)
    {
        if (text.Length == 0)
        {
            return string.Empty;
        }

        string fence = new('`', LongestRun(text) + 1);
        string padding = text.StartsWith('`') || text.EndsWith('`') ? " " : string.Empty;
        return fence + padding + text + padding + fence;
    }

    private static string Fence(string text)
    {
        string fence = new('`', Math.Max(3, LongestRun(text) + 1));
        return fence + "math\n" + text + "\n" + fence;
    }

    private static int LongestRun(string text)
    {
        int longest = 0;
        int run = 0;
        foreach (char c in text)
        {
            run = c == '`' ? run + 1 : 0;
            longest = run > longest ? run : longest;
        }

        return longest;
    }

    // A reader that passes HTML through could take a < b for the start of a tag; a space after the sign means nothing in a formula.
    private static string WithoutTags(string latex)
    {
        if (!latex.Contains('<', StringComparison.Ordinal))
        {
            return latex;
        }

        var text = new StringBuilder(latex.Length + 8);
        for (int i = 0; i < latex.Length; i++)
        {
            _ = text.Append(latex[i]);
            if (latex[i] == '<' && i + 1 < latex.Length && (char.IsAsciiLetter(latex[i + 1]) || latex[i + 1] is '/' or '!' or '?'))
            {
                _ = text.Append(' ');
            }
        }

        return text.ToString();
    }
}
