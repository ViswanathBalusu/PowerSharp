// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Rendering.Tables;

/// <summary>What the layout of a table uses besides the table.</summary>
public sealed record TableLayoutOptions
{
    /// <summary>Gets the default options.</summary>
    public static TableLayoutOptions Default { get; } = new();

    /// <summary>Gets the fonts, or <see langword="null"/> for those that the presentation was loaded with (<see cref="LoadOptions.Fonts"/>).</summary>
    public IFontProvider? Fonts { get; init; }

    /// <summary>Gets where diagnostics go, for example PS1304.</summary>
    public DiagnosticsOptions Diagnostics { get; init; } = DiagnosticsOptions.Default;
}

/// <summary>
/// The sizes of a table as it is drawn (spec 13 section 6.9, FR-TBL-130 to FR-TBL-135). Offsets are from the top left corner of the table; every list has
/// one entry for each column or row, in the logical order. In a right-to-left table column 0 has the largest offset.
/// </summary>
/// <param name="ColumnOffsets">The left side of every column.</param>
/// <param name="RowOffsets">The top of every row.</param>
/// <param name="ColumnWidths">The widths: those of the grid, but at least the margins of the cells and 2 points.</param>
/// <param name="EffectiveRowHeights">The heights of the rows with the growth that their content causes.</param>
/// <param name="Size">The size of the table, which can differ from that of its frame.</param>
/// <param name="Cells">The cells that are shown, in row-major order: a merged area has one entry.</param>
public sealed record TableLayout(
    IReadOnlyList<Length> ColumnOffsets,
    IReadOnlyList<Length> RowOffsets,
    IReadOnlyList<Length> ColumnWidths,
    IReadOnlyList<Length> EffectiveRowHeights,
    Size2D Size,
    IReadOnlyList<CellLayout> Cells)
{
    /// <summary>Gets the cell or merged area at a position of the grid.</summary>
    /// <param name="row">The zero-based row.</param>
    /// <param name="column">The zero-based column.</param>
    /// <returns>The entry of <see cref="Cells"/> that covers the position.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The position is outside of the grid.</exception>
    public CellLayout GetCell(int row, int column)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(row);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(row, RowOffsets.Count);
        ArgumentOutOfRangeException.ThrowIfNegative(column);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(column, ColumnOffsets.Count);
        foreach (CellLayout cell in Cells)
        {
            if (row >= cell.Row && row < cell.Row + cell.RowSpan && column >= cell.Column && column < cell.Column + cell.ColumnSpan)
            {
                return cell;
            }
        }

        throw new ArgumentOutOfRangeException(nameof(row), row, "No cell of the layout covers the position.");
    }
}

/// <summary>The place of a cell or merged area, from the top left corner of the table.</summary>
/// <param name="Row">The zero-based row.</param>
/// <param name="Column">The zero-based column.</param>
/// <param name="RowSpan">The number of rows.</param>
/// <param name="ColumnSpan">The number of columns.</param>
/// <param name="Bounds">The cell between the grid lines.</param>
/// <param name="TextBounds">The box around the lines of the text. Vertical text and glyphs that are wider than the cell can reach beyond <paramref name="Bounds"/>.</param>
/// <param name="MinimalHeight">The height that the text and the margins need. Vertical text needs 2 points, as it wraps to the height of the cell.</param>
/// <param name="Overflows">Whether the text does not fit between the margins.</param>
public sealed record CellLayout(int Row, int Column, int RowSpan, int ColumnSpan, Rect2D Bounds, Rect2D TextBounds, Length MinimalHeight, bool Overflows);
