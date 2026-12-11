// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Equations;

/// <summary>
/// The suggestions of the LaTeX reader for an unknown command (spec 19 section 6.3, FR-MTH-112) and the wording of its refusals of macro
/// definitions (FR-MTH-231).
/// </summary>
/// <remarks>
/// <para>
/// A suggestion is a supported command whose name is within <see cref="MaxEditDistance"/> edits of the unknown name, where an edit is the
/// insertion, deletion or replacement of one character or the swap of two neighbouring characters (the optimal string alignment distance, so that
/// <c>\rigth</c> is one edit from <c>\right</c>). Names are compared as written, with their case. At most <see cref="MaxSuggestions"/> are
/// returned, the closest first; names that are equally close are ordered by whether they start with the same letter as the unknown name and then
/// by ordinal comparison, so the answer does not depend on the order of the tables.
/// </para>
/// <para>
/// The distance is also kept below the length of the unknown name: a name of one character gets no suggestion and a name of two characters
/// gets those within one edit, which keeps short names such as <c>\x</c> from matching every symbol of the table; no suggestion is better than
/// an arbitrary one.
/// </para>
/// </remarks>
internal static class LatexDiagnostics
{
    /// <summary>The greatest edit distance between an unknown command and a suggestion: 2 (FR-MTH-112).</summary>
    internal const int MaxEditDistance = 2;

    /// <summary>The most suggestions an error carries: 3 (FR-MTH-112).</summary>
    internal const int MaxSuggestions = 3;

    /// <summary>The reason of the error for a macro definition, which is refused with or without the option for unknown commands (FR-MTH-231).</summary>
    internal const string MacroDefinitionReason = "macro definitions are not supported; write the expansion in place";

    private static readonly IReadOnlyList<string> s_none = [];

    /// <summary>
    /// Finds the supported commands that are most similar to an unknown one.
    /// </summary>
    /// <param name="name">The unknown command without the backslash.</param>
    /// <param name="inText">
    /// Whether the command was met inside <c>\text{…}</c>, where only the text commands are supported; otherwise the commands and symbols of math
    /// mode are searched.
    /// </param>
    /// <returns>Up to <see cref="MaxSuggestions"/> commands with their backslash, the closest first; empty when none is close enough.</returns>
    internal static IReadOnlyList<string> SuggestCommands(ReadOnlySpan<char> name, bool inText)
    {
        int limit = Math.Min(MaxEditDistance, name.Length - 1);
        if (limit < 1)
        {
            return s_none;
        }

        var best = new List<Candidate>(MaxSuggestions + 1);
        if (inText)
        {
            foreach (string candidate in LatexCommands.TextCommandNames)
            {
                Consider(name, candidate, limit, best);
            }
        }
        else
        {
            foreach (LatexCommandInfo command in LatexCommands.SupportedCommands)
            {
                Consider(name, command.Name, limit, best);
            }

            for (int i = 0; i < LatexSymbols.Count; i++)
            {
                Consider(name, LatexSymbols.GetCommand(i), limit, best);
            }
        }

        if (best.Count == 0)
        {
            return s_none;
        }

        string[] suggestions = new string[best.Count];
        for (int i = 0; i < suggestions.Length; i++)
        {
            suggestions[i] = "\\" + best[i].Name;
        }

        return suggestions;
    }

    /// <summary>
    /// Computes the edit distance of two names: the fewest insertions, deletions, replacements and swaps of two neighbouring characters that turn
    /// one into the other (optimal string alignment distance), comparing UTF-16 code units.
    /// </summary>
    /// <param name="first">The first name.</param>
    /// <param name="second">The second name.</param>
    /// <returns>The distance, 0 for equal names.</returns>
    internal static int EditDistance(ReadOnlySpan<char> first, ReadOnlySpan<char> second)
    {
        if (first.IsEmpty)
        {
            return second.Length;
        }

        if (second.IsEmpty)
        {
            return first.Length;
        }

        int width = second.Length + 1;
        Span<int> buffer = width * 3 <= 192 ? stackalloc int[width * 3] : new int[width * 3];
        Span<int> beforePrevious = buffer[..width];
        Span<int> previous = buffer.Slice(width, width);
        Span<int> current = buffer.Slice(2 * width, width);
        for (int j = 0; j < width; j++)
        {
            previous[j] = j;
        }

        for (int i = 1; i <= first.Length; i++)
        {
            current[0] = i;
            for (int j = 1; j < width; j++)
            {
                int cost = first[i - 1] == second[j - 1] ? 0 : 1;
                int value = Math.Min(Math.Min(previous[j] + 1, current[j - 1] + 1), previous[j - 1] + cost);
                if (i > 1 && j > 1 && first[i - 1] == second[j - 2] && first[i - 2] == second[j - 1])
                {
                    value = Math.Min(value, beforePrevious[j - 2] + 1);
                }

                current[j] = value;
            }

            Span<int> recycled = beforePrevious;
            beforePrevious = previous;
            previous = current;
            current = recycled;
        }

        return previous[second.Length];
    }

    private static void Consider(ReadOnlySpan<char> name, ReadOnlySpan<char> candidate, int limit, List<Candidate> best)
    {
        if (Math.Abs(name.Length - candidate.Length) > limit)
        {
            return;
        }

        int distance = EditDistance(name, candidate);
        if (distance > limit)
        {
            return;
        }

        int mismatch = candidate.Length > 0 && name[0] == candidate[0] ? 0 : 1;
        int index = best.Count;
        for (int i = 0; i < best.Count; i++)
        {
            int order = Compare(distance, mismatch, candidate, best[i]);
            if (order == 0)
            {
                return;
            }

            if (order < 0)
            {
                index = i;
                break;
            }
        }

        if (index >= MaxSuggestions)
        {
            return;
        }

        best.Insert(index, new Candidate(candidate.ToString(), distance, mismatch));
        if (best.Count > MaxSuggestions)
        {
            best.RemoveAt(MaxSuggestions);
        }
    }

    // Negative when the candidate ranks before the other, 0 when it is the same name.
    private static int Compare(int distance, int mismatch, ReadOnlySpan<char> name, Candidate other)
    {
        if (distance != other.Distance)
        {
            return distance.CompareTo(other.Distance);
        }

        if (mismatch != other.Mismatch)
        {
            return mismatch.CompareTo(other.Mismatch);
        }

        return name.SequenceCompareTo(other.Name);
    }

    private readonly record struct Candidate(string Name, int Distance, int Mismatch);
}
