// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Spreadsheet;

namespace PowerSharp.Charts;

public sealed partial class ChartData
{
    /// <summary>
    /// Writes bound data into the chart (spec 16 section 6.18): the categories (the X values of a scatter or bubble chart) and one series per value column, or per pair of value and size columns
    /// in a bubble chart. The source is checked first; with a rejected cell nothing changes. The same input gives the same parts again.
    /// </summary>
    /// <param name="binding">The data.</param>
    /// <param name="cancellationToken">A token.</param>
    /// <returns>What was done.</returns>
    /// <exception cref="ChartWorkbookException">The chart has no workbook that can be read.</exception>
    /// <exception cref="FeatureNotSupportedException">The chart is a pivot chart.</exception>
    public ChartBindingResult Bind(ChartDataBinding binding, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(binding);
        cancellationToken.ThrowIfCancellationRequested();
        ChartSourceData data = binding.Read(cancellationToken);
        Chart chart = Chart;
        bool bubble = chart.Series is [{ Group.Kind: ChartGroupKind.Bubble }, ..];
        if (data.Rejections.Count == 0 && bubble && data.Series.Count % 2 != 0)
        {
            data.Rejections.Add(new ChartBindingRejection(0, 0, "A bubble chart takes two columns per series, the values and the sizes."));
        }

        if (data.Rejections.Count > 0)
        {
            return new ChartBindingResult([], [], data.Coercions, data.Rejections, GetDataRange());
        }

        List<ChartBoundSeries> created = [];
        List<ChartBoundSeries> updated = [];
        ChartDataEditor.Run(chart, _ => ChartBinder.Write(chart, data, binding.Match, binding.RemovesExtraSeries, bubble, created, updated, cancellationToken));
        return new ChartBindingResult(created, updated, data.Coercions, [], GetDataRange());
    }
}

/// <summary>Writes what a source holds, inside one edit of the chart.</summary>
internal static class ChartBinder
{
    public static void Write(
        Chart chart,
        ChartSourceData data,
        ChartBindingMatch match,
        bool removeExtra,
        bool bubble,
        List<ChartBoundSeries> created,
        List<ChartBoundSeries> updated,
        CancellationToken cancellationToken)
    {
        int width = bubble ? 2 : 1;
        List<ChartSeries> existing = [.. chart.Series];
        var targets = new ChartSeries?[data.Series.Count / width];
        for (int i = 0; i < targets.Length; i++)
        {
            string name = data.Series[i * width].Name;
            targets[i] = match == ChartBindingMatch.Name
                ? existing.Find(item => item.GetEffectiveName() == name && !targets.Contains(item))
                : i < existing.Count ? existing[i] : null;
        }

        bool categoriesFirst = existing.Count > 0;
        if (categoriesFirst)
        {
            WriteCategories(chart, data);
        }

        for (int i = 0; i < targets.Length; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            (string name, IReadOnlyList<double?> values) = data.Series[i * width];
            bool isNew = targets[i] is null;
            if (targets[i] is not { } series)
            {
                series = chart.Data.AddSeries(name, values);
            }
            else
            {
                if (series.GetEffectiveName() != name)
                {
                    series.SetName(name);
                }

                series.SetValues(values);
            }

            if (bubble && series.BubbleSizes is { } sizes)
            {
                ChartData.SetDimension(chart, sizes, data.Series[(i * width) + 1].Values);
            }

            targets[i] = series;
            (isNew ? created : updated).Add(new ChartBoundSeries(0, name));
        }

        if (!categoriesFirst)
        {
            WriteCategories(chart, data);
        }

        if (removeExtra)
        {
            foreach (ChartSeries series in existing.Where(series => !targets.Contains(series)))
            {
                chart.Data.RemoveSeries(series, clearCells: true);
            }
        }

        // The positions are those of the chart as it is now.
        List<ChartSeries> plotted = [.. chart.Series];
        int added = 0;
        int changed = 0;
        foreach (ChartSeries? series in targets)
        {
            int position = plotted.IndexOf(series!);
            if (existing.Contains(series!))
            {
                updated[changed] = updated[changed++] with { Position = position };
            }
            else
            {
                created[added] = created[added++] with { Position = position };
            }
        }
    }

    /// <summary>Writes the categories: dates and numbers as such, anything else as texts. A scatter or bubble chart takes numbers where every text is one.</summary>
    public static void WriteCategories(Chart chart, ChartSourceData data)
    {
        bool xy = chart.Series is [{ Group.Kind: ChartGroupKind.Scatter or ChartGroupKind.Bubble }, ..];
        if (data.CategoryDates is { } dates && !xy)
        {
            chart.Data.Categories.SetDates(dates, "yyyy-mm-dd");
        }
        else if (data.CategoryNumbers is { } numbers)
        {
            chart.Data.Categories.SetNumbers(numbers);
        }
        else if (xy && TryNumbers(data.Categories, out double[] parsed))
        {
            chart.Data.Categories.SetNumbers(parsed);
        }
        else
        {
            chart.Data.Categories.Set(data.Categories);
        }
    }

    private static bool TryNumbers(IReadOnlyList<string?> texts, out double[] numbers)
    {
        numbers = new double[texts.Count];
        for (int i = 0; i < numbers.Length; i++)
        {
            if (!double.TryParse(texts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out numbers[i]) || !double.IsFinite(numbers[i]))
            {
                return false;
            }
        }

        return numbers.Length > 0;
    }
}
