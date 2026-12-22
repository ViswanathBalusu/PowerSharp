// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Text.Fonts.Color;

/// <summary>The order in which the strikes of a bitmap font are tried (FR-LYT-337).</summary>
internal static class StrikeOrder
{
    /// <summary>Compares two strikes: the smallest that is large enough comes first, then the larger ones; those that are too small follow from the largest.</summary>
    /// <param name="left">The pixels per em of a strike.</param>
    /// <param name="right">The pixels per em of another strike.</param>
    /// <param name="target">The pixels per em that are needed.</param>
    /// <returns>A negative number when <paramref name="left"/> comes first, a positive number when <paramref name="right"/> does, otherwise 0.</returns>
    public static int Compare(int left, int right, float target)
    {
        bool leftFits = left >= target;
        return leftFits != (right >= target) ? (leftFits ? -1 : 1) : leftFits ? left.CompareTo(right) : right.CompareTo(left);
    }

    /// <summary>Sorts strikes; equal ones keep their order.</summary>
    /// <param name="sizes">The pixels per em of the strikes.</param>
    /// <param name="target">The pixels per em that are needed.</param>
    /// <returns>The indexes of the strikes in the order to try.</returns>
    public static int[] Sort(int[] sizes, float target)
    {
        int[] order = new int[sizes.Length];
        for (int i = 0; i < order.Length; i++)
        {
            order[i] = i;
        }

        Array.Sort(order, (a, b) => Compare(sizes[a], sizes[b], target) is not 0 and var result ? result : a.CompareTo(b));
        return order;
    }
}
