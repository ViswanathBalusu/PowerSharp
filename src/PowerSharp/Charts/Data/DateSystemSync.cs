// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Spreadsheet;

namespace PowerSharp.Charts;

/// <summary>Keeps <see cref="Chart.Date1904"/> and <see cref="ChartWorkbook.DateSystem"/> together (FR-CHM-348). Stored serials never change.</summary>
internal static class DateSystemSync
{
    /// <summary>Gets the date system of a chart.</summary>
    public static DateSystem Of(Chart chart)
    {
        return chart.Date1904 ? DateSystem.Excel1904 : DateSystem.Excel1900;
    }

    /// <summary>Lets the chart follow the workbook from now on.</summary>
    public static void Follow(ChartData data, ChartWorkbook workbook)
    {
        workbook.DateSystemChanged = system =>
        {
            if (data.ChartOrNull is { } chart && Of(chart) != system)
            {
                chart.Date1904 = system == DateSystem.Excel1904;
            }
        };
    }
}
