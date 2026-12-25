// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Spreadsheet;

namespace PowerSharp.Charts;

/// <summary>The texts that legends, labels and axes show for the data (spec 16 section 6.6).</summary>
internal static class LegendEntryTexts
{
    /// <summary>Gets how the numbers of a chart are formatted.</summary>
    internal static NumberFormatContext ContextOf(Chart? chart)
    {
        return NumberFormatContext.Default with { DateSystem = chart?.Date1904 is true ? DateSystem.Excel1904 : DateSystem.Excel1900 };
    }

    /// <summary>Gets the name of a category: its number where the series has no categories, and nothing where they do not reach the point.</summary>
    internal static string GetCategory(Chart? chart, ChartSeries series, int point)
    {
        ChartValues categories = series.Categories;
        if (categories.PointCount == 0)
        {
            return (point + 1).ToString(CultureInfo.InvariantCulture);
        }

        ChartValue value = categories.GetOrBlank(point);
        return value.Kind == ChartValueKind.Number
            ? NumberFormatter.Format(value.Number, NumberFormatCode.Parse(value.FormatCode ?? categories.FormatCode ?? "General"), ContextOf(chart)).Text
            : value.ToString();
    }
}
