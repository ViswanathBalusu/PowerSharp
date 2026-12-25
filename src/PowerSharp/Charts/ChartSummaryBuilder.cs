// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using PowerSharp.Spreadsheet;

namespace PowerSharp.Charts;

public sealed partial class Chart
{
    /// <summary>Describes the chart in words and numbers (spec 16 section 6.16). Only what the chart holds is used; the same chart gives the same summary.</summary>
    /// <param name="options">What it holds.</param>
    /// <returns>The summary.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A limit of <paramref name="options"/> is not positive.</exception>
    public ChartSummary CreateSummary(ChartSummaryOptions? options = null)
    {
        options ??= new ChartSummaryOptions();
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxSeries, nameof(options));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxCategories, nameof(options));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxAltTextLength, nameof(options));
        return ChartSummaryBuilder.Build(this, options);
    }
}

/// <summary>Builds <see cref="ChartSummary"/>.</summary>
internal static class ChartSummaryBuilder
{
    public static ChartSummary Build(Chart chart, ChartSummaryOptions options)
    {
        ChartSummaryTemplate template = ChartAltTextComposer.Select(chart.EditingLanguage, options.Templates);
        ChartType type = chart.Type;
        string phrase = template.TypeNames?.GetValueOrDefault(type) ?? GetTypePhrase(chart, type);

        List<AxisSummary> axes = [.. chart.PlotArea.Axes.Where(static axis => !axis.IsDeleted).Select(static axis => new AxisSummary(
            axis.Role,
            Clean(axis.Title?.GetEffectiveText()),
            axis.Scaling.Minimum,
            axis.Scaling.Maximum))];
        string? title = Clean(chart.GetEffectiveTitle()) ?? axes.Select(static axis => axis.Title).FirstOrDefault(static text => text is not null);
        string? categoryAxis = axes.FirstOrDefault(static axis => axis.Role is AxisRole.PrimaryCategory or AxisRole.SecondaryCategory)?.Title;

        IReadOnlyList<ChartSeries> all = chart.Series;
        NumberFormatContext context = LegendEntryTexts.ContextOf(chart);
        List<SeriesSummary> series = [];
        List<ChartValues?> mains = [];
        List<string> header = [string.Empty];
        List<IReadOnlyList<string>> rows = [];
        bool truncated = all.Count > options.MaxSeries;
        int columns = 0;
        foreach (ChartSeries item in all.Take(options.MaxSeries))
        {
            ChartValues main = ChartDataLayout.GetMain(item, ChartDataLayout.GetShape(item.Group)) ?? item.Values;
            ChartValues categories = item.Categories;
            string name = item.GetEffectiveName();
            int count = Math.Max(main.PointCount, categories.PointCount);
            truncated |= count > options.MaxCategories;
            while (columns < Math.Min(count, options.MaxCategories))
            {
                header.Add(Category(categories, columns, context));
                columns++;
            }

            List<string> row = [name];
            int values = 0;
            int rising = 0;
            int falling = 0;
            double sum = 0;
            (double Value, int Index)? minimum = null;
            (double Value, int Index)? maximum = null;
            (double Value, int Index)? first = null;
            (double Value, int Index)? last = null;
            for (int i = 0; i < main.PointCount; i++)
            {
                ChartValue value = main[i];
                if (i < options.MaxCategories)
                {
                    row.Add(Format(main, value, context));
                }

                if (value.Kind != ChartValueKind.Number)
                {
                    continue;
                }

                (double, int) point = (value.Number, i);
                values++;
                sum += value.Number;
                minimum = minimum is null || value.Number < minimum.Value.Value ? point : minimum;
                maximum = maximum is null || value.Number > maximum.Value.Value ? point : maximum;
                rising += last is { } before && value.Number > before.Value ? 1 : 0;
                falling += last is { } previous && value.Number < previous.Value ? 1 : 0;
                first ??= point;
                last = point;
            }

            TrendDirection trend = TrendDirection.None;
            if (values >= 2)
            {
                // At least 60% of the steps, counted in whole numbers.
                trend = minimum!.Value.Value == maximum!.Value.Value ? TrendDirection.Flat
                    : last!.Value.Value > first!.Value.Value && rising * 5 >= (values - 1) * 3 ? TrendDirection.Increasing
                    : last.Value.Value < first.Value.Value && falling * 5 >= (values - 1) * 3 ? TrendDirection.Decreasing
                    : TrendDirection.Mixed;
            }

            string? CategoryOf((double Value, int Index)? point)
            {
                return point is { } at ? Category(categories, at.Index, context) : null;
            }

            series.Add(new SeriesSummary(name, values, minimum?.Value, maximum?.Value, values == 0 || !double.IsFinite(sum) ? null : sum, CategoryOf(minimum), CategoryOf(maximum), trend)
            {
                FirstValue = first?.Value,
                FirstCategory = CategoryOf(first),
                LastValue = last?.Value,
                LastCategory = CategoryOf(last),
            });
            mains.Add(main);
            rows.Add(row);
        }

        // Shorter series have empty cells, so that the table is a rectangle.
        for (int i = 0; i < rows.Count; i++)
        {
            if (rows[i].Count < header.Count)
            {
                rows[i] = [.. rows[i], .. Enumerable.Repeat(string.Empty, header.Count - rows[i].Count)];
            }
        }

        string alt = ChartAltTextComposer.Compose(
            template,
            phrase,
            Clean(chart.GetEffectiveTitle()),
            categoryAxis,
            series,
            (index, number) => Format(mains[index]!, ChartValue.FromNumber(number, GetCode(mains[index]!, number)), context),
            options.MaxAltTextLength);
        return new ChartSummary(phrase, title, axes, series, new ChartSummaryTable(header, rows), alt, truncated);
    }

    /// <summary>Gets the English words of a type, such as "percent stacked horizontal cylinder chart".</summary>
    public static string GetTypePhrase(Chart? chart, ChartType type)
    {
        if (type == ChartType.Combination && chart is not null)
        {
            List<string> kinds = [.. chart.PlotArea.Groups.Select(static group => GetKindWord(group.Kind)).Distinct()];
            return "combination chart of " + (kinds.Count < 2 ? string.Concat(kinds) : string.Join(", ", kinds.Take(kinds.Count - 1)) + " and " + kinds[^1]);
        }

        switch (type)
        {
            case ChartType.Combination:
                return "combination chart";
            case ChartType.Unknown:
                return "chart";
            case ChartType.HighLowClose:
                return "high-low-close stock chart";
            case ChartType.OpenHighLowClose:
                return "open-high-low-close stock chart";
            case ChartType.VolumeHighLowClose:
                return "volume-high-low-close stock chart";
            case ChartType.VolumeOpenHighLowClose:
                return "volume-open-high-low-close stock chart";
            case ChartType.PieOfPie:
                return "pie of pie chart";
            case ChartType.BarOfPie:
                return "bar of pie chart";
            case ChartType.RegionMap:
                return "map chart";
        }

        string name = type.ToString();
        bool is3D = name.EndsWith("3D", StringComparison.Ordinal);
        var words = new StringBuilder(is3D ? "3-D " : string.Empty);
        string stem = is3D ? name[..^2] : name;
        for (int i = 0; i < stem.Length; i++)
        {
            if (i > 0 && char.IsUpper(stem[i]))
            {
                _ = words.Append(' ');
            }

            _ = words.Append(char.ToLowerInvariant(stem[i]));
        }

        string phrase = words.ToString();
        int with = phrase.IndexOf(" with ", StringComparison.Ordinal);
        return with < 0 ? phrase + " chart" : phrase[..with] + " chart" + phrase[with..];
    }

    private static string GetKindWord(ChartGroupKind kind)
    {
        string name = kind.ToString();
        var words = new StringBuilder();
        for (int i = 0; i < name.Length; i++)
        {
            if (i > 0 && char.IsUpper(name[i]))
            {
                _ = words.Append(' ');
            }

            _ = words.Append(char.ToLowerInvariant(name[i]));
        }

        return words.ToString();
    }

    private static string? Clean(string? text)
    {
        return string.IsNullOrWhiteSpace(text) ? null : string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }

    /// <summary>The number format of the point that holds a number, so that an extreme is written like its cell of the table.</summary>
    private static string? GetCode(ChartValues values, double number)
    {
        for (int i = 0; i < values.PointCount; i++)
        {
            if (values[i] is { Kind: ChartValueKind.Number } value && value.Number.Equals(number))
            {
                return value.FormatCode;
            }
        }

        return null;
    }

    private static string Category(ChartValues categories, int index, NumberFormatContext context)
    {
        if (categories.PointCount == 0)
        {
            return (index + 1).ToString(CultureInfo.InvariantCulture);
        }

        List<string> levels = [];
        for (int level = categories.LevelCount - 1; level > 0; level--)
        {
            // A label of an outer level stands at the first point of its group.
            for (int i = Math.Min(index, categories.PointCount - 1); i >= 0; i--)
            {
                if (categories.GetValue(i, level) is { Kind: not ChartValueKind.Blank } outer)
                {
                    levels.Add(Format(categories, outer, context));
                    break;
                }
            }
        }

        levels.Add(index < categories.PointCount ? Format(categories, categories[index], context) : string.Empty);
        return string.Join(" / ", levels);
    }

    private static string Format(ChartValues values, ChartValue value, NumberFormatContext context)
    {
        return value.Kind switch
        {
            ChartValueKind.Number => NumberFormatter.Format(value.Number, NumberFormatCode.Parse(value.FormatCode ?? values.FormatCode ?? "General"), context).Text,
            ChartValueKind.Blank => string.Empty,
            _ => value.Text ?? string.Empty,
        };
    }
}
