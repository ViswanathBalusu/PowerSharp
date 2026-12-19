// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Formats.Pptx.Shapes;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Shapes;

namespace PowerSharp.Tables;

/// <summary>
/// A table: a graphic frame whose content is an <c>a:tbl</c> (ECMA-376 Part 1 §21.1.3.13; spec 13 sections 3.2 and 3.3, IR-TBL-001). It holds the grid of columns,
/// rows and cells, the option flags, and the fill and effects of the table as a whole.
/// </summary>
/// <remarks>
/// <para>
/// The grid is always complete: every row has exactly one cell per column (FR-TBL-001). Rows and columns are therefore read-only lists, and only the methods of
/// the table change their number (IR-TBL-002). Row and column indexes are zero-based in the logical (left-to-right) order, also in a right-to-left
/// table. A table that PowerSharp creates has at least one row and one column; a file can hold a table without any.
/// </para>
/// <para>
/// The table owns its columns and rows, and each row owns its cells. The content that <see cref="ModelNode.Preserved"/> of the table keeps is that of the graphic
/// frame, as for every other shape; columns, rows and cells keep their own.
/// </para>
/// <para>
/// The other members of spec 13 section 3.3 are added by the tasks that own them: <c>Style</c> (T13.01.08), the structural edits and the text helpers
/// (S13.05, S13.06) and the effective formats (S13.04). <see cref="GetMergeArea"/> answers for the merged areas (T13.01.02, <c>Table.Merge.cs</c>). <c>ShapeCollection.AddTable</c> and <c>InsertTable</c> create tables (T13.05.01).
/// </para>
/// </remarks>
public sealed partial class Table : GraphicFrame
{
    private TableOptions _options;
    private Fill? _background;
    private EffectProperties? _effects;

    /// <summary>
    /// Initializes a detached table without columns and rows. A reader attaches the columns first and then each row with its cells; a row whose number of cells is not
    /// the number of columns is refused.
    /// </summary>
    /// <param name="graphicDataUri">The <c>a:graphicData@uri</c> as read; the Strict form of the table URI is kept.</param>
    /// <exception cref="ArgumentNullException"><paramref name="graphicDataUri"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="graphicDataUri"/> is empty.</exception>
    internal Table(string graphicDataUri = GraphicDataUriTable.TableUri)
        : base(graphicDataUri)
    {
        Columns = new TableColumnCollection(this);
        Rows = new TableRowCollection(this);
    }

    /// <summary>
    /// Initializes a detached table with an empty cell at every grid position, every option off and no fill, effects or identifiers. Like a table that PowerPoint makes,
    /// it has the lock <c>noGrp</c> (SR-TBL-040).
    /// </summary>
    /// <param name="columnWidths">The width of each column, at least one.</param>
    /// <param name="rowHeights">The declared minimum height of each row, at least one.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">An argument is empty.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A width or height is negative or above <c>ST_PositiveCoordinate</c>.</exception>
    internal Table(IReadOnlyList<Length> columnWidths, IReadOnlyList<Length> rowHeights)
        : this()
    {
        ArgumentNullException.ThrowIfNull(columnWidths);
        ArgumentNullException.ThrowIfNull(rowHeights);
        if (columnWidths.Count == 0)
        {
            throw new ArgumentException("A table has at least one column.", nameof(columnWidths));
        }

        if (rowHeights.Count == 0)
        {
            throw new ArgumentException("A table has at least one row.", nameof(rowHeights));
        }

        for (int i = 0; i < columnWidths.Count; i++)
        {
            Columns.AttachLastForRead(new TableColumn(columnWidths[i]));
        }

        for (int i = 0; i < rowHeights.Count; i++)
        {
            Rows.AttachLastForRead(new TableRow(rowHeights[i], columnWidths.Count));
        }

        Locks = ShapeLockFlags.Grouping;
    }

    /// <summary>Gets <see cref="ShapeKind.Table"/>.</summary>
    public override ShapeKind Kind => ShapeKind.Table;

    /// <summary>Gets the columns of the grid in the logical (left-to-right) order (<c>a:tblGrid/a:gridCol</c>).</summary>
    public TableColumnCollection Columns { get; }

    /// <summary>Gets the rows from top to bottom (<c>a:tr</c>).</summary>
    public TableRowCollection Rows { get; }

    /// <summary>Gets the cell at a grid position (<c>a:tc</c>), also when a merged area covers the position (IR-TBL-007).</summary>
    /// <param name="row">The zero-based row.</param>
    /// <param name="column">The zero-based column in the logical order.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="row"/> or <paramref name="column"/> is outside the grid.</exception>
    public TableCell this[int row, int column]
    {
        get
        {
            ArgumentOutOfRangeException.ThrowIfNegative(row);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(row, Rows.Count);
            ArgumentOutOfRangeException.ThrowIfNegative(column);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(column, Columns.Count);
            return Rows[row].CellList[column];
        }
    }

    /// <summary>
    /// Gets or sets the option flags (<c>a:tblPr@firstRow</c>, <c>@firstCol</c>, <c>@lastRow</c>, <c>@lastCol</c>, <c>@bandRow</c>, <c>@bandCol</c> and
    /// <c>@rtl</c>, FR-TBL-002). Setting several flags at once is one change.
    /// </summary>
    public TableOptions Options
    {
        get => _options;
        set => ModelProperty.Set(this, ref _options, value);
    }

    /// <summary>
    /// Gets or sets the fill painted behind all cells (the fill of <c>a:tblPr</c>, FR-TBL-003), or <see langword="null"/> when the table declares none and the
    /// background comes from its style. <see cref="Fill.None"/> is a declared <c>a:noFill</c> and is distinct from <see langword="null"/>.
    /// </summary>
    public Fill? Background
    {
        get => _background;
        set => ModelProperty.Set(this, ref _background, value);
    }

    /// <summary>
    /// Gets or sets the effects of the table as a whole (the effects of <c>a:tblPr</c>, FR-TBL-003), or <see langword="null"/> when the table declares none and they
    /// come from its style.
    /// </summary>
    public EffectProperties? Effects
    {
        get => _effects;
        set => ModelProperty.Set(this, ref _effects, value);
    }

    /// <inheritdoc/>
    /// <remarks>
    /// The anchors of the preserved content of a shape count the children of its <c>p:graphicFrame</c>; the columns and rows are inside one of them, so a change
    /// of the grid must not shift the anchors.
    /// </remarks>
    internal override int PreservedChildBase(object collection)
    {
        return -1;
    }
}
