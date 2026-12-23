// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text;
using PowerSharp.Primitives.Unicode;

namespace PowerSharp.RichText;

/// <summary>Literal search with ordinal comparison, and the whole-word rule (spec 11 section 6.8, FR-TXT-291, FR-TXT-292).</summary>
internal static class LiteralMatcher
{
    /// <summary>Returns the non-overlapping places of a pattern from left to right.</summary>
    internal static IEnumerable<(int Start, int Length)> Find(string text, string pattern, bool matchCase)
    {
        // Ordinal comparison folds case the same way in every culture.
        StringComparison comparison = matchCase ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
        for (int at = 0; at <= text.Length - pattern.Length;)
        {
            int found = text.IndexOf(pattern, at, comparison);
            if (found < 0)
            {
                yield break;
            }

            yield return (found, pattern.Length);
            at = found + pattern.Length;
        }
    }

    /// <summary>Tells whether no word character stands before or after a place (spec 11 section 6.8.2).</summary>
    internal static bool IsWholeWord(string text, int start, int length)
    {
        int end = start + length;
        if (start > 0 && Rune.DecodeLastFromUtf16(text.AsSpan(0, start), out Rune before, out _) == System.Buffers.OperationStatus.Done && IsWord(before))
        {
            return false;
        }

        return !(end < text.Length && Rune.DecodeFromUtf16(text.AsSpan(end), out Rune after, out _) == System.Buffers.OperationStatus.Done && IsWord(after));
    }

    // General_Category L, M, N and Pc.
    private static bool IsWord(Rune rune)
    {
        return CoreUnicode.GetGeneralCategory(rune.Value) is UnicodeGeneralCategory.UppercaseLetter or UnicodeGeneralCategory.LowercaseLetter
            or UnicodeGeneralCategory.TitlecaseLetter or UnicodeGeneralCategory.ModifierLetter or UnicodeGeneralCategory.OtherLetter
            or UnicodeGeneralCategory.NonspacingMark or UnicodeGeneralCategory.SpacingMark or UnicodeGeneralCategory.EnclosingMark
            or UnicodeGeneralCategory.DecimalNumber or UnicodeGeneralCategory.LetterNumber or UnicodeGeneralCategory.OtherNumber
            or UnicodeGeneralCategory.ConnectorPunctuation;
    }
}
