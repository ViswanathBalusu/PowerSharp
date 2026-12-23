// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace PowerSharp.Formatting;

// Immutable list members of the formatting records (IR-FMT-001): a record that holds a list copies it once, exposes it read-only and
// compares and hashes it by element, so two records built from equal lists are equal.
internal static class ValueLists
{
    /// <summary>Copies a list into a read-only list; null becomes the empty list. Null elements are rejected.</summary>
    /// <remarks>Part of the mapping of the DrawingML formatting of <c>p:spPr</c> (ECMA-376 Part 1).</remarks>
    internal static IReadOnlyList<T> Copy<T>(IReadOnlyList<T>? source, string paramName)
        where T : class
    {
        if (source is null || source.Count == 0)
        {
            return EmptyList<T>.Value;
        }

        var copy = new T[source.Count];
        for (int i = 0; i < copy.Length; i++)
        {
            copy[i] = source[i] ?? throw new ArgumentException("The list has a null element at index " + i.ToString(System.Globalization.CultureInfo.InvariantCulture) + ".", paramName);
        }

        return new ReadOnlyCollection<T>(copy);
    }

    internal static bool SequenceEqual<T>(IReadOnlyList<T> left, IReadOnlyList<T> right)
        where T : class
    {
        if (ReferenceEquals(left, right))
        {
            return true;
        }

        if (left.Count != right.Count)
        {
            return false;
        }

        for (int i = 0; i < left.Count; i++)
        {
            if (!EqualityComparer<T>.Default.Equals(left[i], right[i]))
            {
                return false;
            }
        }

        return true;
    }

    internal static int GetHashCode<T>(IReadOnlyList<T> list)
        where T : class
    {
        var hash = new HashCode();
        hash.Add(list.Count);
        foreach (T item in list)
        {
            hash.Add(item);
        }

        return hash.ToHashCode();
    }

    private static class EmptyList<T>
    {
        internal static readonly IReadOnlyList<T> Value = new ReadOnlyCollection<T>([]);
    }
}
