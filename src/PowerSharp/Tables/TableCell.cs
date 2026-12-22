// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Threading;
using PowerSharp.Packaging.Namespaces;

namespace PowerSharp.Tables;

/// <summary>
/// The cell at one grid position of a <see cref="Table"/> (<c>a:tc</c>, ECMA-376 Part 1 §21.1.3.16; spec 13 section 3.3, FR-TBL-001). Every position of the
/// grid has its own cell, also the positions that a merged area covers.
/// </summary>
/// <remarks>
/// <para>
/// A cell is owned by its <see cref="TableRow"/>: it is inserted, moved and deleted with its row or column, never alone.
/// </para>
/// <para>
/// The spans, the continuation flags and the merge origin are what the cell declares about merging (FR-TBL-020); <see cref="Table.GetMergeArea"/> gives the
/// checked answer. A merged area changes these and nothing else of its cells: each cell keeps its own <see cref="Format"/> and text (FR-TBL-029).
/// </para>
/// <para>
/// The text of the cell is its <see cref="TextBody"/> (T13.19.01, in <c>TableCell.TextBody.cs</c>). A reader that holds no text-body mapper keeps the <c>a:txBody</c> element of a
/// cell in <see cref="ModelNode.Preserved"/> instead, and the writer puts it back as it was read.
/// </para>
/// </remarks>
public sealed partial class TableCell : ModelNode, IGridItem
{
    private const string TextBodyElement = "txBody";
    private const string DrawingMl = "http://schemas.openxmlformats.org/drawingml/2006/main";

    private string? _cellId;
    private CellMergeState _merge;
    private CellFormat? _format;
    private int _storedPosition;

    /// <summary>Initializes a detached cell without an identifier or content.</summary>
    internal TableCell()
    {
    }

    /// <summary>Gets the zero-based row of the cell, or -1 when its row is not in a table.</summary>
    public int RowIndex => Row?.Index ?? -1;

    /// <summary>Gets the zero-based column of the cell in the logical order, or -1 when the cell is not in a row.</summary>
    public int ColumnIndex => Parent is null ? -1 : _storedPosition;

    /// <summary>Gets the identifier of the cell (<c>a:tc@id</c>) as read, or <see langword="null"/> when it has none (FR-TBL-006).</summary>
    public string? CellId
    {
        get => _cellId;
        internal set => ModelProperty.Set(this, ref _cellId, value);
    }

    /// <summary>
    /// Gets the number of rows of the merged area that the cell starts (<c>a:tc@rowSpan</c>), or 1 for a cell that does not start one, including a continuation
    /// (FR-TBL-020). It is what the cell declares: <see cref="Table.GetMergeArea"/> says whether the area is complete.
    /// </summary>
    public int RowSpan => _merge.IsContinuation ? 1 : _merge.RowSpan;

    /// <summary>
    /// Gets the number of columns of the merged area that the cell starts (<c>a:tc@gridSpan</c>), or 1 for a cell that does not start one, including a
    /// continuation (FR-TBL-020).
    /// </summary>
    public int ColumnSpan => _merge.IsContinuation ? 1 : _merge.ColumnSpan;

    /// <summary>Gets a value indicating whether the cell continues a merged area from the cell to its left (<c>a:tc@hMerge</c>, FR-TBL-020).</summary>
    public bool IsHorizontalContinuation => _merge.HorizontalContinuation;

    /// <summary>Gets a value indicating whether the cell continues a merged area from the cell above (<c>a:tc@vMerge</c>, FR-TBL-020).</summary>
    public bool IsVerticalContinuation => _merge.VerticalContinuation;

    /// <summary>Gets a value indicating whether the cell is the top-left cell of a merged area: it is not a continuation and spans more than one row or column.</summary>
    public bool IsMergeOrigin => _merge.IsOrigin;

    /// <summary>
    /// Gets the cell that carries the content of the merged area that contains this cell: the origin for a continuation, and the cell itself for the origin, for a
    /// cell that is not merged, for a continuation that no complete area covers, and for a cell that is not in a table (FR-TBL-029, FR-TBL-086).
    /// </summary>
    public TableCell MergeOrigin
    {
        get
        {
            TableRow? row = Row;
            if (!_merge.IsContinuation || row?.Table is not { } table || row.Index < 0)
            {
                return this;
            }

            return MergeMap.Find(table, row.Index, ColumnIndex) is { } area ? table[area.Row, area.Column] : this;
        }
    }

    /// <summary>
    /// Gets the declared formatting of the cell (<c>a:tcPr</c>, FR-TBL-040 to FR-TBL-046). The cell owns it for its whole life: it is created the first time it is
    /// read, so a caller can always write <c>cell.Format.Fill = …</c>.
    /// </summary>
    public CellFormat Format => CellFormat.GetOrCreate(this, ref _format);

    /// <summary>Gets the formatting if it was created, without creating it; a writer uses it to leave out an empty <c>a:tcPr</c> that the file did not have.</summary>
    internal CellFormat? FormatOrNull => Volatile.Read(ref _format);

    /// <summary>Gets what the cell declares about merging.</summary>
    internal CellMergeState MergeState => _merge;

    /// <summary>Gets the row that owns the cell, or <see langword="null"/>.</summary>
    internal TableRow? Row => Parent as TableRow;

    /// <summary>
    /// Sets what the cell declares about merging as one change. A reader brings the markup of a file as it is, also when it is inconsistent; the merge areas of
    /// <see cref="MergeMap"/> are the code that keeps it consistent.
    /// </summary>
    /// <param name="state">The new state.</param>
    /// <returns><see langword="true"/> when the state changed.</returns>
    internal bool SetMergeState(CellMergeState state)
    {
        return ModelProperty.Set(this, ref _merge, state);
    }

    /// <summary>
    /// Gets or sets the <c>a:txBody</c> element of the cell as read, one of the payloads of <see cref="ModelNode.Preserved"/>, or <see langword="null"/> when
    /// the cell keeps none. It stands in for <see cref="TextBody"/> when no text-body mapper read the element; a cell whose body the model holds has none.
    /// Setting it replaces the payload as one change.
    /// </summary>
    /// <exception cref="ArgumentException">The payload is not an <c>a:txBody</c> element; nothing changes.</exception>
    internal PreservedPayload? PreservedTextBody
    {
        get
        {
            if (PreservedOrNull is { } preserved)
            {
                for (int i = 0; i < preserved.Count; i++)
                {
                    if (IsTextBody(preserved[i]))
                    {
                        return preserved[i];
                    }
                }
            }

            return null;
        }

        set
        {
            if (value is not null && !IsTextBody(value))
            {
                throw new ArgumentException("The payload is not an a:txBody element.", nameof(value));
            }

            PreservedPayload? old = PreservedTextBody;
            if (ReferenceEquals(old, value))
            {
                return;
            }

            using var batch = ChangeBatch.Begin(this);
            if (old is not null)
            {
                _ = Preserved.Remove(old);
            }

            if (value is not null)
            {
                Preserved.Add(value);
            }
        }
    }

    /// <inheritdoc/>
    int IGridItem.StoredPosition
    {
        get => _storedPosition;
        set => _storedPosition = value;
    }

    /// <inheritdoc/>
    internal override string DiagnosticName => Row is null
        ? nameof(TableCell)
        : "TableCell r" + RowIndex.ToString(CultureInfo.InvariantCulture) + "c" + ColumnIndex.ToString(CultureInfo.InvariantCulture);

    // The element in the Transitional or the Strict namespace; the payload keeps the one the file uses.
    private static bool IsTextBody(PreservedPayload payload)
    {
        return payload is { Kind: PreservedKind.Element, Format: PreservedFormat.Ooxml, NamespaceUri: { } ns }
            && string.Equals(payload.LocalName, TextBodyElement, StringComparison.Ordinal)
            && string.Equals(OoxmlNamespaces.ToTransitional(ns), DrawingMl, StringComparison.Ordinal);
    }
}

/// <summary>The cells that a <see cref="TableRow"/> owns, in the logical order of the columns. The public API exposes it as a read-only list.</summary>
internal sealed class TableCellCollection : ModelCollection<TableCell>
{
    /// <summary>Initializes the empty cell list of <paramref name="owner"/>.</summary>
    /// <param name="owner">The row.</param>
    internal TableCellCollection(TableRow owner)
        : base(owner)
    {
    }

    /// <inheritdoc/>
    private protected override void OnInserted(int index, TableCell item)
    {
        GridPositions.UpdateFrom(this, index);
    }

    /// <inheritdoc/>
    private protected override void OnDetached(TableCell item)
    {
        GridPositions.UpdateFrom(this, ((IGridItem)item).StoredPosition);
    }

    /// <inheritdoc/>
    private protected override void OnMoved(int fromIndex, int toIndex, TableCell item)
    {
        GridPositions.UpdateBetween(this, fromIndex, toIndex);
    }
}
