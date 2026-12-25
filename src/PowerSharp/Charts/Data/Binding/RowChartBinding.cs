// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;

namespace PowerSharp.Charts;

/// <summary>How typed rows are read.</summary>
public sealed record RowBindingOptions
{
    /// <summary>Gets the name of the column of the categories; the first column when <see langword="null"/>.</summary>
    public string? CategoryColumn { get; init; }

    /// <summary>Gets the names of the columns that are series; every other column when <see langword="null"/>.</summary>
    public IReadOnlyList<string>? SeriesColumns { get; init; }

    /// <summary>Gets how the series find the series of the chart.</summary>
    public ChartBindingMatch MatchSeriesBy { get; init; }

    /// <summary>Gets a value indicating whether series beyond the new data are removed.</summary>
    public bool RemoveExtraSeries { get; init; }
}

internal sealed record RowChartBinding(string[] Columns, object?[][] Rows, RowBindingOptions Options) : ChartDataBinding
{
    internal override ChartBindingMatch Match => Options.MatchSeriesBy;

    internal override bool RemovesExtraSeries => Options.RemoveExtraSeries;

    internal override ChartSourceData Read(CancellationToken cancellationToken)
    {
        return Map(Columns, Rows, Options.CategoryColumn, Options.SeriesColumns, cancellationToken);
    }

    internal static ChartSourceData Map(string[] columns, object?[][] rows, string? categoryColumn, IReadOnlyList<string>? seriesColumns, CancellationToken cancellationToken)
    {
        if (columns.Length < 2 || rows.Length == 0)
        {
            return ChartSourceData.Rejected("The data needs at least one row, a column of categories and at least one column of values.");
        }

        for (int r = 0; r < rows.Length; r++)
        {
            if (rows[r].Length != columns.Length)
            {
                return ChartSourceData.Rejected("A row does not have a value for every column.", "value", r + 1);
            }
        }

        List<string> names = [.. columns];
        int category = categoryColumn is null ? 0 : names.IndexOf(categoryColumn);
        if (category < 0)
        {
            return ChartSourceData.Rejected("No column has the name of the category column.", "categoryField");
        }

        List<int> series = seriesColumns is null
            ? [.. Enumerable.Range(0, names.Count).Where(i => i != category)]
            : [.. seriesColumns.Select(name => names.IndexOf(name))];
        if (series.Count == 0 || series.Contains(-1))
        {
            return ChartSourceData.Rejected("A series column is not one of the columns.", "seriesFields");
        }

        return ChartSourceData.Map(names, rows, category, series, ChartTextValues.Rejected, CultureInfo.InvariantCulture, 1, cancellationToken);
    }
}
