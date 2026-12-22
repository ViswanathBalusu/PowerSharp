// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Animation;

/// <summary>The build list of a timing (<c>p:bldLst</c>, FR-ANI-120): how the text, the charts and the diagrams that the effects animate are built, in document order.</summary>
public sealed class BuildList : ModelCollection<BuildEntry>
{
    private readonly SlideTiming _timing;

    internal BuildList(SlideTiming timing)
        : base(timing)
    {
        _timing = timing;
    }

    /// <summary>Finds the entry of a group of effects.</summary>
    /// <param name="shapeId">The ID of the shape.</param>
    /// <param name="groupId">The number of the group.</param>
    /// <returns>The first entry with both, or <see langword="null"/>.</returns>
    public BuildEntry? Find(uint shapeId, uint groupId)
    {
        foreach (BuildEntry entry in this)
        {
            if (entry.ShapeId == shapeId && entry.GroupId == groupId)
            {
                return entry;
            }
        }

        return null;
    }

    /// <summary>Adds an entry as the last one.</summary>
    /// <param name="entry">The entry, which no other timing has.</param>
    /// <exception cref="ArgumentNullException"><paramref name="entry"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException"><paramref name="entry"/> is part of another timing, or the timing is read-only.</exception>
    public void Add(BuildEntry entry)
    {
        Insert(Count, entry);
    }

    /// <summary>Inserts an entry.</summary>
    /// <param name="index">The position of the entry.</param>
    /// <param name="entry">The entry, which no other timing has.</param>
    /// <exception cref="ArgumentNullException"><paramref name="entry"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is not a position of the list.</exception>
    /// <exception cref="InvalidOperationException"><paramref name="entry"/> is part of another timing, or the timing is read-only.</exception>
    public void Insert(int index, BuildEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        _timing.ThrowIfReadOnly();
        AttachAt(index, entry);
    }

    /// <summary>Removes an entry.</summary>
    /// <param name="entry">The entry.</param>
    /// <returns><see langword="true"/> when the list had it.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="entry"/> is <see langword="null"/>.</exception>
    public bool Remove(BuildEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return DetachItem(entry);
    }

    /// <summary>Moves an entry.</summary>
    /// <param name="fromIndex">The position of the entry.</param>
    /// <param name="toIndex">The position that it gets.</param>
    /// <exception cref="ArgumentOutOfRangeException">An index is not a position of an entry.</exception>
    public void Move(int fromIndex, int toIndex)
    {
        _ = MoveItem(fromIndex, toIndex);
    }
}
