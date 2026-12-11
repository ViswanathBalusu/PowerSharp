// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Text.Unicode;

/// <summary>
/// Enumerates the segments between the default word boundaries of UTF-16 text (UAX #29 section 4, chapter 12 section 6.3,
/// FR-LYT-109): words, runs of white space, numbers and the single characters between them, which double-click selection, word
/// counting and word-wise caret movement work on.
/// </summary>
/// <remarks>
/// <para>
/// The rules are WB1 to WB999 of the UAX #29 revision that matches the Unicode version of <see cref="UnicodeData"/>, including
/// the treatment of Extend, Format and ZWJ characters as part of the character before them (WB4), the look-ahead and look-behind
/// rules for apostrophes, full stops and digits inside words (WB6, WB7, WB11, WB12), Hebrew quotation (WB7a to WB7c), emoji ZWJ
/// sequences (WB3c), runs of white space (WB3d) and regional indicator pairs (WB15, WB16). The enumerator is a forward-only
/// <see langword="ref struct"/> over the caller's memory: it never allocates, reads each code unit at most a few times, and the
/// same text always gives the same segments.
/// </para>
/// <para>
/// A segment is not necessarily a word: white space, punctuation and symbols are segments too, and a caller that wants words
/// tests the characters of <see cref="Current"/>. The segments partition the text: they are never empty, they follow each other
/// without gaps, and empty text has none. A surrogate code unit that is not part of a valid pair counts as U+FFFD (Word_Break
/// value Other). Dictionary-based segmentation of scripts without spaces (FR-LYT-116) and the language-specific tailoring of
/// UAX #29 are not part of the default boundaries; the layout adds them.
/// </para>
/// </remarks>
public ref struct WordBoundaryEnumerator
{
    private readonly ReadOnlySpan<char> _text;
    private int _start;
    private int _end;

    /// <summary>Initializes an enumerator over text.</summary>
    /// <param name="text">The text, UTF-16.</param>
    public WordBoundaryEnumerator(ReadOnlySpan<char> text)
    {
        _text = text;
        _start = 0;
        _end = 0;
    }

    /// <summary>Gets the UTF-16 index of the first code unit of the current segment.</summary>
    public readonly int Start => _start;

    /// <summary>Gets the number of UTF-16 code units of the current segment.</summary>
    public readonly int Length => _end - _start;

    /// <summary>Gets the UTF-16 index after the last code unit of the current segment, which is a word boundary.</summary>
    public readonly int End => _end;

    /// <summary>Gets the current segment.</summary>
    public readonly ReadOnlySpan<char> Current => _text[_start.._end];

    /// <summary>Gets this enumerator, so that <see langword="foreach"/> works on it.</summary>
    /// <returns>This enumerator.</returns>
    public readonly WordBoundaryEnumerator GetEnumerator()
    {
        return this;
    }

    /// <summary>Moves to the next segment.</summary>
    /// <returns><see langword="true"/> when there is a next segment.</returns>
    public bool MoveNext()
    {
        if (_end >= _text.Length)
        {
            return false;
        }

        _start = _end;
        _end = NextBoundary(_text, _start);
        return true;
    }

    /// <summary>Finds the end of the segment that starts at an index, which must be a word boundary.</summary>
    internal static int NextBoundary(ReadOnlySpan<char> text, int start)
    {
        int codePoint = GraphemeEnumerator.Decode(text, start, out int length);
        int position = start + length;

        // The raw class of the previous code point (WB3 to WB3d), the classes of the two before the next code point once
        // Extend, Format and ZWJ characters are folded into their predecessor (WB4), and the run length of regional indicators.
        UcdWordBreak raw = GetWordBreak(codePoint);
        UcdWordBreak previous = raw;
        UcdWordBreak beforePrevious = UcdWordBreak.Other;
        int regionalIndicators = raw == UcdWordBreak.RegionalIndicator ? 1 : 0;

        while (position < text.Length)
        {
            int nextCodePoint = GraphemeEnumerator.Decode(text, position, out int nextLength);
            UcdWordBreak next = GetWordBreak(nextCodePoint);
            int afterNext = position + nextLength;

            if (!IsBoundary(text, raw, previous, beforePrevious, regionalIndicators, next, nextCodePoint, afterNext))
            {
                raw = next;
                if (!IsIgnored(next))
                {
                    regionalIndicators = next == UcdWordBreak.RegionalIndicator ? (previous == UcdWordBreak.RegionalIndicator ? regionalIndicators + 1 : 1) : 0;
                    beforePrevious = previous;
                    previous = next;
                }

                position = afterNext;
                continue;
            }

            break;
        }

        return position;
    }

    private static bool IsBoundary(
        ReadOnlySpan<char> text,
        UcdWordBreak raw,
        UcdWordBreak previous,
        UcdWordBreak beforePrevious,
        int regionalIndicators,
        UcdWordBreak next,
        int nextCodePoint,
        int afterNext)
    {
        // WB3: CR x LF.
        if (raw == UcdWordBreak.CR && next == UcdWordBreak.LF)
        {
            return false;
        }

        // WB3a and WB3b: break around newlines.
        if (raw is UcdWordBreak.Newline or UcdWordBreak.CR or UcdWordBreak.LF
            || next is UcdWordBreak.Newline or UcdWordBreak.CR or UcdWordBreak.LF)
        {
            return true;
        }

        // WB3c: no break within an emoji ZWJ sequence.
        if (raw == UcdWordBreak.ZWJ && UnicodeTables.IsExtendedPictographic(nextCodePoint))
        {
            return false;
        }

        // WB3d: keep horizontal white space together.
        if (raw == UcdWordBreak.WSegSpace && next == UcdWordBreak.WSegSpace)
        {
            return false;
        }

        // WB4: Extend, Format and ZWJ attach to the character before them; the rules below see that character instead.
        if (IsIgnored(next))
        {
            return false;
        }

        // WB5: letters.
        bool previousLetter = IsLetter(previous);
        bool nextLetter = IsLetter(next);
        if (previousLetter && nextLetter)
        {
            return false;
        }

        // WB6: a letter, a mid-word punctuation mark and a letter.
        if (previousLetter && (next is UcdWordBreak.MidLetter or UcdWordBreak.MidNumLet or UcdWordBreak.SingleQuote) && IsLetter(Peek(text, afterNext)))
        {
            return false;
        }

        // WB7: the same after the punctuation mark.
        if (IsLetter(beforePrevious) && (previous is UcdWordBreak.MidLetter or UcdWordBreak.MidNumLet or UcdWordBreak.SingleQuote) && nextLetter)
        {
            return false;
        }

        // WB7a to WB7c: Hebrew letters with single and double quotes.
        if (previous == UcdWordBreak.HebrewLetter && next == UcdWordBreak.SingleQuote)
        {
            return false;
        }

        if (previous == UcdWordBreak.HebrewLetter && next == UcdWordBreak.DoubleQuote && Peek(text, afterNext) == UcdWordBreak.HebrewLetter)
        {
            return false;
        }

        if (beforePrevious == UcdWordBreak.HebrewLetter && previous == UcdWordBreak.DoubleQuote && next == UcdWordBreak.HebrewLetter)
        {
            return false;
        }

        // WB8 to WB10: digits, and digits with letters.
        if ((previous == UcdWordBreak.Numeric && (next == UcdWordBreak.Numeric || nextLetter)) || (previousLetter && next == UcdWordBreak.Numeric))
        {
            return false;
        }

        // WB11: digits with a separator inside; WB12: the same, seen from the first digit.
        if (beforePrevious == UcdWordBreak.Numeric && (previous is UcdWordBreak.MidNum or UcdWordBreak.MidNumLet or UcdWordBreak.SingleQuote) && next == UcdWordBreak.Numeric)
        {
            return false;
        }

        if (previous == UcdWordBreak.Numeric && (next is UcdWordBreak.MidNum or UcdWordBreak.MidNumLet or UcdWordBreak.SingleQuote) && Peek(text, afterNext) == UcdWordBreak.Numeric)
        {
            return false;
        }

        // WB13: Katakana.
        if (previous == UcdWordBreak.Katakana && next == UcdWordBreak.Katakana)
        {
            return false;
        }

        // WB13a and WB13b: connecting punctuation joins letters, digits and Katakana.
        if (next == UcdWordBreak.ExtendNumLet && (previousLetter || previous is UcdWordBreak.Numeric or UcdWordBreak.Katakana or UcdWordBreak.ExtendNumLet))
        {
            return false;
        }

        if (previous == UcdWordBreak.ExtendNumLet && (nextLetter || next is UcdWordBreak.Numeric or UcdWordBreak.Katakana))
        {
            return false;
        }

        // WB15 and WB16: regional indicators pair up from the start of their sequence.
        if (previous == UcdWordBreak.RegionalIndicator && next == UcdWordBreak.RegionalIndicator && (regionalIndicators & 1) == 1)
        {
            return false;
        }

        // WB999.
        return true;
    }

    private static UcdWordBreak GetWordBreak(int codePoint)
    {
        return (UcdWordBreak)((UnicodeTables.GetSegmentationValue(codePoint) >> UnicodeTables.WordBreakShift) & UnicodeTables.WordBreakMask);
    }

    private static bool IsIgnored(UcdWordBreak value)
    {
        return value is UcdWordBreak.Extend or UcdWordBreak.Format or UcdWordBreak.ZWJ;
    }

    private static bool IsLetter(UcdWordBreak value)
    {
        return value is UcdWordBreak.ALetter or UcdWordBreak.HebrewLetter;
    }

    /// <summary>Gets the Word_Break of the first code point at or after an index that WB4 does not fold away; Other at the end of the text.</summary>
    private static UcdWordBreak Peek(ReadOnlySpan<char> text, int index)
    {
        while (index < text.Length)
        {
            int codePoint = GraphemeEnumerator.Decode(text, index, out int length);
            UcdWordBreak value = GetWordBreak(codePoint);
            if (!IsIgnored(value))
            {
                return value;
            }

            index += length;
        }

        return UcdWordBreak.Other;
    }
}
