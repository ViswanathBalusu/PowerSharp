// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Equations;

namespace PowerSharp.Export.Web;

// Formulas and picture sizes in the syntax of a flavor (FR-WEB-240, FR-WEB-241).
internal static class MarkdownMathWriter
{
    public static string Write(MathItem math, MathSyntax syntax, bool isDisplay)
    {
        if (syntax == MathSyntax.None)
        {
            return CodeSpan(math.ToUnicodeMath());
        }

        // A line break would end the paragraph in the middle of the formula.
        string latex = math.ToLatex().ReplaceLineEndings(" ").Trim();
        return syntax switch
        {
            MathSyntax.Dollar => isDisplay ? "$$" + latex + "$$" : "$" + latex + "$",
            MathSyntax.DoubleDollar => "$$" + latex + "$$",
            MathSyntax.BackslashParen => isDisplay ? "\\[" + latex + "\\]" : "\\(" + latex + "\\)",
            _ => isDisplay ? "```math\n" + latex + "\n```" : "$" + CodeSpan(latex) + "$",
        };
    }

    // The fence is one backtick longer than the longest run inside (spec 30 section 6.12).
    public static string CodeSpan(string text)
    {
        int longest = 0;
        int run = 0;
        foreach (char c in text)
        {
            run = c == '`' ? run + 1 : 0;
            longest = run > longest ? run : longest;
        }

        string fence = new('`', longest + 1);
        string padding = text.StartsWith('`') || text.EndsWith('`') ? " " : string.Empty;
        return fence + padding + text + padding + fence;
    }
}
