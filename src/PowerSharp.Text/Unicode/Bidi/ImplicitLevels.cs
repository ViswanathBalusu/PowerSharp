// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;

namespace PowerSharp.Text.Unicode;

/// <summary>
/// The resolution of UAX #9 (Unicode 17) after the explicit levels: the isolating run sequences of rule X10, and per sequence the
/// weak types (W1 to W7, <see cref="WeakTypes"/>), the paired brackets (N0, <see cref="PairedBrackets"/>), the neutral and isolate
/// types (N1, N2) and the implicit levels (I1, I2).
/// </summary>
/// <remarks>
/// <para>
/// The result is the resolved level of every character before the per-line rules: rule L1 (trailing white space, separators and
/// isolates) and the reordering of L2 apply to each line after line breaking (FR-LYT-102, FR-LYT-206).
/// </para>
/// <para>
/// The characters that rule X9 removes take no part in the rules. So that they never split a run of one level, each of them
/// takes the resolved level of the character before it, or the paragraph level at the start of the paragraph.
/// </para>
/// <para>
/// The work is linear in the length of the paragraph, apart from the binary searches of rule X10 per isolate and the bracket
/// search of N0, which is bounded by the bracket depth of 63. It uses no recursion and only pooled buffers.
/// </para>
/// </remarks>
internal static class ImplicitLevels
{
    /// <summary>Applies rule X10 and the rules W1 to I2 to the explicit levels of a paragraph.</summary>
    /// <param name="classes">The original Bidi_Class of each character.</param>
    /// <param name="brackets">
    /// The bracket value of each character (<see cref="PairedBrackets.GetBracket"/>), or an empty span when the paragraph has no
    /// brackets, as with conformance data given in classes.
    /// </param>
    /// <param name="matches">The matches of <see cref="ExplicitLevels.MatchIsolates"/>.</param>
    /// <param name="paragraphLevel">The paragraph embedding level, 0 or 1.</param>
    /// <param name="types">The types of <see cref="ExplicitLevels.ResolveLevels"/>; receives the resolved type, L, R, EN or AN, of each character that X9 keeps.</param>
    /// <param name="levels">The explicit levels of <see cref="ExplicitLevels.ResolveLevels"/>; receives the resolved levels.</param>
    public static void Resolve(ReadOnlySpan<UcdBidiClass> classes, ReadOnlySpan<int> brackets, ReadOnlySpan<int> matches, byte paragraphLevel, Span<UcdBidiClass> types, Span<byte> levels)
    {
        int length = classes.Length;
        if (paragraphLevel > 1)
        {
            throw new ArgumentOutOfRangeException(nameof(paragraphLevel), paragraphLevel, "The paragraph level is 0 or 1.");
        }

        if (matches.Length < length || types.Length < length || levels.Length < length || (!brackets.IsEmpty && brackets.Length < length))
        {
            throw new ArgumentException("A buffer is shorter than the classes.");
        }

        if (length == 0)
        {
            return;
        }

        // The sequence indices, then the scratch space of N0 (twice the longest sequence).
        int[] buffer = ArrayPool<int>.Shared.Rent(3 * length);
        IsolatingRunSequence[] sequenceBuffer = ArrayPool<IsolatingRunSequence>.Shared.Rent(length);
        try
        {
            Span<int> indices = buffer.AsSpan(0, length);
            Span<int> scratch = buffer.AsSpan(length, 2 * length);
            int count = ExplicitLevels.GetIsolatingRunSequences(classes, matches, levels, paragraphLevel, indices, sequenceBuffer);

            // Every sequence is known before any level changes, so resolving in place is safe.
            for (int s = 0; s < count; s++)
            {
                IsolatingRunSequence sequence = sequenceBuffer[s];
                ReadOnlySpan<int> members = indices.Slice(sequence.Start, sequence.Length);
                WeakTypes.Resolve(members, sequence.StartOfSequence, types);
                if (!brackets.IsEmpty)
                {
                    PairedBrackets.Resolve(members, classes, brackets, sequence.Level, sequence.StartOfSequence, types, scratch);
                }

                ResolveNeutralsAndLevels(members, sequence, types, levels);
            }

            byte previous = paragraphLevel;
            for (int i = 0; i < length; i++)
            {
                if (ExplicitLevels.IsRemovedByX9(classes[i]))
                {
                    levels[i] = previous;
                }
                else
                {
                    previous = levels[i];
                }
            }
        }
        finally
        {
            ArrayPool<int>.Shared.Return(buffer);
            ArrayPool<IsolatingRunSequence>.Shared.Return(sequenceBuffer);
        }
    }

    /// <summary>
    /// Applies rules N1 and N2 (a sequence of neutral and isolate types between two strong types of one direction takes that
    /// direction, otherwise the embedding direction; EN and AN count as R, sos and eos as the strong types at the edges) and rules
    /// I1 and I2 to one isolating run sequence.
    /// </summary>
    private static void ResolveNeutralsAndLevels(ReadOnlySpan<int> members, IsolatingRunSequence sequence, Span<UcdBidiClass> types, Span<byte> levels)
    {
        byte level = sequence.Level;
        UcdBidiClass embedding = (level & 1) == 0 ? UcdBidiClass.LeftToRight : UcdBidiClass.RightToLeft;
        UcdBidiClass previous = sequence.StartOfSequence;
        int k = 0;
        while (k < members.Length)
        {
            UcdBidiClass type = types[members[k]];
            if (IsNeutralOrIsolate(type))
            {
                int end = k + 1;
                while (end < members.Length && IsNeutralOrIsolate(types[members[end]]))
                {
                    end++;
                }

                UcdBidiClass next = end < members.Length ? GetDirection(types[members[end]]) : sequence.EndOfSequence;
                UcdBidiClass resolved = previous == next ? next : embedding;
                byte resolvedLevel = GetImplicitLevel(level, resolved);
                for (; k < end; k++)
                {
                    types[members[k]] = resolved;
                    levels[members[k]] = resolvedLevel;
                }

                continue;
            }

            previous = GetDirection(type);
            levels[members[k]] = GetImplicitLevel(level, type);
            k++;
        }
    }

    /// <summary>Gets whether a type after rules W1 to N0 is a neutral or isolate type (NI) of N1: B, S, WS, ON, LRI, RLI, FSI or PDI.</summary>
    private static bool IsNeutralOrIsolate(UcdBidiClass type)
    {
        return type is UcdBidiClass.ParagraphSeparator or UcdBidiClass.SegmentSeparator or UcdBidiClass.WhiteSpace
            or UcdBidiClass.OtherNeutral or UcdBidiClass.LeftToRightIsolate or UcdBidiClass.RightToLeftIsolate
            or UcdBidiClass.FirstStrongIsolate or UcdBidiClass.PopDirectionalIsolate;
    }

    /// <summary>Gets the direction of a strong or number type for N1: L for L, R for R, EN and AN.</summary>
    private static UcdBidiClass GetDirection(UcdBidiClass type)
    {
        return type == UcdBidiClass.LeftToRight ? UcdBidiClass.LeftToRight : UcdBidiClass.RightToLeft;
    }

    /// <summary>
    /// Rules I1 and I2: at an even level R goes up one and AN and EN two; at an odd level L, EN and AN go up one. The result is at
    /// most 126 (max_depth + 1), because explicit levels are at most 125.
    /// </summary>
    private static byte GetImplicitLevel(byte level, UcdBidiClass type)
    {
        if ((level & 1) == 0)
        {
            return type switch
            {
                UcdBidiClass.RightToLeft => (byte)(level + 1),
                UcdBidiClass.ArabicNumber or UcdBidiClass.EuropeanNumber => (byte)(level + 2),
                _ => level,
            };
        }

        return type == UcdBidiClass.RightToLeft ? level : (byte)(level + 1);
    }
}
