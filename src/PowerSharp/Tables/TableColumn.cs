// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.Primitives;
using PowerSharp.Shapes;

namespace PowerSharp.Tables;

/// <summary>
/// A column of the grid of a <see cref="Table"/> (<c>a:gridCol</c>, ECMA-376 Part 1 §21.1.3.2; spec 13 section 3.3, FR-TBL-001): its width, and a view
/// of its cells, which the rows own.
/// </summary>
/// <remarks>
/// Columns are inserted and deleted through the methods of <see cref="Table"/> only (IR-TBL-002). A column that is no longer in a table has
/// the index -1 and no cells.
/// </remarks>
public sealed class TableColumn : ModelNode, IGridItem
{
    private readonly CellView _cells;
    private Length _width;
    private uint? _columnId;
    private int _storedPosition;

    /// <summary>Initializes a detached column without an identifier.</summary>
    /// <param name="width">The width.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="width"/> is negative or above <c>ST_PositiveCoordinate</c>.</exception>
    internal TableColumn(Length width)
    {
        _width = TransformValidation.CheckPositiveCoordinate(width, nameof(width));
        _cells = new CellView(this);
    }

    /// <summary>Gets the zero-based position of the column in the logical order, or -1 when it is not in a table (spec 13 section 3.2).</summary>
    public int Index => Parent is null ? -1 : _storedPosition;

    /// <summary>
    /// Gets or sets the width (<c>a:gridCol@w</c>). Setting it does not move the table: the extent of the frame follows when the presentation is
    /// saved (FR-TBL-112).
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The width is negative or above <c>ST_PositiveCoordinate</c>; nothing changes.</exception>
    public Length Width
    {
        get => _width;
        set
        {
            _ = TransformValidation.CheckPositiveCoordinate(value, nameof(value));
            _ = ModelProperty.Set(this, ref _width, value);
        }
    }

    /// <summary>Gets the identifier that Office gave the column (<c>a16:colId@val</c> of [MS-ODRAWXML]), or <see langword="null"/> when the column has none.</summary>
    public uint? ColumnId
    {
        get => _columnId;
        internal set => ModelProperty.Set(this, ref _columnId, value);
    }

    /// <summary>
    /// Gets the cells of the column (<c>a:tc</c>), one per row of the table from top to bottom. The list is a view that follows the table; it is empty
    /// when the column is not in a table. Enumerating it while rows or columns are inserted or deleted throws <see cref="InvalidOperationException"/>.
    /// </summary>
    public IReadOnlyList<TableCell> Cells => _cells;

    /// <summary>Gets the table that holds the column, or <see langword="null"/>.</summary>
    internal Table? Table => Parent as Table;

    /// <inheritdoc/>
    int IGridItem.StoredPosition
    {
        get => _storedPosition;
        set => _storedPosition = value;
    }

    /// <inheritdoc/>
    internal override string DiagnosticName => Index is >= 0 and var index ? "TableColumn " + index.ToString(CultureInfo.InvariantCulture) : nameof(TableColumn);

    // The cell of every row at the index of the column. It holds no state, so it follows every change of the table.
    private sealed class CellView(TableColumn column) : IReadOnlyList<TableCell>
    {
        public int Count => column.Table?.Rows.Count ?? 0;

        public TableCell this[int index]
        {
            get
            {
                ArgumentOutOfRangeException.ThrowIfNegative(index);
                ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, Count);
                return column.Table!.Rows[index].Cells[column.Index];
            }
        }

        public IEnumerator<TableCell> GetEnumerator()
        {
            if (column.Table is not { } table)
            {
                yield break;
            }

            int index = column.Index;
            foreach (TableRow row in table.Rows)
            {
                if (!ReferenceEquals(column.Table, table) || column.Index != index)
                {
                    throw new InvalidOperationException("The columns of the table were changed while the cells of a column were enumerated.");
                }

                yield return row.Cells[index];
            }
        }

        IEnumerator IEnumerable.GetEnumerator()
        {
            return GetEnumerator();
        }
    }
}

/// <summary>
/// The columns of a <see cref="Table"/> in the logical (left-to-right) order (<c>a:tblGrid</c>, ECMA-376 Part 1 §21.1.3.14; spec 13 section 3.3,
/// FR-TBL-001). The list is read-only: the methods of <see cref="Table"/> insert and delete columns together with their cells (IR-TBL-002).
/// </summary>
public sealed class TableColumnCollection : ModelCollection<TableColumn>
{
    /// <summary>Initializes the empty column list of <paramref name="owner"/>.</summary>
    /// <param name="owner">The table.</param>
    internal TableColumnCollection(Table owner)
        : base(owner)
    {
    }

    /// <inheritdoc/>
    private protected override void OnInserted(int index, TableColumn item)
    {
        GridPositions.UpdateFrom(this, index);
    }

    /// <inheritdoc/>
    private protected override void OnDetached(TableColumn item)
    {
        GridPositions.UpdateFrom(this, ((IGridItem)item).StoredPosition);
    }

    /// <inheritdoc/>
    private protected override void OnMoved(int fromIndex, int toIndex, TableColumn item)
    {
        GridPositions.UpdateBetween(this, fromIndex, toIndex);
    }
}
