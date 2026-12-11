// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Text.Unicode;

/// <summary>
/// Enumerates the extended grapheme clusters of UTF-16 text (UAX #29 section 3, chapter 12 section 6.3, FR-LYT-109): the units
/// that a user perceives as one character, which caret movement, hit testing, character spacing and per-cluster font fallback
/// work on.
/// </summary>
/// <remarks>
/// <para>
/// The rules are GB1 to GB999 of the UAX #29 revision that matches the Unicode version of <see cref="UnicodeData"/>, including
/// the Indic conjunct rule GB9c (a consonant, linkers and extenders, and a following consonant form one cluster), the emoji
/// rule GB11 (emoji ZWJ sequences) and the regional indicator pairs of GB12 and GB13. The enumerator is a forward-only
/// <see langword="ref struct"/> over the caller's memory: it reads the text once, keeps constant state and never allocates, and
/// the same text always gives the same clusters.
/// </para>
/// <para>
/// A surrogate code unit that is not part of a valid pair counts as U+FFFD, a one-unit code point of the property value Other,
/// so malformed text still partitions into clusters. The clusters partition the text: they are never empty, they follow each
/// other without gaps, and empty text has none.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// var clusters = new GraphemeEnumerator(text);
/// while (clusters.MoveNext()) { /* clusters.Start, clusters.Length, clusters.Current */ }
/// </code>
/// </example>
public ref struct GraphemeEnumerator
{
    private readonly ReadOnlySpan<char> _text;
    private int _start;
    private int _end;

    /// <summary>Initializes an enumerator over text.</summary>
    /// <param name="text">The text, UTF-16.</param>
    public GraphemeEnumerator(ReadOnlySpan<char> text)
    {
        _text = text;
        _start = 0;
        _end = 0;
    }

    /// <summary>Gets the UTF-16 index of the first code unit of the current cluster.</summary>
    public readonly int Start => _start;

    /// <summary>Gets the number of UTF-16 code units of the current cluster.</summary>
    public readonly int Length => _end - _start;

    /// <summary>Gets the UTF-16 index after the last code unit of the current cluster.</summary>
    public readonly int End => _end;

    /// <summary>Gets the current cluster.</summary>
    public readonly ReadOnlySpan<char> Current => _text[_start.._end];

    /// <summary>Gets this enumerator, so that <see langword="foreach"/> works on it.</summary>
    /// <returns>This enumerator.</returns>
    public readonly GraphemeEnumerator GetEnumerator()
    {
        return this;
    }

    /// <summary>Moves to the next cluster.</summary>
    /// <returns><see langword="true"/> when there is a next cluster.</returns>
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

    /// <summary>Reads the code point at an index, mapping a surrogate that is not part of a pair to U+FFFD.</summary>
    internal static int Decode(ReadOnlySpan<char> text, int index, out int length)
    {
        char first = text[index];
        if (!char.IsSurrogate(first))
        {
            length = 1;
            return first;
        }

        if (char.IsHighSurrogate(first) && index + 1 < text.Length && char.IsLowSurrogate(text[index + 1]))
        {
            length = 2;
            return char.ConvertToUtf32(first, text[index + 1]);
        }

        length = 1;
        return 0xFFFD;
    }

    /// <summary>Finds the end of the cluster that starts at an index, which must be a cluster boundary.</summary>
    internal static int NextBoundary(ReadOnlySpan<char> text, int start)
    {
        int codePoint = Decode(text, start, out int length);
        int position = start + length;
        ushort value = UnicodeTables.GetSegmentationValue(codePoint);
        var previous = (UcdGraphemeClusterBreak)((value >> UnicodeTables.GraphemeClusterBreakShift) & UnicodeTables.GraphemeClusterBreakMask);
        var incb = (UcdIndicConjunctBreak)((value >> UnicodeTables.IndicConjunctBreakShift) & UnicodeTables.IndicConjunctBreakMask);

        // State of the rules that look behind: GB11 (0 none, 1 after pictographic and extenders, 2 after that and a ZWJ), GB9c
        // (0 none, 1 after a consonant, 2 after a consonant and a linker) and GB12/GB13 (an odd number of regional indicators).
        int pictographic = UnicodeTables.IsExtendedPictographic(codePoint) ? 1 : 0;
        int conjunct = incb == UcdIndicConjunctBreak.Consonant ? 1 : 0;
        bool oddRegionalIndicators = previous == UcdGraphemeClusterBreak.RegionalIndicator;

        while (position < text.Length)
        {
            int nextCodePoint = Decode(text, position, out int nextLength);
            ushort nextValue = UnicodeTables.GetSegmentationValue(nextCodePoint);
            var next = (UcdGraphemeClusterBreak)((nextValue >> UnicodeTables.GraphemeClusterBreakShift) & UnicodeTables.GraphemeClusterBreakMask);
            var nextIncb = (UcdIndicConjunctBreak)((nextValue >> UnicodeTables.IndicConjunctBreakShift) & UnicodeTables.IndicConjunctBreakMask);
            bool nextPictographic = UnicodeTables.IsExtendedPictographic(nextCodePoint);

            if (IsBoundary(previous, next, nextIncb, nextPictographic, pictographic, conjunct, oddRegionalIndicators))
            {
                break;
            }

            if (nextPictographic)
            {
                pictographic = 1;
            }
            else if (pictographic == 1 && next == UcdGraphemeClusterBreak.Extend)
            {
                pictographic = 1;
            }
            else if (pictographic == 1 && next == UcdGraphemeClusterBreak.ZWJ)
            {
                pictographic = 2;
            }
            else
            {
                pictographic = 0;
            }

            switch (nextIncb)
            {
                case UcdIndicConjunctBreak.Consonant:
                    conjunct = 1;
                    break;
                case UcdIndicConjunctBreak.Linker:
                    conjunct = conjunct >= 1 ? 2 : 0;
                    break;
                case UcdIndicConjunctBreak.Extend:
                    break;
                default:
                    conjunct = 0;
                    break;
            }

            oddRegionalIndicators = next == UcdGraphemeClusterBreak.RegionalIndicator && !(previous == UcdGraphemeClusterBreak.RegionalIndicator && oddRegionalIndicators);
            previous = next;
            position += nextLength;
        }

        return position;
    }

    private static bool IsBoundary(
        UcdGraphemeClusterBreak previous,
        UcdGraphemeClusterBreak next,
        UcdIndicConjunctBreak nextIncb,
        bool nextPictographic,
        int pictographic,
        int conjunct,
        bool oddRegionalIndicators)
    {
        // GB3: CR x LF.
        if (previous == UcdGraphemeClusterBreak.CR && next == UcdGraphemeClusterBreak.LF)
        {
            return false;
        }

        // GB4 and GB5: break around controls.
        if (previous is UcdGraphemeClusterBreak.Control or UcdGraphemeClusterBreak.CR or UcdGraphemeClusterBreak.LF
            || next is UcdGraphemeClusterBreak.Control or UcdGraphemeClusterBreak.CR or UcdGraphemeClusterBreak.LF)
        {
            return true;
        }

        // GB6 to GB8: Hangul syllable sequences.
        bool hangul = previous switch
        {
            UcdGraphemeClusterBreak.L => next is UcdGraphemeClusterBreak.L or UcdGraphemeClusterBreak.V or UcdGraphemeClusterBreak.LV or UcdGraphemeClusterBreak.LVT,
            UcdGraphemeClusterBreak.LV or UcdGraphemeClusterBreak.V => next is UcdGraphemeClusterBreak.V or UcdGraphemeClusterBreak.T,
            UcdGraphemeClusterBreak.LVT or UcdGraphemeClusterBreak.T => next == UcdGraphemeClusterBreak.T,
            _ => false,
        };
        if (hangul)
        {
            return false;
        }

        // GB9, GB9a and GB9b: extenders, ZWJ and spacing marks attach to the left; prepended characters to the right.
        if (next is UcdGraphemeClusterBreak.Extend or UcdGraphemeClusterBreak.ZWJ or UcdGraphemeClusterBreak.SpacingMark
            || previous == UcdGraphemeClusterBreak.Prepend)
        {
            return false;
        }

        // GB9c: a consonant, extenders and linkers with at least one linker, then a consonant.
        if (conjunct == 2 && nextIncb == UcdIndicConjunctBreak.Consonant)
        {
            return false;
        }

        // GB11: pictographic, extenders, ZWJ, then pictographic.
        if (pictographic == 2 && nextPictographic)
        {
            return false;
        }

        // GB12 and GB13: regional indicators pair up from the start of their sequence.
        if (previous == UcdGraphemeClusterBreak.RegionalIndicator && next == UcdGraphemeClusterBreak.RegionalIndicator && oddRegionalIndicators)
        {
            return false;
        }

        // GB999.
        return true;
    }
}
