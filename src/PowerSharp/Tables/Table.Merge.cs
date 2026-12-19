// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Tables;

public sealed partial class Table
{
    /// <summary>
    /// Gets the merged area that contains a grid position, or <see langword="null"/> for a cell that is not merged (spec 13 section 3.3, FR-TBL-021). The answer is the
    /// same for the origin and for every continuation of an area, and it always describes a complete, consistent area (spec 13 section 3.2): a cell whose markup
    /// is broken, which only a table that was not repaired on read can have, counts as not merged.
    /// </summary>
    /// <param name="row">The zero-based row.</param>
    /// <param name="column">The zero-based column in the logical order.</param>
    /// <returns>The area as its origin and spans, or <see langword="null"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="row"/> or <paramref name="column"/> is outside the grid.</exception>
    public TableRange? GetMergeArea(int row, int column)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(row);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(row, Rows.Count);
        ArgumentOutOfRangeException.ThrowIfNegative(column);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(column, Columns.Count);
        return MergeMap.Find(this, row, column);
    }
}
