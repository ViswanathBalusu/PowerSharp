// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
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
/// The other members of spec 13 section 3.3 are added by the tasks that own them: the spans, the continuation flags and the merge origin
/// (T13.01.02), <c>Format</c> (T13.01.03) and <c>TextBody</c> (chapter 11). Until the text body is attached, the <c>a:txBody</c> element of a cell that was
/// read from a file is kept in <see cref="ModelNode.Preserved"/> and written back as it was read.
/// </para>
/// </remarks>
public sealed class TableCell : ModelNode, IGridItem
{
    private const string TextBodyElement = "txBody";
    private const string DrawingMl = "http://schemas.openxmlformats.org/drawingml/2006/main";

    private string? _cellId;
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

    /// <summary>Gets the row that owns the cell, or <see langword="null"/>.</summary>
    internal TableRow? Row => Parent as TableRow;

    /// <summary>
    /// Gets or sets the <c>a:txBody</c> element of the cell as read, one of the payloads of <see cref="ModelNode.Preserved"/>, or <see langword="null"/> when
    /// the cell keeps none. It stands in for the text body until chapter 11 attaches it. Setting it replaces the payload as one change.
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
