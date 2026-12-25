// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Data;
using System.Threading;

namespace PowerSharp.Charts;

/// <summary>How a <see cref="DataTable"/> is read.</summary>
public sealed record TableBindingOptions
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

/// <summary>Only the columns, the rows and the values of the table are used, which trimming keeps.</summary>
internal sealed record DataTableChartBinding(DataTable Table, TableBindingOptions Options) : ChartDataBinding
{
    internal override ChartBindingMatch Match => Options.MatchSeriesBy;

    internal override bool RemovesExtraSeries => Options.RemoveExtraSeries;

    internal override ChartSourceData Read(CancellationToken cancellationToken)
    {
        string[] columns = new string[Table.Columns.Count];
        for (int c = 0; c < columns.Length; c++)
        {
            columns[c] = Table.Columns[c].ColumnName;
        }

        List<object?[]> rows = [];
        for (int r = 0; r < Table.Rows.Count; r++)
        {
            if ((r & 0xFFF) == 0xFFF)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            DataRow row = Table.Rows[r];
            if (row.RowState == DataRowState.Deleted)
            {
                continue;
            }

            object?[] values = new object?[columns.Length];
            for (int c = 0; c < values.Length; c++)
            {
                values[c] = row.IsNull(c) ? null : row[c];
            }

            rows.Add(values);
        }

        return RowChartBinding.Map(columns, [.. rows], Options.CategoryColumn, Options.SeriesColumns, cancellationToken);
    }
}
