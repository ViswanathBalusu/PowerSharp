// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Spreadsheet;

namespace PowerSharp.Charts;

/// <summary>A rectangle of cells that a chart refers to. A line is a column when the series lie in columns, and a row otherwise; a position is the cell of a point on it.</summary>
/// <param name="Sheet">The worksheet as the reference names it, or <see langword="null"/> for the first one.</param>
/// <param name="FirstRow">The first row, from 0.</param>
/// <param name="FirstColumn">The first column, from 0.</param>
/// <param name="LastRow">The last row.</param>
/// <param name="LastColumn">The last column.</param>
internal readonly record struct DataBlock(string? Sheet, int FirstRow, int FirstColumn, int LastRow, int LastColumn)
{
    public static DataBlock Of(string? sheet, PlotBy by, int firstLine, int lastLine, int first, int last)
    {
        return by == PlotBy.Columns ? new DataBlock(sheet, first, firstLine, last, lastLine) : new DataBlock(sheet, firstLine, first, lastLine, last);
    }

    /// <summary>Reads the text of a reference.</summary>
    /// <param name="formula">The text.</param>
    /// <returns>The rectangle, or <see langword="null"/> for a name, a union, whole rows or columns, or no reference.</returns>
    public static DataBlock? Parse(string? formula)
    {
        if (formula is null || !CellReferenceReader.TryParse(formula, out ParsedReference? parsed, out _) || parsed.Kind != ReferenceKind.Area)
        {
            return null;
        }

        ReferenceArea area = parsed.Areas[0];
        if (area.Kind is not (ReferenceAreaKind.Cell or ReferenceAreaKind.Range))
        {
            return null;
        }

        CellReference a = area.Range.Start;
        CellReference b = area.Range.End;
        return new DataBlock(a.Sheet ?? parsed.Sheet, Math.Min(a.Row, b.Row), Math.Min(a.Column, b.Column), Math.Max(a.Row, b.Row), Math.Max(a.Column, b.Column));
    }

    public int FirstLine(PlotBy by)
    {
        return by == PlotBy.Columns ? FirstColumn : FirstRow;
    }

    public int LastLine(PlotBy by)
    {
        return by == PlotBy.Columns ? LastColumn : LastRow;
    }

    public int First(PlotBy by)
    {
        return by == PlotBy.Columns ? FirstRow : FirstColumn;
    }

    public int Last(PlotBy by)
    {
        return by == PlotBy.Columns ? LastRow : LastColumn;
    }

    public int Lines(PlotBy by)
    {
        return LastLine(by) - FirstLine(by) + 1;
    }

    public int Positions(PlotBy by)
    {
        return Last(by) - First(by) + 1;
    }

    public DataBlock WithPositions(PlotBy by, int first, int last)
    {
        return Of(Sheet, by, FirstLine(by), LastLine(by), first, last);
    }

    public DataBlock WithLines(PlotBy by, int firstLine, int lastLine)
    {
        return Of(Sheet, by, firstLine, lastLine, First(by), Last(by));
    }

    public DataBlock Union(DataBlock other)
    {
        return new DataBlock(Sheet, Math.Min(FirstRow, other.FirstRow), Math.Min(FirstColumn, other.FirstColumn), Math.Max(LastRow, other.LastRow), Math.Max(LastColumn, other.LastColumn));
    }

    public bool IsOnSheetOf(DataBlock other)
    {
        return string.Equals(Sheet, other.Sheet, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Writes the rectangle as an absolute reference; the name of the worksheet has quotes when it needs them.</summary>
    /// <returns>The reference.</returns>
    public string Format()
    {
        var start = new CellReference(FirstRow, FirstColumn, RowAbsolute: true, ColumnAbsolute: true, Sheet);
        return FirstRow == LastRow && FirstColumn == LastColumn
            ? CellReferenceFormatter.Format(start)
            : CellReferenceFormatter.Format(new CellRange(start, new CellReference(LastRow, LastColumn, RowAbsolute: true, ColumnAbsolute: true, Sheet)));
    }
}

/// <summary>Which dimensions the lines of a data range hold (spec 16 section 6.8).</summary>
internal enum ChartLayoutShape
{
    /// <summary>Categories, then a line of values for each series.</summary>
    Categories,

    /// <summary>X values, then a line of Y values for each series.</summary>
    Scatter,

    /// <summary>X values, then a line of Y values and one of sizes for each series.</summary>
    Bubble,

    /// <summary>The levels of a hierarchy from the outer one to the leaves, then the sizes.</summary>
    Hierarchy,

    /// <summary>Only a line of values for each series.</summary>
    ValuesOnly,

    /// <summary>The names of places from the outer one to the inner one, then the values that color them.</summary>
    Geography,
}

/// <summary>A data range with its layout.</summary>
/// <param name="Block">All cells, the empty corner included.</param>
/// <param name="By">Whether a series is a column or a row.</param>
/// <param name="HeaderCount">The number of positions with series names.</param>
/// <param name="LevelCount">The number of lines with categories.</param>
internal readonly record struct ChartDataRectangle(DataBlock Block, PlotBy By, int HeaderCount, int LevelCount);

/// <summary>Finds the data range of a chart in its references (spec 16 section 6.8). It needs no workbook.</summary>
internal static class ChartDataLayout
{
    public static ChartLayoutShape GetShape(ChartGroup group)
    {
        return group switch
        {
            ScatterChartGroup => ChartLayoutShape.Scatter,
            BubbleChartGroup => ChartLayoutShape.Bubble,

            // The bins of a histogram can be categories, which have a line then.
            ExtendedChartGroup { Layout: ExtendedChartLayout.Histogram or ExtendedChartLayout.Pareto } bins when bins.SeriesList.Any(static series => series.Categories.Source != ChartValueSource.None) => ChartLayoutShape.Categories,
            ExtendedChartGroup extended => GetShape(extended.Layout),
            _ => ChartLayoutShape.Categories,
        };
    }

    public static ChartLayoutShape GetShape(ExtendedChartLayout layout)
    {
        return layout switch
        {
            ExtendedChartLayout.Treemap or ExtendedChartLayout.Sunburst => ChartLayoutShape.Hierarchy,
            ExtendedChartLayout.Histogram or ExtendedChartLayout.Pareto => ChartLayoutShape.ValuesOnly,
            ExtendedChartLayout.RegionMap => ChartLayoutShape.Geography,
            _ => ChartLayoutShape.Categories,
        };
    }

    /// <summary>Gets the dimension that a line of a series holds.</summary>
    /// <param name="series">The series.</param>
    /// <param name="shape">The shape of the data.</param>
    /// <returns>The dimension, or <see langword="null"/>.</returns>
    public static ChartValues? GetMain(ChartSeries series, ChartLayoutShape shape)
    {
        return shape switch
        {
            ChartLayoutShape.Hierarchy => series.Sizes,
            ChartLayoutShape.Geography => series.ColorValues,
            _ => series.Values,
        };
    }

    /// <summary>Gets the dimension that the line of a series in a group holds, adding it when the series has none.</summary>
    /// <param name="series">The series, which must be in a group.</param>
    /// <returns>The sizes of a hierarchy, the color values of a map, and otherwise the values.</returns>
    public static ChartValues GetOrCreateMain(ChartSeries series)
    {
        return series.GetOrCreateDimension(GetShape(series.Group) switch
        {
            ChartLayoutShape.Hierarchy => ChartDimension.Sizes,
            ChartLayoutShape.Geography => ChartDimension.ColorValues,
            _ => ChartDimension.Values,
        });
    }

    /// <summary>Gets the cells of <see cref="GetOrCreateMain"/>.</summary>
    /// <param name="series">The series, or <see langword="null"/>.</param>
    /// <returns>The cells, or <see langword="null"/> when they are not one rectangle.</returns>
    public static DataBlock? FindMainBlock(ChartSeries? series)
    {
        return series is null ? null : DataBlock.Parse(GetMain(series, GetShape(series.Group))?.Formula);
    }

    /// <summary>Finds how the series lie from the shape of their references.</summary>
    /// <param name="chart">The chart.</param>
    /// <returns>The direction, or <see langword="null"/> when the references do not say.</returns>
    public static PlotBy? FindPlotBy(Chart chart)
    {
        foreach (ChartSeries series in chart.Series)
        {
            DataBlock? values = DataBlock.Parse(GetMain(series, GetShape(series.Group))?.Formula);
            if (values is { } block)
            {
                if (block.LastRow > block.FirstRow != block.LastColumn > block.FirstColumn)
                {
                    return block.LastRow > block.FirstRow ? PlotBy.Columns : PlotBy.Rows;
                }

                if (DataBlock.Parse(series.Name.Formula) is { } name && block.FirstRow == name.FirstRow != (block.FirstColumn == name.FirstColumn))
                {
                    return block.FirstColumn == name.FirstColumn ? PlotBy.Columns : PlotBy.Rows;
                }
            }
        }

        return null;
    }

    /// <summary>Gets the smallest rectangle around the names, categories and values of the plotted series on one worksheet.</summary>
    /// <param name="chart">The chart.</param>
    /// <returns>The rectangle, or <see langword="null"/> when no reference is one, or when they are on several worksheets.</returns>
    public static DataBlock? GetBounds(Chart chart)
    {
        DataBlock? bounds = null;
        foreach (ChartSeries series in chart.Series)
        {
            foreach (string? formula in ChartReferences.GetDimensions(series).Select(static values => values.Formula).Prepend(series.Name.Formula))
            {
                if (DataBlock.Parse(formula) is not { } block)
                {
                    continue;
                }

                if (bounds is { } known && !known.IsOnSheetOf(block))
                {
                    return null;
                }

                bounds = bounds?.Union(block) ?? block;
            }
        }

        return bounds;
    }

    /// <summary>Gets the data range when the references of all plotted series are exactly the layout of one.</summary>
    /// <param name="chart">The chart.</param>
    /// <returns>The range, or <see langword="null"/>.</returns>
    public static ChartDataRectangle? Find(Chart chart)
    {
        IReadOnlyList<ChartSeries> series = chart.Series;
        if (series.Count == 0 || GetBounds(chart) is not { } bounds)
        {
            return null;
        }

        ChartLayoutShape shape = GetShape(series[0].Group);
        if (series.Any(item => GetShape(item.Group) != shape))
        {
            return null;
        }

        PlotBy by = chart.Data.PlotBy;
        var actual = new List<ChartSeriesReferences>();
        foreach (ChartSeries item in series)
        {
            if (GetReferences(item, shape) is not { } references)
            {
                return null;
            }

            actual.Add(references);
        }

        ChartSeriesReferences first = actual[0];
        var rectangle = new ChartDataRectangle(bounds, by, first.Name?.Positions(by) ?? 0, first.Categories?.Lines(by) ?? 0);

        // Series can be plotted in another order than they lie in.
        actual.Sort((left, right) => left.Main.FirstLine(by).CompareTo(right.Main.FirstLine(by)));
        return ChartReferenceBuilder.TryBuild(rectangle, shape, out IReadOnlyList<ChartSeriesReferences>? expected) && expected.SequenceEqual(actual) ? rectangle : null;
    }

    // Null when a dimension has another source than one rectangle.
    private static ChartSeriesReferences? GetReferences(ChartSeries series, ChartLayoutShape shape)
    {
        bool isValid = true;
        DataBlock? name = Read(series.Name.Kind == ChartTextKind.None, series.Name.Formula);
        DataBlock? categories = Read(series.Categories.Source == ChartValueSource.None, series.Categories.Formula);
        DataBlock? main = DataBlock.Parse(GetMain(series, shape)?.Formula);
        DataBlock? sizes = shape == ChartLayoutShape.Bubble ? Read(series.BubbleSizes is not { Source: not ChartValueSource.None }, series.BubbleSizes?.Formula) : null;
        return isValid && main is { } block ? new ChartSeriesReferences(name, categories, block, sizes) : null;

        DataBlock? Read(bool isAbsent, string? formula)
        {
            DataBlock? read = DataBlock.Parse(formula);
            isValid &= isAbsent || read is not null;
            return read;
        }
    }
}
