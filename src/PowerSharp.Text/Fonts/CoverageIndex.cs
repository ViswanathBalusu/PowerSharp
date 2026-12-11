// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Text.Fonts;

/// <summary>
/// Collects code points into the sorted, merged ranges of a <see cref="CoverageIndex"/>. Code points may be added in any order and
/// more than once; adding in ascending order, as a <c>cmap</c> subtable does, costs no sorting.
/// </summary>
/// <remarks>The builder is not thread-safe. Values outside U+0000 to U+10FFFF are ignored.</remarks>
internal sealed class CodePointSetBuilder
{
    /// <summary>The largest code point, U+10FFFF.</summary>
    internal const uint MaxCodePoint = 0x10FFFF;

    private readonly List<(int First, int Last)> _ranges = [];
    private bool _sorted = true;

    /// <summary>Adds one code point.</summary>
    /// <param name="codePoint">The code point.</param>
    internal void Add(int codePoint)
    {
        Add(codePoint, codePoint);
    }

    /// <summary>Adds the code points of an inclusive range.</summary>
    /// <param name="first">The first code point.</param>
    /// <param name="last">The last code point.</param>
    internal void Add(int first, int last)
    {
        first = Math.Max(first, 0);
        last = Math.Min(last, (int)MaxCodePoint);
        if (first > last)
        {
            return;
        }

        if (_ranges.Count > 0)
        {
            (int lastFirst, int lastLast) = _ranges[^1];
            if (first >= lastFirst && first <= lastLast + 1)
            {
                // Adjacent to or overlapping the range that was added last: the common case when codes arrive in ascending order.
                _ranges[^1] = (lastFirst, Math.Max(lastLast, last));
                return;
            }

            if (first < lastFirst)
            {
                _sorted = false;
            }
        }

        _ranges.Add((first, last));
    }

    /// <summary>Creates the index of the code points that were added.</summary>
    /// <returns>The index.</returns>
    internal CoverageIndex Build()
    {
        if (_ranges.Count == 0)
        {
            return CoverageIndex.Empty;
        }

        (int First, int Last)[] ranges = [.. _ranges];
        if (!_sorted)
        {
            Array.Sort(ranges, static (left, right) => left.First != right.First ? left.First.CompareTo(right.First) : left.Last.CompareTo(right.Last));
        }

        var bounds = new List<int>(ranges.Length * 2);
        long count = 0;
        int first = ranges[0].First;
        int last = ranges[0].Last;
        for (int i = 1; i < ranges.Length; i++)
        {
            if (ranges[i].First <= last + 1)
            {
                last = Math.Max(last, ranges[i].Last);
                continue;
            }

            bounds.Add(first);
            bounds.Add(last);
            count += (long)last - first + 1;
            first = ranges[i].First;
            last = ranges[i].Last;
        }

        bounds.Add(first);
        bounds.Add(last);
        count += (long)last - first + 1;
        return new CoverageIndex([.. bounds], (int)count);
    }
}

/// <summary>
/// The Unicode coverage of a face: the set of code points its <c>cmap</c> maps to a glyph other than <c>.notdef</c> (chapter 12
/// section 4.2, FR-LYT-044), kept as sorted inclusive ranges so that a face with 60,000 characters in a few hundred runs takes a few
/// kilobytes and a query is a binary search. Fallback asks it whether a face can render a grapheme cluster (section 6.4.1 step 8).
/// </summary>
/// <remarks>
/// The set is exactly the code points for which <see cref="FontFace.TryGetGlyph(int, out ushort)"/> returns <see langword="true"/>:
/// it follows the same <c>cmap</c> subtable choice, the symbol-font rule of FR-LYT-011, the Mac OS Roman mapping and the format 13
/// last resort of section 6.1.2. The index is immutable and thread-safe.
/// </remarks>
internal sealed class CoverageIndex
{
    private readonly int[] _bounds;

    internal CoverageIndex(int[] bounds, int count)
    {
        _bounds = bounds;
        Count = count;
    }

    /// <summary>Gets the index that covers no code point.</summary>
    internal static CoverageIndex Empty { get; } = new([], 0);

    /// <summary>Gets the number of code points in the set.</summary>
    internal int Count { get; }

    /// <summary>Gets the number of runs of consecutive code points.</summary>
    internal int RangeCount => _bounds.Length / 2;

    /// <summary>Computes the coverage of a face from its <c>cmap</c> (FR-LYT-044).</summary>
    /// <param name="face">The face.</param>
    /// <returns>The coverage; empty when the face maps nothing.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="face"/> is <see langword="null"/>.</exception>
    internal static CoverageIndex Create(FontFace face)
    {
        ArgumentNullException.ThrowIfNull(face);
        var builder = new CodePointSetBuilder();
        face.AddCoverage(builder);
        return builder.Build();
    }

    /// <summary>Gets one run of consecutive code points.</summary>
    /// <param name="index">The index of the run, from 0 to <see cref="RangeCount"/> - 1; runs are in ascending order.</param>
    /// <returns>The first and the last code point of the run, both inclusive.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is out of range.</exception>
    internal (int First, int Last) GetRange(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, RangeCount);
        return (_bounds[2 * index], _bounds[(2 * index) + 1]);
    }

    /// <summary>Tells whether the face maps a code point to a glyph.</summary>
    /// <param name="codePoint">The code point.</param>
    /// <returns><see langword="true"/> when it is in the set.</returns>
    internal bool Contains(int codePoint)
    {
        // The last run whose first code point is not above the code point.
        int low = 0;
        int high = _bounds.Length / 2;
        while (low < high)
        {
            int middle = (int)((uint)(low + high) >> 1);
            if (_bounds[2 * middle] <= codePoint)
            {
                low = middle + 1;
            }
            else
            {
                high = middle;
            }
        }

        return low > 0 && codePoint <= _bounds[(2 * (low - 1)) + 1];
    }

    /// <summary>Tells whether the face maps every code point of a sequence, such as the code points of a grapheme cluster.</summary>
    /// <param name="codePoints">The code points.</param>
    /// <returns><see langword="true"/> when all are in the set; also for an empty sequence.</returns>
    internal bool ContainsAll(ReadOnlySpan<int> codePoints)
    {
        foreach (int codePoint in codePoints)
        {
            if (!Contains(codePoint))
            {
                return false;
            }
        }

        return true;
    }
}
