// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Shapes;

/// <summary>
/// Allocates the shape IDs (<c>cNvPr@id</c>, ECMA-376 Part 1 §19.3.1.12) of one shape tree: the per-tree allocator of
/// IR-ARC-011 for the tree model of spec 09 sections 3.2 and 3.7 (FR-SHP-274, FR-SHP-275).
/// </summary>
/// <remarks>
/// <para>
/// IDs read from a file are reserved with <see cref="TryReserve"/> and keep their value, the root ID of the tree and the ID 0
/// included. A new ID is one greater than the largest ID of the tree that lies in the range PowerSharp allocates from, 1 to
/// 2,147,483,647 (<see cref="MaxAllocatedId"/>; SR-SHP-081). Only when that maximum itself is used does the allocator take the
/// lowest value of the range that was never used. It never allocates 0 and never a value above the maximum. An ID is never
/// forgotten, so none is handed out twice, even after the shape that carried it was removed.
/// </para>
/// <para>
/// IDs that a file declares outside the range, 0 and the values above 2,147,483,647 that <c>ST_DrawingElementId</c> allows, are
/// reserved so that they are preserved and found as used, but they do not move the point from which new IDs are allocated.
/// </para>
/// <para>
/// The one exception is an ID reserved or allocated inside a transaction that is rolled back: the tree passes the journal of the
/// transaction, and the rollback makes the ID unused again and takes it from the shape that got it, so that the next run gives the same IDs
/// (spec 38 FR-AIX-034). Undo and redo give no ID back, so an undone shape comes back with its ID and no other shape has it.
/// </para>
/// <para>The allocator is not thread-safe; mutation of a presentation is single-threaded (spec 01 section 8).</para>
/// </remarks>
internal sealed class ShapeIdAllocator
{
    /// <summary>The smallest ID that is allocated: 1. The ID 0 is only ever read from a file.</summary>
    internal const uint MinAllocatedId = 1;

    /// <summary>The largest ID that is allocated: 2,147,483,647 (SR-SHP-081).</summary>
    internal const uint MaxAllocatedId = IdAllocator.MaxSignedId;

    // The IDs from MinAllocatedId to MaxAllocatedId, reserved or allocated.
    private readonly IdAllocator _ids = IdAllocator.ForShapes();

    // The IDs a file declares outside that range (0 and above MaxAllocatedId); created on first use.
    private HashSet<uint>? _outsideRange;

    /// <summary>Gets the number of IDs reserved or allocated so far, those outside the allocated range included.</summary>
    internal int Count => _ids.Count + (_outsideRange?.Count ?? 0);

    /// <summary>
    /// Gets the largest ID in the allocated range that was reserved or allocated, or <see langword="null"/> when none was: the
    /// ID above which the next one is allocated.
    /// </summary>
    internal uint? Highest => _ids.Highest;

    /// <summary>Returns whether <paramref name="id"/> was reserved or allocated and will never be allocated again.</summary>
    /// <param name="id">The ID.</param>
    /// <returns><see langword="true"/> when the ID is used.</returns>
    internal bool IsUsed(uint id)
    {
        return IsAllocatable(id) ? _ids.IsUsed(id) : _outsideRange?.Contains(id) == true;
    }

    /// <summary>Marks an ID read from a file as used; the ID keeps its value.</summary>
    /// <param name="id">The ID, any <c>ST_DrawingElementId</c> value.</param>
    /// <param name="journal">The journal of the open transaction, or <see langword="null"/>.</param>
    /// <returns>
    /// <see langword="true"/> when the ID is now reserved; <see langword="false"/> when it was already used, so the caller can
    /// repair the duplicate (spec 09 section 6.14) and report the repair.
    /// </returns>
    internal bool TryReserve(uint id, IAllocatorJournal? journal = null)
    {
        if (IsAllocatable(id))
        {
            return _ids.TryReserve(id, journal);
        }

        HashSet<uint> outside = _outsideRange ??= [];
        if (!outside.Add(id))
        {
            return false;
        }

        journal?.Reserved(outside, id);
        return true;
    }

    /// <summary>Allocates a new ID of the tree that was never used and marks it used.</summary>
    /// <param name="journal">The journal of the open transaction, or <see langword="null"/>.</param>
    /// <returns>The ID: 1 or more, at most 2,147,483,647, above every ID of the allocated range that the tree used, until that maximum is reached.</returns>
    /// <exception cref="ResourceLimitExceededException">Every ID of the allocated range is used.</exception>
    internal uint Allocate(IAllocatorJournal? journal = null)
    {
        return _ids.Allocate(journal);
    }

    private static bool IsAllocatable(uint id)
    {
        return id is >= MinAllocatedId and <= MaxAllocatedId;
    }
}
