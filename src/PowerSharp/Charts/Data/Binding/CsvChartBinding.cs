// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;

namespace PowerSharp.Charts;

/// <summary>How CSV text is read.</summary>
public sealed record CsvBindingOptions
{
    /// <summary>Gets the delimiter.</summary>
    public char Delimiter { get; init; } = ',';

    /// <summary>Gets the quote.</summary>
    public char Quote { get; init; } = '"';

    /// <summary>Gets a value indicating whether the first row names the columns.</summary>
    public bool HasHeaderRow { get; init; } = true;

    /// <summary>Gets the name of the column of the categories; the first column when <see langword="null"/>.</summary>
    public string? CategoryColumn { get; init; }

    /// <summary>Gets the culture of the numbers; the invariant one when <see langword="null"/>.</summary>
    public CultureInfo? Culture { get; init; }

    /// <summary>Gets how the series find the series of the chart.</summary>
    public ChartBindingMatch MatchSeriesBy { get; init; }

    /// <summary>Gets a value indicating whether series beyond the new data are removed.</summary>
    public bool RemoveExtraSeries { get; init; }
}

internal sealed record CsvChartBinding(string Csv, CsvBindingOptions Options) : ChartDataBinding
{
    internal override ChartBindingMatch Match => Options.MatchSeriesBy;

    internal override bool RemovesExtraSeries => Options.RemoveExtraSeries;

    internal override ChartSourceData Read(CancellationToken cancellationToken)
    {
        if (!Rfc4180Reader.TryRead(Csv, Options.Delimiter, Options.Quote, cancellationToken, out List<List<string>> rows, out (int Row, int Column) open))
        {
            return ChartSourceData.Rejected("A quoted field has no closing quote.", "value", open.Row, open.Column);
        }

        return FromGrid(rows, Options.HasHeaderRow, Options.CategoryColumn, Options.Culture ?? CultureInfo.InvariantCulture, cancellationToken);
    }

    /// <summary>Reads rows of texts, such as those of a CSV file or a table.</summary>
    internal static ChartSourceData FromGrid(List<List<string>> rows, bool hasHeader, string? categoryColumn, CultureInfo culture, CancellationToken cancellationToken)
    {
        int first = hasHeader ? 1 : 0;
        if (rows.Count <= first || rows[0].Count < 2 || rows.Any(row => row.Count != rows[0].Count))
        {
            return ChartSourceData.Rejected("The data needs a header row and at least one more row, a column of categories and at least one column of values, all rows of one length.");
        }

        List<string> names = hasHeader ? rows[0] : [.. Enumerable.Range(0, rows[0].Count).Select(static i => string.Create(CultureInfo.InvariantCulture, $"Series {i}"))];
        int categories = 0;
        if (categoryColumn is not null)
        {
            categories = hasHeader ? names.IndexOf(categoryColumn) : -1;
            if (categories < 0)
            {
                return ChartSourceData.Rejected("No column has the name of the category column.", "categoryField");
            }
        }

        return ChartSourceData.Map(
            names,
            [.. rows.Skip(first).Select(static row => (IReadOnlyList<object?>)row.ToArray<object?>())],
            categories,
            [.. Enumerable.Range(0, names.Count).Where(i => i != categories)],
            ChartTextValues.Parsed,
            culture,
            first + 1,
            cancellationToken);
    }
}
