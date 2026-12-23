// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;

namespace PowerSharp.Charts;

/// <summary>Finds everything in a chart that can refer to cells.</summary>
internal static class ChartReferences
{
    /// <summary>Lists the dimensions and texts of a chart, those without a reference included.</summary>
    /// <param name="chart">The chart.</param>
    /// <returns>Each a <see cref="ChartValues"/> or a <see cref="ChartText"/>.</returns>
    public static List<ChartElement> GetAll(Chart chart)
    {
        List<ChartElement> all = [];
        Add(chart.Title?.Text);
        foreach (ChartAxis axis in chart.PlotArea.AxisList)
        {
            Add(axis.Title?.Text);
        }

        foreach (ChartGroup group in chart.PlotArea.GroupList)
        {
            AddLabels(group.DataLabels);
            foreach (ChartSeries series in group.SeriesList)
            {
                Add(series.Name);
                foreach (ChartValues values in GetDimensions(series))
                {
                    Add(values);
                }

                AddLabels(series.DataLabels);
                foreach (Trendline trendline in series.TrendlineList)
                {
                    Add(trendline.Label?.Text);
                }

                foreach (ErrorBars bars in series.ErrorBarList)
                {
                    Add(bars.Plus);
                    Add(bars.Minus);
                }
            }
        }

        return all;

        void Add(ChartElement? element)
        {
            if (element is not null)
            {
                all.Add(element);
            }
        }

        void AddLabels(DataLabelSettings? labels)
        {
            if (labels is null)
            {
                return;
            }

            Add(labels.ValueFromCellsRange);
            foreach (DataLabel label in labels.LabelList.All)
            {
                Add(label.Text);
            }
        }
    }

    /// <summary>Lists the plotted dimensions of a series.</summary>
    /// <param name="series">The series.</param>
    /// <returns>The dimensions.</returns>
    public static IEnumerable<ChartValues> GetDimensions(ChartSeries series)
    {
        yield return series.Categories;
        yield return series.Values;
        if (series.BubbleSizes is { } bubbles)
        {
            yield return bubbles;
        }

        if (series.Sizes is { } sizes)
        {
            yield return sizes;
        }

        if (series.ColorValues is { } colors)
        {
            yield return colors;
        }

        if (series.EntityIds is { } entities)
        {
            yield return entities;
        }
    }

    public static string? GetFormula(ChartElement holder)
    {
        return holder is ChartValues values ? values.Formula : (holder as ChartText)?.Formula;
    }

    /// <summary>Changes the reference and leaves the cache as it is.</summary>
    /// <param name="holder">The dimension or text.</param>
    /// <param name="formula">The reference.</param>
    public static void SetFormula(ChartElement holder, string formula)
    {
        if (holder is ChartValues values)
        {
            values.SetContent(values.Content.WithFormula(formula));
        }
        else if (holder is ChartText text)
        {
            text.SetReference(formula, text.HasCache ? text.PlainText : null);
        }
    }
}
