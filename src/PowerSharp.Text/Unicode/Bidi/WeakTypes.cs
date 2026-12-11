// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Text.Unicode;

/// <summary>
/// The rules W1 to W7 of UAX #9 (Unicode 17), which resolve the weak types (NSM, EN, ES, ET, AN, CS) and AL of one isolating
/// run sequence.
/// </summary>
/// <remarks>
/// The sequence is given as the indices of its characters in text order (rule X10); the characters that rule X9 removes are not
/// among them, so adjacency in the rules is adjacency in the sequence. The rules run in three linear passes without allocation:
/// W1 to W3, then W4, then W5 to W7. Each pass keeps what the next rule needs of the earlier characters, so the result is the same
/// as applying the seven rules one after the other to the whole sequence.
/// </remarks>
internal static class WeakTypes
{
    /// <summary>Applies rules W1 to W7 to one isolating run sequence.</summary>
    /// <param name="sequence">The indices of the sequence's characters in <paramref name="types"/>, in text order.</param>
    /// <param name="startOfSequence">The type sos of the sequence: L or R.</param>
    /// <param name="types">
    /// The current type of every character of the paragraph, after the overrides of rules X1 to X8; the characters of the sequence
    /// are changed in place. Afterwards they are L, R, EN, AN, ON, or one of the neutral and isolate types B, S, WS, LRI, RLI, FSI
    /// and PDI.
    /// </param>
    public static void Resolve(ReadOnlySpan<int> sequence, UcdBidiClass startOfSequence, Span<UcdBidiClass> types)
    {
        ResolveMarksAndArabicLetters(sequence, startOfSequence, types);
        ResolveSingleSeparators(sequence, types);
        ResolveTerminatorsAndNumbers(sequence, startOfSequence, types);
    }

    /// <summary>Gets whether a type is an isolate initiator or PDI, the types after which rule W1 makes an NSM ON.</summary>
    private static bool IsIsolateControl(UcdBidiClass type)
    {
        return type is UcdBidiClass.LeftToRightIsolate or UcdBidiClass.RightToLeftIsolate
            or UcdBidiClass.FirstStrongIsolate or UcdBidiClass.PopDirectionalIsolate;
    }

    /// <summary>Rules W1 (NSM), W2 (EN after AL) and W3 (AL to R) in one pass.</summary>
    private static void ResolveMarksAndArabicLetters(ReadOnlySpan<int> sequence, UcdBidiClass startOfSequence, Span<UcdBidiClass> types)
    {
        // The type of the previous character after W1, and the last strong type (L, R or AL) after W1, which W2 searches for.
        UcdBidiClass previous = startOfSequence;
        UcdBidiClass lastStrong = startOfSequence;
        foreach (int index in sequence)
        {
            UcdBidiClass type = types[index];
            if (type == UcdBidiClass.NonspacingMark)
            {
                // W1: an NSM takes the type of the previous character, ON after an isolate initiator or PDI, sos at the start.
                type = IsIsolateControl(previous) ? UcdBidiClass.OtherNeutral : previous;
            }

            previous = type;
            switch (type)
            {
                case UcdBidiClass.LeftToRight:
                case UcdBidiClass.RightToLeft:
                    lastStrong = type;
                    break;
                case UcdBidiClass.ArabicLetter:
                    // W3, after W2 has seen the AL.
                    lastStrong = type;
                    type = UcdBidiClass.RightToLeft;
                    break;
                case UcdBidiClass.EuropeanNumber when lastStrong == UcdBidiClass.ArabicLetter:
                    // W2.
                    type = UcdBidiClass.ArabicNumber;
                    break;
            }

            types[index] = type;
        }
    }

    /// <summary>Rule W4: a single ES between two EN becomes EN; a single CS between two numbers of the same type takes that type.</summary>
    private static void ResolveSingleSeparators(ReadOnlySpan<int> sequence, Span<UcdBidiClass> types)
    {
        // A separator that changes is followed by a number, never by another separator, so changing in place does not affect the
        // next decision.
        for (int k = 1; k < sequence.Length - 1; k++)
        {
            UcdBidiClass type = types[sequence[k]];
            if (type is not (UcdBidiClass.EuropeanSeparator or UcdBidiClass.CommonSeparator))
            {
                continue;
            }

            UcdBidiClass before = types[sequence[k - 1]];
            if (before != types[sequence[k + 1]])
            {
                continue;
            }

            if (before == UcdBidiClass.EuropeanNumber || (before == UcdBidiClass.ArabicNumber && type == UcdBidiClass.CommonSeparator))
            {
                types[sequence[k]] = before;
            }
        }
    }

    /// <summary>
    /// Rules W5 (a sequence of ET next to EN becomes EN), W6 (the remaining separators and terminators become ON) and W7 (EN after
    /// L, or after sos L, becomes L) in one pass.
    /// </summary>
    private static void ResolveTerminatorsAndNumbers(ReadOnlySpan<int> sequence, UcdBidiClass startOfSequence, Span<UcdBidiClass> types)
    {
        // The type of the previous character after W5, and the last strong type (L or R) that W7 searches for.
        UcdBidiClass previous = startOfSequence;
        UcdBidiClass lastStrong = startOfSequence;
        int k = 0;
        while (k < sequence.Length)
        {
            UcdBidiClass type = types[sequence[k]];
            if (type == UcdBidiClass.EuropeanTerminator)
            {
                // W5 decides a whole sequence of ET at once, by the types before and after it; the type after it is still the
                // type after W4, as W5 needs.
                int end = k + 1;
                while (end < sequence.Length && types[sequence[end]] == UcdBidiClass.EuropeanTerminator)
                {
                    end++;
                }

                bool number = previous == UcdBidiClass.EuropeanNumber
                    || (end < sequence.Length && types[sequence[end]] == UcdBidiClass.EuropeanNumber);
                UcdBidiClass resolved = !number ? UcdBidiClass.OtherNeutral
                    : lastStrong == UcdBidiClass.LeftToRight ? UcdBidiClass.LeftToRight : UcdBidiClass.EuropeanNumber;
                for (; k < end; k++)
                {
                    types[sequence[k]] = resolved;
                }

                previous = number ? UcdBidiClass.EuropeanNumber : UcdBidiClass.EuropeanTerminator;
                continue;
            }

            previous = type;
            switch (type)
            {
                case UcdBidiClass.LeftToRight:
                case UcdBidiClass.RightToLeft:
                    lastStrong = type;
                    break;
                case UcdBidiClass.EuropeanSeparator:
                case UcdBidiClass.CommonSeparator:
                    // W6.
                    types[sequence[k]] = UcdBidiClass.OtherNeutral;
                    break;
                case UcdBidiClass.EuropeanNumber when lastStrong == UcdBidiClass.LeftToRight:
                    // W7.
                    types[sequence[k]] = UcdBidiClass.LeftToRight;
                    break;
            }

            k++;
        }
    }
}
