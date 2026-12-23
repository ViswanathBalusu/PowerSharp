// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Spreadsheet;
using PowerSharp.Spreadsheet.Calculation;

namespace PowerSharp.Charts;

/// <summary>Writes every cache of a chart from the cells (FR-CHM-340, spec 16 section 6.9).</summary>
internal static class ChartRefresher
{
    /// <summary>Recalculates and writes the caches, as one change of the presentation.</summary>
    /// <param name="chart">The chart.</param>
    /// <param name="workbook">Its workbook.</param>
    /// <param name="recalculate">Whether formulas are recalculated first.</param>
    /// <param name="trigger">What asks for it.</param>
    /// <param name="clearUnresolved">Whether a reference that leads to no cells loses its points.</param>
    /// <param name="cancellationToken">A token; recalculation and the caches check it at least every 4,096 cells.</param>
    /// <returns>The result.</returns>
    public static ChartRefreshResult Refresh(Chart chart, ChartWorkbook workbook, bool recalculate, CalculationTrigger trigger, bool clearUnresolved = false, CancellationToken cancellationToken = default)
    {
        ChartData data = chart.Data;
        bool recalculated = false;
        var caches = new ChartCacheWriter(chart, workbook) { ClearsUnresolved = clearUnresolved, Cancellation = cancellationToken };
        cancellationToken.ThrowIfCancellationRequested();
        data.IsRefreshing = true;
        try
        {
            // The cells of a linked workbook are read as they were saved.
            workbook.Calculation.Cancellation = cancellationToken;
            recalculated = recalculate && !workbook.IsReadOnly && workbook.Calculation.RecalculateFor(trigger);

            using var batch = ChangeBatch.Begin(data);
            foreach (ChartElement holder in ChartReferences.GetAll(chart))
            {
                caches.Write(holder);
            }

            chart.Date1904 = workbook.DateSystem == DateSystem.Excel1904;
        }
        finally
        {
            data.IsRefreshing = false;
            workbook.Calculation.Cancellation = default;
        }

        return new ChartRefreshResult(caches.Written, recalculated);
    }
}
