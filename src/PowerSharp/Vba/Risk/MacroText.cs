// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Vba.Risk;

/// <summary>
/// The character-level rules of the macro scanner: what an identifier character is, where a comment starts and whether a line continues
/// (FR-VBA-167). None of it parses VBA; it only separates code from comments and string literals well enough for word matching.
/// </summary>
internal static class MacroText
{
    /// <summary>Returns whether <paramref name="c"/> can be part of a VBA word: a letter, a digit or an underscore.</summary>
    /// <param name="c">The character.</param>
    /// <returns><see langword="true"/> for an identifier character.</returns>
    internal static bool IsIdentifierChar(char c)
    {
        return c == '_' || char.IsLetterOrDigit(c);
    }

    /// <summary>
    /// Returns the length of the code part of a physical line: the line up to a <c>'</c> comment or a <c>Rem</c> comment that starts
    /// outside a string literal. <c>Rem</c> counts as a comment at the start of a statement: at the start of the line (unless the previous
    /// line continues), after a <c>:</c> that is not part of <c>:=</c>, and after <c>Then</c> or <c>Else</c>.
    /// </summary>
    /// <param name="line">The physical line, without its line break.</param>
    /// <param name="atStatementStart"><see langword="false"/> when the line continues the previous one.</param>
    /// <returns>The length of the code part, which is <c>line.Length</c> for a line without a comment.</returns>
    internal static int CodeLength(ReadOnlySpan<char> line, bool atStatementStart)
    {
        bool inString = false;
        bool statementStart = atStatementStart;
        int i = 0;
        while (i < line.Length)
        {
            char c = line[i];
            if (inString)
            {
                if (c == '"')
                {
                    if (i + 1 < line.Length && line[i + 1] == '"')
                    {
                        i++;
                    }
                    else
                    {
                        inString = false;
                    }
                }

                i++;
                continue;
            }

            if (c == '"')
            {
                inString = true;
                statementStart = false;
                i++;
            }
            else if (c == '\'')
            {
                return i;
            }
            else if (c == ':')
            {
                if (i + 1 < line.Length && line[i + 1] == '=')
                {
                    i += 2;
                    statementStart = false;
                }
                else
                {
                    statementStart = true;
                    i++;
                }
            }
            else if (c is ' ' or '\t')
            {
                i++;
            }
            else if (IsIdentifierChar(c))
            {
                int start = i;
                while (i < line.Length && IsIdentifierChar(line[i]))
                {
                    i++;
                }

                ReadOnlySpan<char> word = line[start..i];
                if (statementStart && word.Equals("Rem", StringComparison.OrdinalIgnoreCase))
                {
                    return start;
                }

                statementStart = word.Equals("Then", StringComparison.OrdinalIgnoreCase)
                    || word.Equals("Else", StringComparison.OrdinalIgnoreCase);
            }
            else
            {
                statementStart = false;
                i++;
            }
        }

        return line.Length;
    }

    /// <summary>
    /// Returns whether the code part of a line ends with the line continuation character: an underscore that follows white space (or
    /// stands alone), with nothing after it but white space.
    /// </summary>
    /// <param name="code">The code part of the line.</param>
    /// <param name="codeLength">The length of <paramref name="code"/> without the continuation character, when it continues.</param>
    /// <returns><see langword="true"/> when the line continues on the next one.</returns>
    internal static bool Continues(ReadOnlySpan<char> code, out int codeLength)
    {
        int end = code.Length;
        while (end > 0 && code[end - 1] is ' ' or '\t')
        {
            end--;
        }

        if (end > 0 && code[end - 1] == '_' && (end == 1 || code[end - 2] is ' ' or '\t'))
        {
            codeLength = end - 1;
            return true;
        }

        codeLength = code.Length;
        return false;
    }
}
