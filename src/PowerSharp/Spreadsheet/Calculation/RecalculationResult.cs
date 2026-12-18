// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;

namespace PowerSharp.Spreadsheet;

/// <summary>
/// What one <see cref="ChartWorkbook.Recalculate"/> call did (spec 16 section 6.12, FR-CHM-326). The result is the same for the same workbook and
/// options.
/// </summary>
/// <param name="EvaluatedCells">
/// The number of formula cells whose formulas were evaluated. The cells of a circular reference, which keep their cached values, and volatile cells
/// that keep their cached values are not counted.
/// </param>
/// <param name="ChangedCells">The number of cells whose value changed, the cells that array formulas write included.</param>
/// <param name="ErrorCells">The number of cells that the recalculation set, whose value is an error.</param>
/// <param name="ChangedCellReferences">
/// The changed cells as worksheet-qualified A1 references without <c>$</c> (<c>Sheet1!B2</c>, <c>'Q1 data'!B2</c>), in (worksheet index, row,
/// column) order; at most 1,000.
/// </param>
/// <param name="ChangedCellReferencesTruncated"><see langword="true"/> when more cells changed than <paramref name="ChangedCellReferences"/> lists.</param>
/// <param name="Cycles">The circular references found, in evaluation order; empty when there was none.</param>
/// <param name="UnsupportedFunctions">The names of the functions outside the supported set that were met (spec 16 section 6.11.9), in upper case and in ordinal order, each once.</param>
public sealed record RecalculationResult(
    int EvaluatedCells,
    int ChangedCells,
    int ErrorCells,
    IReadOnlyList<string> ChangedCellReferences,
    bool ChangedCellReferencesTruncated,
    IReadOnlyList<FormulaCycle> Cycles,
    IReadOnlyList<string> UnsupportedFunctions);

/// <summary>
/// One circular reference (spec 16 section 6.12.5, FR-CHM-321): worksheet-qualified A1 references without <c>$</c> and defined names, each of which
/// refers to the next, the last referring to the first.
/// </summary>
/// <param name="Cells">The cells and names of the cycle, starting with the one that sorts first.</param>
public sealed record FormulaCycle(IReadOnlyList<string> Cells);
