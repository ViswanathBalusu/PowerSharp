// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;

namespace PowerSharp.Text.Unicode;

/// <summary>
/// An isolating run sequence of UAX #9 (BD13, rule X10): the level runs that the weak, neutral and implicit rules resolve as one
/// unit, with the types of its start and end.
/// </summary>
/// <param name="Start">The index of the sequence's first entry in the index buffer that <see cref="ExplicitLevels.GetIsolatingRunSequences"/> filled.</param>
/// <param name="Length">The number of characters of the sequence; at least 1.</param>
/// <param name="Level">The embedding level of every character of the sequence.</param>
/// <param name="StartOfSequence">The type sos: <see cref="UcdBidiClass.LeftToRight"/> or <see cref="UcdBidiClass.RightToLeft"/>.</param>
/// <param name="EndOfSequence">The type eos: <see cref="UcdBidiClass.LeftToRight"/> or <see cref="UcdBidiClass.RightToLeft"/>.</param>
internal readonly record struct IsolatingRunSequence(int Start, int Length, byte Level, UcdBidiClass StartOfSequence, UcdBidiClass EndOfSequence);

/// <summary>
/// The paragraph level and the explicit levels and directions of UAX #9 (Unicode 17): rules P2 and P3, the matching of isolate
/// initiators and PDIs (BD9), the directional status stack of rules X1 to X8 with the maximum depth of 125 and the overflow
/// counters, the characters that rule X9 removes, and the level runs and isolating run sequences of rule X10 (BD7, BD13).
/// </summary>
/// <remarks>
/// <para>
/// The methods work on one Bidi_Class per character (code point) of one paragraph, so that the conformance data, which is given
/// in classes, runs through the same code as text. They take caller-provided spans, allocate nothing on the heap except pooled
/// buffers, use no recursion and run in linear time, apart from a binary search per isolate in rule X10.
/// </para>
/// <para>
/// The characters that rule X9 removes (embedding and override initiators, PDF and BN) are kept in the spans, as section 5.2 of
/// UAX #9 allows: an initiator gets the level of the stack entry before its push, a PDF the level after its pop, and a BN the
/// current level. The later rules skip them by <see cref="IsRemovedByX9"/>.
/// </para>
/// <para>
/// A paragraph separator (class B) inside the span ends every embedding, override and isolate (rule X8) and takes the paragraph
/// level; isolates do not match across it and P2 stops at it. The span is still treated as one paragraph: splitting text into
/// paragraphs (rule P1) is the caller's job.
/// </para>
/// </remarks>
internal static class ExplicitLevels
{
    /// <summary>The maximum explicit embedding depth, max_depth of BD2.</summary>
    public const int MaxDepth = 125;

    private const byte OverrideNeutral = 0;
    private const byte OverrideLeftToRight = 1;
    private const byte OverrideRightToLeft = 2;
    private const byte OverrideMask = 3;
    private const byte IsolateFlag = 4;

    /// <summary>Gets whether a class is an isolate initiator (BD8): LRI, RLI or FSI.</summary>
    public static bool IsIsolateInitiator(UcdBidiClass bidiClass)
    {
        return bidiClass is UcdBidiClass.LeftToRightIsolate or UcdBidiClass.RightToLeftIsolate or UcdBidiClass.FirstStrongIsolate;
    }

    /// <summary>Gets whether rule X9 removes characters of a class: LRE, RLE, LRO, RLO, PDF and BN.</summary>
    public static bool IsRemovedByX9(UcdBidiClass bidiClass)
    {
        return bidiClass is UcdBidiClass.LeftToRightEmbedding or UcdBidiClass.RightToLeftEmbedding
            or UcdBidiClass.LeftToRightOverride or UcdBidiClass.RightToLeftOverride
            or UcdBidiClass.PopDirectionalFormat or UcdBidiClass.BoundaryNeutral;
    }

    /// <summary>Matches the isolate initiators and PDIs of a paragraph (BD9).</summary>
    /// <param name="classes">The Bidi_Class of each character.</param>
    /// <param name="matches">
    /// Receives, for an isolate initiator, the index of its matching PDI; for a PDI, the index of its matching isolate initiator;
    /// -1 for every other character and for initiators and PDIs without a match. At least as long as <paramref name="classes"/>.
    /// </param>
    public static void MatchIsolates(ReadOnlySpan<UcdBidiClass> classes, Span<int> matches)
    {
        if (matches.Length < classes.Length)
        {
            throw new ArgumentException("The match buffer is shorter than the classes.", nameof(matches));
        }

        // The open initiators form a stack linked through their own entries of matches, so no other buffer is needed.
        int top = -1;
        for (int i = 0; i < classes.Length; i++)
        {
            UcdBidiClass bidiClass = classes[i];
            if (IsIsolateInitiator(bidiClass))
            {
                matches[i] = top;
                top = i;
            }
            else if (bidiClass == UcdBidiClass.PopDirectionalIsolate && top >= 0)
            {
                int below = matches[top];
                matches[top] = i;
                matches[i] = top;
                top = below;
            }
            else
            {
                matches[i] = -1;
                if (bidiClass == UcdBidiClass.ParagraphSeparator)
                {
                    top = Unmatch(matches, top);
                }
            }
        }

        Unmatch(matches, top);
    }

    /// <summary>
    /// Gets the level that rules P2 and P3 give a paragraph, or that rule X5c gives the content of an FSI: 1 when the first strong
    /// character (L, R or AL) that is not inside an isolate is R or AL, otherwise 0.
    /// </summary>
    /// <param name="classes">The Bidi_Class of each character.</param>
    /// <param name="matches">The matches of <see cref="MatchIsolates"/>.</param>
    /// <param name="start">The index of the first character to look at.</param>
    /// <param name="end">The index after the last character to look at; the search also ends at a paragraph separator.</param>
    /// <returns>0 or 1.</returns>
    public static byte GetFirstStrongLevel(ReadOnlySpan<UcdBidiClass> classes, ReadOnlySpan<int> matches, int start, int end)
    {
        for (int i = start; i < end; i++)
        {
            switch (classes[i])
            {
                case UcdBidiClass.LeftToRight:
                case UcdBidiClass.ParagraphSeparator:
                    return 0;
                case UcdBidiClass.RightToLeft:
                case UcdBidiClass.ArabicLetter:
                    return 1;
                case UcdBidiClass.LeftToRightIsolate:
                case UcdBidiClass.RightToLeftIsolate:
                case UcdBidiClass.FirstStrongIsolate:
                    if (matches[i] < 0)
                    {
                        // Without a matching PDI the isolate runs to the end of the paragraph.
                        return 0;
                    }

                    // Skip to the matching PDI; the loop steps past it.
                    i = matches[i];
                    break;
            }
        }

        return 0;
    }

    /// <summary>Applies rules X1 to X8: the explicit embedding level of every character and the types after directional overrides.</summary>
    /// <param name="classes">The Bidi_Class of each character.</param>
    /// <param name="matches">The matches of <see cref="MatchIsolates"/>.</param>
    /// <param name="paragraphLevel">The paragraph embedding level, 0 or 1.</param>
    /// <param name="types">
    /// Receives the class of each character, reset to L or R where an override applies (rules X5a to X6a); at least as long as
    /// <paramref name="classes"/>. Keep it apart from <paramref name="classes"/>: rule X10 and the later rules need the original
    /// classes too.
    /// </param>
    /// <param name="levels">Receives the explicit embedding level of each character; at least as long as <paramref name="classes"/>.</param>
    /// <returns><see langword="true"/> when an embedding, override or isolate was ignored because it would exceed the maximum depth (diagnostic PS1212).</returns>
    public static bool ResolveLevels(ReadOnlySpan<UcdBidiClass> classes, ReadOnlySpan<int> matches, byte paragraphLevel, Span<UcdBidiClass> types, Span<byte> levels)
    {
        if (paragraphLevel > 1)
        {
            throw new ArgumentOutOfRangeException(nameof(paragraphLevel), paragraphLevel, "The paragraph level is 0 or 1.");
        }

        if (matches.Length < classes.Length || types.Length < classes.Length || levels.Length < classes.Length)
        {
            throw new ArgumentException("A buffer is shorter than the classes.");
        }

        // X1: the directional status stack holds max_depth + 2 entries; the overflow counters start at zero.
        Span<byte> stackLevels = stackalloc byte[MaxDepth + 2];
        Span<byte> stackStatus = stackalloc byte[MaxDepth + 2];
        stackLevels[0] = paragraphLevel;
        stackStatus[0] = OverrideNeutral;
        int depth = 1;
        int overflowIsolates = 0;
        int overflowEmbeddings = 0;
        int validIsolates = 0;
        bool overflowed = false;

        for (int i = 0; i < classes.Length; i++)
        {
            UcdBidiClass bidiClass = classes[i];
            byte level = stackLevels[depth - 1];
            byte status = stackStatus[depth - 1];
            types[i] = bidiClass;
            levels[i] = level;
            switch (bidiClass)
            {
                case UcdBidiClass.RightToLeftEmbedding:
                case UcdBidiClass.LeftToRightEmbedding:
                case UcdBidiClass.RightToLeftOverride:
                case UcdBidiClass.LeftToRightOverride:
                    {
                        // X2 to X5. The initiator keeps the level before the push (section 5.2).
                        bool rightToLeft = bidiClass is UcdBidiClass.RightToLeftEmbedding or UcdBidiClass.RightToLeftOverride;
                        int next = NextLevel(level, rightToLeft);
                        if (next <= MaxDepth && overflowIsolates == 0 && overflowEmbeddings == 0)
                        {
                            byte overrideStatus = bidiClass switch
                            {
                                UcdBidiClass.RightToLeftOverride => OverrideRightToLeft,
                                UcdBidiClass.LeftToRightOverride => OverrideLeftToRight,
                                _ => OverrideNeutral,
                            };
                            stackLevels[depth] = (byte)next;
                            stackStatus[depth] = overrideStatus;
                            depth++;
                        }
                        else
                        {
                            overflowed = true;
                            if (overflowIsolates == 0)
                            {
                                overflowEmbeddings++;
                            }
                        }

                        break;
                    }

                case UcdBidiClass.RightToLeftIsolate:
                case UcdBidiClass.LeftToRightIsolate:
                case UcdBidiClass.FirstStrongIsolate:
                    {
                        // X5a to X5c. The initiator takes the current level and the current override.
                        ApplyOverride(status, ref types[i]);
                        bool rightToLeft = bidiClass == UcdBidiClass.RightToLeftIsolate
                            || (bidiClass == UcdBidiClass.FirstStrongIsolate
                                && GetFirstStrongLevel(classes, matches, i + 1, matches[i] >= 0 ? matches[i] : classes.Length) == 1);
                        int next = NextLevel(level, rightToLeft);
                        if (next <= MaxDepth && overflowIsolates == 0 && overflowEmbeddings == 0)
                        {
                            validIsolates++;
                            stackLevels[depth] = (byte)next;
                            stackStatus[depth] = OverrideNeutral | IsolateFlag;
                            depth++;
                        }
                        else
                        {
                            overflowed = true;
                            overflowIsolates++;
                        }

                        break;
                    }

                case UcdBidiClass.PopDirectionalIsolate:
                    {
                        // X6a.
                        if (overflowIsolates > 0)
                        {
                            overflowIsolates--;
                        }
                        else if (validIsolates > 0)
                        {
                            overflowEmbeddings = 0;
                            while ((stackStatus[depth - 1] & IsolateFlag) == 0)
                            {
                                depth--;
                            }

                            depth--;
                            validIsolates--;
                        }

                        levels[i] = stackLevels[depth - 1];
                        ApplyOverride(stackStatus[depth - 1], ref types[i]);
                        break;
                    }

                case UcdBidiClass.PopDirectionalFormat:
                    {
                        // X7. The PDF takes the level after the pop (section 5.2).
                        // Inside an overflow isolate a PDF does nothing.
                        if (overflowIsolates == 0)
                        {
                            if (overflowEmbeddings > 0)
                            {
                                overflowEmbeddings--;
                            }
                            else if ((status & IsolateFlag) == 0 && depth >= 2)
                            {
                                depth--;
                            }
                        }

                        levels[i] = stackLevels[depth - 1];
                        break;
                    }

                case UcdBidiClass.ParagraphSeparator:
                    {
                        // X8: the end of the paragraph ends every embedding, override and isolate.
                        levels[i] = paragraphLevel;
                        depth = 1;
                        overflowIsolates = 0;
                        overflowEmbeddings = 0;
                        validIsolates = 0;
                        break;
                    }

                case UcdBidiClass.BoundaryNeutral:
                    // Removed by X9; it keeps the current level (section 5.2).
                    break;

                default:
                    // X6.
                    ApplyOverride(status, ref types[i]);
                    break;
            }
        }

        return overflowed;
    }

    /// <summary>
    /// Applies rule X10: splits the characters that rule X9 keeps into level runs (BD7), joins the runs that isolates connect into
    /// isolating run sequences (BD13), and determines the sos and eos of every sequence.
    /// </summary>
    /// <param name="classes">The original Bidi_Class of each character, before overrides.</param>
    /// <param name="matches">The matches of <see cref="MatchIsolates"/>.</param>
    /// <param name="levels">The explicit levels of <see cref="ResolveLevels"/>.</param>
    /// <param name="paragraphLevel">The paragraph embedding level, 0 or 1.</param>
    /// <param name="indices">
    /// Receives the indices of the characters that rule X9 keeps, sequence after sequence, each sequence in text order; at least as
    /// long as <paramref name="classes"/>.
    /// </param>
    /// <param name="sequences">Receives the sequences in the order of their first character; at least as long as <paramref name="classes"/>.</param>
    /// <returns>The number of sequences.</returns>
    public static int GetIsolatingRunSequences(ReadOnlySpan<UcdBidiClass> classes, ReadOnlySpan<int> matches, ReadOnlySpan<byte> levels, byte paragraphLevel, Span<int> indices, Span<IsolatingRunSequence> sequences)
    {
        int length = classes.Length;
        if (matches.Length < length || levels.Length < length || indices.Length < length || sequences.Length < length)
        {
            throw new ArgumentException("A buffer is shorter than the classes.");
        }

        int[] buffer = ArrayPool<int>.Shared.Rent((2 * length) + 1);
        try
        {
            // The kept characters in text order, and the start of each level run among them.
            Span<int> kept = buffer.AsSpan(0, length);
            Span<int> runStarts = buffer.AsSpan(length, length + 1);
            int keptCount = 0;
            int runCount = 0;
            for (int i = 0; i < length; i++)
            {
                if (IsRemovedByX9(classes[i]))
                {
                    continue;
                }

                if (keptCount == 0 || levels[i] != levels[kept[keptCount - 1]])
                {
                    runStarts[runCount++] = keptCount;
                }

                kept[keptCount++] = i;
            }

            runStarts[runCount] = keptCount;
            kept = kept[..keptCount];

            int written = 0;
            int sequenceCount = 0;
            for (int run = 0; run < runCount; run++)
            {
                int first = kept[runStarts[run]];
                if (classes[first] == UcdBidiClass.PopDirectionalIsolate && matches[first] >= 0)
                {
                    // The run continues the sequence of its matching initiator.
                    continue;
                }

                int start = written;
                int lastKept;
                int current = run;
                while (true)
                {
                    int from = runStarts[current];
                    int to = runStarts[current + 1];
                    kept[from..to].CopyTo(indices[written..]);
                    written += to - from;
                    lastKept = to - 1;
                    int last = kept[lastKept];
                    if (!IsIsolateInitiator(classes[last]) || matches[last] < 0)
                    {
                        break;
                    }

                    // The matching PDI starts a level run of its own: every character between it and the initiator has a higher level.
                    int pdi = kept.BinarySearch(matches[last]);
                    current = pdi < 0 ? -1 : runStarts[..runCount].BinarySearch(pdi);
                    if (current < 0)
                    {
                        break;
                    }
                }

                byte level = levels[first];
                int firstKept = runStarts[run];
                byte before = firstKept > 0 ? levels[kept[firstKept - 1]] : paragraphLevel;
                byte after = IsIsolateInitiator(classes[kept[lastKept]]) || lastKept + 1 >= keptCount ? paragraphLevel : levels[kept[lastKept + 1]];
                sequences[sequenceCount++] = new IsolatingRunSequence(start, written - start, level, TypeOfLevel(Math.Max(level, before)), TypeOfLevel(Math.Max(level, after)));
            }

            return sequenceCount;
        }
        finally
        {
            ArrayPool<int>.Shared.Return(buffer);
        }
    }

    /// <summary>Gets the least odd (right-to-left) or even (left-to-right) level greater than a level.</summary>
    private static int NextLevel(int level, bool rightToLeft)
    {
        return rightToLeft ? (level + 1) | 1 : (level + 2) & ~1;
    }

    private static void ApplyOverride(byte status, ref UcdBidiClass type)
    {
        switch (status & OverrideMask)
        {
            case OverrideLeftToRight:
                type = UcdBidiClass.LeftToRight;
                break;
            case OverrideRightToLeft:
                type = UcdBidiClass.RightToLeft;
                break;
        }
    }

    private static UcdBidiClass TypeOfLevel(int level)
    {
        return (level & 1) == 0 ? UcdBidiClass.LeftToRight : UcdBidiClass.RightToLeft;
    }

    /// <summary>Marks every open initiator of the linked stack as unmatched.</summary>
    /// <returns>-1, the empty stack.</returns>
    private static int Unmatch(Span<int> matches, int top)
    {
        while (top >= 0)
        {
            int below = matches[top];
            matches[top] = -1;
            top = below;
        }

        return -1;
    }
}
