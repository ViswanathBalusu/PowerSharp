// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.AgentInterface;

/// <summary>
/// Keeps the three names closest to a requested name, for the "did you mean" lists of the agent interface: the closest shape names of an
/// unresolved name alias (spec 38 FR-AIX-102) and the closest operation names of an unknown <c>op</c> (FR-AIX-132).
/// </summary>
/// <remarks>
/// Closeness is an edit distance on UTF-16 code units in which an insertion, a deletion or a substitution costs 2 and a substitution that
/// only changes the case costs 1, so that <c>title 1</c> is nearer to <c>Title 1</c> than to <c>Title 2</c>. Ties go to the name offered
/// first, so the caller's offering order is the tie-break, and the same name is kept once. Empty names are never suggested. Only the first
/// 64 code units of a name take part, which bounds the work of one comparison.
/// </remarks>
internal sealed class NameSuggestions
{
    /// <summary>The largest number of names kept.</summary>
    internal const int MaxResults = 3;

    private const int MaxCompared = 64;

    private readonly string?[] _names = new string?[MaxResults];
    private readonly int[] _distances = new int[MaxResults];
    private int _count;

    /// <summary>Offers a candidate name.</summary>
    /// <param name="candidate">The candidate.</param>
    /// <param name="requested">The name asked for.</param>
    public void Offer(string candidate, ReadOnlySpan<char> requested)
    {
        if (candidate.Length == 0)
        {
            return;
        }

        for (int i = 0; i < _count; i++)
        {
            if (string.Equals(_names[i], candidate, StringComparison.Ordinal))
            {
                return;
            }
        }

        Span<int> scratch = stackalloc int[2 * (MaxCompared + 1)];
        int distance = Distance(requested[..Math.Min(requested.Length, MaxCompared)], candidate.AsSpan(0, Math.Min(candidate.Length, MaxCompared)), scratch);
        if (_count == MaxResults && distance >= _distances[MaxResults - 1])
        {
            return;
        }

        int position = _count < MaxResults ? _count : MaxResults - 1;
        while (position > 0 && _distances[position - 1] > distance)
        {
            _names[position] = _names[position - 1];
            _distances[position] = _distances[position - 1];
            position--;
        }

        _names[position] = candidate;
        _distances[position] = distance;
        if (_count < MaxResults)
        {
            _count++;
        }
    }

    /// <summary>Returns the names kept, closest first.</summary>
    /// <returns>Up to <see cref="MaxResults"/> names.</returns>
    public string[] ToArray()
    {
        string[] result = new string[_count];
        for (int i = 0; i < _count; i++)
        {
            result[i] = _names[i]!;
        }

        return result;
    }

    /// <summary>The weighted edit distance of the class remarks.</summary>
    /// <param name="a">The first text, at most 64 code units.</param>
    /// <param name="b">The second text, at most 64 code units.</param>
    /// <param name="scratch">Two rows of 65 integers.</param>
    /// <returns>The distance.</returns>
    private static int Distance(ReadOnlySpan<char> a, ReadOnlySpan<char> b, Span<int> scratch)
    {
        Span<int> previous = scratch[..(b.Length + 1)];
        Span<int> current = scratch.Slice(b.Length + 1, b.Length + 1);
        for (int j = 0; j <= b.Length; j++)
        {
            previous[j] = 2 * j;
        }

        for (int i = 1; i <= a.Length; i++)
        {
            current[0] = 2 * i;
            for (int j = 1; j <= b.Length; j++)
            {
                int substitute = previous[j - 1] + Substitution(a[i - 1], b[j - 1]);
                int delete = previous[j] + 2;
                int insert = current[j - 1] + 2;
                current[j] = Math.Min(substitute, Math.Min(delete, insert));
            }

            Span<int> swap = previous;
            previous = current;
            current = swap;
        }

        return previous[b.Length];
    }

    private static int Substitution(char x, char y)
    {
        if (x == y)
        {
            return 0;
        }

        return char.ToUpperInvariant(x) == char.ToUpperInvariant(y) ? 1 : 2;
    }
}
