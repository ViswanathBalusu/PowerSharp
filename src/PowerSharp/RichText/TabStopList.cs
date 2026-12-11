// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections;
using System.Collections.Generic;
using PowerSharp.Primitives;

namespace PowerSharp.RichText;

/// <summary>
/// The tab stops of a paragraph property set (<c>a:tabLst</c>): an immutable snapshot, so that a caller that holds the list
/// read from <see cref="ParagraphProperties.TabStops"/> never sees it change and every change goes through a mutation of the
/// owning properties (FR-ARC-031). The list built by the API is sorted by position without duplicate positions and has at
/// most 32 stops (FR-TXT-045); the list of a file keeps its declared order and count (FR-TXT-045, SR-TXT-054).
/// </summary>
internal sealed class TabStopList : IReadOnlyList<TabStop>
{
    /// <summary>The most tab stops that PowerPoint accepts in one paragraph.</summary>
    internal const int MaxCount = 32;

    private static readonly TabStopList s_empty = new([]);

    private readonly TabStop[] _items;

    private TabStopList(TabStop[] items)
    {
        _items = items;
    }

    /// <summary>Gets the list without tab stops, which is a declared empty <c>a:tabLst</c>.</summary>
    internal static TabStopList Empty => s_empty;

    /// <summary>Gets the number of tab stops.</summary>
    public int Count => _items.Length;

    /// <summary>Gets the tab stop at an index.</summary>
    /// <param name="index">The zero-based index.</param>
    /// <returns>The tab stop.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is outside the list.</exception>
    public TabStop this[int index]
    {
        get
        {
            if ((uint)index >= (uint)_items.Length)
            {
                throw new ArgumentOutOfRangeException(nameof(index), index, "The index is outside the list of tab stops.");
            }

            return _items[index];
        }
    }

    /// <summary>Builds the list of tab stops that an API caller sets: sorted by position, with a duplicate position replaced by its last occurrence.</summary>
    /// <param name="tabStops">The tab stops, in any order.</param>
    /// <param name="paramName">The parameter name for the exception.</param>
    /// <returns>The list.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="tabStops"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">More than 32 distinct positions remain.</exception>
    internal static TabStopList Normalize(IEnumerable<TabStop> tabStops, string paramName)
    {
        ArgumentNullException.ThrowIfNull(tabStops, paramName);

        // A later tab stop at a position replaces the earlier ones; the dictionary maps a position to its slot in the result.
        var slots = new Dictionary<long, int>();
        var result = new List<TabStop>();
        foreach (TabStop tab in tabStops)
        {
            if (slots.TryGetValue(tab.Position.Emu, out int slot))
            {
                result[slot] = tab;
            }
            else
            {
                slots.Add(tab.Position.Emu, result.Count);
                result.Add(tab);
            }
        }

        if (result.Count > MaxCount)
        {
            throw new ArgumentException("A paragraph can have at most " + MaxCount + " tab stops, but " + result.Count + " distinct positions were given.", paramName);
        }

        TabStop[] items = result.ToArray();
        Array.Sort(items, static (a, b) => a.Position.Emu.CompareTo(b.Position.Emu));
        return items.Length == 0 ? s_empty : new TabStopList(items);
    }

    /// <summary>Builds the list of a file: the declared order and count are kept.</summary>
    /// <param name="tabStops">The tab stops as declared.</param>
    /// <param name="paramName">The parameter name for the exception.</param>
    /// <returns>The list.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="tabStops"/> is <see langword="null"/>.</exception>
    internal static TabStopList FromFile(IEnumerable<TabStop> tabStops, string paramName)
    {
        ArgumentNullException.ThrowIfNull(tabStops, paramName);
        var items = new List<TabStop>(tabStops);
        return items.Count == 0 ? s_empty : new TabStopList(items.ToArray());
    }

    /// <summary>Returns this list with a tab stop added, or replacing the tab stop at the same position, in sorted order.</summary>
    /// <param name="tabStop">The tab stop.</param>
    /// <returns>The new list.</returns>
    /// <exception cref="ArgumentException">The list would have more than 32 stops.</exception>
    internal TabStopList With(TabStop tabStop)
    {
        var all = new List<TabStop>(_items.Length + 1);
        all.AddRange(_items);
        all.Add(tabStop);
        return Normalize(all, nameof(tabStop));
    }

    /// <summary>Returns this list without the tab stop at a position.</summary>
    /// <param name="position">The position.</param>
    /// <returns>The new list, or this list when no tab stop is at <paramref name="position"/>.</returns>
    internal TabStopList Without(Length position)
    {
        var kept = new List<TabStop>(_items.Length);
        foreach (TabStop tab in _items)
        {
            if (tab.Position != position)
            {
                kept.Add(tab);
            }
        }

        if (kept.Count == _items.Length)
        {
            return this;
        }

        return kept.Count == 0 ? s_empty : new TabStopList(kept.ToArray());
    }

    /// <summary>Tells whether another list holds the same tab stops in the same order.</summary>
    /// <param name="other">The other list.</param>
    /// <returns><see langword="true"/> when both lists are equal.</returns>
    internal bool HasSameItems(TabStopList other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return _items.AsSpan().SequenceEqual(other._items);
    }

    /// <inheritdoc />
    public IEnumerator<TabStop> GetEnumerator()
    {
        return ((IEnumerable<TabStop>)_items).GetEnumerator();
    }

    /// <inheritdoc />
    IEnumerator IEnumerable.GetEnumerator()
    {
        return GetEnumerator();
    }
}
