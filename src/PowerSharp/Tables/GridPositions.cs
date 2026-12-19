// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Tables;

/// <summary>A column, row or cell that keeps its position in its collection, so that reading an index does not search the collection.</summary>
internal interface IGridItem
{
    /// <summary>Gets or sets the position that <see cref="GridPositions"/> last gave the item; only meaningful while the item is in a collection.</summary>
    int StoredPosition { get; set; }
}

/// <summary>
/// Keeps <see cref="IGridItem.StoredPosition"/> of the items of a collection equal to their positions. The collections of a table call it from the
/// hooks of <see cref="ModelCollection{T}"/> that run after every structural change.
/// </summary>
/// <remarks>
/// A position depends on the order of the items only, so it is not journaled, and unlike the hooks that journal what they change these also run
/// while a journal undoes a change: the undo that puts the order back puts the positions back. Positions are written by mutations only, so
/// reading the indexes of an unmodified table from several threads is safe (NFR-TBL-006).
/// </remarks>
internal static class GridPositions
{
    /// <summary>Gives the items from <paramref name="first"/> to the end their positions, after an item was inserted at that position or left it.</summary>
    /// <typeparam name="T">The item type.</typeparam>
    /// <param name="items">The collection.</param>
    /// <param name="first">The first position that changed.</param>
    internal static void UpdateFrom<T>(ModelCollection<T> items, int first)
        where T : ModelNode, IGridItem
    {
        UpdateRange(items, first, items.Count - 1);
    }

    /// <summary>Gives the items between two positions, both included, their positions, after an item moved from one to the other.</summary>
    /// <typeparam name="T">The item type.</typeparam>
    /// <param name="items">The collection.</param>
    /// <param name="fromIndex">The position before the move.</param>
    /// <param name="toIndex">The position after the move.</param>
    internal static void UpdateBetween<T>(ModelCollection<T> items, int fromIndex, int toIndex)
        where T : ModelNode, IGridItem
    {
        UpdateRange(items, int.Min(fromIndex, toIndex), int.Max(fromIndex, toIndex));
    }

    private static void UpdateRange<T>(ModelCollection<T> items, int first, int last)
        where T : ModelNode, IGridItem
    {
        for (int i = first; i <= last; i++)
        {
            items[i].StoredPosition = i;
        }
    }
}
