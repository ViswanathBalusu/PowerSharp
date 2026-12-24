// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Animation;

/// <summary>
/// Allocates the time node IDs of one <see cref="SlideTiming"/> (<c>p:cTn@id</c>, <c>ST_TLTimeNodeID</c>, spec 20 section 3.4,
/// FR-ANI-006, IR-ARC-011). IDs read from a file are reserved with <see cref="TryReserve"/> and keep their value; a new ID is one
/// greater than the largest ID ever used, and the first one is 1, the ID PowerPoint gives the root. An ID is never allocated again
/// within the life of the timing, also after the node that carried it was removed; only a transaction that is rolled back gives back the
/// IDs handed out while it was open (spec 38 FR-AIX-034). The result depends only on the reserved set, so it is deterministic.
/// </summary>
/// <remarks>The allocator is not thread-safe; mutation of a presentation is single-threaded (spec 01 section 8).</remarks>
internal sealed class TimeNodeIdAllocator
{
    /// <summary>The ID given to the first node of an empty timing.</summary>
    internal const uint FirstId = 1;

    private readonly IdAllocator _ids = new("TimeNodeIds", 0, uint.MaxValue);

    /// <summary>Gets the number of IDs reserved or allocated so far.</summary>
    internal int Count => _ids.Count;

    /// <summary>Gets the largest ID ever used, or <see langword="null"/> when none was.</summary>
    internal uint? Highest => _ids.Highest;

    /// <summary>Returns whether <paramref name="id"/> was reserved or allocated.</summary>
    /// <param name="id">The ID.</param>
    /// <returns><see langword="true"/> when the ID is used and will never be allocated again.</returns>
    internal bool IsUsed(uint id)
    {
        return _ids.IsUsed(id);
    }

    /// <summary>Makes room for the IDs of a subtree that is about to be added.</summary>
    /// <param name="added">The number of nodes.</param>
    internal void EnsureCapacity(int added)
    {
        _ids.EnsureCapacity(added);
    }

    /// <summary>Marks an ID read from a file as used; the ID keeps its value, and so does 0.</summary>
    /// <param name="id">The ID.</param>
    /// <param name="journal">The journal of the open transaction, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when the ID is now reserved; <see langword="false"/> when it was already used.</returns>
    internal bool TryReserve(uint id, IAllocatorJournal? journal = null)
    {
        return _ids.TryReserve(id, journal);
    }

    /// <summary>Allocates a new ID above every ID that was ever used and marks it used.</summary>
    /// <param name="journal">The journal of the open transaction, or <see langword="null"/>.</param>
    /// <returns>The ID.</returns>
    /// <exception cref="ResourceLimitExceededException">Every ID is used.</exception>
    internal uint Allocate(IAllocatorJournal? journal = null)
    {
        if (_ids.Highest is null)
        {
            _ = _ids.TryReserve(FirstId, journal);
            return FirstId;
        }

        return _ids.Allocate(journal);
    }
}
