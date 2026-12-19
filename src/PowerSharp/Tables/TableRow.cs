// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.Primitives;
using PowerSharp.Shapes;

namespace PowerSharp.Tables;

/// <summary>
/// A row of a <see cref="Table"/> (<c>a:tr</c>, ECMA-376 Part 1 §21.1.3.18; spec 13 section 3.3, FR-TBL-001): its declared minimum height and the cells it
/// owns, one per grid column.
/// </summary>
/// <remarks>
/// Rows are inserted and deleted through the methods of <see cref="Table"/> only (IR-TBL-002). A row that is no longer in a table keeps its
/// cells and has the index -1.
/// </remarks>
public sealed class TableRow : ModelNode, IGridItem
{
    private readonly TableCellCollection _cells;
    private Length _height;
    private uint? _rowId;
    private int _storedPosition;

    /// <summary>
    /// Initializes a detached row without an identifier. A reader that knows the cells of a row only one by one starts with no cells and attaches them to
    /// <see cref="CellList"/> before it attaches the row.
    /// </summary>
    /// <param name="height">The declared minimum height.</param>
    /// <param name="cellCount">The number of new, empty cells.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="height"/> is negative or above <c>ST_PositiveCoordinate</c>, or <paramref name="cellCount"/> is negative.
    /// </exception>
    internal TableRow(Length height, int cellCount = 0)
    {
        _height = TransformValidation.CheckPositiveCoordinate(height, nameof(height));
        ArgumentOutOfRangeException.ThrowIfNegative(cellCount);
        _cells = new TableCellCollection(this);
        for (int i = 0; i < cellCount; i++)
        {
            _cells.AttachLastForRead(new TableCell());
        }
    }

    /// <summary>Gets the zero-based position of the row in the table, or -1 when it is not in a table (spec 13 section 3.2).</summary>
    public int Index => Parent is null ? -1 : _storedPosition;

    /// <summary>
    /// Gets or sets the declared minimum height (<c>a:tr@h</c>). The row is drawn higher when its content needs it (spec 13 section 6.9). Setting it does
    /// not move the table: the extent of the frame follows when the presentation is saved (FR-TBL-112).
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The height is negative or above <c>ST_PositiveCoordinate</c>; nothing changes.</exception>
    public Length Height
    {
        get => _height;
        set
        {
            _ = TransformValidation.CheckPositiveCoordinate(value, nameof(value));
            _ = ModelProperty.Set(this, ref _height, value);
        }
    }

    /// <summary>Gets the identifier that Office gave the row (<c>a16:rowId@val</c> of [MS-ODRAWXML]), or <see langword="null"/> when the row has none.</summary>
    public uint? RowId
    {
        get => _rowId;
        internal set => ModelProperty.Set(this, ref _rowId, value);
    }

    /// <summary>
    /// Gets the cells of the row (<c>a:tc</c>) in the logical (left-to-right) order, one per column of the table. The list follows the table; it is
    /// read-only, as cells come and go with rows and columns.
    /// </summary>
    public IReadOnlyList<TableCell> Cells => _cells;

    /// <summary>
    /// Gets the cells as the collection that owns them, for the readers and the structural edits of <see cref="Table"/>. The number of cells of a row in a
    /// table changes only together with the number of columns and the cells of every other row, inside one <see cref="ChangeBatch"/>.
    /// </summary>
    internal TableCellCollection CellList => _cells;

    /// <summary>Gets the table that holds the row, or <see langword="null"/>.</summary>
    internal Table? Table => Parent as Table;

    /// <inheritdoc/>
    int IGridItem.StoredPosition
    {
        get => _storedPosition;
        set => _storedPosition = value;
    }

    /// <inheritdoc/>
    internal override string DiagnosticName => Index is >= 0 and var index ? "TableRow " + index.ToString(CultureInfo.InvariantCulture) : nameof(TableRow);
}

/// <summary>
/// The rows of a <see cref="Table"/> from top to bottom (<c>a:tr</c>, ECMA-376 Part 1 §21.1.3.18; spec 13 section 3.3, FR-TBL-001). The list is read-only: the
/// methods of <see cref="Table"/> insert and delete rows (IR-TBL-002).
/// </summary>
public sealed class TableRowCollection : ModelCollection<TableRow>
{
    private readonly Table _table;

    /// <summary>Initializes the empty row list of <paramref name="owner"/>.</summary>
    /// <param name="owner">The table.</param>
    internal TableRowCollection(Table owner)
        : base(owner)
    {
        _table = owner;
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Refuses a row that does not have exactly one cell per column, so that no path breaks the grid (spec 13 section 3.2). An undo puts a row back at a
    /// moment when the columns of the same change may not be back yet, and ends at a state that was complete, so it is not checked.
    /// </remarks>
    /// <exception cref="InvalidOperationException">The row has another number of cells than the table has columns; nothing changes.</exception>
    private protected override void OnAttaching(TableRow item)
    {
        if (!IsUndoing && item.CellList.Count != _table.Columns.Count)
        {
            throw new InvalidOperationException(
                "Cannot put a row of " + item.CellList.Count.ToString(CultureInfo.InvariantCulture) + " cells into a table of "
                + _table.Columns.Count.ToString(CultureInfo.InvariantCulture) + " columns: every row has one cell per column.");
        }
    }

    /// <inheritdoc/>
    private protected override void OnInserted(int index, TableRow item)
    {
        GridPositions.UpdateFrom(this, index);
    }

    /// <inheritdoc/>
    private protected override void OnDetached(TableRow item)
    {
        GridPositions.UpdateFrom(this, ((IGridItem)item).StoredPosition);
    }

    /// <inheritdoc/>
    private protected override void OnMoved(int fromIndex, int toIndex, TableRow item)
    {
        GridPositions.UpdateBetween(this, fromIndex, toIndex);
    }
}
