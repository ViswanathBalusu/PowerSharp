// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace PowerSharp.Shapes.Geometry;

/// <summary>The helpers of the immutable list properties of the custom geometry records (value copy, element-wise equality and hash).</summary>
internal static class GeometryLists
{
    /// <summary>Copies a list into a read-only collection that no caller can change.</summary>
    /// <typeparam name="T">The element type.</typeparam>
    /// <param name="source">The list to copy.</param>
    /// <param name="paramName">The parameter name for the exception.</param>
    /// <returns>A read-only copy; elements are kept as they are, <see langword="null"/> elements of reference types included.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> is <see langword="null"/>.</exception>
    internal static ReadOnlyCollection<T> Copy<T>(IReadOnlyList<T>? source, string paramName)
    {
        ArgumentNullException.ThrowIfNull(source, paramName);
        return Array.AsReadOnly([.. source]);
    }

    /// <summary>Gets an empty read-only collection.</summary>
    /// <typeparam name="T">The element type.</typeparam>
    /// <returns>The shared empty collection.</returns>
    internal static ReadOnlyCollection<T> Empty<T>()
    {
        return EmptyHolder<T>.Value;
    }

    /// <summary>Tells whether two lists hold equal elements in the same order.</summary>
    /// <typeparam name="T">The element type.</typeparam>
    /// <param name="left">The first list.</param>
    /// <param name="right">The second list.</param>
    /// <returns><see langword="true"/> when the lists have the same length and equal elements at every index.</returns>
    internal static bool SequenceEqual<T>(IReadOnlyList<T> left, IReadOnlyList<T> right)
    {
        if (ReferenceEquals(left, right))
        {
            return true;
        }

        if (left.Count != right.Count)
        {
            return false;
        }

        EqualityComparer<T> comparer = EqualityComparer<T>.Default;
        for (int i = 0; i < left.Count; i++)
        {
            if (!comparer.Equals(left[i], right[i]))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Adds the elements of a list to a hash code, in order.</summary>
    /// <typeparam name="T">The element type.</typeparam>
    /// <param name="hash">The hash code to add to.</param>
    /// <param name="list">The list.</param>
    internal static void AddTo<T>(ref HashCode hash, IReadOnlyList<T> list)
    {
        hash.Add(list.Count);
        for (int i = 0; i < list.Count; i++)
        {
            hash.Add(list[i]);
        }
    }

    private static class EmptyHolder<T>
    {
        internal static readonly ReadOnlyCollection<T> Value = Array.AsReadOnly(Array.Empty<T>());
    }
}
