// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections;
using System.Collections.Generic;

namespace PowerSharp;

/// <summary>
/// The preserved payloads of one model node: an ordered list of content that the model does not understand, each with
/// the anchor it sits at (spec 01 section 6.4, FR-ARC-020). Reached through <see cref="ModelNode.Preserved"/>.
/// </summary>
/// <remarks>
/// <para>
/// The list keeps the order in which the payloads were added, which is the order of the source, so that payloads that
/// share an anchor are re-emitted in that order. Readers add payloads while they build the node; the node keeps them until it is
/// deleted, and its payloads go with it. Cloning a node copies its payloads: they are immutable, so the copy shares them.
/// </para>
/// <para>
/// Anchors follow the node's known children. When a child is inserted into or removed from one of the node's collections,
/// the anchors that are relative to children shift so that every payload keeps its place between the same neighbours: a
/// payload stays with the child its anchor names (<c>AfterChild(n)</c> stays behind child <c>n</c>, <c>BeforeChild(n)</c>
/// stays in front of child <c>n</c>, and a <c>BeforeChild</c> at the child count stays at the end). When a child is removed
/// its payloads are not removed with it: they close up around the gap. A move is a removal and an insertion. These shifts
/// are part of the mutation that causes them and do not count as a mutation of their own.
/// </para>
/// <para>
/// Reading is safe from several threads while nobody mutates the presentation (spec 01 section 8).
/// </para>
/// </remarks>
public sealed class PreservedContent : IReadOnlyList<PreservedPayload>
{
    private readonly ModelNode _owner;
    private readonly List<PreservedPayload> _payloads = [];

    internal PreservedContent(ModelNode owner)
    {
        _owner = owner;
    }

    /// <summary>Gets the node that carries the payloads.</summary>
    public ModelNode Owner => _owner;

    /// <summary>Gets the number of payloads.</summary>
    public int Count => _payloads.Count;

    /// <summary>Gets the total of <see cref="PreservedPayload.ByteSize"/> over all payloads.</summary>
    public long TotalBytes
    {
        get
        {
            long total = 0;
            for (int i = 0; i < _payloads.Count; i++)
            {
                total += _payloads[i].ByteSize;
            }

            return total;
        }
    }

    /// <summary>Gets the payload at <paramref name="index"/> of the list, in the order they were added.</summary>
    /// <param name="index">The zero-based position.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is negative or not less than <see cref="Count"/>.</exception>
    public PreservedPayload this[int index] => _payloads[index];

    /// <summary>Returns an enumerator over the payloads in the order they were added.</summary>
    /// <returns>The enumerator.</returns>
    public IEnumerator<PreservedPayload> GetEnumerator()
    {
        return _payloads.GetEnumerator();
    }

    IEnumerator IEnumerable.GetEnumerator()
    {
        return GetEnumerator();
    }

    /// <summary>Returns the payloads that sit exactly at <paramref name="anchor"/>, in the order they were added.</summary>
    /// <param name="anchor">The anchor.</param>
    /// <returns>A snapshot of the matching payloads; empty when there are none.</returns>
    public IReadOnlyList<PreservedPayload> GetAt(PreservedAnchor anchor)
    {
        var result = new List<PreservedPayload>();
        for (int i = 0; i < _payloads.Count; i++)
        {
            if (_payloads[i].Anchor == anchor)
            {
                result.Add(_payloads[i]);
            }
        }

        return result;
    }

    /// <summary>Returns the payloads whose anchor is of <paramref name="kind"/>, in the order they were added.</summary>
    /// <param name="kind">The anchor kind.</param>
    /// <returns>A snapshot of the matching payloads; empty when there are none.</returns>
    public IReadOnlyList<PreservedPayload> GetOfKind(PreservedAnchorKind kind)
    {
        var result = new List<PreservedPayload>();
        for (int i = 0; i < _payloads.Count; i++)
        {
            if (_payloads[i].Anchor.Kind == kind)
            {
                result.Add(_payloads[i]);
            }
        }

        return result;
    }

    /// <summary>
    /// Returns the payloads of the gap in front of the known child at <paramref name="gap"/> in the order a writer emits
    /// them: those anchored <c>AfterChild(gap - 1)</c>, then those anchored <c>BeforeChild(gap)</c>, each in the order they
    /// were added. Gap 0 is in front of the first child and a gap equal to the child count is behind the last.
    /// </summary>
    /// <param name="gap">The position, from 0 to the number of known children inclusive.</param>
    /// <returns>A snapshot of the payloads; empty when there are none.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="gap"/> is negative.</exception>
    public IReadOnlyList<PreservedPayload> GetInGap(int gap)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(gap);
        var result = new List<PreservedPayload>();
        if (gap > 0)
        {
            result.AddRange(GetAt(PreservedAnchor.AfterChild(gap - 1)));
        }

        result.AddRange(GetAt(PreservedAnchor.BeforeChild(gap)));
        return result;
    }

    /// <summary>Returns the position of <paramref name="payload"/> in the list, also when it was moved to another anchor since it was read.</summary>
    /// <param name="payload">The payload.</param>
    /// <returns>The position, or -1 when the payload is not in this list.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="payload"/> is <see langword="null"/>.</exception>
    public int IndexOf(PreservedPayload payload)
    {
        ArgumentNullException.ThrowIfNull(payload);
        for (int i = 0; i < _payloads.Count; i++)
        {
            if (_payloads[i].IsSameEntryAs(payload))
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>Returns whether <paramref name="payload"/> is in this list; see <see cref="IndexOf"/>.</summary>
    /// <param name="payload">The payload.</param>
    /// <returns><see langword="true"/> when the payload is in this list.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="payload"/> is <see langword="null"/>.</exception>
    public bool Contains(PreservedPayload payload)
    {
        return IndexOf(payload) >= 0;
    }

    /// <summary>Appends a payload.</summary>
    /// <param name="payload">The payload.</param>
    /// <exception cref="ArgumentNullException"><paramref name="payload"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The payload, or a copy of it at another anchor, is already in this list.</exception>
    internal void Add(PreservedPayload payload)
    {
        ArgumentNullException.ThrowIfNull(payload);
        if (IndexOf(payload) >= 0)
        {
            throw new ArgumentException("The payload is already preserved on " + _owner.DiagnosticName + ".", nameof(payload));
        }

        var stamp = PresentationVersion.Find(_owner);
        using var mutation = MutationScope.Begin(stamp);
        JournalChanging();
        _payloads.Add(payload);
        _owner.OnChanged(ChangeKind.Property);
    }

    /// <summary>Puts another payload in the place of one, with the anchor of the old one.</summary>
    /// <param name="payload">The payload, or an older copy of it.</param>
    /// <param name="replacement">The other payload.</param>
    /// <returns><see langword="true"/> when the payload was in the list.</returns>
    internal bool Replace(PreservedPayload payload, PreservedPayload replacement)
    {
        ArgumentNullException.ThrowIfNull(replacement);
        int index = IndexOf(payload);
        if (index < 0)
        {
            return false;
        }

        var stamp = PresentationVersion.Find(_owner);
        using var mutation = MutationScope.Begin(stamp);
        JournalChanging();
        _payloads[index] = replacement.WithAnchor(_payloads[index].Anchor);
        _owner.OnChanged(ChangeKind.Property);
        return true;
    }

    /// <summary>Removes a payload.</summary>
    /// <param name="payload">The payload, or an older copy of it.</param>
    /// <returns><see langword="true"/> when the payload was in the list and was removed.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="payload"/> is <see langword="null"/>.</exception>
    internal bool Remove(PreservedPayload payload)
    {
        int index = IndexOf(payload);
        if (index < 0)
        {
            return false;
        }

        RemoveAt(index);
        return true;
    }

    /// <summary>Removes the payload at <paramref name="index"/>.</summary>
    /// <param name="index">The position in the list.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is negative or not less than <see cref="Count"/>.</exception>
    internal void RemoveAt(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, _payloads.Count);
        var stamp = PresentationVersion.Find(_owner);
        using var mutation = MutationScope.Begin(stamp);
        JournalChanging();
        _payloads.RemoveAt(index);
        _owner.OnChanged(ChangeKind.Property);
    }

    /// <summary>Removes every payload. Clearing an empty list changes nothing.</summary>
    internal void Clear()
    {
        if (_payloads.Count == 0)
        {
            return;
        }

        var stamp = PresentationVersion.Find(_owner);
        using var mutation = MutationScope.Begin(stamp);
        JournalChanging();
        _payloads.Clear();
        _owner.OnChanged(ChangeKind.Property);
    }

    /// <summary>Returns the payloads in list order, for a transaction that may have to put them back (FR-AIX-140).</summary>
    /// <returns>A copy of the list; the payloads are immutable and shared.</returns>
    internal PreservedPayload[] SnapshotPayloads()
    {
        return [.. _payloads];
    }

    /// <summary>
    /// Puts back the payloads that <see cref="SnapshotPayloads"/> returned, anchors included. A rollback calls it with the journal
    /// suspended; it is not a mutation of its own (the rollback records one change for everything it undoes).
    /// </summary>
    /// <param name="payloads">The payloads, in list order.</param>
    internal void RestorePayloads(PreservedPayload[] payloads)
    {
        ArgumentNullException.ThrowIfNull(payloads);
        _payloads.Clear();
        _payloads.AddRange(payloads);
    }

    /// <summary>Shifts the anchors for a known child inserted at <paramref name="index"/>; called inside the structural mutation.</summary>
    /// <param name="index">The position of the new child in the node's sequence of known children.</param>
    internal void OnChildInserted(int index)
    {
        for (int i = 0; i < _payloads.Count; i++)
        {
            PreservedPayload payload = _payloads[i];
            PreservedAnchor shifted = payload.Anchor.AfterChildInserted(index);
            if (shifted != payload.Anchor)
            {
                _payloads[i] = payload.WithAnchor(shifted);
            }
        }
    }

    /// <summary>Shifts the anchors for known children removed; called inside the structural mutation.</summary>
    /// <param name="start">The position of the first removed child in the node's sequence of known children.</param>
    /// <param name="count">The number of removed children.</param>
    internal void OnChildrenRemoved(int start, int count)
    {
        for (int i = 0; i < _payloads.Count; i++)
        {
            PreservedPayload payload = _payloads[i];
            PreservedAnchor shifted = payload.Anchor.AfterChildrenRemoved(start, count);
            if (shifted != payload.Anchor)
            {
                _payloads[i] = payload.WithAnchor(shifted);
            }
        }
    }

    /// <summary>Shifts the anchors for a known child moved from <paramref name="fromIndex"/> to <paramref name="toIndex"/>: a removal followed by an insertion.</summary>
    /// <param name="fromIndex">The position of the child before the move.</param>
    /// <param name="toIndex">The position of the child after the move.</param>
    internal void OnChildMoved(int fromIndex, int toIndex)
    {
        OnChildrenRemoved(fromIndex, 1);
        OnChildInserted(toIndex);
    }

    // Tells the open transaction, if any, that the list is about to change; the owner records the change right after.
    private void JournalChanging()
    {
        PresentationVersion? journaled = ModelJournal.Find(_owner, out bool versioned);
        if (journaled is null)
        {
            return;
        }

        journaled.Journal!.OnPreservedChanging(this);
        if (versioned)
        {
            journaled.MarkJournaled();
        }
    }
}
