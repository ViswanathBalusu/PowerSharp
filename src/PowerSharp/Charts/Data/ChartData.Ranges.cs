// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using PowerSharp.Spreadsheet;

namespace PowerSharp.Charts;

public sealed partial class ChartData
{
    /// <summary>Gets the range with the names, categories and values of all plotted series (FR-CHM-256).</summary>
    /// <returns>The range, for example <c>Sheet1!$A$1:$D$5</c>, or <see langword="null"/> when the references of the chart are not one table.</returns>
    public string? GetDataRange()
    {
        return ChartDataLayout.Find(Chart)?.Block.Format();
    }

    /// <summary>
    /// Takes the data of the chart from a range (FR-CHM-256): series names in the first row, categories in the first column, or the other way round. Leading columns without a header are all categories; in a
    /// treemap, sunburst or region map all columns but the last one are.
    /// Series keep their formats by position; missing ones are added and those beyond the range are removed.
    /// </summary>
    /// <param name="range">The range.</param>
    /// <param name="plotBy">Whether a series is a column or a row, or <see langword="null"/> to leave that as it is.</param>
    /// <exception cref="InvalidCellReferenceException"><paramref name="range"/> is not a reference.</exception>
    /// <exception cref="ArgumentException"><paramref name="range"/> is not one rectangle of an existing worksheet, or has no room for a series.</exception>
    /// <exception cref="ChartWorkbookException">The chart has no workbook that can be read.</exception>
    /// <exception cref="Primitives.Diagnostics.FeatureNotSupportedException">The chart is a pivot chart.</exception>
    public void SetDataRange(string range, PlotBy? plotBy = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(range);
        if (plotBy is { } given)
        {
            ModelProperty.ThrowIfUndefined(given, nameof(plotBy));
        }

        _ = CellReferenceReader.Parse(range, Reporter);
        DataBlock block = DataBlock.Parse(range) ?? throw new ArgumentException("The range must be one rectangle of cells.", nameof(range));
        ChartDataEditor.Run(Chart, editor =>
        {
            Worksheet sheet = editor.Workbook.Worksheets.FirstOrDefault(sheet => block.Sheet is null || string.Equals(sheet.Name, block.Sheet, StringComparison.OrdinalIgnoreCase))
                ?? throw new ArgumentException("The workbook of the chart has no worksheet " + block.Sheet + ".", nameof(range));
            block = block with { Sheet = sheet.Name };
            PlotBy by = plotBy ?? editor.By;
            ChartLayoutShape shape = GetShape(editor.Chart);
            int headers = block.Positions(by) > 1 ? 1 : 0;
            if (shape == ChartLayoutShape.ValuesOnly && block.Lines(by) > 1)
            {
                Cell first = by == PlotBy.Columns ? sheet[block.FirstRow + headers, block.FirstColumn] : sheet[block.FirstRow, block.FirstColumn + headers];
                shape = first.Value.Kind == CellValueKind.Text ? ChartLayoutShape.Categories : shape;
            }

            var rectangle = new ChartDataRectangle(block, by, headers, CountLevels(sheet, block, by, headers, shape));
            Bind(editor, rectangle, shape, dropPoints: false);
        });
    }

    /// <summary>Makes the categories the series and the series the categories (FR-CHM-257). The cells stay where they are; the formats of points are dropped.</summary>
    /// <exception cref="InvalidOperationException">The references of the series do not form one rectangle, or the chart is a histogram, Pareto chart, treemap, sunburst or region map, whose rows are no series.</exception>
    /// <exception cref="ChartWorkbookException">The chart has no workbook that can be read.</exception>
    /// <exception cref="Primitives.Diagnostics.FeatureNotSupportedException">The chart is a pivot chart.</exception>
    public void SwitchRowColumn()
    {
        ChartDataEditor.Run(Chart, static editor =>
        {
            ChartDataRectangle range = ChartDataLayout.Find(editor.Chart) ?? throw new InvalidOperationException("The series references do not form one rectangle.");
            if (GetShape(editor.Chart) is ChartLayoutShape.Hierarchy or ChartLayoutShape.Geography or ChartLayoutShape.ValuesOnly)
            {
                throw new InvalidOperationException("The rows and columns of the data of a chart of the type " + editor.Chart.Type + " cannot change places.");
            }

            _ = editor.Workbook;
            PlotBy by = range.By == PlotBy.Columns ? PlotBy.Rows : PlotBy.Columns;
            Bind(editor, new ChartDataRectangle(range.Block, by, range.LevelCount, range.HeaderCount), GetShape(editor.Chart), dropPoints: true);
        });
    }

    private static ChartLayoutShape GetShape(Chart chart)
    {
        return chart.Series is [var first, ..] ? ChartDataLayout.GetShape(first.Group) : ChartLayoutShape.Categories;
    }

    // The header cells of category columns are empty, or have the name that a table gives an empty one.
    private static int CountLevels(Worksheet sheet, DataBlock block, PlotBy by, int headers, ChartLayoutShape shape)
    {
        int width = shape == ChartLayoutShape.Bubble ? 2 : 1;
        int most = block.Lines(by) - width;
        if (most <= 0)
        {
            return 0;
        }

        if (shape == ChartLayoutShape.ValuesOnly)
        {
            return 0;
        }

        if (shape is ChartLayoutShape.Hierarchy or ChartLayoutShape.Geography)
        {
            return most;
        }

        if (shape != ChartLayoutShape.Categories || headers == 0)
        {
            return 1;
        }

        int count = 0;
        while (count < most)
        {
            int line = block.FirstLine(by) + count;
            CellValue header = (by == PlotBy.Columns ? sheet[block.FirstRow, line] : sheet[line, block.FirstColumn]).Value;
            bool isEmpty = header.IsEmpty
                || (header.Kind == CellValueKind.Text && (string.IsNullOrWhiteSpace(header.Text) || header.Text == "Column" + (count + 1).ToString(CultureInfo.InvariantCulture)));
            if (!isEmpty)
            {
                break;
            }

            count++;
        }

        return Math.Max(count, 1);
    }

    private static void Bind(ChartDataEditor editor, ChartDataRectangle range, ChartLayoutShape shape, bool dropPoints)
    {
        if (!ChartReferenceBuilder.TryBuild(range, shape, out IReadOnlyList<ChartSeriesReferences>? references))
        {
            throw new ArgumentException("The range " + range.Block.Format() + " has no room for the names, categories and values of a series.", nameof(range));
        }

        Chart chart = editor.Chart;
        var legend = LegendOverrideMap.Capture(chart);
        List<ChartSeries> plotted = [.. chart.Series];
        for (int index = plotted.Count; index < references.Count; index++)
        {
            plotted.Add(AttachNew(chart, plotted.Count == 0 ? null : plotted[^1], null));
        }

        for (int index = plotted.Count - 1; index >= references.Count; index--)
        {
            Detach(chart, plotted[index]);
            plotted.RemoveAt(index);
        }

        chart.Data.SetPlotBy(range.By);
        for (int index = 0; index < plotted.Count; index++)
        {
            ChartSeries series = plotted[index];
            ChartSeriesReferences cells = references[index];
            if (cells.Name is { } name)
            {
                editor.Refer(series.Name, name);
            }
            else
            {
                series.Name.Clear();
            }

            if (cells.Categories is { } categories)
            {
                editor.Refer(series.Categories, categories);
            }
            else
            {
                series.Categories.SetContent(ChartValueContent.Empty);
            }

            editor.Refer(ChartDataLayout.GetOrCreateMain(series), cells.Main);
            if (cells.Sizes is { } sizes)
            {
                editor.Refer(series.GetOrCreateDimension(ChartDimension.BubbleSizes), sizes);
            }

            if (dropPoints)
            {
                series.PointFormatList.Rekey(static _ => null, static (_, _) => { });
                series.HierarchyFormats.Rekey(static _ => null, static (_, _) => { });
                series.DataLabels?.LabelList.Rekey(static _ => null, static (_, _) => { });
            }
        }

        Renumber(chart, plotted);
        legend.Apply();
    }
}
