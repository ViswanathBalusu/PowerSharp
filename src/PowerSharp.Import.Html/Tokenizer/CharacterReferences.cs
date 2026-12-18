// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Import.Html;

/// <summary>
/// The lookups of the character reference states of the HTML tokenizer (WHATWG HTML 13.2.5.78 and 13.2.5.84, spec 31 FR-IMP-344): the longest named
/// reference of the table of section 13.5 at the start of a text, and the replacement rules of the numeric character reference end state.
/// </summary>
internal static class CharacterReferences
{
    /// <summary>The largest code point plus one; a numeric reference that grows beyond it stays there, so the arithmetic cannot overflow.</summary>
    internal const int Saturated = 0x110000;

    // The second column of the table of 13.2.5.84 for the numbers 0x80 to 0x9F; zero where the table has no row.
    private static ReadOnlySpan<ushort> C1Replacements =>
    [
        0x20AC, 0, 0x201A, 0x0192, 0x201E, 0x2026, 0x2020, 0x2021, 0x02C6, 0x2030, 0x0160, 0x2039, 0x0152, 0, 0x017D, 0,
        0, 0x2018, 0x2019, 0x201C, 0x201D, 0x2022, 0x2013, 0x2014, 0x02DC, 0x2122, 0x0161, 0x203A, 0x0153, 0, 0x017E, 0x0178,
    ];

    /// <summary>
    /// Finds the longest name of the named character reference table that <paramref name="text"/> starts with: "consume the maximum number of characters
    /// possible, where the consumed characters are one of the identifiers in the first column of the named character references table".
    /// </summary>
    /// <param name="text">The input from the first character after the ampersand.</param>
    /// <param name="length">The number of characters of the name that matched, including its semicolon when it has one.</param>
    /// <param name="value">The one or two code points that the name stands for.</param>
    /// <returns><see langword="true"/> when a name matched.</returns>
    internal static bool TryMatchNamed(ReadOnlySpan<char> text, out int length, out ReadOnlySpan<char> value)
    {
        // Every name is ASCII alphanumerics with an optional final semicolon, so the candidates are the prefixes of the alphanumeric run and the run
        // with the semicolon that follows it.
        int max = Math.Min(text.Length, NamedEntities.MaxNameLength);
        int run = 0;
        while (run < max && char.IsAsciiLetterOrDigit(text[run]))
        {
            run++;
        }

        int longest = run < max && text[run] == ';' ? run + 1 : run;
        for (int candidate = longest; candidate > 0; candidate--)
        {
            if (NamedEntities.TryGetValue(text[..candidate], out value))
            {
                length = candidate;
                return true;
            }
        }

        length = 0;
        value = default;
        return false;
    }

    /// <summary>The checks of the numeric character reference end state: the code point that a numeric reference stands for, and its parse error.</summary>
    /// <param name="code">The character reference code; at most <see cref="Saturated"/>.</param>
    /// <param name="error">The parse error, or <see cref="HtmlParseError.None"/>.</param>
    /// <returns>The code point to emit: U+FFFD for 0, surrogates and values above U+10FFFF, the windows-1252 character for the C1 numbers of the table, else <paramref name="code"/>.</returns>
    internal static int ResolveNumeric(int code, out HtmlParseError error)
    {
        if (code == 0)
        {
            error = HtmlParseError.NullCharacterReference;
            return 0xFFFD;
        }

        if (code > 0x10FFFF)
        {
            error = HtmlParseError.CharacterReferenceOutsideUnicodeRange;
            return 0xFFFD;
        }

        if (code is >= 0xD800 and <= 0xDFFF)
        {
            error = HtmlParseError.SurrogateCharacterReference;
            return 0xFFFD;
        }

        if (IsNoncharacter(code))
        {
            error = HtmlParseError.NoncharacterCharacterReference;
            return code;
        }

        if (code == 0x0D || (IsControl(code) && !IsAsciiWhitespace(code)))
        {
            error = HtmlParseError.ControlCharacterReference;
            if (code is >= 0x80 and <= 0x9F && C1Replacements[code - 0x80] is var replacement and not 0)
            {
                return replacement;
            }

            return code;
        }

        error = HtmlParseError.None;
        return code;
    }

    /// <summary>A noncharacter: U+FDD0 to U+FDEF, and the last two code points of every plane.</summary>
    /// <param name="code">The code point.</param>
    /// <returns><see langword="true"/> for a noncharacter.</returns>
    internal static bool IsNoncharacter(int code)
    {
        return code is >= 0xFDD0 and <= 0xFDEF || (code & 0xFFFE) == 0xFFFE;
    }

    // A C0 control (U+0000 to U+001F) or U+007F to U+009F (Infra "control").
    private static bool IsControl(int code)
    {
        return code is <= 0x1F or >= 0x7F and <= 0x9F;
    }

    private static bool IsAsciiWhitespace(int code)
    {
        return code is 0x09 or 0x0A or 0x0C or 0x0D or 0x20;
    }
}
