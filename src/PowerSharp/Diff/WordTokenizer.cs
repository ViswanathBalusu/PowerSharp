// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace PowerSharp.Diffing;

/// <summary>What a token of <see cref="WordTokenizer"/> is.</summary>
internal enum WordTokenKind
{
    /// <summary>Letters and digits, or one ideograph, kana or Hangul syllable.</summary>
    Word = 0,

    /// <summary>White space, all that stands together.</summary>
    Whitespace = 1,

    /// <summary>One character that is neither.</summary>
    Punctuation = 2,
}

/// <summary>A token: a range of UTF-16 code units and its kind.</summary>
/// <param name="Start">The first code unit.</param>
/// <param name="End">The code unit after the last one.</param>
/// <param name="Kind">The kind.</param>
internal readonly record struct WordToken(int Start, int End, WordTokenKind Kind);

/// <summary>
/// Splits a text into words, white space and punctuation (FR-ENH-003). The tokens cover the text without gaps and never split a surrogate pair or take a combining mark
/// from its letter. Chinese, Japanese and Korean text has no spaces that mark words, or its words change inside, so each of its characters is a token.
/// </summary>
internal static class WordTokenizer
{
    private const int ZeroWidthJoiner = 0x200D;

    /// <summary>Splits a text.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The tokens in order.</returns>
    internal static List<WordToken> Tokenize(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var tokens = new List<WordToken>();
        bool isOpen = false;
        bool joins = false;
        for (int position = 0; position < text.Length;)
        {
            // An unpaired surrogate is one code unit of punctuation.
            bool isValid = Rune.TryGetRuneAt(text, position, out Rune rune);
            int end = position + (isValid ? rune.Utf16SequenceLength : 1);
            if (isValid && tokens.Count > 0 && (joins || IsAttached(rune)) && tokens[^1].Kind != WordTokenKind.Whitespace)
            {
                tokens[^1] = tokens[^1] with { End = end };
                joins = rune.Value == ZeroWidthJoiner;
                position = end;
                continue;
            }

            WordTokenKind kind = !isValid ? WordTokenKind.Punctuation
                : Rune.IsWhiteSpace(rune) ? WordTokenKind.Whitespace
                : Rune.IsLetterOrDigit(rune) || rune.Value == '_' ? WordTokenKind.Word
                : WordTokenKind.Punctuation;
            bool isAlone = kind == WordTokenKind.Punctuation || (kind == WordTokenKind.Word && IsEastAsian(rune.Value));
            if (isOpen && !isAlone && tokens[^1].Kind == kind)
            {
                tokens[^1] = tokens[^1] with { End = end };
            }
            else
            {
                tokens.Add(new WordToken(position, end, kind));
            }

            isOpen = !isAlone;
            position = end;
        }

        return tokens;
    }

    // Combining marks, variation selectors and the joiner belong to the character before them, and what follows a joiner belongs to it too.
    private static bool IsAttached(Rune rune)
    {
        return rune.Value == ZeroWidthJoiner
            || Rune.GetUnicodeCategory(rune) is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark;
    }

    private static bool IsEastAsian(int value)
    {
        return value is
            (>= 0x1100 and <= 0x11FF)
            or (>= 0x2E80 and <= 0x2FDF)
            or (>= 0x3005 and <= 0x3007)
            or (>= 0x3021 and <= 0x3029)
            or (>= 0x3031 and <= 0x303C)
            or (>= 0x3041 and <= 0x33FF)
            or (>= 0x3400 and <= 0x4DBF)
            or (>= 0x4E00 and <= 0x9FFF)
            or (>= 0xA960 and <= 0xA97F)
            or (>= 0xAC00 and <= 0xD7FF)
            or (>= 0xF900 and <= 0xFAFF)
            or (>= 0xFF66 and <= 0xFFDC)
            or (>= 0x16FE0 and <= 0x18DFF)
            or (>= 0x1AFF0 and <= 0x1B2FF)
            or (>= 0x20000 and <= 0x3FFFF);
    }
}
