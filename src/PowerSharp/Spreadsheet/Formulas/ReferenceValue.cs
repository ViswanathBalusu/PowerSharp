// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Spreadsheet.Formulas;

/// <summary>
/// A rectangle of one worksheet, as zero-based inclusive bounds: one area of a <see cref="ReferenceValue"/> (spec 16 section 6.11.10). Whole
/// columns and whole rows keep the full height or width of the grid, and <see cref="ClipToUsedRange"/> limits them for evaluation (FR-CHM-301).
/// </summary>
/// <param name="Sheet">The worksheet.</param>
/// <param name="FirstRow">The first row.</param>
/// <param name="FirstColumn">The first column.</param>
/// <param name="LastRow">The last row; before <paramref name="FirstRow"/> when the block holds no cell.</param>
/// <param name="LastColumn">The last column; before <paramref name="FirstColumn"/> when the block holds no cell.</param>
internal readonly record struct ReferenceBlock(Worksheet Sheet, int FirstRow, int FirstColumn, int LastRow, int LastColumn)
{
    /// <summary>Gets a value that tells whether the block runs from the first row to the last row of the grid, as whole columns do.</summary>
    internal bool IsWholeHeight => FirstRow == 0 && LastRow == SpreadsheetGrid.MaxRows - 1;

    /// <summary>Gets a value that tells whether the block runs from the first column to the last column of the grid, as whole rows do.</summary>
    internal bool IsWholeWidth => FirstColumn == 0 && LastColumn == SpreadsheetGrid.MaxColumns - 1;

    /// <summary>Gets a value that tells whether the block holds no cell.</summary>
    internal bool IsEmpty => LastRow < FirstRow || LastColumn < FirstColumn;

    /// <summary>Gets the number of cells of the block.</summary>
    internal long CellCount => IsEmpty ? 0L : (long)(LastRow - FirstRow + 1) * (LastColumn - FirstColumn + 1);

    /// <summary>
    /// Limits a block of whole columns or whole rows (and the whole grid) to the used range of its worksheet, which is how evaluation and the data
    /// of a chart read them; any other block is returned as it is. A worksheet without cells leaves an empty block.
    /// </summary>
    /// <returns>The block that evaluation reads.</returns>
    internal ReferenceBlock ClipToUsedRange()
    {
        if (!IsWholeHeight && !IsWholeWidth)
        {
            return this;
        }

        if (!Sheet.Store.TryGetBounds(out int firstRow, out int firstColumn, out int lastRow, out int lastColumn))
        {
            return this with { LastRow = FirstRow - 1 };
        }

        return this with
        {
            FirstRow = Math.Max(FirstRow, firstRow),
            FirstColumn = Math.Max(FirstColumn, firstColumn),
            LastRow = Math.Min(LastRow, lastRow),
            LastColumn = Math.Min(LastColumn, lastColumn),
        };
    }
}

/// <summary>One cell of a reference: the worksheet, the zero-based row and the zero-based column.</summary>
/// <param name="Sheet">The worksheet.</param>
/// <param name="Row">The zero-based row.</param>
/// <param name="Column">The zero-based column.</param>
internal readonly record struct ReferenceCell(Worksheet Sheet, int Row, int Column)
{
    /// <summary>Gets the handle on the cell.</summary>
    internal Cell Cell => Sheet[Row, Column];
}

/// <summary>
/// A reference into another workbook, as the formula wrote it (<c>[1]Sheet1!A1:B2</c>, <c>[1]!Name</c>): what the external-link resolver of
/// T16.23.06 reads the cached values of the external-link part by.
/// </summary>
/// <param name="WorkbookIndex">The one-based position in <c>x:externalReferences</c>.</param>
/// <param name="FirstSheet">The worksheet, or the first worksheet of a three-dimensional reference; <see langword="null"/> for a name of the workbook.</param>
/// <param name="LastSheet">The last worksheet of a three-dimensional reference, or <see langword="null"/>.</param>
/// <param name="Name">The defined name of <c>[1]!Name</c>, or <see langword="null"/> for a reference to cells.</param>
/// <param name="Areas">The rectangles on the worksheet, normalized to the top left and the bottom right corner; empty for a name.</param>
internal sealed record ExternalReference(int WorkbookIndex, string? FirstSheet, string? LastSheet, string? Name, IReadOnlyList<GridRange> Areas);

/// <summary>What a <see cref="ReferenceValue"/> holds.</summary>
internal enum ReferenceValueKind : byte
{
    /// <summary>One or more rectangles of the workbook: <see cref="ReferenceValue.Blocks"/>.</summary>
    Blocks = 0,

    /// <summary>A reference error such as <c>#REF!</c> or <c>#NULL!</c>: <see cref="ReferenceValue.Error"/>.</summary>
    Error,

    /// <summary>A reference into another workbook, which the external-link resolver reads: <see cref="ReferenceValue.External"/>.</summary>
    External,
}

/// <summary>
/// What a reference of a formula or of a chart resolves to (FR-CHM-301, spec 16 section 6.11.10): the rectangles it covers in the order of the
/// reference (a multi-area reference lists its areas as written, a three-dimensional one lists its worksheets in workbook order), or the error that
/// the reference gives, or a reference into another workbook. The value is immutable.
/// </summary>
internal sealed class ReferenceValue
{
    private static readonly ReferenceBlock[] s_noBlocks = [];

    private ReferenceValue(ReferenceValueKind kind, IReadOnlyList<ReferenceBlock> blocks, CellError error, ExternalReference? external)
    {
        Kind = kind;
        Blocks = blocks;
        Error = error;
        External = external;
    }

    /// <summary>Gets what the value holds.</summary>
    internal ReferenceValueKind Kind { get; }

    /// <summary>Gets the rectangles in order; empty unless <see cref="Kind"/> is <see cref="ReferenceValueKind.Blocks"/>.</summary>
    internal IReadOnlyList<ReferenceBlock> Blocks { get; }

    /// <summary>Gets the error of a <see cref="ReferenceValueKind.Error"/>; <see cref="CellError.Null"/> for the other kinds.</summary>
    internal CellError Error { get; }

    /// <summary>Gets the reference of a <see cref="ReferenceValueKind.External"/>, or <see langword="null"/>.</summary>
    internal ExternalReference? External { get; }

    /// <summary>Gets a value that tells whether the rectangles are on more than one worksheet, as a three-dimensional reference is.</summary>
    internal bool SpansWorksheets
    {
        get
        {
            for (int i = 1; i < Blocks.Count; i++)
            {
                if (!ReferenceEquals(Blocks[i].Sheet, Blocks[0].Sheet))
                {
                    return true;
                }
            }

            return false;
        }
    }

    internal static ReferenceValue ForBlocks(IReadOnlyList<ReferenceBlock> blocks)
    {
        ArgumentNullException.ThrowIfNull(blocks);
        return new ReferenceValue(ReferenceValueKind.Blocks, blocks, CellError.Null, null);
    }

    internal static ReferenceValue ForError(CellError error)
    {
        return new ReferenceValue(ReferenceValueKind.Error, s_noBlocks, error, null);
    }

    internal static ReferenceValue ForExternal(ExternalReference external)
    {
        ArgumentNullException.ThrowIfNull(external);
        return new ReferenceValue(ReferenceValueKind.External, s_noBlocks, CellError.Null, external);
    }

    /// <summary>Counts the cells that the reference covers.</summary>
    /// <param name="clipToUsedRange">Whether whole rows and whole columns count only the part inside the used range of their worksheet, as evaluation reads them.</param>
    /// <returns>The number of cells; 0 for an error or a reference into another workbook. A cell that two areas of a union share counts twice.</returns>
    internal long GetCellCount(bool clipToUsedRange)
    {
        long total = 0;
        foreach (ReferenceBlock block in Blocks)
        {
            total += (clipToUsedRange ? block.ClipToUsedRange() : block).CellCount;
        }

        return total;
    }

    /// <summary>
    /// Lists the cells in the order of the areas and, inside an area, row by row from the left (so that a one-column area reads top to bottom and a
    /// one-row area left to right, spec 16 section 6.11.10). Nothing is allocated for the cells that are not asked for, so the caller checks
    /// <see cref="GetCellCount"/> against <c>ChartWorkbookOptions.MaxCells</c> first.
    /// </summary>
    /// <param name="clipToUsedRange">Whether whole rows and whole columns give only the part inside the used range of their worksheet.</param>
    /// <param name="skipHidden">Whether the cells of hidden rows and hidden columns are left out.</param>
    /// <returns>The cells; none for an error or a reference into another workbook.</returns>
    internal IEnumerable<ReferenceCell> EnumerateCells(bool clipToUsedRange, bool skipHidden = false)
    {
        foreach (ReferenceBlock listed in Blocks)
        {
            ReferenceBlock block = clipToUsedRange ? listed.ClipToUsedRange() : listed;
            if (block.IsEmpty)
            {
                continue;
            }

            for (int row = block.FirstRow; row <= block.LastRow; row++)
            {
                if (skipHidden && block.Sheet.IsRowHidden(row))
                {
                    continue;
                }

                for (int column = block.FirstColumn; column <= block.LastColumn; column++)
                {
                    if (!skipHidden || !block.Sheet.IsColumnHidden(column))
                    {
                        yield return new ReferenceCell(block.Sheet, row, column);
                    }
                }
            }
        }
    }
}
