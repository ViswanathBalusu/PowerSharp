// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Diagnostics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Tables;

namespace PowerSharp.Formats.Pptx.Tables;

/// <summary>
/// Repairs the merge markup of a table that was read (spec 13 section 6.1 steps 2 and 3, FR-TBL-022, T13.01.07), so that every span and continuation flag of the model belongs to an area
/// of <see cref="MergeMap"/>. Step 1, one cell for each column in every row, is done by <see cref="TableReader"/> while it reads a row, because the model takes no other row.
/// </summary>
/// <remarks>
/// <para>
/// <b>Spans (PS1301).</b> The spans of every cell are clamped to the columns and rows that the grid has from the cell on. This includes the spans of a continuation cell, which Office writes
/// as the extent of the area in the other direction and which the model keeps but does not use.
/// </para>
/// <para>
/// <b>Areas (PS1302).</b> The cells are taken in row-major order. An origin takes the cells of its spans, and each of them gets exactly the flags of its place in the area; a cell whose flags
/// change loses its own spans. An origin whose area would take a cell of an earlier area becomes a single cell. An origin inside an earlier area is a covered cell and becomes a
/// continuation. A continuation cell that no area covers becomes an ordinary cell without spans. Text and format of the cells are not touched (FR-TBL-029).
/// </para>
/// <para>
/// <b>Diagnostics.</b> Every change is reported with the key of the table, so that a table gives one PS1301 and one PS1302, whose counts are the numbers of changes.
/// </para>
/// <para>
/// <b>Cost.</b> Each cell is visited once and covered once, whatever spans a damaged file declares: an area of an earlier row that overlaps the area of a later origin has a cell in the row of
/// that origin, because both are rectangles and the earlier one starts above it, so one row decides whether two areas overlap.
/// </para>
/// </remarks>
internal static class TableGridRepair
{
    /// <summary>Repairs the spans and continuation flags of a table.</summary>
    /// <param name="table">The table, with one cell for each column in every row.</param>
    /// <param name="diagnostics">The reporter of the load.</param>
    /// <param name="location">Where the table is in its part.</param>
    /// <param name="key">What identifies the table among those of the part, for the de-duplication of the diagnostics.</param>
    /// <returns><see langword="true"/> when a cell was changed.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="table"/>, <paramref name="diagnostics"/> or <paramref name="key"/> is <see langword="null"/>.</exception>
    public static bool RepairMerges(Table table, DiagnosticsReporter diagnostics, DiagnosticLocation location, string key)
    {
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(diagnostics);
        ArgumentNullException.ThrowIfNull(key);
        if (!HasMergeMarkup(table))
        {
            return false;
        }

        int rows = table.Rows.Count;
        int columns = table.Columns.Count;

        // For each position, the position of the origin that covers it plus one, so that 0 is a position that no area has taken.
        int[] origins = new int[checked(rows * columns)];
        int[] nextTaken = new int[columns];
        bool changed = false;
        for (int r = 0; r < rows; r++)
        {
            TableCellCollection cells = table.Rows[r].CellList;
            FindTaken(origins.AsSpan(r * columns, columns), nextTaken);
            for (int c = 0; c < columns; c++)
            {
                TableCell cell = cells[c];
                CellMergeState read = cell.MergeState;
                var state = new CellMergeState(int.Min(read.RowSpan, rows - r), int.Min(read.ColumnSpan, columns - c), read.HorizontalContinuation, read.VerticalContinuation);
                if (state != read)
                {
                    diagnostics.Report(DiagnosticDescriptors.GridInconsistencyRepaired, location, default, "PS1301:" + key);
                }

                CellMergeState repaired = RepairArea(origins, nextTaken, columns, r, c, state);
                if (repaired != state)
                {
                    diagnostics.Report(DiagnosticDescriptors.InvalidMergeMarkupRepaired, location, default, "PS1302:" + key);
                }

                changed |= cell.SetMergeState(repaired);
            }
        }

        return changed;
    }

    private static bool HasMergeMarkup(Table table)
    {
        foreach (TableRow row in table.Rows)
        {
            foreach (TableCell cell in row.CellList)
            {
                if (cell.MergeState != default)
                {
                    return true;
                }
            }
        }

        return false;
    }

    // For each column of a row, the first column from it on that an area of an earlier row has taken, or the number of columns.
    private static void FindTaken(ReadOnlySpan<int> origins, int[] nextTaken)
    {
        int next = origins.Length;
        for (int c = origins.Length - 1; c >= 0; c--)
        {
            if (origins[c] != 0)
            {
                next = c;
            }

            nextTaken[c] = next;
        }
    }

    // The state of a cell whose spans fit the grid, after it took the cells of its area if it starts one.
    private static CellMergeState RepairArea(int[] origins, int[] nextTaken, int columns, int row, int column, CellMergeState state)
    {
        int origin = origins[(row * columns) + column] - 1;
        if (origin >= 0)
        {
            bool horizontal = column > origin % columns;
            bool vertical = row > origin / columns;
            return state.HorizontalContinuation == horizontal && state.VerticalContinuation == vertical ? state : new CellMergeState(1, 1, horizontal, vertical);
        }

        // No area that starts further left in this row reaches this cell, so only the areas of earlier rows can be in the way.
        if (state.IsContinuation || (state.IsOrigin && nextTaken[column] < column + state.ColumnSpan))
        {
            return default;
        }

        if (state.IsOrigin)
        {
            for (int r = row; r < row + state.RowSpan; r++)
            {
                Array.Fill(origins, (row * columns) + column + 1, (r * columns) + column, state.ColumnSpan);
            }
        }

        return state;
    }
}
