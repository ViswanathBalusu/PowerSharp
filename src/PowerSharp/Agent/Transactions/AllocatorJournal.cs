// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;

namespace PowerSharp.AgentInterface;

/// <summary>
/// What an open <see cref="DeckTransaction"/> did to the ID allocators of its presentation, so that a rollback restores them and the next
/// run gives the same IDs and refs (spec 38 FR-AIX-034, FR-AIX-036, open question 9; spec 01 section 8).
/// </summary>
/// <remarks>
/// <para>
/// <b>The rule.</b> An ID names one element for the life of the presentation. It is free again only when nothing can bring the element
/// back that had it:
/// </para>
/// <list type="bullet">
/// <item><description>
/// <b>Rollback</b> of a transaction or to a savepoint, which is how a dry run, a rejected batch, a failed operation of a batch that is not
/// atomic, and a failed import end, restores every allocator to its state at the start or at the savepoint. The changes never became a
/// change set, so no undo or redo can bring their elements back. A node that got its ID inside loses it again, so that a caller that still
/// holds the node and adds it later gets a new ID for it and never a duplicate.
/// </description></item>
/// <item><description>
/// <b>Undo and redo</b> of history never touch an allocator. An undone element keeps its ID, redo brings back the same element with the
/// same ID, and an element created after an undo gets an ID above all of them, also once the undone change set can no longer be redone.
/// An agent that saw a ref in an applied batch therefore never finds another element behind it.
/// </description></item>
/// <item><description>
/// <b>An inexact rollback</b>, one that leaves an irreversible change in place or fails halfway, gives nothing back, because an element that
/// stayed may carry one of the IDs. <see cref="Keep"/> makes that final for the rest of the transaction.
/// </description></item>
/// <item><description>
/// <b>A commit</b> keeps every ID. So does a batch that was applied without changing the deck, whose results may name an ID that a read
/// assigned.
/// </description></item>
/// </list>
/// <para>
/// The journal covers what the rollback of the model covers: an ID given to a node of a detached subtree that the transaction does not track
/// stays, as the node does. The one exception is the ref number of a comment, a counter of the whole presentation, which is given back also
/// for a comment of a slide that was still detached, so that an operation that builds a slide before it adds it returns the same refs after
/// a dry run.
/// </para>
/// <para>
/// A dry run works on the presentation itself, so while it runs it is a mutation like any other: the presentation must not be read by other
/// threads meanwhile (spec 01 section 8). When it has ended, nothing of it can be seen.
/// </para>
/// </remarks>
internal sealed class AllocatorJournal : IAllocatorJournal
{
    private readonly List<AllocatorChange> _changes = [];
    private bool _isKept;

    /// <summary>Gets the number of changes held: the position that a savepoint remembers.</summary>
    internal int Position => _changes.Count;

    /// <inheritdoc/>
    public void Add(AllocatorChange change)
    {
        if (!_isKept)
        {
            _changes.Add(change);
        }
    }

    /// <summary>Makes every ID handed out so far, and every later one of the transaction, stay used.</summary>
    internal void Keep()
    {
        _isKept = true;
        _changes.Clear();
    }

    /// <summary>Undoes the changes after <paramref name="position"/>, newest first. Does nothing once the IDs are kept.</summary>
    /// <param name="position">A value of <see cref="Position"/> read earlier in the transaction.</param>
    internal void UndoTo(int position)
    {
        if (_isKept)
        {
            return;
        }

        for (int i = _changes.Count - 1; i >= position; i--)
        {
            _changes[i].Undo();
        }

        _changes.RemoveRange(position, _changes.Count - position);
    }
}
