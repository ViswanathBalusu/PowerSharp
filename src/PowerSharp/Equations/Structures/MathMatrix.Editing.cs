// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.RichText;

namespace PowerSharp.Equations;

/// <summary>Editing of the grid of a matrix: rows and columns are inserted and removed (spec 19 section 3.3, FR-MTH-070, FR-MTH-010).</summary>
public sealed partial class MathMatrix
{
    /// <summary>
    /// Inserts a row of empty cells at <paramref name="index"/>; the rows from that position on move one step back. The grid stays
    /// rectangular and the column properties are untouched (FR-MTH-070). The call records one change.
    /// </summary>
    /// <param name="index">The position of the new row, from 0 to <see cref="RowCount"/> inclusive.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is negative or greater than <see cref="RowCount"/>.</exception>
    /// <exception cref="InvalidOperationException">The matrix would have more than 10,000 cells (<c>Math.MaxMatrixCells</c>); nothing changes.</exception>
    public void InsertRow(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(index, _rowCount);
        ThrowIfTooManyCells(_rowCount + 1, _columnCount);
        var cells = new MathArgument[_columnCount];
        for (int i = 0; i < cells.Length; i++)
        {
            cells[i] = new MathArgument();
        }

        TextBody.MarkLayoutDirty(this);
        using var batch = ChangeBatch.Begin(this);
        _cells.AttachRangeAt(index * _columnCount, cells);
        _rowCount++;
    }

    /// <summary>
    /// Removes the row at <paramref name="index"/> with its cells; the cells are detached and keep their nodes. The rows after it move
    /// one step forward. The call records one change.
    /// </summary>
    /// <param name="index">The position of the row.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is negative or not less than <see cref="RowCount"/>.</exception>
    /// <exception cref="InvalidOperationException">The matrix has only one row, which it keeps (FR-MTH-070). Nothing changes.</exception>
    public void RemoveRowAt(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, _rowCount);
        if (_rowCount == 1)
        {
            throw new InvalidOperationException("A matrix keeps at least one row; the last cannot be removed.");
        }

        TextBody.MarkLayoutDirty(this);
        using var batch = ChangeBatch.Begin(this);
        for (int column = _columnCount - 1; column >= 0; column--)
        {
            _ = _cells.DetachAt((index * _columnCount) + column);
        }

        _rowCount--;
    }

    /// <summary>
    /// Inserts a column of empty cells at <paramref name="index"/>; the columns from that position on move one step back together
    /// with their declared alignments (FR-MTH-070). The new column declares no alignment, so it is centered. The call records one change.
    /// </summary>
    /// <param name="index">The position of the new column, from 0 to <see cref="ColumnCount"/> inclusive.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is negative or greater than <see cref="ColumnCount"/>.</exception>
    /// <exception cref="InvalidOperationException">The matrix would have more than 10,000 cells (<c>Math.MaxMatrixCells</c>); nothing changes.</exception>
    public void InsertColumn(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(index, _columnCount);
        ThrowIfTooManyCells(_rowCount, _columnCount + 1);
        TextBody.MarkLayoutDirty(this);
        using var batch = ChangeBatch.Begin(this);

        // From the last row up, so that the positions of the rows above are still those of the old layout.
        for (int row = _rowCount - 1; row >= 0; row--)
        {
            _cells.AttachAt((row * _columnCount) + index, new MathArgument());
        }

        _columnAlignments.Insert(index, null);
        _columnCount++;
    }

    /// <summary>
    /// Removes the column at <paramref name="index"/> with its cells and its declared alignment; the cells are detached and keep their
    /// nodes. The columns after it move one step forward together with their alignments. The call records one change.
    /// </summary>
    /// <param name="index">The position of the column.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is negative or not less than <see cref="ColumnCount"/>.</exception>
    /// <exception cref="InvalidOperationException">The matrix has only one column, which it keeps (FR-MTH-070). Nothing changes.</exception>
    public void RemoveColumnAt(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, _columnCount);
        if (_columnCount == 1)
        {
            throw new InvalidOperationException("A matrix keeps at least one column; the last cannot be removed.");
        }

        TextBody.MarkLayoutDirty(this);
        using var batch = ChangeBatch.Begin(this);
        for (int row = _rowCount - 1; row >= 0; row--)
        {
            _ = _cells.DetachAt((row * _columnCount) + index);
        }

        _columnAlignments.RemoveAt(index);
        _columnCount--;
    }

    private static void ThrowIfTooManyCells(int rows, int columns)
    {
        if ((long)rows * columns > MaximumCells)
        {
            throw new InvalidOperationException(
                "A matrix has at most " + MaximumCells + " cells (Math.MaxMatrixCells); " + rows + " rows of " + columns + " columns is more.");
        }
    }
}
