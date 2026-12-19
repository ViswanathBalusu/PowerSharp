// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Tables;

/// <summary>
/// A rectangle of grid positions of a <see cref="Table"/>: the origin (top-left) position and the number of rows and columns it covers (spec 13 section 3.3,
/// IR-TBL-003). It is the shape of a merged area (<c>a:tc@rowSpan</c> and <c>@gridSpan</c>, ECMA-376 Part 1 §21.1.3.16) and of the ranges that the editing
/// methods take.
/// </summary>
/// <remarks>
/// <para>
/// An immutable value. The constructor checks what does not depend on a table: the origin is not negative, the spans are at least 1, and the last row and
/// column fit in <see cref="int"/>. Whether the range lies inside a grid is checked by the method that receives it. The default value has zero spans: it
/// covers nothing and is not a valid range.
/// </para>
/// <para>
/// Rows and columns are zero-based in the logical (left-to-right) order, also in a right-to-left table.
/// </para>
/// </remarks>
public readonly record struct TableRange
{
    /// <summary>Initializes a range.</summary>
    /// <param name="row">The zero-based row of the top-left position.</param>
    /// <param name="column">The zero-based column of the top-left position.</param>
    /// <param name="rowSpan">The number of rows, at least 1.</param>
    /// <param name="columnSpan">The number of columns, at least 1.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="row"/> or <paramref name="column"/> is negative, a span is below 1, or the last row or column does not fit in <see cref="int"/>.
    /// </exception>
    public TableRange(int row, int column, int rowSpan, int columnSpan)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(row);
        ArgumentOutOfRangeException.ThrowIfNegative(column);
        ArgumentOutOfRangeException.ThrowIfLessThan(rowSpan, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(columnSpan, 1);
        if ((long)row + rowSpan > int.MaxValue)
        {
            throw new ArgumentOutOfRangeException(nameof(rowSpan), rowSpan, "The last row of the range does not fit in a 32-bit integer.");
        }

        if ((long)column + columnSpan > int.MaxValue)
        {
            throw new ArgumentOutOfRangeException(nameof(columnSpan), columnSpan, "The last column of the range does not fit in a 32-bit integer.");
        }

        Row = row;
        Column = column;
        RowSpan = rowSpan;
        ColumnSpan = columnSpan;
    }

    /// <summary>Gets the zero-based row of the top-left position.</summary>
    public int Row { get; }

    /// <summary>Gets the zero-based column of the top-left position, in the logical order.</summary>
    public int Column { get; }

    /// <summary>Gets the number of rows the range covers (<c>rowSpan</c> of a merged area).</summary>
    public int RowSpan { get; }

    /// <summary>Gets the number of columns the range covers (<c>gridSpan</c> of a merged area).</summary>
    public int ColumnSpan { get; }

    /// <summary>Gets the zero-based row of the last position the range covers.</summary>
    public int LastRow => Row + RowSpan - 1;

    /// <summary>Gets the zero-based column of the last position the range covers.</summary>
    public int LastColumn => Column + ColumnSpan - 1;

    /// <summary>Gets the number of positions the range covers.</summary>
    public long CellCount => (long)RowSpan * ColumnSpan;

    /// <summary>Deconstructs the range into its origin and spans.</summary>
    /// <param name="row">The row of the top-left position.</param>
    /// <param name="column">The column of the top-left position.</param>
    /// <param name="rowSpan">The number of rows.</param>
    /// <param name="columnSpan">The number of columns.</param>
    public void Deconstruct(out int row, out int column, out int rowSpan, out int columnSpan)
    {
        row = Row;
        column = Column;
        rowSpan = RowSpan;
        columnSpan = ColumnSpan;
    }

    /// <summary>Tells whether a grid position lies in the range.</summary>
    /// <param name="row">The zero-based row.</param>
    /// <param name="column">The zero-based column.</param>
    /// <returns><see langword="true"/> when the position is one of the positions the range covers.</returns>
    public bool Contains(int row, int column)
    {
        return row >= Row && row <= LastRow && column >= Column && column <= LastColumn;
    }

    /// <summary>Tells whether another range lies completely inside this one.</summary>
    /// <param name="other">The other range.</param>
    /// <returns><see langword="true"/> when every position of <paramref name="other"/> is in this range; a default range, which covers nothing, is never contained.</returns>
    public bool Contains(TableRange other)
    {
        return other.RowSpan > 0 && other.ColumnSpan > 0 && Contains(other.Row, other.Column) && Contains(other.LastRow, other.LastColumn);
    }

    /// <summary>Tells whether the two ranges have at least one position in common.</summary>
    /// <param name="other">The other range.</param>
    /// <returns><see langword="true"/> when they overlap; a default range, which covers nothing, overlaps nothing.</returns>
    public bool IntersectsWith(TableRange other)
    {
        return RowSpan > 0 && ColumnSpan > 0 && other.RowSpan > 0 && other.ColumnSpan > 0
            && Row <= other.LastRow && other.Row <= LastRow && Column <= other.LastColumn && other.Column <= LastColumn;
    }
}
