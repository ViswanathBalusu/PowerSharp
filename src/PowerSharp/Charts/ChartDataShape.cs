// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json.Serialization;
using System.Threading;

namespace PowerSharp.Charts;

/// <summary>What the categories are.</summary>
public enum ChartCategoryKind
{
    /// <summary>There are none.</summary>
    None = 0,

    /// <summary>Texts.</summary>
    Text = 1,

    /// <summary>Dates.</summary>
    Date = 2,

    /// <summary>Numbers, which can be X values.</summary>
    Number = 3,
}

/// <summary>The shape of chart data, which <see cref="ChartRecommender"/> reads (spec 16 section 6.17).</summary>
public sealed record ChartDataShape
{
    /// <summary>Gets the number of series.</summary>
    public int SeriesCount { get; init; }

    /// <summary>Gets the number of points of the longest series.</summary>
    public int PointCount { get; init; }

    /// <summary>Gets what the categories are.</summary>
    public ChartCategoryKind CategoryKind { get; init; }

    /// <summary>Gets the mean length of the category texts.</summary>
    public double AverageLabelCharacters { get; init; }

    /// <summary>Gets a value indicating whether a value is below zero.</summary>
    public bool HasNegativeValues { get; init; }

    /// <summary>Gets the smallest value.</summary>
    public double? Minimum { get; init; }

    /// <summary>Gets the largest value.</summary>
    public double? Maximum { get; init; }

    /// <summary>
    /// Gets a value indicating whether the values are shares of a whole: one series that sums to 1 or 100, or several series that do so in every category, none below zero.
    /// </summary>
    public bool IsPartToWhole { get; init; }

    /// <summary>Gets the number of category levels.</summary>
    public int HierarchyDepth { get; init; }

    /// <summary>Gets a value indicating whether the data is in pairs of a numeric X and a value.</summary>
    public bool HasXYPairs { get; init; }

    /// <summary>Gets a value indicating whether every pair has a size too.</summary>
    public bool HasSizes { get; init; }

    /// <summary>Gets a value indicating whether the X values rise.</summary>
    public bool IsXSorted { get; init; }

    /// <summary>Gets a value indicating whether the data is a distribution: one series of more than 20 values without categories.</summary>
    public bool IsDistribution { get; init; }

    /// <summary>Gets a value indicating whether the values are changes that add up, as the caller says.</summary>
    public bool IsCumulative { get; init; }

    /// <summary>Gets a value indicating whether one series of at least three texts falls from each stage to the next without going below zero.</summary>
    public bool IsDecreasingStages { get; init; }

    /// <summary>Gets how many times larger the largest magnitude of one series is than that of another; 1 for one series.</summary>
    public double MagnitudeRatio
    {
        get;

        // The JSON source generator sets what the JSON does not have to zero, which is no ratio.
        init => field = value == 0 ? 1 : value;
    } = 1;

    /// <summary>Gets the data that the shape was made from, which a readability scorer gets to see.</summary>
    [JsonIgnore]
    internal ChartSpecData? Data { get; init; }

    /// <summary>Describes categories and series.</summary>
    /// <param name="categories">The categories, or <see langword="null"/>.</param>
    /// <param name="series">The values of each series; <see langword="null"/> is a blank.</param>
    /// <param name="isCumulative">Whether the values are changes that add up.</param>
    /// <returns>The shape.</returns>
    public static ChartDataShape FromValues(IReadOnlyList<string?>? categories, IReadOnlyList<IReadOnlyList<double?>> series, bool isCumulative = false)
    {
        ArgumentNullException.ThrowIfNull(series);
        var data = new ChartSpecData
        {
            Categories = categories,
            Series = [.. series.Select(static (values, i) => new ChartSpecSeries { Name = string.Create(CultureInfo.InvariantCulture, $"Series {i + 1}"), Values = values })],
        };
        return Describe(data, KindOf(categories), categories is null ? 0 : 1, isCumulative);
    }

    /// <summary>Describes CSV text.</summary>
    /// <param name="csv">The text.</param>
    /// <param name="options">How to read it.</param>
    /// <param name="isCumulative">Whether the values are changes that add up.</param>
    /// <returns>The shape.</returns>
    /// <exception cref="ArgumentException">The text cannot be used as chart data.</exception>
    public static ChartDataShape FromCsv(string csv, CsvBindingOptions? options = null, bool isCumulative = false)
    {
        ChartSourceData source = ChartDataBinding.FromCsv(csv, options).Read(CancellationToken.None);
        if (source.Rejections is [ChartBindingRejection first, ..])
        {
            throw new ArgumentException(first.Reason, nameof(csv));
        }

        return FromSource(source, isCumulative);
    }

    /// <summary>Describes the data of a chart.</summary>
    /// <param name="chart">The chart.</param>
    /// <param name="isCumulative">Whether the values are changes that add up.</param>
    /// <returns>The shape.</returns>
    public static ChartDataShape FromChart(Chart chart, bool isCumulative = false)
    {
        ArgumentNullException.ThrowIfNull(chart);
        ChartSpecData data = ChartSpecReader.ReadData(chart);
        ChartValues? categories = chart.Series.Select(static series => series.Categories).FirstOrDefault(static values => values.PointCount > 0);
        bool xy = chart.Series is [{ Group.Kind: ChartGroupKind.Scatter or ChartGroupKind.Bubble }, ..];
        ChartCategoryKind kind = categories is null ? ChartCategoryKind.None
            : categories.PointCount == 0 || categories[0].Kind != ChartValueKind.Number ? KindOf(data.Categories)
            : categories.FormatCode is { } code && PowerSharp.Spreadsheet.NumberFormatCode.Parse(code).IsDateTime ? ChartCategoryKind.Date
            : ChartCategoryKind.Number;
        ChartDataShape shape = Describe(data, kind, categories?.LevelCount ?? 0, isCumulative);
        return xy ? shape with { HasXYPairs = true, HasSizes = chart.Series.All(static series => series.BubbleSizes?.PointCount > 0) } : shape;
    }

    /// <summary>Describes what a data source holds.</summary>
    internal static ChartDataShape FromSource(ChartSourceData source, bool isCumulative)
    {
        var data = new ChartSpecData
        {
            Categories = source.Categories,
            Series = [.. source.Series.Select(static series => new ChartSpecSeries { Name = series.Name, Values = series.Values })],
        };
        ChartCategoryKind kind = source.CategoryDates is not null ? ChartCategoryKind.Date
            : source.CategoryNumbers is not null ? ChartCategoryKind.Number
            : KindOf(source.Categories);
        return Describe(data, kind, 1, isCumulative);
    }

    /// <summary>Describes the data of a specification.</summary>
    internal static ChartDataShape FromSpec(ChartSpecData data)
    {
        bool xy = data.Series.Any(static series => series.XValues is not null);
        IReadOnlyList<string?>? categories = data.Levels is { Count: > 0 } levels ? levels[0] : data.Categories;
        ChartCategoryKind kind = categories is null ? ChartCategoryKind.None : data.CategoryNumberFormat is not { } format ? KindOf(categories)
            : PowerSharp.Spreadsheet.NumberFormatCode.Parse(format).IsDateTime ? ChartCategoryKind.Date : ChartCategoryKind.Number;
        ChartDataShape shape = Describe(data, kind, data.Levels?.Count ?? (categories is null ? 0 : 1), isCumulative: false);
        return xy ? shape with { HasXYPairs = true, HasSizes = data.Series.All(static series => series.BubbleSizes is not null) } : shape;
    }

    private static ChartCategoryKind KindOf(IReadOnlyList<string?>? categories)
    {
        List<string> texts = categories is null ? [] : [.. categories.Where(static text => !string.IsNullOrWhiteSpace(text)).Select(static text => text!)];
        if (texts.Count == 0)
        {
            return ChartCategoryKind.None;
        }

        if (texts.All(static text => double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double number) && double.IsFinite(number)))
        {
            return ChartCategoryKind.Number;
        }

        return texts.All(static text => DateOnly.TryParseExact(text, ["yyyy-MM-dd", "yyyy-MM", "M/d/yyyy"], CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
            ? ChartCategoryKind.Date
            : ChartCategoryKind.Text;
    }

    private static ChartDataShape Describe(ChartSpecData data, ChartCategoryKind kind, int depth, bool isCumulative)
    {
        IReadOnlyList<ChartSpecSeries> series = data.Series;
        List<IReadOnlyList<double?>> values = [.. series.Select(static item => item.Values ?? item.Sizes ?? [])];
        int points = values.Count == 0 ? 0 : values.Max(static list => list.Count);
        List<double> all = [.. values.SelectMany(static list => list).OfType<double>()];
        List<double> magnitudes = [.. values.Select(static list => list.OfType<double>().Select(Math.Abs).DefaultIfEmpty(0).Max()).Where(static max => max > 0)];
        bool negative = all.Exists(static value => value < 0);
        if (data.Levels is { Count: > 0 } levels)
        {
            depth = levels.Count;
        }

        bool whole = false;
        if (!negative && all.Count > 0)
        {
            List<double> sums = values.Count == 1
                ? [all.Sum()]
                : [.. Enumerable.Range(0, points).Select(i => values.Sum(list => i < list.Count ? list[i] ?? 0 : 0))];
            whole = IsWhole(sums, 1) || IsWhole(sums, 100);
        }

        List<double> first = values.Count == 1 ? [.. values[0].OfType<double>()] : [];
        List<string> texts = data.Categories is null ? [] : [.. data.Categories.OfType<string>()];
        bool numeric = kind == ChartCategoryKind.Number;
        return new ChartDataShape
        {
            SeriesCount = series.Count,
            PointCount = points,
            CategoryKind = kind,
            AverageLabelCharacters = kind == ChartCategoryKind.Text ? texts.Average(static text => (double)text.Length) : 0,
            HasNegativeValues = negative,
            Minimum = all.Count == 0 ? null : all.Min(),
            Maximum = all.Count == 0 ? null : all.Max(),
            IsPartToWhole = whole,
            HierarchyDepth = depth,
            HasXYPairs = numeric,
            IsXSorted = numeric && IsRising(texts),
            IsDistribution = series.Count == 1 && all.Count > 20 && kind == ChartCategoryKind.None,
            IsCumulative = isCumulative,
            IsDecreasingStages = kind == ChartCategoryKind.Text && first.Count >= 3 && !negative && first.Zip(first.Skip(1)).All(static pair => pair.Second < pair.First),
            MagnitudeRatio = magnitudes.Count < 2 ? 1 : Math.Min(magnitudes.Max() / magnitudes.Min(), double.MaxValue),
            Data = data,
        };
    }

    private static bool IsWhole(List<double> sums, double whole)
    {
        return sums.TrueForAll(sum => Math.Abs(sum - whole) <= whole * 0.005);
    }

    private static bool IsRising(List<string> texts)
    {
        double previous = double.NegativeInfinity;
        foreach (string text in texts)
        {
            if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double number) || number < previous)
            {
                return false;
            }

            previous = number;
        }

        return true;
    }
}
