// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Tables;

/// <summary>How <see cref="Table.DeleteRows"/> and <see cref="Table.DeleteColumns"/> treat merged areas (spec 13 section 6.8).</summary>
/// <remarks>The <c>gridSpan</c>, <c>rowSpan</c>, <c>hMerge</c> and <c>vMerge</c> attributes of <c>a:tc</c> (ECMA-376 Part 1).</remarks>
public sealed record DeleteOptions
{
    /// <summary>Gets a value indicating whether every row or column of an area that the range touches is deleted too; off by default, so areas shrink.</summary>
    public bool WholeMergeAreas { get; init; }
}

// Deleting rows and columns (spec 13 section 6.8, FR-TBL-105, FR-TBL-106). Each call is one change.
public sealed partial class Table
{
    /// <summary>
    /// Deletes <paramref name="count"/> rows from <paramref name="index"/>. A merged area that crosses the range loses the deleted rows; when its origin row goes, the
    /// origin cell, with its text and formatting, moves to the first row that stays (FR-TBL-105).
    /// </summary>
    /// <param name="index">The first row.</param>
    /// <param name="count">The number of rows, at least 1.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <exception cref="ArgumentOutOfRangeException">The range is not in the table.</exception>
    /// <exception cref="InvalidOperationException">The range covers every row; delete the shape instead (FR-TBL-106).</exception>
    public void DeleteRows(int index, int count, DeleteOptions? options = null)
    {
        CheckRange(index, count, Rows.Count);
        var map = MergeMap.Build(this);
        (int first, int last) = (index, index + count - 1);
        if (options?.WholeMergeAreas == true)
        {
            (first, last) = Widen(map.Areas, first, last, rows: true);
        }

        int removed = last - first + 1;
        if (removed >= Rows.Count)
        {
            throw new InvalidOperationException("Every row would be deleted. A table has at least one row; delete the shape to remove the table.");
        }

        using var batch = ChangeBatch.Begin(this);
        var shrunk = new List<TableRange>();
        foreach (TableRange area in map.Areas)
        {
            int overlap = Math.Min(area.LastRow, last) - Math.Max(area.Row, first) + 1;
            if (overlap <= 0 || (area.Row >= first && area.LastRow <= last))
            {
                continue;
            }

            if (area.Row >= first)
            {
                Swap(Rows[area.Row], area.Column, Rows[last + 1], area.Column);
            }

            shrunk.Add(new TableRange(Math.Min(area.Row, first), area.Column, area.RowSpan - overlap, area.ColumnSpan));
        }

        for (int r = last; r >= first; r--)
        {
            _ = Rows.DetachAt(r);
        }

        foreach (TableRange area in shrunk)
        {
            SetAreaStates(area);
        }
    }

    /// <summary>
    /// Deletes <paramref name="count"/> columns from <paramref name="index"/>, the counterpart of <see cref="DeleteRows"/>. The table gets narrower by the widths of the
    /// deleted columns (FR-TBL-105).
    /// </summary>
    /// <param name="index">The first column in the logical order.</param>
    /// <param name="count">The number of columns, at least 1.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <exception cref="ArgumentOutOfRangeException">The range is not in the table.</exception>
    /// <exception cref="InvalidOperationException">The range covers every column; delete the shape instead (FR-TBL-106).</exception>
    public void DeleteColumns(int index, int count, DeleteOptions? options = null)
    {
        CheckRange(index, count, Columns.Count);
        var map = MergeMap.Build(this);
        (int first, int last) = (index, index + count - 1);
        if (options?.WholeMergeAreas == true)
        {
            (first, last) = Widen(map.Areas, first, last, rows: false);
        }

        int removed = last - first + 1;
        if (removed >= Columns.Count)
        {
            throw new InvalidOperationException("Every column would be deleted. A table has at least one column; delete the shape to remove the table.");
        }

        using var batch = ChangeBatch.Begin(this);
        var shrunk = new List<TableRange>();
        foreach (TableRange area in map.Areas)
        {
            int overlap = Math.Min(area.LastColumn, last) - Math.Max(area.Column, first) + 1;
            if (overlap <= 0 || (area.Column >= first && area.LastColumn <= last))
            {
                continue;
            }

            if (area.Column >= first)
            {
                Swap(Rows[area.Row], area.Column, Rows[area.Row], last + 1);
            }

            shrunk.Add(new TableRange(area.Row, Math.Min(area.Column, first), area.RowSpan, area.ColumnSpan - overlap));
        }

        for (int c = last; c >= first; c--)
        {
            foreach (TableRow row in Rows)
            {
                _ = row.CellList.DetachAt(c);
            }

            _ = Columns.DetachAt(c);
        }

        foreach (TableRange area in shrunk)
        {
            SetAreaStates(area);
        }
    }

    // Exchanges two cells, so that the origin of an area moves as the object it is: with its text, formatting, identifier and preserved content.
    private static void Swap(TableRow firstRow, int firstColumn, TableRow secondRow, int secondColumn)
    {
        TableCell origin = firstRow.CellList.DetachAt(firstColumn);
        int second = ReferenceEquals(firstRow, secondRow) ? secondColumn - 1 : secondColumn;
        TableCell other = secondRow.CellList.DetachAt(second);
        if (ReferenceEquals(firstRow, secondRow))
        {
            firstRow.CellList.AttachAt(firstColumn, other);
            firstRow.CellList.AttachAt(secondColumn, origin);
            return;
        }

        secondRow.CellList.AttachAt(secondColumn, origin);
        firstRow.CellList.AttachAt(firstColumn, other);
    }

    private static (int First, int Last) Widen(IReadOnlyList<TableRange> areas, int first, int last, bool rows)
    {
        bool grew = true;
        while (grew)
        {
            grew = false;
            foreach (TableRange area in areas)
            {
                (int start, int end) = rows ? (area.Row, area.LastRow) : (area.Column, area.LastColumn);
                if (start <= last && end >= first && (start < first || end > last))
                {
                    first = Math.Min(first, start);
                    last = Math.Max(last, end);
                    grew = true;
                }
            }
        }

        return (first, last);
    }

    private static void CheckRange(int index, int count, int length)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, length);
        ArgumentOutOfRangeException.ThrowIfLessThan(count, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(count, length - index);
    }
}
