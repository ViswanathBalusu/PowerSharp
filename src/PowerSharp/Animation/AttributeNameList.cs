// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections;
using System.Collections.Generic;

namespace PowerSharp.Animation;

/// <summary>
/// The ordered attribute names that a behavior animates (<c>p:attrNameLst</c>, spec 20 section 3.5, FR-ANI-060, SR-ANI-061),
/// reached through <see cref="BehaviorNode.AttributeNames"/>.
/// </summary>
/// <remarks>
/// <para>
/// The names are immutable <see cref="AnimatedAttribute"/> values; the list changes through its methods, and every call that changes
/// the list records one mutation of the presentation. The list is never <see langword="null"/>: a behavior that has no names has an
/// empty list, which is not written. The order is the order of the file, and a name may appear more than once, as a file may repeat it.
/// </para>
/// <para>Names are compared ordinally, like <see cref="AnimatedAttribute"/> itself.</para>
/// </remarks>
public sealed class AttributeNameList : ModelNode, IReadOnlyList<AnimatedAttribute>
{
    private readonly List<AnimatedAttribute> _items = [];

    /// <summary>Initializes an empty list.</summary>
    internal AttributeNameList()
    {
    }

    /// <summary>Gets the number of names.</summary>
    public int Count => _items.Count;

    /// <summary>Gets the name at <paramref name="index"/>.</summary>
    /// <param name="index">The zero-based position.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is negative or not less than <see cref="Count"/>.</exception>
    public AnimatedAttribute this[int index] => _items[index];

    /// <inheritdoc />
    internal override void BeforeChangeRecorded()
    {
        (Parent as TimeNode)?.Timing.MarkChanged();
    }

    /// <inheritdoc/>
    internal override string DiagnosticName => "the attribute names of " + (Parent?.DiagnosticName ?? "a behavior");

    /// <summary>Returns the position of the first name that equals <paramref name="attribute"/>.</summary>
    /// <param name="attribute">The name, compared ordinally.</param>
    /// <returns>The position, or -1 when the list has no equal name.</returns>
    public int IndexOf(AnimatedAttribute attribute)
    {
        return _items.IndexOf(attribute);
    }

    /// <summary>Returns whether the list has a name that equals <paramref name="attribute"/>.</summary>
    /// <param name="attribute">The name, compared ordinally.</param>
    /// <returns><see langword="true"/> when the list has an equal name.</returns>
    public bool Contains(AnimatedAttribute attribute)
    {
        return IndexOf(attribute) >= 0;
    }

    /// <summary>Appends a name.</summary>
    /// <param name="attribute">The name.</param>
    /// <exception cref="ArgumentException"><paramref name="attribute"/> is the default value, which has no name.</exception>
    public void Add(AnimatedAttribute attribute)
    {
        Insert(_items.Count, attribute);
    }

    /// <summary>Inserts a name at <paramref name="index"/>; the names from that position on move one step back.</summary>
    /// <param name="index">The position, from 0 to <see cref="Count"/> inclusive.</param>
    /// <param name="attribute">The name.</param>
    /// <exception cref="ArgumentException"><paramref name="attribute"/> is the default value, which has no name.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is negative or greater than <see cref="Count"/>.</exception>
    public void Insert(int index, AnimatedAttribute attribute)
    {
        ThrowIfDefault(attribute);
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(index, _items.Count);
        ModelJournal.ListChanging(this, _items);
        _items.Insert(index, attribute);
        OnChanged(ChangeKind.Property);
    }

    /// <summary>Removes the first name that equals <paramref name="attribute"/>.</summary>
    /// <param name="attribute">The name, compared ordinally.</param>
    /// <returns><see langword="true"/> when a name was removed; <see langword="false"/> when the list has no equal name.</returns>
    public bool Remove(AnimatedAttribute attribute)
    {
        int index = IndexOf(attribute);
        if (index < 0)
        {
            return false;
        }

        RemoveAt(index);
        return true;
    }

    /// <summary>Removes the name at <paramref name="index"/>.</summary>
    /// <param name="index">The position.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is negative or not less than <see cref="Count"/>.</exception>
    public void RemoveAt(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, _items.Count);
        ModelJournal.ListChanging(this, _items);
        _items.RemoveAt(index);
        OnChanged(ChangeKind.Property);
    }

    /// <summary>Removes every name, so that the list is no longer written. Clearing an empty list changes nothing.</summary>
    public void Clear()
    {
        if (_items.Count == 0)
        {
            return;
        }

        ModelJournal.ListChanging(this, _items);
        _items.Clear();
        OnChanged(ChangeKind.Property);
    }

    /// <summary>Returns an enumerator over the names in order.</summary>
    /// <returns>The enumerator, which throws <see cref="InvalidOperationException"/> when the list changes while it is in use.</returns>
    public IEnumerator<AnimatedAttribute> GetEnumerator()
    {
        return _items.GetEnumerator();
    }

    IEnumerator IEnumerable.GetEnumerator()
    {
        return GetEnumerator();
    }

    /// <summary>Adds a name that a file has. It may be empty: PowerPoint writes an empty one into the effect "Random Effects".</summary>
    /// <param name="name">The text of the name.</param>
    internal void AddRead(string name)
    {
        ModelJournal.ListChanging(this, _items);
        _items.Add(name.Length == 0 ? default : new AnimatedAttribute(name));
        OnChanged(ChangeKind.Property);
    }

    private static void ThrowIfDefault(AnimatedAttribute attribute)
    {
        if (attribute.Name.Length == 0)
        {
            throw new ArgumentException(
                "The default AnimatedAttribute has no name. Use a well-known member such as AnimatedAttribute.PptX or new AnimatedAttribute(\"name\").",
                nameof(attribute));
        }
    }
}
