// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using PowerSharp.Spreadsheet;

namespace PowerSharp.Benchmarks.Charts;

/// <summary>Full recalculation of 10,000 formulas, and incremental recalculation after one edit with 100 dependants (NFR-CHM-004).</summary>
public static class RecalculationBenchmarks
{
    /// <summary>Measures.</summary>
    /// <returns>Milliseconds of the full and of the incremental recalculation.</returns>
    public static (double Full, double Incremental) Measure()
    {
        (Presentation deck, ChartWorkbook workbook, Worksheet sheet) = Create();
        using Presentation presentation = deck;
        double full = ChartBenchmarkDecks.Median(3, () => _ = workbook.Recalculate(new RecalculationOptions { Full = true }));
        double value = 1;
        double incremental = ChartBenchmarkDecks.Median(5, () =>
        {
            sheet[0, 3].SetValue(++value);
            _ = workbook.Recalculate();
        });
        return (full, incremental);
    }

    /// <summary>Builds a workbook with 10,000 formulas, of which 100 depend on the cell D1.</summary>
    /// <returns>The deck that owns the workbook, the workbook and the sheet with the formulas.</returns>
    public static (Presentation Presentation, ChartWorkbook Workbook, Worksheet Sheet) Create()
    {
        Presentation presentation = ChartBenchmarkDecks.Create(1, 1, 2);
        ChartWorkbook workbook = ChartBenchmarkDecks.ChartOf(presentation).Data.GetWorkbook();
        Worksheet sheet = workbook.AddWorksheet("Bench");
        for (int row = 0; row < 10_000; row++)
        {
            sheet[row, 0].SetValue(row);
            string a = "A" + (row + 1).ToString(CultureInfo.InvariantCulture);
            sheet[row, 1].SetFormula(row < 100 ? "$D$1+" + a : "SUM(" + a + ",1)*2");
        }

        sheet[0, 3].SetValue(1);
        return (presentation, workbook, sheet);
    }
}
