// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Formats.Pptx.Charts;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Spreadsheet;

namespace PowerSharp.Charts;

public sealed partial class ChartData
{
    /// <summary>
    /// Adds a series behind the others (FR-CHM-251). Its name and values go to the column behind the data range, or the row below it; cells that are there move away. In a chart whose values are
    /// literals the new ones are literals too.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <param name="values">The values; <see langword="null"/> is a blank.</param>
    /// <param name="type">The type, or <see langword="null"/> for the one of the last series.</param>
    /// <returns>The series.</returns>
    /// <exception cref="ChartCombinationException">The type cannot be combined with those of the chart.</exception>
    /// <exception cref="ArgumentException">A value is not finite, or <paramref name="type"/> is one of whole charts.</exception>
    /// <exception cref="ChartWorkbookException">The chart has no workbook that can be read.</exception>
    /// <exception cref="FeatureNotSupportedException">The chart is a pivot chart.</exception>
    public ChartSeries AddSeries(string name, IReadOnlyList<double?> values, ChartType? type = null)
    {
        return InsertSeries(Chart.Series.Count, name, values, type);
    }

    /// <summary>Inserts a series; see <see cref="AddSeries"/>. Its column or row is the one of the series that was at the position.</summary>
    /// <param name="position">The position among the plotted series, up to their number.</param>
    /// <param name="name">The name.</param>
    /// <param name="values">The values; <see langword="null"/> is a blank.</param>
    /// <param name="type">The type, or <see langword="null"/> for the one of the series that was at the position.</param>
    /// <returns>The series.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="position"/> is out of range.</exception>
    /// <exception cref="ChartCombinationException">The type cannot be combined with those of the chart.</exception>
    /// <exception cref="ArgumentException">A value is not finite, or <paramref name="type"/> is one of whole charts.</exception>
    /// <exception cref="ChartWorkbookException">The chart has no workbook that can be read.</exception>
    /// <exception cref="FeatureNotSupportedException">The chart is a pivot chart.</exception>
    public ChartSeries InsertSeries(int position, string name, IReadOnlyList<double?> values, ChartType? type = null)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(values);
        IReadOnlyList<ChartSeries> before = Chart.Series;
        ArgumentOutOfRangeException.ThrowIfNegative(position);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(position, before.Count);
        foreach (double? value in values)
        {
            if (value is { } number && !double.IsFinite(number))
            {
                throw new ArgumentException("The values of a chart must be finite.", nameof(values));
            }
        }

        return ChartDataEditor.Run(Chart, editor =>
        {
            var legend = LegendOverrideMap.Capture(editor.Chart);
            ChartSeries? neighbor = before.Count == 0 ? null : before[Math.Min(position, before.Count - 1)];
            ChartSeries series = AttachNew(editor.Chart, neighbor, type);
            if (UsesCells(before))
            {
                WriteNewSeries(editor, series, neighbor, position < before.Count, name, values);
            }
            else
            {
                series.Name.SetLiteral(name);
                ChartDataLayout.GetOrCreateMain(series).SetContent(ChartValues.ToNumbers([.. values.Select(ToValue)], "General"));
                if (neighbor is { Categories.Source: not ChartValueSource.None })
                {
                    series.Categories.SetContent(neighbor.Categories.Content);
                }
            }

            Renumber(editor.Chart, [.. before.Take(position), series, .. before.Skip(position)]);
            legend.Apply();
            return series;
        });
    }

    /// <summary>Removes a series with its formats, labels, trendlines and error bars (FR-CHM-049).</summary>
    /// <param name="series">The series.</param>
    /// <param name="clearCells">Whether the columns or rows of its values are deleted from the worksheet too. One that another series uses stays.</param>
    /// <exception cref="ArgumentException">The series is not one of the chart.</exception>
    /// <exception cref="ChartWorkbookException">The cells are to be deleted, and the chart has no workbook that can be read.</exception>
    /// <exception cref="FeatureNotSupportedException">The chart is a pivot chart.</exception>
    public void RemoveSeries(ChartSeries series, bool clearCells = false)
    {
        ArgumentNullException.ThrowIfNull(series);
        RequireOwn(series);
        ChartDataEditor.Run(Chart, editor =>
        {
            var legend = LegendOverrideMap.Capture(editor.Chart);
            DataBlock?[] blocks = [.. ChartReferences.GetDimensions(series).Skip(1).Select(static values => DataBlock.Parse(values.Formula)).Distinct()];
            PlotBy by = editor.By;
            if (HasWorkbook && (clearCells || GetWorkbookIfOpen() is not null))
            {
                // The table around the data is found while the series is still there.
                _ = editor.Workbook;
            }

            Detach(editor.Chart, series);
            if (clearCells)
            {
                foreach (DataBlock block in blocks.OfType<DataBlock>().OrderByDescending(block => block.FirstLine(by)))
                {
                    if (block.Lines(by) == 1 && !IsLineUsed(editor.Chart, block, by))
                    {
                        editor.DeleteLines(by, block);
                    }
                }
            }

            Renumber(editor.Chart, editor.Chart.Series);
            legend.Apply();
        });
    }

    /// <summary>Moves a series to another position of the plot order. The cells stay where they are.</summary>
    /// <param name="series">The series, which must be plotted.</param>
    /// <param name="newPosition">Its new position among the plotted series.</param>
    /// <exception cref="ArgumentException">The series is not a plotted one of the chart.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="newPosition"/> is out of range.</exception>
    /// <exception cref="FeatureNotSupportedException">The chart is a pivot chart.</exception>
    public void MoveSeries(ChartSeries series, int newPosition)
    {
        ArgumentNullException.ThrowIfNull(series);
        RequireOwn(series);
        List<ChartSeries> order = [.. Chart.Series];
        ArgumentOutOfRangeException.ThrowIfNegative(newPosition);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(newPosition, order.Count);
        if (!order.Remove(series))
        {
            throw new ArgumentException("The series is filtered out, so it has no position.", nameof(series));
        }

        order.Insert(newPosition, series);
        ChartDataEditor.Run(Chart, editor =>
        {
            var legend = LegendOverrideMap.Capture(editor.Chart);
            Renumber(editor.Chart, order);
            legend.Apply();
        });
    }

    /// <summary>Tells whether new data goes to cells: not when all data of the chart is literal.</summary>
    /// <param name="series">The series.</param>
    /// <returns>The answer.</returns>
    internal static bool UsesCells(IReadOnlyList<ChartSeries> series)
    {
        bool hasLiterals = false;
        foreach (ChartSeries item in series)
        {
            foreach (ChartValues values in ChartReferences.GetDimensions(item))
            {
                if (values.Source == ChartValueSource.Reference)
                {
                    return true;
                }

                hasLiterals |= values.Source != ChartValueSource.None;
            }
        }

        return !hasLiterals;
    }

    /// <summary>Adds a series without data to the group of its type.</summary>
    /// <param name="chart">The chart.</param>
    /// <param name="neighbor">The series that it takes the type of, or <see langword="null"/>.</param>
    /// <param name="type">The type, or <see langword="null"/>.</param>
    /// <returns>The series.</returns>
    internal static ChartSeries AttachNew(Chart chart, ChartSeries? neighbor, ChartType? type)
    {
        ResourceLimits limits = chart.Presentation?.Slides.Limits ?? ResourceLimits.Server;
        int count = chart.PlotArea.GroupList.Sum(static group => group.SeriesList.Count);
        if (count >= limits.MaxChartSeries)
        {
            chart.Data.Reporter.ThrowLimitExceeded(LimitIds.MaxChartSeries, limits.MaxChartSeries, count + 1L);
        }

        ChartType look = type ?? neighbor?.Type ?? ChartType.ClusteredColumn;
        if (chart.PlotArea.GroupList.Count == 0 && ChartTypeDeriver.IsExtended(look) != (chart.Kind == ChartKind.Extended))
        {
            throw new InvalidOperationException("The chart is " + (chart.Kind == ChartKind.Extended ? "an extended" : "a classic") + " one and cannot have a series of the type " + look + ". Name a type of its kind.");
        }

        ChartGroup group = type is null && neighbor is not null ? neighbor.Group : ChartGroupMover.FindOrCreate(chart, look, neighbor?.Group.AxisGroup ?? AxisGroup.Primary);
        int index = ChartIdAllocator.GetSeriesIndex(chart.PlotArea);
        var series = new ChartSeries(index, ChartIdAllocator.GetSeriesOrder(chart.PlotArea), group.Kind is ChartGroupKind.Scatter or ChartGroupKind.Bubble);
        group.SeriesList.AttachLast(series);
        if (chart.Parts?.Chart.Name.Value is { } part)
        {
            series.SetUniqueId(ChartGuidFactory.Create(part, "ser", index).ToString("B").ToUpperInvariant());
        }

        if (ChartPresets.Find(look) is { } preset)
        {
            ChartPresets.ApplyTo(series, preset);
        }

        return series;
    }

    /// <summary>Removes a series, and its group with the axes when it was the last one.</summary>
    /// <param name="chart">The chart.</param>
    /// <param name="series">The series.</param>
    internal static void Detach(Chart chart, ChartSeries series)
    {
        ChartGroup group = series.Group;
        _ = group.SeriesList.DetachItem(series);
        ChartGroupMover.RemoveIfEmpty(chart.PlotArea, group);
    }

    /// <summary>Numbers the plot order without gaps. The filtered series keep their places between the others.</summary>
    /// <param name="chart">The chart.</param>
    /// <param name="plotted">The plotted series in their order.</param>
    internal static void Renumber(Chart chart, IReadOnlyList<ChartSeries> plotted)
    {
        List<ChartSeries> all = [.. plotted];
        foreach (ChartSeries filtered in chart.PlotArea.GroupList.SelectMany(static group => group.SeriesList).Where(static series => series.IsFiltered).OrderBy(static series => series.Order))
        {
            all.Insert(Math.Min(filtered.Order, all.Count), filtered);
        }

        for (int order = 0; order < all.Count; order++)
        {
            all[order].Order = order;
        }
    }

    private static ChartValue ToValue(double? value)
    {
        return value is { } number ? ChartValue.FromNumber(number) : ChartValue.Blank;
    }

    private static void WriteNewSeries(ChartDataEditor editor, ChartSeries series, ChartSeries? neighbor, bool isBefore, string name, IReadOnlyList<double?> values)
    {
        // The new series refers to nothing yet, so the bounds are those of the others.
        ChartWorkbook workbook = editor.Workbook;
        PlotBy by = editor.By;
        DataBlock? main = ChartDataLayout.FindMainBlock(neighbor);
        DataBlock? bounds = ChartDataLayout.GetBounds(editor.Chart);
        if ((main ?? bounds) is not { } sheetBlock)
        {
            if (neighbor is not null)
            {
                throw new InvalidOperationException("The values of the chart are not in one range of cells, so there is no place for a new series. Set a range with SetReference first.");
            }

            // The first line is for the categories.
            sheetBlock = new DataBlock(workbook.Worksheets[0].Name, 1, 1, 1, 1);
        }

        int first = sheetBlock.First(by);
        int header = DataBlock.Parse(neighbor?.Name.Formula)?.First(by) ?? first - 1;
        int width = series.Group.Kind == ChartGroupKind.Bubble ? 2 : 1;
        int line = neighbor is null
            ? ChartDataLayout.GetShape(series.Group) == ChartLayoutShape.ValuesOnly ? 0 : 1
            : isBefore && main is { } next
                ? next.FirstLine(by)
                : (bounds is { } all && all.IsOnSheetOf(sheetBlock) ? all : sheetBlock).LastLine(by) + 1;
        if (neighbor is not null)
        {
            editor.InsertLines(sheetBlock, line, width);
        }

        DataBlock block = editor.Resize(DataBlock.Of(sheetBlock.Sheet, by, line, line, first, first), Math.Max(values.Count, 1));
        for (int index = 0; index < values.Count; index++)
        {
            ChartDataEditor.SetNumber(editor.GetCell(block, line, first + index), values[index]);
        }

        if (header >= 0)
        {
            editor.GetCell(block, line, header).SetValue(name);
            editor.Refer(series.Name, DataBlock.Of(block.Sheet, by, line, line, header, header));
        }
        else
        {
            series.Name.SetLiteral(name);
        }

        editor.Refer(ChartDataLayout.GetOrCreateMain(series), block);
        if (width == 2)
        {
            // A bubble needs a size to be seen.
            for (int index = 0; index < values.Count; index++)
            {
                ChartDataEditor.SetNumber(editor.GetCell(block, line + 1, first + index), values[index] is null ? null : 1);
            }

            editor.Refer(series.GetOrCreateDimension(ChartDimension.BubbleSizes), block.WithLines(by, line + 1, line + 1));
        }

        if (neighbor is { Categories.Source: not ChartValueSource.None })
        {
            series.Categories.SetContent(neighbor.Categories.Content);
        }
    }

    private static bool IsLineUsed(Chart chart, DataBlock line, PlotBy by)
    {
        foreach (ChartElement holder in ChartReferences.GetAll(chart))
        {
            if (DataBlock.Parse(ChartReferences.GetFormula(holder)) is { } block && block.IsOnSheetOf(line) && block.FirstLine(by) <= line.LastLine(by) && block.LastLine(by) >= line.FirstLine(by))
            {
                return true;
            }
        }

        return false;
    }

    private ChartWorkbook? GetWorkbookIfOpen()
    {
        return _handle?.Workbook;
    }

    private void RequireOwn(ChartSeries series)
    {
        if (!ReferenceEquals(series.ChartOrNull, Chart))
        {
            throw new ArgumentException("The series does not belong to this chart.", nameof(series));
        }
    }
}
