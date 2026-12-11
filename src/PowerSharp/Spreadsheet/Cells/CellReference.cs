// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Spreadsheet;

/// <summary>
/// One cell reference of a workbook (spec 16 section 3.15): zero-based row and column, the <c>$</c> markers of A1 notation and the worksheet
/// that qualifies it. The record does not check the grid; the readers and the parser of references do (spec 16 FR-CHM-301).
/// </summary>
/// <param name="Row">The zero-based row; the grid has the rows 0 to 1,048,575 (A1 rows 1 to 1,048,576).</param>
/// <param name="Column">The zero-based column; the grid has the columns 0 to 16,383 (A to XFD).</param>
/// <param name="RowAbsolute">Whether the row has a <c>$</c> marker.</param>
/// <param name="ColumnAbsolute">Whether the column has a <c>$</c> marker.</param>
/// <param name="Sheet">The name of the worksheet that qualifies the reference, or <see langword="null"/> when it is not qualified.</param>
public readonly record struct CellReference(int Row, int Column, bool RowAbsolute, bool ColumnAbsolute, string? Sheet);

/// <summary>A rectangular range of cells (spec 16 section 3.15) from <paramref name="Start"/> to <paramref name="End"/>, both included.</summary>
/// <param name="Start">The first cell, at the top left of the range.</param>
/// <param name="End">The last cell, at the bottom right of the range.</param>
public readonly record struct CellRange(CellReference Start, CellReference End);
