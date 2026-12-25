// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Threading;

namespace PowerSharp.Charts;

/// <summary>How bound series find the series that the chart has.</summary>
public enum ChartBindingMatch
{
    /// <summary>By position.</summary>
    Position = 0,

    /// <summary>By name.</summary>
    Name = 1,
}

/// <summary>Chart data that is read from text, JSON, a table or rows (spec 16 sections 3.20 and 6.18). <see cref="ChartData.Bind(ChartDataBinding, System.Threading.CancellationToken)"/> writes it into a chart.</summary>
[ModelHierarchy]
public abstract record ChartDataBinding
{
    private protected ChartDataBinding()
    {
    }

    /// <summary>Gets how the series find the series whose formatting they keep.</summary>
    internal abstract ChartBindingMatch Match { get; }

    /// <summary>Gets a value indicating whether series beyond the new data are removed.</summary>
    internal abstract bool RemovesExtraSeries { get; }

    /// <summary>Binds RFC 4180 text.</summary>
    /// <param name="csv">The text.</param>
    /// <param name="options">How to read it.</param>
    /// <returns>The binding.</returns>
    public static ChartDataBinding FromCsv(string csv, CsvBindingOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(csv);
        options ??= new CsvBindingOptions();
        if (options.Delimiter == options.Quote || options.Delimiter is '\r' or '\n' || options.Quote is '\r' or '\n')
        {
            throw new ArgumentException("The delimiter and the quote differ and are not line breaks.", nameof(options));
        }

        return new CsvChartBinding(csv, options);
    }

    /// <summary>Binds an array of objects or an object of arrays.</summary>
    /// <param name="json">The JSON. It is copied, so the document may be disposed of.</param>
    /// <param name="options">How to read it.</param>
    /// <returns>The binding.</returns>
    public static ChartDataBinding FromJson(JsonElement json, JsonBindingOptions? options = null)
    {
        return new JsonChartBinding(json.Clone(), options ?? new JsonBindingOptions());
    }

    /// <summary>Binds the columns and rows of a table. It is read when the data is bound.</summary>
    /// <param name="table">The table.</param>
    /// <param name="options">How to read it.</param>
    /// <returns>The binding.</returns>
    public static ChartDataBinding FromDataTable(DataTable table, TableBindingOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(table);
        return new DataTableChartBinding(table, options ?? new TableBindingOptions());
    }

    /// <summary>Binds typed rows. They are read once, now.</summary>
    /// <param name="columns">The names of the columns.</param>
    /// <param name="rows">The rows; each has a value per column.</param>
    /// <param name="options">How to read them.</param>
    /// <returns>The binding.</returns>
    public static ChartDataBinding FromRows(IReadOnlyList<string> columns, IEnumerable<IReadOnlyList<object?>> rows, RowBindingOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(columns);
        ArgumentNullException.ThrowIfNull(rows);
        return new RowChartBinding([.. columns], [.. rows.Select(static row => row?.ToArray() ?? [])], options ?? new RowBindingOptions());
    }

    /// <summary>Reads the source. Nothing is thrown for data that cannot be used; the result lists what was rejected.</summary>
    internal abstract ChartSourceData Read(CancellationToken cancellationToken);
}

/// <summary>A cell that cannot be bound.</summary>
/// <param name="Row">The row from 1, with the header row where the source has one; 0 when the data as a whole is rejected.</param>
/// <param name="Column">The column from 1; 0 when no single column is meant.</param>
/// <param name="Reason">Why.</param>
public sealed record ChartBindingRejection(int Row, int Column, string Reason)
{
    /// <summary>Gets the member of the source that is meant: <c>value</c>, <c>pointer</c>, <c>categoryField</c> or <c>seriesFields</c>.</summary>
    internal string Member { get; init; } = "value";
}

/// <summary>A text that was taken as a number.</summary>
/// <param name="Row">The row, as in <see cref="ChartBindingRejection"/>.</param>
/// <param name="Column">The column from 1.</param>
/// <param name="Text">The text.</param>
/// <param name="Value">The number.</param>
public sealed record ChartCoercedValue(int Row, int Column, string Text, double Value);

/// <summary>What a source holds: categories (texts, numbers or dates) and series, or what is wrong with it.</summary>
internal sealed class ChartSourceData
{
    private const int MaxRejections = 100;

    public IReadOnlyList<string?> Categories { get; private set; } = [];

    public IReadOnlyList<double>? CategoryNumbers { get; private set; }

    public IReadOnlyList<DateOnly>? CategoryDates { get; private set; }

    public List<(string Name, IReadOnlyList<double?> Values)> Series { get; } = [];

    public List<ChartBindingRejection> Rejections { get; } = [];

    public List<ChartCoercedValue> Coercions { get; } = [];

    public static ChartSourceData Rejected(string reason, string member = "value", int row = 0, int column = 0)
    {
        var data = new ChartSourceData();
        data.Rejections.Add(new ChartBindingRejection(row, column, reason) { Member = member });
        return data;
    }

    /// <summary>Takes the categories of one column and the values of the others.</summary>
    /// <param name="names">The names of the series.</param>
    /// <param name="rows">The rows.</param>
    /// <param name="categoryColumn">The column of the categories.</param>
    /// <param name="valueColumns">The columns of the series.</param>
    /// <param name="texts">What a text in a value column is.</param>
    /// <param name="culture">The culture of such a text.</param>
    /// <param name="firstRow">The number of the first row.</param>
    /// <param name="cancellationToken">A token.</param>
    /// <returns>The data.</returns>
    public static ChartSourceData Map(
        IReadOnlyList<string> names,
        IReadOnlyList<IReadOnlyList<object?>> rows,
        int categoryColumn,
        IReadOnlyList<int> valueColumns,
        ChartTextValues texts,
        CultureInfo culture,
        int firstRow,
        CancellationToken cancellationToken)
    {
        var data = new ChartSourceData();
        NumberStyles styles = ReferenceEquals(culture, CultureInfo.InvariantCulture) ? NumberStyles.Float : NumberStyles.Float | NumberStyles.AllowThousands;
        int cells = 0;
        for (int s = 0; s < valueColumns.Count; s++)
        {
            int column = valueColumns[s];
            double?[] values = new double?[rows.Count];
            for (int r = 0; r < rows.Count; r++)
            {
                if ((++cells & 0xFFF) == 0)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                }

                object? value = rows[r][column];
                if (value is null or DBNull || (value is string blank && blank.AsSpan().Trim().IsEmpty))
                {
                    continue;
                }

                // The culture is the one that the caller gives for its numbers.
#pragma warning disable PSR006
                double? number = value switch
                {
                    double d => d,
                    float f => f,
                    decimal m => (double)m,
                    sbyte or byte or short or ushort or int or uint or long or ulong => Convert.ToDouble(value, CultureInfo.InvariantCulture),
                    string text when texts != ChartTextValues.Rejected && double.TryParse(text, styles, culture, out double parsed) => parsed,
                    _ => null,
                };
#pragma warning restore PSR006

                if (number is not { } finite || !double.IsFinite(finite))
                {
                    data.Rejections.Add(new ChartBindingRejection(
                        r + firstRow,
                        column + 1,
                        string.Create(CultureInfo.InvariantCulture, $"Row {r + firstRow}, column {column + 1} is not a number: '{Short(value)}'.")));
                    if (data.Rejections.Count >= MaxRejections)
                    {
                        return data;
                    }

                    continue;
                }

                if (value is string coerced && texts == ChartTextValues.Coerced)
                {
                    data.Coercions.Add(new ChartCoercedValue(r + firstRow, column + 1, coerced, finite));
                }

                values[r] = finite;
            }

            data.Series.Add((names[column], values));
        }

        data.SetCategories([.. rows.Select(row => row[categoryColumn] is DBNull ? null : row[categoryColumn])]);
        return data;
    }

    private void SetCategories(object?[] values)
    {
        if (values.Length > 0 && values.All(static value => value is DateOnly || value is DateTime { TimeOfDay.Ticks: 0 }))
        {
            CategoryDates = [.. values.Select(static value => value is DateOnly date ? date : DateOnly.FromDateTime((DateTime)value!))];
        }
        else if (values.Length > 0 && values.All(static value => value is double or float or decimal or sbyte or byte or short or ushort or int or uint or long or ulong
            && double.IsFinite(Convert.ToDouble(value, CultureInfo.InvariantCulture))))
        {
            CategoryNumbers = [.. values.Select(static value => Convert.ToDouble(value, CultureInfo.InvariantCulture))];
        }

        Categories = [.. values.Select(static value => value switch
        {
            null => null,
            DateOnly date => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            DateTime time => time.ToString("s", CultureInfo.InvariantCulture),
            _ => Convert.ToString(value, CultureInfo.InvariantCulture),
        })];
    }

    private static string Short(object value)
    {
        string text = Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty;
        return text.Length <= 64 ? text : text[..64];
    }
}

/// <summary>What a text in a value column is.</summary>
internal enum ChartTextValues
{
    /// <summary>The source is text, so it is a number when it parses.</summary>
    Parsed,

    /// <summary>A number when it parses, and reported as coerced.</summary>
    Coerced,

    /// <summary>Rejected.</summary>
    Rejected,
}
