// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp;

/// <summary>
/// The legacy comment indexes of one author: the <c>idx</c> of the author's <c>p:cm</c> comments and the author's
/// <c>p:cmAuthor@lastIdx</c> (spec 07 sections 3.4 and 6.8, FR-DOM-169). Each author numbers its comments on its own, across
/// all slides.
/// </summary>
/// <remarks>
/// <para>
/// A new index is <see cref="LastIdx"/> plus one, so the first index of an author that has none is 1 and an index is never given
/// twice, also after the comment that used it was removed. <see cref="LastIdx"/> is kept at the largest index used, and is never
/// lowered: a <c>lastIdx</c> declared by a file that is larger than every index in it is kept, so that the next comment does not
/// reuse an index that a removed comment had. Only when <see cref="LastIdx"/> is the largest <see cref="uint"/> is the lowest
/// index that was never used taken instead. A transaction that is rolled back gives back the indexes that were reserved or allocated while
/// it was open (spec 38 FR-AIX-034); undo and redo give none back.
/// </para>
/// <para>
/// A reader reserves the indexes of the comments it reads with <see cref="TryReserve"/> and renumbers a comment whose index is
/// already used (<c>PS0708</c>); the storage conversion allocates the indexes of comments that had none with
/// <see cref="Allocate"/>. The class is not thread-safe; mutation of a presentation is single-threaded (spec 01 section 8).
/// </para>
/// </remarks>
internal sealed class LegacyCommentIndex
{
    private readonly HashSet<uint> _used = [];
    private readonly CommentAuthor? _author;
    private uint _lastIdx;

    /// <summary>Initializes the indexes of an author that has no comments yet.</summary>
    /// <param name="author">The author, whose transaction journals the indexes, or <see langword="null"/> for indexes on their own.</param>
    internal LegacyCommentIndex(CommentAuthor? author = null)
    {
        _author = author;
    }

    /// <summary>Gets the largest index used or declared; 0 while the author has none.</summary>
    internal uint LastIdx => _lastIdx;

    /// <summary>Gets the number of indexes reserved or allocated.</summary>
    internal int Count => _used.Count;

    private IAllocatorJournal? Journal => ModelJournal.FindAllocators(_author);

    /// <summary>Returns whether <paramref name="idx"/> was reserved or allocated, also for a comment that was removed.</summary>
    /// <param name="idx">The index.</param>
    /// <returns><see langword="true"/> when the index is used and will not be allocated again.</returns>
    internal bool IsUsed(uint idx)
    {
        return _used.Contains(idx);
    }

    /// <summary>
    /// Records the <c>lastIdx</c> that the file declares for the author. It raises <see cref="LastIdx"/> and never lowers it.
    /// </summary>
    /// <param name="declared">The declared <c>p:cmAuthor@lastIdx</c>.</param>
    internal void DeclareLastIdx(uint declared)
    {
        Declare(declared, Journal);
    }

    /// <summary>Marks the index of a comment read from a file as used; the index keeps its value and raises <see cref="LastIdx"/> when it is larger.</summary>
    /// <param name="idx">The <c>p:cm@idx</c>.</param>
    /// <returns><see langword="true"/> when the index is now reserved; <see langword="false"/> when it was already used, so the caller can renumber it and report the repair.</returns>
    internal bool TryReserve(uint idx)
    {
        if (_used.Contains(idx))
        {
            return false;
        }

        Use(idx);
        return true;
    }

    /// <summary>Allocates the next index, <see cref="LastIdx"/> plus one, and marks it used.</summary>
    /// <returns>The index, at least 1.</returns>
    /// <exception cref="InvalidOperationException">Every index from 1 to the largest <see cref="uint"/> is used.</exception>
    internal uint Allocate()
    {
        uint idx = _lastIdx < uint.MaxValue ? _lastIdx + 1 : LowestUnused();
        Use(idx);
        return idx;
    }

    private void Use(uint idx)
    {
        IAllocatorJournal? journal = Journal;
        _ = _used.Add(idx);
        journal?.Reserved(_used, idx);
        Declare(idx, journal);
    }

    private void Declare(uint declared, IAllocatorJournal? journal)
    {
        if (declared > _lastIdx)
        {
            uint previous = _lastIdx;
            _lastIdx = declared;
            journal?.CounterAdvanced(this, ref _lastIdx, previous);
        }
    }

    private uint LowestUnused()
    {
        uint candidate = 1;
        while (_used.Contains(candidate))
        {
            if (candidate == uint.MaxValue)
            {
                throw new InvalidOperationException("Every legacy comment index of the author is used.");
            }

            candidate++;
        }

        return candidate;
    }
}
