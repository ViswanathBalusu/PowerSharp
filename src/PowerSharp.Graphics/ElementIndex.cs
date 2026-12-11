// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using PowerSharp.Graphics.Commands;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Graphics;

/// <summary>
/// The element annotations of a display list (FR-DLS-019): for every <see cref="Opcode.BeginElement"/>/<see cref="Opcode.EndElement"/>
/// scope, the canonical element ref, the conservative page-space bounds and the range of commands, in the order the scopes open.
/// Vision marks, hit testing and render diffs map pixels and regions back to elements through it.
/// </summary>
/// <remarks>
/// <para>
/// Element scopes nest like groups and their children, so an entry has a <see cref="ElementEntry.Depth"/> and a
/// <see cref="ElementEntry.ParentIndex"/>; the bounds of a group include those of its children. The same ref may open more than one
/// scope (an element drawn in pieces); <see cref="FindAll"/> returns every scope of a ref and <see cref="TryGetBounds"/> the union of
/// their bounds. A scope's bounds come from <see cref="DisplayList.CommandBounds"/>, so they are conservative: they contain everything
/// the element paints, clipped by the clips around it, and may be larger. A list that stores no command bounds
/// (<see cref="HasBounds"/> is <see langword="false"/>) still lists the scopes, with empty bounds.
/// </para>
/// <para>The index is immutable and may be read from any number of threads. Get it from <see cref="DisplayList.Elements"/>.</para>
/// </remarks>
public sealed class ElementIndex
{
    private readonly ElementEntry[] _entries;
    private readonly Dictionary<string, int[]> _byRef;

    // The caller hands over ownership of the array and must not change it afterwards.
    internal ElementIndex(ElementEntry[] entries, bool hasBounds)
    {
        _entries = entries;
        HasBounds = hasBounds;
        var groups = new Dictionary<string, List<int>>(StringComparer.Ordinal);
        for (int i = 0; i < entries.Length; i++)
        {
            if (!groups.TryGetValue(entries[i].Ref, out List<int>? list))
            {
                list = [];
                groups.Add(entries[i].Ref, list);
            }

            list.Add(i);
        }

        _byRef = new Dictionary<string, int[]>(groups.Count, StringComparer.Ordinal);
        foreach (KeyValuePair<string, List<int>> group in groups)
        {
            _byRef.Add(group.Key, group.Value.ToArray());
        }
    }

    /// <summary>Gets the number of element scopes.</summary>
    public int Count => _entries.Length;

    /// <summary>Gets a value that tells whether the display list stores command bounds, so that the entries have bounds.</summary>
    public bool HasBounds { get; }

    /// <summary>Gets the element scopes in the order they open, which is drawing order; a group comes before its children.</summary>
    /// <remarks>The span is a read-only view of the index's own storage; enumerating it does not allocate.</remarks>
    public ReadOnlySpan<ElementEntry> Entries => _entries;

    /// <summary>Gets one element scope.</summary>
    /// <param name="index">The zero-based position in <see cref="Entries"/>.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is negative or not less than <see cref="Count"/>.</exception>
    public ElementEntry this[int index]
    {
        get
        {
            ArgumentOutOfRangeException.ThrowIfNegative(index);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, _entries.Length);
            return _entries[index];
        }
    }

    /// <summary>Tells whether any element scope carries a ref.</summary>
    /// <param name="elementRef">The canonical element ref, compared ordinally.</param>
    /// <returns><see langword="true"/> when at least one scope has the ref.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="elementRef"/> is <see langword="null"/>.</exception>
    public bool Contains(string elementRef)
    {
        ArgumentNullException.ThrowIfNull(elementRef);
        return _byRef.ContainsKey(elementRef);
    }

    /// <summary>Gets the first scope, in drawing order, that carries a ref.</summary>
    /// <param name="elementRef">The canonical element ref, compared ordinally.</param>
    /// <param name="entry">The scope; <see langword="default"/> when there is none.</param>
    /// <returns><see langword="true"/> when a scope has the ref.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="elementRef"/> is <see langword="null"/>.</exception>
    public bool TryGetEntry(string elementRef, out ElementEntry entry)
    {
        ArgumentNullException.ThrowIfNull(elementRef);
        if (_byRef.TryGetValue(elementRef, out int[]? indexes))
        {
            entry = _entries[indexes[0]];
            return true;
        }

        entry = default;
        return false;
    }

    /// <summary>Gets every scope that carries a ref, in drawing order.</summary>
    /// <param name="elementRef">The canonical element ref, compared ordinally.</param>
    /// <returns>A new array; empty when no scope has the ref.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="elementRef"/> is <see langword="null"/>.</exception>
    public ElementEntry[] FindAll(string elementRef)
    {
        ArgumentNullException.ThrowIfNull(elementRef);
        if (!_byRef.TryGetValue(elementRef, out int[]? indexes))
        {
            return [];
        }

        var result = new ElementEntry[indexes.Length];
        for (int i = 0; i < result.Length; i++)
        {
            result[i] = _entries[indexes[i]];
        }

        return result;
    }

    /// <summary>Gets the page-space bounds of an element: the union of the bounds of every scope that carries its ref.</summary>
    /// <param name="elementRef">The canonical element ref, compared ordinally.</param>
    /// <param name="bounds">The bounds; <see langword="default"/> when the ref is unknown or draws nothing.</param>
    /// <returns><see langword="true"/> when a scope has the ref and some scope with it has bounds.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="elementRef"/> is <see langword="null"/>.</exception>
    public bool TryGetBounds(string elementRef, out RectangleF bounds)
    {
        ArgumentNullException.ThrowIfNull(elementRef);
        bounds = default;
        if (!_byRef.TryGetValue(elementRef, out int[]? indexes))
        {
            return false;
        }

        bool found = false;
        float left = 0f;
        float top = 0f;
        float right = 0f;
        float bottom = 0f;
        foreach (int index in indexes)
        {
            ElementEntry entry = _entries[index];
            if (!entry.HasBounds)
            {
                continue;
            }

            left = found ? Math.Min(left, entry.Bounds.Left) : entry.Bounds.Left;
            top = found ? Math.Min(top, entry.Bounds.Top) : entry.Bounds.Top;
            right = found ? Math.Max(right, entry.Bounds.Right) : entry.Bounds.Right;
            bottom = found ? Math.Max(bottom, entry.Bounds.Bottom) : entry.Bounds.Bottom;
            found = true;
        }

        if (found)
        {
            bounds = new RectangleF(left, top, Extent(left, right), Extent(top, bottom));
        }

        return found;
    }

    // The float width must reach the upper edge when added to the lower one, so that the union is never smaller than its parts.
    private static float Extent(float low, float high)
    {
        float extent = high - low;
        while (low + extent < high)
        {
            extent = MathF.BitIncrement(extent);
        }

        return extent;
    }

    /// <summary>Lists the element scopes, one line each, with the invariant culture, for debug text and snapshots.</summary>
    /// <returns>
    /// One line per scope in drawing order, separated by <c>\n</c> without a final line break, for example
    /// <c>element "slide:1/shape:2" depth 1 commands 3..7 bounds 10 20 30 40</c>; the empty string for an index without scopes.
    /// </returns>
    public string ToDebugText()
    {
        var text = new StringBuilder();
        for (int i = 0; i < _entries.Length; i++)
        {
            if (i != 0)
            {
                text.Append('\n');
            }

            _entries[i].Append(text);
        }

        return text.ToString();
    }

    /// <summary>Formats the number of scopes, for debugging.</summary>
    /// <returns>For example <c>ElementIndex: 3 elements</c>.</returns>
    public override string ToString()
    {
        return string.Create(CultureInfo.InvariantCulture, $"ElementIndex: {_entries.Length} elements");
    }
}
