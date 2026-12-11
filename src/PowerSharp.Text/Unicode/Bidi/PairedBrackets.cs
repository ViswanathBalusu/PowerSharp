// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Text.Unicode;

/// <summary>
/// The paired brackets of UAX #9 (Unicode 17): the bracket identity of a code point with its canonical equivalents, the pairing of
/// BD16 and rule N0, which gives both brackets of a pair one strong direction.
/// </summary>
/// <remarks>
/// <para>
/// A bracket is passed as an integer per character: the opening bracket's code point for an opening paired bracket, the negated
/// code point of the opening bracket it pairs with for a closing one, and 0 otherwise, so that an opening and a closing bracket
/// match exactly when their values add up to 0. Both code points are mapped to their canonical equivalents first (U+2329 and
/// U+232A to U+3008 and U+3009), as BD16 requires.
/// </para>
/// <para>
/// A character is a paired bracket only while its current type is ON (BD14, BD15): a bracket under a directional override is not.
/// The pairing keeps at most 63 open brackets, as BD16 says; the 64th opening bracket ends the pairing of the sequence. Pairs are
/// found without sorting, because the openers are recorded in text order, and N0 runs in time linear in the sequence times the
/// bracket depth, which is at most 63.
/// </para>
/// </remarks>
internal static class PairedBrackets
{
    /// <summary>The size of the bracket stack of BD16.</summary>
    public const int MaxDepth = 63;

    /// <summary>Gets the bracket value of a code point, as described in the remarks of <see cref="PairedBrackets"/>.</summary>
    /// <param name="codePoint">The code point.</param>
    /// <returns>The canonical opening bracket, its negation for a closing bracket, or 0.</returns>
    public static int GetBracket(int codePoint)
    {
        switch (UnicodeTables.GetBidiPairedBracketType(codePoint))
        {
            case UcdBidiPairedBracketType.Open:
                return GetCanonicalBracket(codePoint);
            case UcdBidiPairedBracketType.Close when UnicodeTables.TryGetBidiPairedBracket(codePoint, out int opening):
                return -GetCanonicalBracket(opening);
            default:
                return 0;
        }
    }

    /// <summary>
    /// Applies BD16 and rule N0 to one isolating run sequence: finds the bracket pairs and gives the brackets of each pair, in the
    /// order of the opening brackets, the embedding direction, the opposite direction, or leaves them neutral.
    /// </summary>
    /// <param name="sequence">The indices of the sequence's characters, in text order.</param>
    /// <param name="classes">The original Bidi_Class of every character, which tells the NSMs that follow a bracket.</param>
    /// <param name="brackets">The bracket value of every character; see the remarks of <see cref="PairedBrackets"/>.</param>
    /// <param name="level">The embedding level of the sequence.</param>
    /// <param name="startOfSequence">The type sos of the sequence: L or R.</param>
    /// <param name="types">The types of every character after rules W1 to W7; the brackets that N0 resolves and the NSMs after them change in place.</param>
    /// <param name="scratch">A buffer of at least twice the length of <paramref name="sequence"/>.</param>
    public static void Resolve(ReadOnlySpan<int> sequence, ReadOnlySpan<UcdBidiClass> classes, ReadOnlySpan<int> brackets, byte level, UcdBidiClass startOfSequence, Span<UcdBidiClass> types, Span<int> scratch)
    {
        // BD16. The openers are recorded in text order with the position of their closer (-1 while unmatched); the stack holds
        // the record numbers of the openers that are still open.
        Span<int> openers = scratch[..sequence.Length];
        Span<int> closers = scratch.Slice(sequence.Length, sequence.Length);
        Span<int> stack = stackalloc int[MaxDepth];
        int recorded = 0;
        int depth = 0;
        int pairs = 0;
        for (int k = 0; k < sequence.Length; k++)
        {
            int index = sequence[k];
            int bracket = brackets[index];
            if (bracket == 0 || types[index] != UcdBidiClass.OtherNeutral)
            {
                continue;
            }

            if (bracket > 0)
            {
                if (depth == MaxDepth)
                {
                    // No room on the stack: BD16 stops for the rest of the sequence.
                    break;
                }

                openers[recorded] = k;
                closers[recorded] = -1;
                stack[depth++] = recorded++;
                continue;
            }

            // A closing bracket pairs with the nearest open bracket of its kind and closes every bracket opened after that one.
            for (int entry = depth - 1; entry >= 0; entry--)
            {
                int opener = stack[entry];
                if (brackets[sequence[openers[opener]]] + bracket == 0)
                {
                    closers[opener] = k;
                    depth = entry;
                    pairs++;
                    break;
                }
            }
        }

        if (pairs == 0)
        {
            return;
        }

        // N0, pair after pair in the order of the opening brackets. EN and AN count as R.
        UcdBidiClass embedding = (level & 1) == 0 ? UcdBidiClass.LeftToRight : UcdBidiClass.RightToLeft;
        for (int pair = 0; pair < recorded; pair++)
        {
            int open = openers[pair];
            int close = closers[pair];
            if (close < 0)
            {
                continue;
            }

            // N0 b and c: a strong type inside the brackets, preferring the embedding direction.
            bool opposite = false;
            bool matching = false;
            for (int k = open + 1; k < close; k++)
            {
                UcdBidiClass strong = GetStrongType(types[sequence[k]]);
                if (strong == embedding)
                {
                    matching = true;
                    break;
                }

                opposite |= strong != UcdBidiClass.OtherNeutral;
            }

            UcdBidiClass direction;
            if (matching)
            {
                direction = embedding;
            }
            else if (opposite)
            {
                // N0 c: the opposite direction when the context before the opening bracket has it too, else the embedding direction.
                UcdBidiClass context = startOfSequence;
                for (int k = open - 1; k >= 0; k--)
                {
                    UcdBidiClass strong = GetStrongType(types[sequence[k]]);
                    if (strong != UcdBidiClass.OtherNeutral)
                    {
                        context = strong;
                        break;
                    }
                }

                direction = context != embedding ? context : embedding;
            }
            else
            {
                // N0 d: no strong type inside; the brackets stay neutral.
                continue;
            }

            SetType(sequence, classes, types, open, direction);
            SetType(sequence, classes, types, close, direction);
        }
    }

    /// <summary>Gets L for L, R for R, EN and AN, and ON for every other type, as N0 sees them.</summary>
    private static UcdBidiClass GetStrongType(UcdBidiClass type)
    {
        return type switch
        {
            UcdBidiClass.LeftToRight => UcdBidiClass.LeftToRight,
            UcdBidiClass.RightToLeft or UcdBidiClass.EuropeanNumber or UcdBidiClass.ArabicNumber => UcdBidiClass.RightToLeft,
            _ => UcdBidiClass.OtherNeutral,
        };
    }

    /// <summary>
    /// Sets the type of a bracket, and of the characters that were NSM before rule W1 and follow it directly: W1 gave them the
    /// bracket's type ON, which N0 changes with the bracket. An NSM under an override has type L or R and keeps it.
    /// </summary>
    private static void SetType(ReadOnlySpan<int> sequence, ReadOnlySpan<UcdBidiClass> classes, Span<UcdBidiClass> types, int position, UcdBidiClass direction)
    {
        types[sequence[position]] = direction;
        for (int k = position + 1; k < sequence.Length; k++)
        {
            int index = sequence[k];
            if (classes[index] != UcdBidiClass.NonspacingMark || types[index] != UcdBidiClass.OtherNeutral)
            {
                break;
            }

            types[index] = direction;
        }
    }

    /// <summary>Maps the two brackets with a singleton canonical decomposition to their decompositions.</summary>
    private static int GetCanonicalBracket(int codePoint)
    {
        return codePoint switch
        {
            0x2329 => 0x3008,
            0x232A => 0x3009,
            _ => codePoint,
        };
    }
}
