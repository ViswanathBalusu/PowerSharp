// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;

namespace PowerSharp.Spreadsheet.Import;

/// <summary>The position of a cell on its worksheet.</summary>
/// <param name="Row">The zero-based row.</param>
/// <param name="Column">The zero-based column.</param>
public readonly record struct CellAddress(int Row, int Column)
{
    /// <summary>Gets the address as A1 text, for example <c>B3</c> for row 2 and column 1.</summary>
    /// <returns>The text; the numbers in brackets when the address is outside the grid of a worksheet.</returns>
    public override string ToString()
    {
        return Row is >= 0 and < SpreadsheetGrid.MaxRows && Column is >= 0 and < SpreadsheetGrid.MaxColumns
            ? CellReferenceFormatter.ColumnName(Column) + (Row + 1).ToString(CultureInfo.InvariantCulture)
            : string.Create(CultureInfo.InvariantCulture, $"[{Row},{Column}]");
    }
}

/// <summary>One cell of a workbook that was opened to be read: a copy of what the cell holds, which does not change.</summary>
/// <param name="Sheet">The name of the worksheet.</param>
/// <param name="Address">The position on the worksheet.</param>
/// <param name="Value">The value; that of a formula cell is the cached or the calculated result.</param>
/// <param name="Formula">The formula in A1 notation without the leading <c>=</c>, or <see langword="null"/> when the cell has none.</param>
/// <param name="FormattedText">The value as the number format of the cell shows it; empty for an empty cell.</param>
/// <param name="StyleIndex">The index of the cell format in the styles of the workbook; 0 is the default format.</param>
public readonly record struct WorkbookCell(string Sheet, CellAddress Address, CellValue Value, string? Formula, string FormattedText, int StyleIndex)
{
    /// <summary>Gets the address as A1 text, for example <c>B3</c>.</summary>
    public string Name => Address.ToString();
}
