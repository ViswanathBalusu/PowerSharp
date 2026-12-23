// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Spreadsheet;

namespace PowerSharp.Charts;

public sealed partial class ChartAxis
{
    /// <summary>
    /// Makes the axis one of dates when every category that is not blank is a number with a date format, and one of texts otherwise (FR-CHM-084). The first series on the axis with
    /// categories decides.
    /// </summary>
    /// <exception cref="InvalidOperationException">The axis is a value or series axis.</exception>
    public void SetCategoryKindAutomatically()
    {
        using var batch = ChangeBatch.Begin(this);
        SetCategoryKind(HasDates() ? AxisKind.Date : AxisKind.Category);
        AutoCategoryKind = true;
    }

    private bool HasDates()
    {
        foreach (ChartSeries series in ChartOrNull?.Series ?? [])
        {
            ChartValues categories = series.Categories;
            if (categories.Source == ChartValueSource.None || !series.Group.AxisIds.Contains(Id))
            {
                continue;
            }

            bool hasDates = false;
            foreach (ChartValue value in categories)
            {
                if (value.Kind == ChartValueKind.Blank)
                {
                    continue;
                }

                if (value.Kind != ChartValueKind.Number || !NumberFormatCode.Parse(value.FormatCode ?? categories.FormatCode ?? "General").IsDateTime)
                {
                    return false;
                }

                hasDates = true;
            }

            return hasDates;
        }

        return false;
    }
}
