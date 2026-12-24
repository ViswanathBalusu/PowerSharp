// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;

namespace PowerSharp.Animation;

/// <summary>
/// The ordered keyframes of an animate behavior (<c>p:tavLst</c>, spec 20 section 3.5, FR-ANI-062, FR-ANI-063, SR-ANI-063), reached
/// through <see cref="AnimateBehavior.Keyframes"/>.
/// </summary>
/// <remarks>
/// <para>
/// The keyframes are immutable values (<see cref="AnimationKeyframe"/>); the list changes through its methods, and every call that
/// changes the list records one mutation of the presentation. The list is never <see langword="null"/>: a behavior that has no
/// keyframes has an empty list, which is not written.
/// </para>
/// <para>
/// The times of the keyframes never decrease along the list, and an insertion or a replacement that breaks that throws
/// <see cref="ArgumentException"/> and leaves the list as it was (FR-ANI-063). Equal times are allowed. An indefinite time holds the
/// value of the previous keyframe (FR-ANI-413) and has no position of its own, so it fits anywhere, and the order is checked between
/// the keyframes that have a time.
/// </para>
/// </remarks>
public sealed class KeyframeList : ModelNode, IReadOnlyList<AnimationKeyframe>
{
    private readonly List<AnimationKeyframe> _items;

    /// <summary>Initializes an empty list.</summary>
    /// <param name="items">The keyframes that the list has from the start, whose times are in order.</param>
    internal KeyframeList(AnimationKeyframe[] items)
    {
        _items = [.. items];
    }

    /// <summary>Gets the number of keyframes.</summary>
    public int Count => _items.Count;

    /// <summary>Gets the keyframe at <paramref name="index"/>.</summary>
    /// <param name="index">The zero-based position.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is negative or not less than <see cref="Count"/>.</exception>
    public AnimationKeyframe this[int index] => _items[index];

    /// <inheritdoc />
    internal override void BeforeChangeRecorded()
    {
        (Parent as TimeNode)?.Timing.MarkChanged();
    }

    /// <inheritdoc/>
    internal override string DiagnosticName => "the keyframes of " + (Parent?.DiagnosticName ?? "a behavior");

    /// <summary>Returns the position of the first keyframe that equals <paramref name="keyframe"/>.</summary>
    /// <param name="keyframe">The keyframe, compared by value.</param>
    /// <returns>The position, or -1 when the list has no equal keyframe.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="keyframe"/> is <see langword="null"/>.</exception>
    public int IndexOf(AnimationKeyframe keyframe)
    {
        ArgumentNullException.ThrowIfNull(keyframe);
        return _items.IndexOf(keyframe);
    }

    /// <summary>Returns whether the list has a keyframe that equals <paramref name="keyframe"/>.</summary>
    /// <param name="keyframe">The keyframe, compared by value.</param>
    /// <returns><see langword="true"/> when the list has an equal keyframe.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="keyframe"/> is <see langword="null"/>.</exception>
    public bool Contains(AnimationKeyframe keyframe)
    {
        return IndexOf(keyframe) >= 0;
    }

    /// <summary>Appends a keyframe, which must not be earlier than the last keyframe that has a time.</summary>
    /// <param name="keyframe">The keyframe.</param>
    /// <exception cref="ArgumentNullException"><paramref name="keyframe"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The time of <paramref name="keyframe"/> is earlier than the time of a keyframe before it (FR-ANI-063).</exception>
    public void Add(AnimationKeyframe keyframe)
    {
        Insert(_items.Count, keyframe);
    }

    /// <summary>Inserts a keyframe at <paramref name="index"/>; the keyframes from that position on move one step back.</summary>
    /// <param name="index">The position, from 0 to <see cref="Count"/> inclusive.</param>
    /// <param name="keyframe">The keyframe.</param>
    /// <exception cref="ArgumentNullException"><paramref name="keyframe"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is negative or greater than <see cref="Count"/>.</exception>
    /// <exception cref="ArgumentException">The time of <paramref name="keyframe"/> is earlier than the time of a keyframe before the position, or later than the time of one after it (FR-ANI-063).</exception>
    public void Insert(int index, AnimationKeyframe keyframe)
    {
        ArgumentNullException.ThrowIfNull(keyframe);
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(index, _items.Count);
        CheckOrder(index, index, keyframe);
        ModelJournal.ListChanging(this, _items);
        _items.Insert(index, keyframe);
        OnChanged(ChangeKind.Property);
    }

    /// <summary>Replaces the keyframe at <paramref name="index"/>.</summary>
    /// <param name="index">The position of the keyframe to replace.</param>
    /// <param name="keyframe">The new keyframe.</param>
    /// <exception cref="ArgumentNullException"><paramref name="keyframe"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is negative or not less than <see cref="Count"/>.</exception>
    /// <exception cref="ArgumentException">The time of <paramref name="keyframe"/> is earlier than the time of a keyframe before the position, or later than the time of one after it (FR-ANI-063).</exception>
    public void Replace(int index, AnimationKeyframe keyframe)
    {
        ArgumentNullException.ThrowIfNull(keyframe);
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, _items.Count);
        if (_items[index].Equals(keyframe))
        {
            return;
        }

        CheckOrder(index, index + 1, keyframe);
        ModelJournal.ListChanging(this, _items);
        _items[index] = keyframe;
        OnChanged(ChangeKind.Property);
    }

    /// <summary>Removes the first keyframe that equals <paramref name="keyframe"/>.</summary>
    /// <param name="keyframe">The keyframe, compared by value.</param>
    /// <returns><see langword="true"/> when a keyframe was removed; <see langword="false"/> when the list has no equal keyframe.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="keyframe"/> is <see langword="null"/>.</exception>
    public bool Remove(AnimationKeyframe keyframe)
    {
        int index = IndexOf(keyframe);
        if (index < 0)
        {
            return false;
        }

        RemoveAt(index);
        return true;
    }

    /// <summary>Removes the keyframe at <paramref name="index"/>; removing keeps the remaining keyframes in order.</summary>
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

    /// <summary>Removes every keyframe, so that the list is no longer written. Clearing an empty list changes nothing.</summary>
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

    /// <summary>Returns an enumerator over the keyframes in order.</summary>
    /// <returns>The enumerator, which throws <see cref="InvalidOperationException"/> when the list changes while it is in use.</returns>
    public IEnumerator<AnimationKeyframe> GetEnumerator()
    {
        return _items.GetEnumerator();
    }

    IEnumerator IEnumerable.GetEnumerator()
    {
        return GetEnumerator();
    }

    // Checks the keyframe against the nearest keyframes that have a time before and after the place it takes. The keyframes at
    // positions below `before` precede it; those from `after` on follow it (for a replacement, the one that is replaced is skipped).
    private void CheckOrder(int before, int after, AnimationKeyframe keyframe)
    {
        if (keyframe.Time.IsIndefinite)
        {
            return;
        }

        for (int i = before - 1; i >= 0; i--)
        {
            KeyTime earlier = _items[i].Time;
            if (earlier.IsIndefinite)
            {
                continue;
            }

            if (earlier.Fraction!.Value.Units > keyframe.Time.Fraction!.Value.Units)
            {
                throw OutOfOrder(keyframe, i, earlier, isBefore: true);
            }

            break;
        }

        for (int i = after; i < _items.Count; i++)
        {
            KeyTime later = _items[i].Time;
            if (later.IsIndefinite)
            {
                continue;
            }

            if (later.Fraction!.Value.Units < keyframe.Time.Fraction!.Value.Units)
            {
                throw OutOfOrder(keyframe, i, later, isBefore: false);
            }

            break;
        }
    }

    private static ArgumentException OutOfOrder(AnimationKeyframe keyframe, int otherIndex, KeyTime other, bool isBefore)
    {
        return new ArgumentException(
            string.Create(
                CultureInfo.InvariantCulture,
                $"A keyframe at time {keyframe.Time} cannot go {(isBefore ? "after" : "before")} the keyframe {otherIndex} at time {other} (units of 1/100,000 of the duration): the times of keyframes must not decrease. Insert the keyframe at the position that keeps them in order."),
            nameof(keyframe));
    }
}
