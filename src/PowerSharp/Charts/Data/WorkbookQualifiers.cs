// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Text;

namespace PowerSharp.Charts;

/// <summary>Takes the names and folders of other workbooks out of a reference: <c>'C:\data\[sales.xlsx]Sheet 1'!$A$1</c> becomes <c>'Sheet 1'!$A$1</c>.</summary>
internal static class WorkbookQualifiers
{
    private static readonly SearchValues<char> s_notInSheetNames = SearchValues.Create("\\/:*?[]");

    /// <summary>Removes the qualifiers. A reference without one is returned as it is.</summary>
    /// <param name="formula">The reference.</param>
    /// <returns>The reference to the same cells of a workbook that is not named.</returns>
    public static string Remove(string formula)
    {
        ArgumentNullException.ThrowIfNull(formula);
        if (!formula.Contains('!', StringComparison.Ordinal))
        {
            return formula;
        }

        var result = new StringBuilder(formula.Length);
        for (int i = 0; i < formula.Length;)
        {
            char c = formula[i];
            if (c == '"')
            {
                int end = EndOfQuoted(formula, i);
                _ = result.Append(formula, i, end - i);
                i = end;
            }
            else if (c == '\'')
            {
                int end = EndOfQuoted(formula, i);
                ReadOnlySpan<char> name = formula.AsSpan(i + 1, Math.Max(0, end - i - 2));
                int bracket = name.LastIndexOf(']');
                if (bracket >= 0)
                {
                    _ = result.Append('\'').Append(name[(bracket + 1)..]).Append('\'');
                }
                else if (name.IndexOfAny(s_notInSheetNames) >= 0 && end < formula.Length && formula[end] == '!')
                {
                    // A name of the whole workbook: 'C:\data\sales.xlsx'!Total.
                    end++;
                }
                else
                {
                    _ = result.Append(formula, i, end - i);
                }

                i = end;
            }
            else if (c == '[' && (i == 0 || formula[i - 1] is '(' or ',' or ';' or '=' or '+' or '-' or '*' or '/' or '^' or '&' or '<' or '>' or ' ') && formula.IndexOf(']', i) is > 0 and var close)
            {
                i = close + 1;

                // [sales.xlsx]!Total
                if (i < formula.Length && formula[i] == '!')
                {
                    i++;
                }
            }
            else
            {
                _ = result.Append(c);
                i++;
            }
        }

        return result.ToString();
    }

    // The index after the closing quote; a doubled quote stands for one inside.
    private static int EndOfQuoted(string text, int start)
    {
        char quote = text[start];
        for (int i = start + 1; i < text.Length; i++)
        {
            if (text[i] != quote)
            {
                continue;
            }

            if (i + 1 < text.Length && text[i + 1] == quote)
            {
                i++;
                continue;
            }

            return i + 1;
        }

        return text.Length;
    }
}
