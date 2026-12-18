// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections;
using System.Collections.Generic;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Themes;

/// <summary>
/// One entry of the custom color list of a theme (<c>a:custClr</c>, ECMA-376 part 1 section 20.1.4.1.8, spec 08 section 4.5,
/// FR-THM-083): a color with an optional name, kept for the color picker of an editor.
/// </summary>
/// <param name="Name">The name (<c>name</c>), or <see langword="null"/> when the entry has none.</param>
/// <param name="Color">The color; any model, including a scheme color.</param>
public readonly record struct CustomColor(string? Name, ColorSpec Color);

/// <summary>
/// The custom colors of a theme (<c>a:custClrLst</c>, <see cref="Theme.CustomColors"/>), in file order (spec 08 section 4.5,
/// FR-THM-083).
/// </summary>
/// <remarks>
/// <para>
/// Entries are immutable <see cref="CustomColor"/> values and may repeat; the collection changes through its members, and each call
/// that changes it records one mutation. An empty list is not written. The number of entries is limited by
/// <c>MaxCustomColors</c> (1024 unless the reader of a file was given another limit); adding one beyond it throws
/// <see cref="ResourceLimitExceededException"/>.
/// </para>
/// <para>Editing the list clears <see cref="Theme.Family"/>, like every edit of a theme.</para>
/// </remarks>
public sealed class CustomColorCollection : ModelNode, IReadOnlyList<CustomColor>
{
    private static readonly long s_defaultMaxCount = new ResourceLimits().MaxCustomColors;

    private readonly List<CustomColor> _items = [];

    /// <summary>Initializes an empty collection.</summary>
    internal CustomColorCollection()
    {
        MaxCount = s_defaultMaxCount;
    }

    /// <summary>Gets the number of custom colors.</summary>
    public int Count => _items.Count;

    /// <summary>Gets or sets the most entries the collection may hold (<c>MaxCustomColors</c>); the readers set it from the limits of the load.</summary>
    internal long MaxCount { get; set; }

    /// <inheritdoc/>
    internal override string DiagnosticName => "the custom colors of a theme";

    /// <summary>Gets the custom color at <paramref name="index"/>.</summary>
    /// <param name="index">The zero-based position.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is negative or not less than <see cref="Count"/>.</exception>
    public CustomColor this[int index] => _items[index];

    /// <summary>Appends a custom color.</summary>
    /// <param name="color">The entry; its color must not be <see langword="null"/>.</param>
    /// <exception cref="ArgumentNullException">The color of <paramref name="color"/> is <see langword="null"/> (as in <see langword="default"/>).</exception>
    /// <exception cref="ResourceLimitExceededException">The collection already holds the most entries it may. Nothing changes.</exception>
    public void Add(CustomColor color)
    {
        ArgumentNullException.ThrowIfNull(color.Color);
        ThemeEdits.EnsureRoom(this, LimitIds.MaxCustomColors, MaxCount, _items.Count);
        ModelJournal.ListChanging(this, _items);
        _items.Add(color);
        OnChanged(ChangeKind.Property);
        ThemeEdits.Note(this);
    }

    /// <summary>Removes the custom color at <paramref name="index"/>; the entries after it move one step forward.</summary>
    /// <param name="index">The zero-based position.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is negative or not less than <see cref="Count"/>.</exception>
    public void RemoveAt(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, _items.Count);
        ModelJournal.ListChanging(this, _items);
        _items.RemoveAt(index);
        OnChanged(ChangeKind.Property);
        ThemeEdits.Note(this);
    }

    /// <summary>Removes every custom color. Clearing an empty collection changes nothing.</summary>
    public void Clear()
    {
        if (_items.Count == 0)
        {
            return;
        }

        ModelJournal.ListChanging(this, _items);
        _items.Clear();
        OnChanged(ChangeKind.Property);
        ThemeEdits.Note(this);
    }

    /// <summary>Returns an enumerator over the custom colors in order.</summary>
    /// <returns>The enumerator, which throws <see cref="InvalidOperationException"/> when the collection changes while it is in use.</returns>
    public IEnumerator<CustomColor> GetEnumerator()
    {
        return _items.GetEnumerator();
    }

    IEnumerator IEnumerable.GetEnumerator()
    {
        return GetEnumerator();
    }

    /// <summary>
    /// Appends an entry read from a file as a reader does while it builds the model: the change is not recorded.
    /// </summary>
    /// <param name="name">The <c>name</c> attribute, or <see langword="null"/>.</param>
    /// <param name="color">The color of the entry.</param>
    /// <exception cref="ArgumentNullException"><paramref name="color"/> is <see langword="null"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">The collection already holds the most entries it may.</exception>
    internal void AddLoaded(string? name, ColorSpec color)
    {
        ArgumentNullException.ThrowIfNull(color);
        ThemeEdits.EnsureRoom(this, LimitIds.MaxCustomColors, MaxCount, _items.Count);
        _items.Add(new CustomColor(name, color));
    }

    /// <summary>Copies the entries of <paramref name="source"/> without recording a change, for the clone of a theme.</summary>
    /// <param name="source">The collection to copy.</param>
    internal void CopyFrom(CustomColorCollection source)
    {
        _items.AddRange(source._items);
        MaxCount = source.MaxCount;
        ThemeCloning.CopyPreserved(source, this);
    }
}
