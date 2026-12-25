// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Spreadsheet.Calculation;

namespace PowerSharp.Spreadsheet.Import;

/// <summary>
/// Writes the caches of an imported chart from the present cells of its workbook (spec 31 FR-IMP-457). The rules of the caches are those of the charts of presentations
/// (FR-CHM-340); a reference that leads to no cells of the workbook keeps the values that were saved with the chart.
/// </summary>
internal static class ChartCacheRefresher
{
    /// <summary>Refreshes the caches. Call it inside <see cref="Workbook.Read{T}"/>.</summary>
    /// <param name="chart">The chart, which has no workbook yet.</param>
    /// <param name="workbook">The workbook that the chart comes from.</param>
    /// <returns>How many references were written.</returns>
    internal static int Refresh(Chart chart, Workbook workbook)
    {
        return ChartRefresher.Refresh(chart, workbook.Book, recalculate: false, CalculationTrigger.ChartRefresh, cancellationToken: workbook.Scope.Cancellation).ReferenceCount;
    }
}
