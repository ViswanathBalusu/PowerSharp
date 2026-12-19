// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;

namespace PowerSharp.Tables;

/// <summary>
/// What a cell declares about merging (<c>a:tc@rowSpan</c>, <c>@gridSpan</c>, <c>@vMerge</c> and <c>@hMerge</c>, ECMA-376 Part 1 §21.1.3.16; spec 13 section 3.2):
/// the number of rows and columns of the area the cell starts, and whether it continues an area horizontally or vertically.
/// </summary>
/// <remarks>
/// One value held in one journaled field of the cell, so that a change of the four parts is one change for an undo, a redo and a rollback. The spans are stored
/// as the number of rows and columns beyond the first, so that <c>default</c> is the state of a cell that is not merged.
/// </remarks>
internal readonly record struct CellMergeState
{
    private readonly int _extraRows;
    private readonly int _extraColumns;

    /// <summary>Initializes the state.</summary>
    /// <param name="rowSpan">The declared number of rows, at least 1.</param>
    /// <param name="columnSpan">The declared number of columns, at least 1.</param>
    /// <param name="horizontalContinuation">Whether the cell is a horizontal continuation (<c>hMerge</c>).</param>
    /// <param name="verticalContinuation">Whether the cell is a vertical continuation (<c>vMerge</c>).</param>
    /// <exception cref="ArgumentOutOfRangeException">A span is below 1.</exception>
    internal CellMergeState(int rowSpan, int columnSpan, bool horizontalContinuation, bool verticalContinuation)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(rowSpan, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(columnSpan, 1);
        _extraRows = rowSpan - 1;
        _extraColumns = columnSpan - 1;
        HorizontalContinuation = horizontalContinuation;
        VerticalContinuation = verticalContinuation;
    }

    /// <summary>Gets the declared number of rows; it counts only for a cell that is not a continuation.</summary>
    internal int RowSpan => _extraRows + 1;

    /// <summary>Gets the declared number of columns; it counts only for a cell that is not a continuation.</summary>
    internal int ColumnSpan => _extraColumns + 1;

    /// <summary>Gets a value indicating whether the cell is flagged as a horizontal continuation.</summary>
    internal bool HorizontalContinuation { get; }

    /// <summary>Gets a value indicating whether the cell is flagged as a vertical continuation.</summary>
    internal bool VerticalContinuation { get; }

    /// <summary>Gets a value indicating whether the cell is flagged as a continuation in either direction.</summary>
    internal bool IsContinuation => HorizontalContinuation || VerticalContinuation;

    /// <summary>Gets a value indicating whether the cell is not a continuation and declares a span of more than one row or column.</summary>
    internal bool IsOrigin => !IsContinuation && (_extraRows > 0 || _extraColumns > 0);
}

/// <summary>A defect that <see cref="MergeMap"/> found in the merge markup of a table.</summary>
internal enum MergeIssueKind
{
    /// <summary>The cell declares spans that reach past the last row or column of the grid (FR-TBL-022).</summary>
    SpanBeyondGrid,

    /// <summary>A cell that the spans of an origin cover lacks the continuation flag the area needs.</summary>
    MissingContinuationFlag,

    /// <summary>A cell that the spans of an origin cover belongs to another area or is an origin itself.</summary>
    Overlap,

    /// <summary>A cell is flagged as a continuation, but no valid area covers it.</summary>
    OrphanContinuation,
}

/// <summary>One defect of the merge markup and the position of the cell where it shows.</summary>
/// <param name="Row">The zero-based row of the cell.</param>
/// <param name="Column">The zero-based column of the cell.</param>
/// <param name="Kind">What is wrong.</param>
internal readonly record struct MergeIssue(int Row, int Column, MergeIssueKind Kind);

/// <summary>
/// The merged areas of a <see cref="Table"/> (spec 13 sections 3.2 and 6.1, FR-TBL-020, FR-TBL-021, FR-TBL-029): the rule that turns what the cells declare
/// (<see cref="CellMergeState"/>) into rectangles, the lookups, and the only code that writes the spans and flags of an area.
/// </summary>
/// <remarks>
/// <para>
/// There is no stored map. The truth is the journaled state of every cell, so an undo, a redo and a rollback bring the merges back together with the cells, and a
/// column or row that comes and goes inside a <see cref="ChangeBatch"/> needs no map update: a new cell is not merged, and a moved cell takes its state along.
/// The lookups read the cells at the moment they are asked, never throw for a grid that a batch has left half edited (a missing cell counts as a cell that is
/// not merged), and never read more than one row and one column of cells, plus the area they find.
/// </para>
/// <para>
/// An area is the rectangle of an origin (a cell with no continuation flag and a span above one) whose spans stay inside the grid and whose other cells carry
/// exactly the flags of their place: <c>hMerge</c> when they are right of the origin column, <c>vMerge</c> when they are below the origin row (invariants of
/// section 3.2). Two such areas cannot share a cell, because a shared cell would have to carry the flags of both. A merge markup that breaks the rule is not an
/// area. This class does not repair it: <see cref="Build"/> lists the defects in <see cref="Issues"/> for the repair on read (T13.01.07, PS1301 and PS1302), and
/// the lookups treat the broken origin as a cell that is not merged.
/// </para>
/// <para>
/// A merge changes the spans and flags only. The text, the format and the other state of every cell are not touched (FR-TBL-029): an area keeps the
/// <c>a:tcPr</c> of each of its cells, and an unmerge gives each cell its own again.
/// </para>
/// </remarks>
internal sealed class MergeMap
{
    private readonly int _rows;
    private readonly int _columns;
    private readonly int[] _areaOf;
    private readonly List<TableRange> _areas;
    private readonly List<MergeIssue> _issues;

    private MergeMap(int rows, int columns, int[] areaOf, List<TableRange> areas, List<MergeIssue> issues)
    {
        _rows = rows;
        _columns = columns;
        _areaOf = areaOf;
        _areas = areas;
        _issues = issues;
    }

    /// <summary>Gets the number of rows of the table when the snapshot was taken.</summary>
    internal int RowCount => _rows;

    /// <summary>Gets the number of columns of the table when the snapshot was taken.</summary>
    internal int ColumnCount => _columns;

    /// <summary>Gets the valid areas in the row-major order of their origins.</summary>
    internal IReadOnlyList<TableRange> Areas => _areas;

    /// <summary>Gets the defects of the merge markup in the order they were found: those of origins in row-major order, then the orphan continuations.</summary>
    internal IReadOnlyList<MergeIssue> Issues => _issues;

    /// <summary>Gets a value indicating whether the merge markup has no defect.</summary>
    internal bool IsConsistent => _issues.Count == 0;

    /// <summary>
    /// Takes a snapshot of the areas of a table. The snapshot does not follow later changes; take a new one after the table changed, and never keep one across a
    /// mutation of the table.
    /// </summary>
    /// <param name="table">The table.</param>
    /// <returns>The snapshot.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="table"/> is <see langword="null"/>.</exception>
    internal static MergeMap Build(Table table)
    {
        ArgumentNullException.ThrowIfNull(table);
        int rows = table.Rows.Count;
        int columns = table.Columns.Count;
        int[] areaOf = new int[checked(rows * columns)];
        Array.Fill(areaOf, -1);
        var areas = new List<TableRange>();
        var issues = new List<MergeIssue>();
        for (int r = 0; r < rows; r++)
        {
            TableCellCollection cells = table.Rows[r].CellList;
            int width = int.Min(columns, cells.Count);
            for (int c = 0; c < width; c++)
            {
                CellMergeState state = cells[c].MergeState;
                AreaCheck check = CheckArea(table, r, c, state, out int badRow, out int badColumn);
                switch (check)
                {
                    case AreaCheck.NotAnOrigin:
                        break;
                    case AreaCheck.Valid:
                        var area = new TableRange(r, c, state.RowSpan, state.ColumnSpan);
                        if (!TryClaim(areaOf, columns, area, areas.Count, out int claimedRow, out int claimedColumn))
                        {
                            // Cannot happen for areas that passed the check (two of them never share a cell); kept so that a bug cannot corrupt the snapshot.
                            issues.Add(new MergeIssue(claimedRow, claimedColumn, MergeIssueKind.Overlap));
                            break;
                        }

                        areas.Add(area);
                        break;
                    case AreaCheck.SpanBeyondGrid:
                        issues.Add(new MergeIssue(r, c, MergeIssueKind.SpanBeyondGrid));
                        break;
                    case AreaCheck.MissingContinuationFlag:
                        issues.Add(new MergeIssue(badRow, badColumn, MergeIssueKind.MissingContinuationFlag));
                        break;
                    default:
                        issues.Add(new MergeIssue(badRow, badColumn, MergeIssueKind.Overlap));
                        break;
                }
            }
        }

        for (int r = 0; r < rows; r++)
        {
            TableCellCollection cells = table.Rows[r].CellList;
            int width = int.Min(columns, cells.Count);
            for (int c = 0; c < width; c++)
            {
                if (cells[c].MergeState.IsContinuation && areaOf[(r * columns) + c] < 0)
                {
                    issues.Add(new MergeIssue(r, c, MergeIssueKind.OrphanContinuation));
                }
            }
        }

        return new MergeMap(rows, columns, areaOf, areas, issues);
    }

    /// <summary>Gets the area that contains a position.</summary>
    /// <param name="row">The zero-based row.</param>
    /// <param name="column">The zero-based column.</param>
    /// <returns>The area, or <see langword="null"/> when no valid area contains the position.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="row"/> or <paramref name="column"/> is outside the grid of the snapshot.</exception>
    internal TableRange? AreaAt(int row, int column)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(row);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(row, _rows);
        ArgumentOutOfRangeException.ThrowIfNegative(column);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(column, _columns);
        int index = _areaOf[(row * _columns) + column];
        return index < 0 ? null : _areas[index];
    }

    /// <summary>
    /// Finds the area that contains a position without taking a snapshot: a cell that is not merged answers at once, and a merged one walks to its origin and checks
    /// that area only. It gives the same answer as <see cref="AreaAt"/> of a snapshot taken at the same moment.
    /// </summary>
    /// <param name="table">The table.</param>
    /// <param name="row">The zero-based row.</param>
    /// <param name="column">The zero-based column.</param>
    /// <returns>The area, or <see langword="null"/> when the position is outside the grid, has no cell, or no valid area contains it.</returns>
    internal static TableRange? Find(Table table, int row, int column)
    {
        TableCell? cell = CellAt(table, row, column);
        if (cell is null)
        {
            return null;
        }

        CellMergeState state = cell.MergeState;
        if (!state.IsContinuation && !state.IsOrigin)
        {
            return null;
        }

        int originRow = row;
        int originColumn = column;
        while (state.HorizontalContinuation && originColumn > 0)
        {
            originColumn--;
            cell = CellAt(table, originRow, originColumn);
            if (cell is null)
            {
                return null;
            }

            state = cell.MergeState;
        }

        while (state.VerticalContinuation && originRow > 0)
        {
            originRow--;
            cell = CellAt(table, originRow, originColumn);
            if (cell is null)
            {
                return null;
            }

            state = cell.MergeState;
        }

        if (CheckArea(table, originRow, originColumn, state, out _, out _) != AreaCheck.Valid)
        {
            return null;
        }

        var area = new TableRange(originRow, originColumn, state.RowSpan, state.ColumnSpan);
        return area.Contains(row, column) ? area : null;
    }

    /// <summary>
    /// Merges a range: its top-left cell becomes the origin with the spans of the range and every other cell becomes a continuation, as one change. Areas that
    /// lie completely inside the range are absorbed. The text and the format of the cells are not touched; moving the text is the job of the merge operation.
    /// </summary>
    /// <param name="table">The table.</param>
    /// <param name="range">The range, with at least two positions, inside the grid.</param>
    /// <exception cref="ArgumentNullException"><paramref name="table"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="range"/> is not inside the grid, or covers fewer than two positions.</exception>
    /// <exception cref="InvalidOperationException">An area crosses the border of the range or contains it; nothing changes. The merge operation splits such areas first.</exception>
    internal static void SetArea(Table table, TableRange range)
    {
        ArgumentNullException.ThrowIfNull(table);
        if (range.RowSpan < 1 || range.ColumnSpan < 1 || range.LastRow >= table.Rows.Count || range.LastColumn >= table.Columns.Count)
        {
            throw new ArgumentOutOfRangeException(nameof(range), range, "The range is not inside the grid of the table.");
        }

        if (range.CellCount < 2)
        {
            throw new ArgumentOutOfRangeException(nameof(range), range, "A merged area has at least two cells.");
        }

        var cells = new TableCell[checked((int)range.CellCount)];
        for (int r = 0; r < range.RowSpan; r++)
        {
            for (int c = 0; c < range.ColumnSpan; c++)
            {
                cells[(r * range.ColumnSpan) + c] = CellAt(table, range.Row + r, range.Column + c)
                    ?? throw new InvalidOperationException("The grid of the table is incomplete at row " + Number(range.Row + r) + ", column " + Number(range.Column + c) + ".");
            }
        }

        // An area that has a cell inside the range and a cell outside it has a cell on the border of the range, so the border is all that needs a look.
        for (int r = 0; r < range.RowSpan; r++)
        {
            for (int c = 0; c < range.ColumnSpan; c++)
            {
                if (r != 0 && r != range.RowSpan - 1 && c != 0 && c != range.ColumnSpan - 1)
                {
                    continue;
                }

                if (Find(table, range.Row + r, range.Column + c) is { } existing && !range.Contains(existing))
                {
                    throw new InvalidOperationException(
                        "The range overlaps the merged area at row " + Number(existing.Row) + ", column " + Number(existing.Column) + " (" + Number(existing.RowSpan) + " rows, "
                        + Number(existing.ColumnSpan) + " columns) without containing it.");
                }
            }
        }

        using var batch = ChangeBatch.Begin(table);
        for (int r = 0; r < range.RowSpan; r++)
        {
            for (int c = 0; c < range.ColumnSpan; c++)
            {
                _ = cells[(r * range.ColumnSpan) + c].SetMergeState(
                    r == 0 && c == 0
                        ? new CellMergeState(range.RowSpan, range.ColumnSpan, horizontalContinuation: false, verticalContinuation: false)
                        : new CellMergeState(1, 1, horizontalContinuation: c > 0, verticalContinuation: r > 0));
            }
        }
    }

    /// <summary>Unmerges the area that contains a position: every cell of it becomes a cell that is not merged, as one change. Text and format are not touched.</summary>
    /// <param name="table">The table.</param>
    /// <param name="row">The zero-based row of any position of the area.</param>
    /// <param name="column">The zero-based column of any position of the area.</param>
    /// <returns>The area that was unmerged, or <see langword="null"/> and nothing changed when no valid area contains the position.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="table"/> is <see langword="null"/>.</exception>
    internal static TableRange? ClearArea(Table table, int row, int column)
    {
        ArgumentNullException.ThrowIfNull(table);
        if (Find(table, row, column) is not { } area)
        {
            return null;
        }

        using var batch = ChangeBatch.Begin(table);
        for (int r = area.Row; r <= area.LastRow; r++)
        {
            for (int c = area.Column; c <= area.LastColumn; c++)
            {
                _ = CellAt(table, r, c)!.SetMergeState(default);
            }
        }

        return area;
    }

    // The cell at a position, or null outside the grid and where a row is shorter than the columns (a batch can leave the grid in that state for a moment).
    private static TableCell? CellAt(Table table, int row, int column)
    {
        if ((uint)row >= (uint)table.Rows.Count || (uint)column >= (uint)table.Columns.Count)
        {
            return null;
        }

        TableCellCollection cells = table.Rows[row].CellList;
        return (uint)column < (uint)cells.Count ? cells[column] : null;
    }

    private static string Number(int value)
    {
        return value.ToString(CultureInfo.InvariantCulture);
    }

    private static bool TryClaim(int[] areaOf, int columns, TableRange area, int index, out int claimedRow, out int claimedColumn)
    {
        claimedRow = -1;
        claimedColumn = -1;
        for (int r = area.Row; r <= area.LastRow; r++)
        {
            for (int c = area.Column; c <= area.LastColumn; c++)
            {
                if (areaOf[(r * columns) + c] >= 0)
                {
                    claimedRow = r;
                    claimedColumn = c;
                    return false;
                }
            }
        }

        for (int r = area.Row; r <= area.LastRow; r++)
        {
            Array.Fill(areaOf, index, (r * columns) + area.Column, area.ColumnSpan);
        }

        return true;
    }

    // Decides whether the cell at (row, column) with this state is the origin of a complete, consistent area; when it is an origin that is not, says what is wrong and where.
    private static AreaCheck CheckArea(Table table, int row, int column, CellMergeState state, out int badRow, out int badColumn)
    {
        badRow = row;
        badColumn = column;
        if (!state.IsOrigin)
        {
            return AreaCheck.NotAnOrigin;
        }

        if ((long)row + state.RowSpan > table.Rows.Count || (long)column + state.ColumnSpan > table.Columns.Count)
        {
            return AreaCheck.SpanBeyondGrid;
        }

        for (int r = row; r < row + state.RowSpan; r++)
        {
            for (int c = column; c < column + state.ColumnSpan; c++)
            {
                if (r == row && c == column)
                {
                    continue;
                }

                bool wantHorizontal = c > column;
                bool wantVertical = r > row;
                CellMergeState other = default;
                if (CellAt(table, r, c) is { } cell)
                {
                    other = cell.MergeState;
                    if (other.HorizontalContinuation == wantHorizontal && other.VerticalContinuation == wantVertical)
                    {
                        continue;
                    }
                }

                badRow = r;
                badColumn = c;

                // Flags that are a part of the wanted ones, on a cell that starts no area of its own, only lack the rest.
                bool onlyLacks = (!other.HorizontalContinuation || wantHorizontal) && (!other.VerticalContinuation || wantVertical) && !other.IsOrigin;
                return onlyLacks ? AreaCheck.MissingContinuationFlag : AreaCheck.Overlap;
            }
        }

        return AreaCheck.Valid;
    }

    private enum AreaCheck
    {
        NotAnOrigin,
        Valid,
        SpanBeyondGrid,
        MissingContinuationFlag,
        Overlap,
    }
}
