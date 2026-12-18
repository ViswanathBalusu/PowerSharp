// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Inspection;

/// <summary>The canonical orders of the inspection model: ordinal text order in which runs of digits compare by value.</summary>
internal static class InspectionOrder
{
    /// <summary>
    /// Compares two texts ordinally, except that a run of ASCII digits in both compares by its numeric value (so <c>slide:9</c> comes before
    /// <c>slide:10</c>). Runs of equal value compare by their length, so the order is total and agrees with ordinal equality.
    /// </summary>
    /// <param name="left">The left text.</param>
    /// <param name="right">The right text.</param>
    /// <returns>A negative number when <paramref name="left"/> comes first, zero when the texts are equal, a positive number otherwise.</returns>
    internal static int CompareNatural(string left, string right)
    {
        int i = 0;
        int j = 0;
        while (i < left.Length && j < right.Length)
        {
            char a = left[i];
            char b = right[j];
            if (char.IsAsciiDigit(a) && char.IsAsciiDigit(b))
            {
                int startLeft = i;
                while (i < left.Length && char.IsAsciiDigit(left[i]))
                {
                    i++;
                }

                int startRight = j;
                while (j < right.Length && char.IsAsciiDigit(right[j]))
                {
                    j++;
                }

                ReadOnlySpan<char> runLeft = left.AsSpan(startLeft, i - startLeft);
                ReadOnlySpan<char> runRight = right.AsSpan(startRight, j - startRight);
                ReadOnlySpan<char> valueLeft = runLeft.TrimStart('0');
                ReadOnlySpan<char> valueRight = runRight.TrimStart('0');
                int result = valueLeft.Length.CompareTo(valueRight.Length);
                if (result == 0)
                {
                    result = valueLeft.SequenceCompareTo(valueRight);
                }

                if (result == 0)
                {
                    result = runLeft.Length.CompareTo(runRight.Length);
                }

                if (result != 0)
                {
                    return result;
                }

                continue;
            }

            if (a != b)
            {
                return a < b ? -1 : 1;
            }

            i++;
            j++;
        }

        return (left.Length - i).CompareTo(right.Length - j);
    }

    /// <summary>Compares two lists element by element; a list that is a prefix of the other comes first.</summary>
    /// <typeparam name="T">The element type.</typeparam>
    /// <param name="left">The left list.</param>
    /// <param name="right">The right list.</param>
    /// <param name="compare">The comparison of two elements.</param>
    /// <returns>The comparison result.</returns>
    internal static int CompareLists<T>(IReadOnlyList<T> left, IReadOnlyList<T> right, Func<T, T, int> compare)
    {
        int shared = Math.Min(left.Count, right.Count);
        for (int i = 0; i < shared; i++)
        {
            int result = compare(left[i], right[i]);
            if (result != 0)
            {
                return result;
            }
        }

        return left.Count.CompareTo(right.Count);
    }

    /// <summary>Sorts the values by their key in natural order and drops values whose key repeats.</summary>
    /// <typeparam name="T">The value type.</typeparam>
    /// <param name="values">The values; the array is reused for the result when it has no duplicate.</param>
    /// <param name="key">Gives the text that identifies a value.</param>
    /// <returns>The sorted values without repeated keys.</returns>
    internal static T[] SortDistinct<T>(T[] values, Func<T, string> key)
    {
        if (values.Length < 2)
        {
            return values;
        }

        Array.Sort(values, (a, b) => CompareNatural(key(a), key(b)));
        var result = new List<T>(values.Length) { values[0] };
        for (int i = 1; i < values.Length; i++)
        {
            if (CompareNatural(key(values[i - 1]), key(values[i])) != 0)
            {
                result.Add(values[i]);
            }
        }

        return result.Count == values.Length ? values : [.. result];
    }
}
