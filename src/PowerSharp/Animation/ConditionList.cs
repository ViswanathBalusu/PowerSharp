// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections;
using System.Collections.Generic;

namespace PowerSharp.Animation;

/// <summary>Which condition list of a time node a <see cref="ConditionList"/> is.</summary>
internal enum ConditionListKind
{
    /// <summary><c>p:stCondLst</c>, <see cref="CommonTimeNode.StartConditions"/>.</summary>
    Start,

    /// <summary><c>p:endCondLst</c>, <see cref="CommonTimeNode.EndConditions"/>.</summary>
    End,

    /// <summary><c>p:prevCondLst</c>, <see cref="SequenceTimeNode.PreviousConditions"/>.</summary>
    Previous,

    /// <summary><c>p:nextCondLst</c>, <see cref="SequenceTimeNode.NextConditions"/>.</summary>
    Next,
}

/// <summary>
/// An ordered list of the conditions of a time node (<c>p:stCondLst</c>, <c>p:endCondLst</c>, <c>p:prevCondLst</c> or
/// <c>p:nextCondLst</c>, spec 20 section 3.4, FR-ANI-041, FR-ANI-042, SR-ANI-042). A node has four at most, reached through
/// <see cref="CommonTimeNode.StartConditions"/>, <see cref="CommonTimeNode.EndConditions"/>,
/// <see cref="SequenceTimeNode.PreviousConditions"/> and <see cref="SequenceTimeNode.NextConditions"/>.
/// </summary>
/// <remarks>
/// <para>
/// The conditions are immutable values (<see cref="TimeCondition"/>); the list changes through its methods, and every call that
/// changes the list records one mutation of the presentation. A list is never <see langword="null"/>: a node that has no such list in
/// its file has an empty one, which is not written. A list that a file declares without conditions is declared and is written
/// empty (SR-ANI-042); a list that has conditions is declared too.
/// </para>
/// <para>
/// A condition that refers to a time node by ID is found with <see cref="TimeCondition.Resolve"/>. When a subtree whose IDs collide is
/// added to a timing, its nodes get new IDs and the conditions inside the subtree are rebound to them (spec 20 section 3.11).
/// </para>
/// </remarks>
public sealed class ConditionList : ModelNode, IReadOnlyList<TimeCondition>
{
    private readonly List<TimeCondition> _items = [];
    private readonly ConditionListKind _kind;

    // Set by a file reader for a list that the file declares without conditions; cleared by Clear.
    private bool _declaredEmpty;

    /// <summary>Initializes an empty list.</summary>
    /// <param name="kind">Which list of its node it is.</param>
    /// <param name="only">The only condition of a list that a file declares, or <see langword="null"/> for a new list.</param>
    internal ConditionList(ConditionListKind kind, TimeCondition? only = null)
    {
        _kind = kind;
        if (only is not null)
        {
            // The file declares the list, which it stays when the condition is removed.
            _items.Add(only);
            _declaredEmpty = true;
        }
    }

    /// <summary>Gets the number of conditions.</summary>
    public int Count => _items.Count;

    /// <summary>Gets the condition at <paramref name="index"/>.</summary>
    /// <param name="index">The zero-based position.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is negative or not less than <see cref="Count"/>.</exception>
    public TimeCondition this[int index] => _items[index];

    /// <summary>
    /// Gets a value indicating whether the list is written: it has conditions, or a file declared it empty (SR-ANI-042). A list that
    /// is not declared is absent from the file.
    /// </summary>
    public bool IsDeclared => _items.Count > 0 || _declaredEmpty;

    /// <inheritdoc />
    internal override void BeforeChangeRecorded()
    {
        (Parent as CommonTimeNode ?? (Parent as TimeNode)?.Timing)?.MarkChanged();
    }

    /// <inheritdoc/>
    internal override string DiagnosticName => "the " + _kind switch
    {
        ConditionListKind.Start => "start conditions",
        ConditionListKind.End => "end conditions",
        ConditionListKind.Previous => "previous conditions",
        _ => "next conditions",
    } + " of " + (Parent?.DiagnosticName ?? "a time node");

    /// <summary>Returns the position of the first condition that equals <paramref name="condition"/>.</summary>
    /// <param name="condition">The condition, compared by value.</param>
    /// <returns>The position, or -1 when the list has no equal condition.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="condition"/> is <see langword="null"/>.</exception>
    public int IndexOf(TimeCondition condition)
    {
        ArgumentNullException.ThrowIfNull(condition);
        return _items.IndexOf(condition);
    }

    /// <summary>Returns whether the list has a condition that equals <paramref name="condition"/>.</summary>
    /// <param name="condition">The condition, compared by value.</param>
    /// <returns><see langword="true"/> when the list has an equal condition.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="condition"/> is <see langword="null"/>.</exception>
    public bool Contains(TimeCondition condition)
    {
        return IndexOf(condition) >= 0;
    }

    /// <summary>Appends a condition.</summary>
    /// <param name="condition">The condition.</param>
    /// <exception cref="ArgumentNullException"><paramref name="condition"/> is <see langword="null"/>.</exception>
    public void Add(TimeCondition condition)
    {
        Insert(_items.Count, condition);
    }

    /// <summary>Inserts a condition at <paramref name="index"/>; the conditions from that position on move one step back.</summary>
    /// <param name="index">The position, from 0 to <see cref="Count"/> inclusive.</param>
    /// <param name="condition">The condition.</param>
    /// <exception cref="ArgumentNullException"><paramref name="condition"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is negative or greater than <see cref="Count"/>.</exception>
    public void Insert(int index, TimeCondition condition)
    {
        ArgumentNullException.ThrowIfNull(condition);
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(index, _items.Count);
        bool wasDeclared = IsDeclared;
        ModelJournal.ListChanging(this, _items);
        _items.Insert(index, condition);
        Changed(wasDeclared);
    }

    /// <summary>Replaces the condition at <paramref name="index"/>.</summary>
    /// <param name="index">The position of the condition to replace.</param>
    /// <param name="condition">The new condition.</param>
    /// <exception cref="ArgumentNullException"><paramref name="condition"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is negative or not less than <see cref="Count"/>.</exception>
    public void Replace(int index, TimeCondition condition)
    {
        ArgumentNullException.ThrowIfNull(condition);
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, _items.Count);
        if (_items[index].Equals(condition))
        {
            return;
        }

        ModelJournal.ListChanging(this, _items);
        _items[index] = condition;
        OnChanged(ChangeKind.Property);
    }

    /// <summary>Removes the first condition that equals <paramref name="condition"/>.</summary>
    /// <param name="condition">The condition, compared by value.</param>
    /// <returns><see langword="true"/> when a condition was removed; <see langword="false"/> when the list has no equal condition.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="condition"/> is <see langword="null"/>.</exception>
    public bool Remove(TimeCondition condition)
    {
        int index = IndexOf(condition);
        if (index < 0)
        {
            return false;
        }

        RemoveAt(index);
        return true;
    }

    /// <summary>Removes the condition at <paramref name="index"/>. The list is no longer written when its last condition is removed, unless a file declared it empty.</summary>
    /// <param name="index">The position.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is negative or not less than <see cref="Count"/>.</exception>
    public void RemoveAt(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, _items.Count);
        bool wasDeclared = IsDeclared;
        ModelJournal.ListChanging(this, _items);
        _items.RemoveAt(index);
        Changed(wasDeclared);
    }

    /// <summary>
    /// Moves the condition at <paramref name="fromIndex"/> so that it ends at <paramref name="toIndex"/>; the conditions between shift
    /// by one. Moving a condition to its own position changes nothing.
    /// </summary>
    /// <param name="fromIndex">The current position.</param>
    /// <param name="toIndex">The position after the move.</param>
    /// <exception cref="ArgumentOutOfRangeException">An index is negative or not less than <see cref="Count"/>.</exception>
    public void Move(int fromIndex, int toIndex)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(fromIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(fromIndex, _items.Count);
        ArgumentOutOfRangeException.ThrowIfNegative(toIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(toIndex, _items.Count);
        if (fromIndex == toIndex)
        {
            return;
        }

        ModelJournal.ListChanging(this, _items);
        TimeCondition condition = _items[fromIndex];
        _items.RemoveAt(fromIndex);
        _items.Insert(toIndex, condition);
        OnChanged(ChangeKind.Property);
    }

    /// <summary>Removes every condition and the declaration of the list, so that the list is no longer written. Clearing an undeclared list changes nothing.</summary>
    public void Clear()
    {
        if (!IsDeclared)
        {
            return;
        }

        ModelJournal.ListChanging(this, _items);
        ModelJournal.UnversionedFieldChanging(this, ref _declaredEmpty);
        _items.Clear();
        _declaredEmpty = false;
        Changed(wasDeclared: true);
    }

    /// <summary>Returns an enumerator over the conditions in order.</summary>
    /// <returns>The enumerator, which throws <see cref="InvalidOperationException"/> when the list changes while it is in use.</returns>
    public IEnumerator<TimeCondition> GetEnumerator()
    {
        return _items.GetEnumerator();
    }

    IEnumerator IEnumerable.GetEnumerator()
    {
        return GetEnumerator();
    }

    /// <summary>Marks the list as declared in the file while it has no conditions, so that it is written empty (SR-ANI-042).</summary>
    internal void DeclareEmpty()
    {
        if (IsDeclared)
        {
            return;
        }

        ModelJournal.ListChanging(this, _items);
        ModelJournal.UnversionedFieldChanging(this, ref _declaredEmpty);
        _declaredEmpty = true;
        Changed(wasDeclared: false);
    }

    /// <summary>
    /// Replaces the condition at <paramref name="index"/> without recording a mutation, for a change that is part of a larger
    /// mutation that records itself, such as the rebinding of conditions when a subtree joins a timing.
    /// </summary>
    /// <param name="index">The position.</param>
    /// <param name="condition">The new condition.</param>
    internal void RewriteAt(int index, TimeCondition condition)
    {
        BeforeChangeRecorded();
        ModelJournal.ListChanging(this, _items, recorded: false);
        _items[index] = condition;
    }

    // Records the mutation, and tells the node when the list started or stopped being declared, so that the anchors of its preserved
    // content keep their place between the same known children.
    private void Changed(bool wasDeclared)
    {
        bool isDeclared = IsDeclared;
        if (wasDeclared != isDeclared && Parent is CommonTimeNode owner && _kind is ConditionListKind.Start or ConditionListKind.End)
        {
            owner.OnLeadingChildPresenceChanged(_kind == ConditionListKind.Start ? CommonTimeNode.StartConditionsSlot : CommonTimeNode.EndConditionsSlot, isDeclared);
        }

        OnChanged(ChangeKind.Property);
    }
}
