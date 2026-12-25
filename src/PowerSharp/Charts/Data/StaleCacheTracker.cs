// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Spreadsheet;
using PowerSharp.Spreadsheet.Formulas;

namespace PowerSharp.Charts;

/// <summary>Marks the caches whose cells were changed outside of the data API (FR-CHM-065, FR-CHM-342).</summary>
internal static class StaleCacheTracker
{
    /// <summary>Marks the references of a chart.</summary>
    /// <param name="chart">The chart.</param>
    /// <param name="workbook">Its workbook.</param>
    /// <param name="sheet">The worksheet of a changed cell, or <see langword="null"/> when every reference is stale.</param>
    /// <param name="row">The row of the cell.</param>
    /// <param name="column">The column of the cell.</param>
    /// <returns><see langword="true"/> when a reference covers the change.</returns>
    public static bool Mark(Chart chart, ChartWorkbook workbook, Worksheet? sheet, int row, int column)
    {
        var caches = new ChartCacheWriter(chart, workbook);
        bool isStale = false;
        foreach (ChartElement holder in ChartReferences.GetAll(chart))
        {
            if (ChartReferences.GetFormula(holder) is not { } formula || (sheet is not null && !Covers(caches, formula, sheet, row, column)))
            {
                continue;
            }

            isStale = true;
            if (holder is ChartValues values)
            {
                values.MarkCacheStale();
            }
        }

        return isStale;
    }

    /// <summary>Tells whether a reference leads to a cell.</summary>
    /// <param name="caches">Resolves the reference.</param>
    /// <param name="formula">The reference.</param>
    /// <param name="sheet">The worksheet of the cell.</param>
    /// <param name="row">The zero-based row.</param>
    /// <param name="column">The zero-based column.</param>
    /// <returns><see langword="true"/> when the cell is one of those that the reference names.</returns>
    internal static bool Covers(ChartCacheWriter caches, string formula, Worksheet sheet, int row, int column)
    {
        return caches.TryResolveWhole(formula, out IReadOnlyList<ReferenceBlock>? blocks)
            && blocks.Any(block => ReferenceEquals(block.Sheet, sheet) && row >= block.FirstRow && row <= block.LastRow && column >= block.FirstColumn && column <= block.LastColumn);
    }
}
