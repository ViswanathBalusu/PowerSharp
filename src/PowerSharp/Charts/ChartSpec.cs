// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using PowerSharp.Spreadsheet;

namespace PowerSharp.Charts;

/// <summary>Where the legend of a <see cref="ChartSpec"/> is.</summary>
public enum ChartSpecLegend
{
    /// <summary>No legend.</summary>
    None = 0,

    /// <summary>Right.</summary>
    Right = 1,

    /// <summary>Left.</summary>
    Left = 2,

    /// <summary>Top.</summary>
    Top = 3,

    /// <summary>Bottom.</summary>
    Bottom = 4,

    /// <summary>The top right corner.</summary>
    TopRight = 5,
}

/// <summary>
/// A chart written down: what <c>addChart</c> takes (spec 16 sections 3.20 and 12.3). <see cref="Chart.ToSpec"/> reads it from a chart and <see cref="Apply"/> writes it into one; a
/// member that is <see langword="null"/> leaves what the chart has.
/// </summary>
public sealed record ChartSpec
{
    /// <summary>The value of <see cref="Title"/> for the automatic title.</summary>
    public const string AutomaticTitle = "auto";

    /// <summary>The value of <see cref="AltText"/> that takes the alternative text of the summary of the chart.</summary>
    public const string SummaryAltText = "summary";

    /// <summary>Gets the type; <see cref="ChartType.Combination"/> takes the types of the series.</summary>
    public ChartType Type { get; init; } = ChartType.ClusteredColumn;

    /// <summary>Gets the data.</summary>
    public ChartSpecData? Data { get; init; }

    /// <summary>Gets the title: a text, <see cref="AutomaticTitle"/>, or an empty text for none.</summary>
    public string? Title { get; init; }

    /// <summary>Gets the legend.</summary>
    public ChartSpecLegend? Legend { get; init; }

    /// <summary>Gets the number of the chart style, 1 to 48.</summary>
    public int? Style { get; init; }

    /// <summary>Gets the name of a color palette. It cannot be read back from a chart.</summary>
    public string? Palette { get; init; }

    /// <summary>Gets the data labels of the chart groups.</summary>
    public ChartSpecDataLabels? DataLabels { get; init; }

    /// <summary>Gets the number format of the values.</summary>
    public string? NumberFormat { get; init; }

    /// <summary>Gets the alternative text.</summary>
    public string? AltText { get; init; }

    /// <summary>Gets the options of axes.</summary>
    public IReadOnlyList<ChartSpecAxis>? Axes { get; init; }

    /// <summary>Writes the chart, as one change.</summary>
    /// <param name="chart">The chart.</param>
    /// <exception cref="ArgumentException">The data of the specification cannot be used.</exception>
    /// <exception cref="ChartCombinationException">The types cannot be combined.</exception>
    /// <exception cref="ChartWorkbookException">The chart has no workbook that can be read.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.FeatureNotSupportedException">The chart is a pivot chart.</exception>
    public void Apply(Chart chart)
    {
        ArgumentNullException.ThrowIfNull(chart);
        ChartSpecWriter.Write(this, chart);
    }
}

/// <summary>The categories and the series of a <see cref="ChartSpec"/>.</summary>
public sealed record ChartSpecData
{
    /// <summary>Gets the categories as texts.</summary>
    public IReadOnlyList<string?>? Categories { get; init; }

    /// <summary>Gets the format of categories that are numbers or dates, written as invariant numbers in <see cref="Categories"/>.</summary>
    public string? CategoryNumberFormat { get; init; }

    /// <summary>Gets several levels of categories, the one next to the axis first.</summary>
    public IReadOnlyList<IReadOnlyList<string?>>? Levels { get; init; }

    /// <summary>Gets the series.</summary>
    public IReadOnlyList<ChartSpecSeries> Series
    {
        get;

        // The JSON source generator sets what the JSON does not have to null.
        init => field = value ?? [];
    } = [];
}

/// <summary>One series of a <see cref="ChartSpec"/>.</summary>
public sealed record ChartSpecSeries
{
    /// <summary>Gets the name.</summary>
    public string? Name { get; init; }

    /// <summary>Gets the values; <see langword="null"/> is a blank.</summary>
    public IReadOnlyList<double?>? Values { get; init; }

    /// <summary>Gets the X values of a scatter or bubble series.</summary>
    public IReadOnlyList<double?>? XValues { get; init; }

    /// <summary>Gets the sizes of bubbles.</summary>
    public IReadOnlyList<double?>? BubbleSizes { get; init; }

    /// <summary>Gets the sizes of a hierarchy chart.</summary>
    public IReadOnlyList<double?>? Sizes { get; init; }

    /// <summary>Gets the type, where it is not that of the chart.</summary>
    public ChartType? Type { get; init; }

    /// <summary>Gets the axis group.</summary>
    public AxisGroup? AxisGroup { get; init; }

    /// <summary>Gets the data labels of the series.</summary>
    public ChartSpecDataLabels? DataLabels { get; init; }
}

/// <summary>The parts of data labels.</summary>
public sealed record ChartSpecDataLabels
{
    /// <summary>Gets whether the value is shown.</summary>
    public bool? Value { get; init; }

    /// <summary>Gets whether the category is shown.</summary>
    public bool? CategoryName { get; init; }

    /// <summary>Gets whether the series name is shown.</summary>
    public bool? SeriesName { get; init; }

    /// <summary>Gets whether the percentage is shown.</summary>
    public bool? Percentage { get; init; }

    /// <summary>Gets whether the bubble size is shown.</summary>
    public bool? BubbleSize { get; init; }

    /// <summary>Gets whether the legend key is shown.</summary>
    public bool? LegendKey { get; init; }

    /// <summary>Gets the position.</summary>
    public DataLabelPosition? Position { get; init; }

    /// <summary>Gets the number format.</summary>
    public string? NumberFormat { get; init; }
}

/// <summary>The options of one axis.</summary>
public sealed record ChartSpecAxis
{
    /// <summary>Gets which axis.</summary>
    public required AxisRole Role { get; init; }

    /// <summary>Gets the title; an empty text for none.</summary>
    public string? Title { get; init; }

    /// <summary>Gets the lower bound.</summary>
    public double? Minimum { get; init; }

    /// <summary>Gets the upper bound.</summary>
    public double? Maximum { get; init; }

    /// <summary>Gets the base of a logarithmic scale.</summary>
    public double? LogBase { get; init; }

    /// <summary>Gets whether the axis runs the other way.</summary>
    public bool? Reversed { get; init; }

    /// <summary>Gets the number format of the labels.</summary>
    public string? NumberFormat { get; init; }

    /// <summary>Gets whether there are major gridlines.</summary>
    public bool? MajorGridlines { get; init; }

    /// <summary>Gets whether there are minor gridlines.</summary>
    public bool? MinorGridlines { get; init; }

    /// <summary>Gets whether the axis is deleted.</summary>
    public bool? Deleted { get; init; }
}

/// <summary>What <see cref="Chart.ToSpec"/> reads.</summary>
public sealed record ChartSpecOptions
{
    /// <summary>Gets a value indicating whether the categories and values are read.</summary>
    public bool IncludeData { get; init; } = true;
}

public sealed partial class Chart
{
    /// <summary>Writes the chart down (FR-CHM-400).</summary>
    /// <param name="options">What is read.</param>
    /// <returns>The specification.</returns>
    public ChartSpec ToSpec(ChartSpecOptions? options = null)
    {
        return ChartSpecReader.Read(this, options ?? new ChartSpecOptions());
    }
}

internal static class ChartSpecReader
{
    public static ChartSpec Read(Chart chart, ChartSpecOptions options)
    {
        ChartType type = chart.Type;
        ChartSpecData? data = options.IncludeData ? ReadData(chart) : null;
        List<ChartSpecAxis> axes = [.. chart.PlotArea.Axes.Select(static axis => new ChartSpecAxis
        {
            Role = axis.Role,
            Title = axis.Title is { } title ? title.GetEffectiveText() : string.Empty,
            Minimum = axis.Scaling.Minimum,
            Maximum = axis.Scaling.Maximum,
            LogBase = axis.Scaling.LogBase,
            Reversed = axis.Scaling.Orientation == AxisOrientation.MaxMin,
            NumberFormat = axis.NumberFormat is { SourceLinked: false } format ? format.FormatCode : null,
            MajorGridlines = axis.MajorGridlines is not null,
            MinorGridlines = axis.MinorGridlines is not null,
            Deleted = axis.IsDeleted,
        })];
        return new ChartSpec
        {
            Type = type,
            Data = data,
            Title = chart.Title is { Text: not null } title ? title.GetEffectiveText() : chart.Title is null && chart.AutoTitleDeleted ? string.Empty : ChartSpec.AutomaticTitle,
            Legend = chart.Legend is not { } legend ? ChartSpecLegend.None : ToSpec(legend.Position),
            Style = chart.Style.Number,
            DataLabels = ReadLabels(chart.PlotArea.Groups.Count > 0 ? chart.PlotArea.Groups[0].DataLabels : null),
            NumberFormat = chart.Series.Select(static series => series.Values.FormatCode).FirstOrDefault(static code => code is not null and not "General"),
            AltText = (chart.Parent as ChartFrame)?.AltText,
            Axes = axes.Count == 0 ? null : axes,
        };
    }

    public static ChartSpecData ReadData(Chart chart)
    {
        IReadOnlyList<ChartSeries> all = chart.Series;
        bool xy = all is [{ Group.Kind: ChartGroupKind.Scatter or ChartGroupKind.Bubble }, ..];
        ChartType type = chart.Type;
        ChartValues? categories = all.Select(static series => series.Categories).FirstOrDefault(static values => values.PointCount > 0);
        List<string?>? texts = null;
        List<IReadOnlyList<string?>>? levels = null;
        string? format = null;
        if (!xy && categories is not null)
        {
            if (categories.LevelCount > 1)
            {
                levels = [.. Enumerable.Range(0, categories.LevelCount).Select(level => (IReadOnlyList<string?>)[.. Enumerable.Range(0, categories.PointCount).Select(i => Text(categories.GetValue(i, level)))])];
            }
            else
            {
                format = categories[0].Kind != ChartValueKind.Number ? null : categories.FormatCode ?? "General";
                texts = [.. Enumerable.Range(0, categories.PointCount).Select(i => Text(categories[i]))];
            }
        }

        return new ChartSpecData
        {
            Categories = texts,
            CategoryNumberFormat = format,
            Levels = levels,
            Series = [.. all.Select(series =>
            {
                ChartLayoutShape shape = ChartDataLayout.GetShape(series.Group);
                IReadOnlyList<double?>? main = Numbers(ChartDataLayout.GetMain(series, shape) ?? series.Values);
                return new ChartSpecSeries
                {
                    Name = series.GetEffectiveName(),
                    Values = shape == ChartLayoutShape.Hierarchy ? null : main,
                    Sizes = shape == ChartLayoutShape.Hierarchy ? main : null,
                    XValues = xy ? Numbers(series.XValues) : null,
                    BubbleSizes = series.BubbleSizes is { PointCount: > 0 } sizes ? Numbers(sizes) : null,
                    Type = type == ChartType.Combination || series.Type != type ? series.Type : null,
                    AxisGroup = series.Group.AxisGroup == AxisGroup.Secondary ? AxisGroup.Secondary : null,
                    DataLabels = ReadLabels(series.DataLabels),
                };
            })],
        };
    }

    public static ChartSpecDataLabels? ReadLabels(DataLabelSettings? labels)
    {
        return labels is null
            ? null
            : new ChartSpecDataLabels
            {
                Value = labels.ShowValue,
                CategoryName = labels.ShowCategoryName,
                SeriesName = labels.ShowSeriesName,
                Percentage = labels.ShowPercentage,
                BubbleSize = labels.ShowBubbleSize,
                LegendKey = labels.ShowLegendKey,
                Position = labels.Position,
                NumberFormat = labels.NumberFormat?.FormatCode,
            };
    }

    private static ChartSpecLegend ToSpec(LegendPosition position)
    {
        return position switch
        {
            LegendPosition.Left => ChartSpecLegend.Left,
            LegendPosition.Top => ChartSpecLegend.Top,
            LegendPosition.Bottom => ChartSpecLegend.Bottom,
            LegendPosition.TopRight => ChartSpecLegend.TopRight,
            _ => ChartSpecLegend.Right,
        };
    }

    private static string? Text(ChartValue value)
    {
        return value.Kind switch
        {
            ChartValueKind.Number => value.Number.ToString("R", CultureInfo.InvariantCulture),
            ChartValueKind.Blank => null,
            _ => value.Text,
        };
    }

    private static double?[] Numbers(ChartValues values)
    {
        double?[] numbers = new double?[values.PointCount];
        for (int i = 0; i < numbers.Length; i++)
        {
            numbers[i] = values[i] is { Kind: ChartValueKind.Number } value ? value.Number : null;
        }

        return numbers;
    }
}

/// <summary>Writes a specification into a chart.</summary>
internal static class ChartSpecWriter
{
    public static void Write(ChartSpec spec, Chart chart)
    {
        ChartDataEditor.Run(chart, editing =>
        {
            // A stock chart needs its series before it can have its type; the X values of the others need the type first.
            bool stock = spec.Type is ChartType.HighLowClose or ChartType.OpenHighLowClose or ChartType.VolumeHighLowClose or ChartType.VolumeOpenHighLowClose;
            if (spec.Data is { } first && stock)
            {
                WriteData(chart, first);
            }

            if (spec.Type is not (ChartType.Combination or ChartType.Unknown) && chart.Type != spec.Type && chart.Series.Count > 0)
            {
                _ = chart.SetType(spec.Type);
            }

            if (spec.Data is { } data && !stock)
            {
                WriteData(chart, data);
            }

            WriteOptions(spec, chart);
        });
    }

    /// <summary>Writes everything but the type and the data.</summary>
    public static void WriteOptions(ChartSpec spec, Chart chart)
    {
        if (spec.Title is { } title)
        {
            if (title.Length == 0)
            {
                chart.RemoveTitle();
            }
            else if (title == ChartSpec.AutomaticTitle)
            {
                _ = chart.ShowAutomaticTitle();
            }
            else
            {
                _ = chart.SetTitle(title);
            }
        }

        if (spec.Legend is { } legend)
        {
            if (legend == ChartSpecLegend.None)
            {
                chart.HideLegend();
            }
            else
            {
                LegendPosition position = legend switch
                {
                    ChartSpecLegend.Left => LegendPosition.Left,
                    ChartSpecLegend.Top => LegendPosition.Top,
                    ChartSpecLegend.Bottom => LegendPosition.Bottom,
                    ChartSpecLegend.TopRight => LegendPosition.TopRight,
                    _ => LegendPosition.Right,
                };
                if (chart.Legend is { } present)
                {
                    present.Position = position;
                }
                else
                {
                    _ = chart.ShowLegend(position);
                }
            }
        }

        if (spec.Palette is not null || (spec.Style is { } wanted && wanted != chart.Style.Number))
        {
            chart.ApplyStyle(spec.Style is { } number ? new ChartStyle(number) : chart.Style, spec.Palette);
        }

        foreach (ChartSpecAxis options in spec.Axes ?? [])
        {
            if (chart.PlotArea.GetAxis(options.Role) is { } axis)
            {
                WriteAxis(axis, options);
            }
        }

        if (spec.DataLabels is { } labels)
        {
            foreach (ChartGroup group in chart.PlotArea.Groups)
            {
                WriteLabels(group.GetOrCreateDataLabels(), labels);
            }
        }

        if (spec.NumberFormat is { } format)
        {
            WriteNumberFormat(chart, format);
        }

        if (spec.AltText is { } altText && chart.Parent is ChartFrame frame)
        {
            frame.AltText = altText == ChartSpec.SummaryAltText ? chart.CreateSummary().AltText : altText;
        }
    }

    public static void WriteData(Chart chart, ChartSpecData data)
    {
        var source = new List<(string Name, IReadOnlyList<double?> Values)>(data.Series.Count);
        for (int i = 0; i < data.Series.Count; i++)
        {
            ChartSpecSeries series = data.Series[i];
            string name = series.Name ?? string.Create(CultureInfo.InvariantCulture, $"Series {i + 1}");
            source.Add((name, series.Values ?? series.Sizes ?? throw new ArgumentException("Every series needs values or sizes.", nameof(data))));
        }

        if (source.Count == 0)
        {
            throw new ArgumentException("There is no series.", nameof(data));
        }

        // Series that are there keep their formatting by position; the categories come with the data.
        int existing = chart.Series.Count;
        if (existing == 0)
        {
            _ = chart.Data.AddSeries(source[0].Name, source[0].Values);
        }

        WriteCategories(chart, data);
        for (int i = 0; i < source.Count; i++)
        {
            ChartSeries series;
            if (i < chart.Series.Count)
            {
                series = chart.Series[i];
                if (series.GetEffectiveName() != source[i].Name)
                {
                    series.SetName(source[i].Name);
                }

                ChartLayoutShape shape = ChartDataLayout.GetShape(series.Group);
                if (shape == ChartLayoutShape.Hierarchy && ChartDataLayout.GetMain(series, shape) is { } sizes)
                {
                    ChartData.SetDimension(chart, sizes, source[i].Values);
                }
                else
                {
                    series.SetValues(source[i].Values);
                }
            }
            else
            {
                series = chart.Data.AddSeries(source[i].Name, source[i].Values, data.Series[i].Type);
            }

            ChartSpecSeries wanted = data.Series[i];
            if (wanted.Type is { } type && type != series.Type)
            {
                series.SetType(type, wanted.AxisGroup ?? series.Group.AxisGroup);
                series = chart.Series[i];
            }
            else if (wanted.AxisGroup is { } group && group != series.Group.AxisGroup)
            {
                series.SetAxisGroup(group);
                series = chart.Series[i];
            }

            if (wanted.XValues is { } x)
            {
                ChartData.SetDimension(chart, series.XValues, x);
            }

            if (wanted.BubbleSizes is { } bubbles && series.BubbleSizes is { } target)
            {
                ChartData.SetDimension(chart, target, bubbles);
            }

            if (wanted.DataLabels is { } labels)
            {
                WriteLabels(series.GetOrCreateDataLabels(), labels);
            }
        }

        while (chart.Series.Count > source.Count)
        {
            chart.Data.RemoveSeries(chart.Series[^1], clearCells: true);
        }
    }

    private static void WriteCategories(Chart chart, ChartSpecData data)
    {
        if (data.Levels is { Count: > 0 } levels)
        {
            chart.Data.Categories.Set(levels);
        }
        else if (data.Categories is { } categories)
        {
            if (data.CategoryNumberFormat is { } format)
            {
                double[] numbers = [.. categories.Select(static text => double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double number) && double.IsFinite(number)
                    ? number
                    : throw new ArgumentException("Categories with a number format are numbers.", nameof(data)))];
                chart.Data.Categories.SetNumbers(numbers, format);
            }
            else
            {
                chart.Data.Categories.Set(categories);
            }
        }
    }

    private static void WriteAxis(ChartAxis axis, ChartSpecAxis options)
    {
        if (options.Title is { } title)
        {
            if (title.Length == 0)
            {
                axis.RemoveTitle();
            }
            else if (axis.Title?.GetEffectiveText() != title)
            {
                _ = axis.SetTitle(title);
            }
        }

        AxisScaling scaling = axis.Scaling;
        axis.Scaling = scaling with
        {
            Minimum = options.Minimum ?? scaling.Minimum,
            Maximum = options.Maximum ?? scaling.Maximum,
            LogBase = options.LogBase ?? scaling.LogBase,
            Orientation = options.Reversed switch { true => AxisOrientation.MaxMin, false => AxisOrientation.MinMax, null => scaling.Orientation },
        };
        if (options.NumberFormat is { } format)
        {
            axis.NumberFormat = new AxisNumberFormat(format, false);
        }

        if (options.MajorGridlines is not null || options.MinorGridlines is not null)
        {
            axis.SetGridlines(options.MajorGridlines ?? axis.MajorGridlines is not null, options.MinorGridlines ?? axis.MinorGridlines is not null);
        }

        if (options.Deleted is { } deleted)
        {
            axis.IsDeleted = deleted;
        }
    }

    private static void WriteLabels(DataLabelSettings settings, ChartSpecDataLabels labels)
    {
        settings.ShowValue = labels.Value ?? settings.ShowValue;
        settings.ShowCategoryName = labels.CategoryName ?? settings.ShowCategoryName;
        settings.ShowSeriesName = labels.SeriesName ?? settings.ShowSeriesName;
        settings.ShowPercentage = labels.Percentage ?? settings.ShowPercentage;
        settings.ShowBubbleSize = labels.BubbleSize ?? settings.ShowBubbleSize;
        settings.ShowLegendKey = labels.LegendKey ?? settings.ShowLegendKey;
        settings.Position = labels.Position ?? settings.Position;
        if (labels.NumberFormat is { } format)
        {
            settings.NumberFormat = new AxisNumberFormat(format, false);
        }
    }

    /// <summary>Gives the cells of the values, or the literal values, their number format.</summary>
    private static void WriteNumberFormat(Chart chart, string format)
    {
        _ = NumberFormatCode.Parse(format);
        ChartDataEditor.Run(chart, editor =>
        {
            foreach (ChartSeries series in chart.Series)
            {
                ChartValues values = ChartDataLayout.GetMain(series, ChartDataLayout.GetShape(series.Group)) ?? series.Values;
                if (DataBlock.Parse(values.Formula) is { } block && block.Lines(editor.By) == 1)
                {
                    for (int i = block.First(editor.By); i <= block.Last(editor.By); i++)
                    {
                        editor.GetCell(block, block.FirstLine(editor.By), i).SetNumberFormat(format);
                    }

                    editor.Touch(values);
                }
                else if (values.Formula is null)
                {
                    values.SetLiterals([.. Enumerable.Range(0, values.PointCount).Select(i => values[i])], format);
                }
            }
        });
    }
}
