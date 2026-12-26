// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using PowerSharp.Formats.Pptx.Charts;
using PowerSharp.Formatting;

namespace PowerSharp.Charts;

/// <summary>The configuration of a chart type: the row of the table of spec 16 section 6.4.</summary>
/// <param name="Type">The type.</param>
/// <param name="Kind">The kind of the group.</param>
internal sealed record ChartPreset(ChartType Type, ChartGroupKind Kind)
{
    public BarDirection? Direction { get; init; }

    public BarGrouping? BarGrouping { get; init; }

    public LineGrouping? LineGrouping { get; init; }

    public BarShape Shape { get; init; }

    public bool HasMarkers { get; init; } = true;

    public bool HasLines { get; init; } = true;

    public bool IsSmooth { get; init; }

    public bool IsExploded { get; init; }

    public bool IsFilled { get; init; }

    public bool IsWireframe { get; init; }

    public bool IsBubble3D { get; init; }

    public OfPieType OfPieType { get; init; }

    /// <summary>Gets the number of series with prices, or 0 when the type is no stock chart.</summary>
    public int StockSeries { get; init; }

    public bool HasVolume { get; init; }

    public ExtendedChartLayout? Layout { get; init; }

    public bool IsXy => Kind is ChartGroupKind.Scatter or ChartGroupKind.Bubble;

    public bool HasAxes => Kind == ChartGroupKind.Extended
        ? Layout is not (ExtendedChartLayout.Treemap or ExtendedChartLayout.Sunburst or ExtendedChartLayout.RegionMap)
        : !ChartKindCapabilities.IsPieFamily(Kind);

    public bool HasSeriesAxis => Kind is ChartGroupKind.Line3D or ChartGroupKind.Surface or ChartGroupKind.Surface3D
        || BarGrouping == Charts.BarGrouping.Standard
        || (Kind == ChartGroupKind.Area3D && LineGrouping == Charts.LineGrouping.Standard);

    /// <summary>Creates the group without axes and series.</summary>
    /// <returns>The group.</returns>
    public ChartGroup CreateGroup()
    {
        switch (Kind)
        {
            case ChartGroupKind.Bar:
                bool isClustered = BarGrouping == Charts.BarGrouping.Clustered;
                return new BarChartGroup(is3D: false)
                {
                    VaryColors = false,
                    Direction = Direction!.Value,
                    Grouping = BarGrouping!.Value,
                    GapWidth = ChartPresets.GapWidth,
                    Overlap = isClustered ? ChartPresets.ClusteredOverlap : ChartPresets.StackedOverlap,
                };
            case ChartGroupKind.Bar3D:
                return new BarChartGroup(is3D: true) { VaryColors = false, Direction = Direction!.Value, Grouping = BarGrouping!.Value, GapWidth = ChartPresets.GapWidth3D, Shape = Shape };
            case ChartGroupKind.Line:
                return new LineChartGroup(is3D: false) { VaryColors = false, Grouping = LineGrouping!.Value, ShowMarkers = true };
            case ChartGroupKind.Line3D:
                return new LineChartGroup(is3D: true) { VaryColors = false, Grouping = LineGrouping!.Value };
            case ChartGroupKind.Area or ChartGroupKind.Area3D:
                return new AreaChartGroup(Kind == ChartGroupKind.Area3D) { VaryColors = false, Grouping = LineGrouping!.Value };
            case ChartGroupKind.Pie or ChartGroupKind.Pie3D:
                return new PieChartGroup(Kind == ChartGroupKind.Pie3D) { VaryColors = true };
            case ChartGroupKind.Doughnut:
                return new DoughnutChartGroup { VaryColors = true, HoleSize = ChartPresets.HoleSize };
            case ChartGroupKind.OfPie:
                return new OfPieChartGroup { VaryColors = true, OfPieType = OfPieType };
            case ChartGroupKind.Radar:
                return new RadarChartGroup { VaryColors = false, Style = IsFilled ? RadarStyle.Filled : RadarStyle.Marker };
            case ChartGroupKind.Scatter:
                return new ScatterChartGroup { VaryColors = false, Style = IsSmooth ? ScatterStyle.SmoothMarker : ScatterStyle.LineMarker };
            case ChartGroupKind.Stock:
                var stock = new StockChartGroup();
                _ = stock.ShowHighLowLines();
                if (StockSeries == 4)
                {
                    _ = stock.ShowUpDownBars();
                }

                return stock;
            case ChartGroupKind.Surface or ChartGroupKind.Surface3D:
                return new SurfaceChartGroup(Kind == ChartGroupKind.Surface3D) { Wireframe = IsWireframe };
            case ChartGroupKind.Bubble:
                return new BubbleChartGroup { VaryColors = false };
            default:
                return new ExtendedChartGroup(Layout!.Value);
        }
    }
}

/// <summary>The configurations of the 81 chart types and what a new chart starts with (FR-CHM-231, FR-CHM-237).</summary>
internal static class ChartPresets
{
    // Calibration constants of new charts (spec 16 section 6.4, provisional). The widths of 3D bars and the explosion are team choices.
    internal const int GapWidth = 219;
    internal const int GapWidth3D = 150;
    internal const int ClusteredOverlap = -27;
    internal const int StackedOverlap = 100;
    internal const int HoleSize = 50;
    internal const int Explosion = 25;
    internal const int ExtendedGapWidth = 50;
    internal const int FunnelGapWidth = 6;

    private static readonly ImmutableArray<ChartPreset?> s_presets = CreateAll();

    /// <summary>Gets the configuration of a type.</summary>
    /// <param name="type">The type.</param>
    /// <returns>The configuration, or <see langword="null"/> for a type that is none of a series.</returns>
    public static ChartPreset? Find(ChartType type)
    {
        return (uint)type < (uint)s_presets.Length ? s_presets[(int)type] : null;
    }

    /// <summary>Gives a series the features that make its type.</summary>
    /// <param name="series">The series, in a group of the configuration.</param>
    /// <param name="preset">The configuration.</param>
    /// <param name="isClose">Whether the series has the closing prices of a stock chart, which have markers when there is no opening price.</param>
    public static void ApplyTo(ChartSeries series, ChartPreset preset, bool isClose = false)
    {
        bool isStock = preset.Kind == ChartGroupKind.Stock;
        if (preset.Kind is ChartGroupKind.Line or ChartGroupKind.Radar or ChartGroupKind.Scatter || isStock)
        {
            bool hasMarkers = isStock ? isClose && preset.StockSeries == 3 : preset.HasMarkers && !preset.IsFilled;
            if (!hasMarkers)
            {
                series.GetOrCreateMarker().Symbol = MarkerSymbol.None;
            }
            else if (series.Marker is { Symbol: MarkerSymbol.None })
            {
                series.LoadMarker(null);
            }
        }

        if (preset.Kind == ChartGroupKind.Scatter || isStock)
        {
            LineProperties? line = series.Format.Line;
            if (isStock || !preset.HasLines)
            {
                series.Format.Line = (line ?? new LineProperties()) with { Fill = Fill.None };
            }
            else if (line is { Fill: NoFill })
            {
                series.Format.Line = null;
            }
        }

        if (preset.Kind is ChartGroupKind.Scatter or ChartGroupKind.Line)
        {
            series.Smooth = preset.IsSmooth;
        }

        if (ChartKindCapabilities.IsPieFamily(preset.Kind) && preset.IsExploded != series.Explosion > 0)
        {
            series.Explosion = preset.IsExploded ? Explosion : 0;
        }

        if (preset.Kind == ChartGroupKind.Bar3D && series.Shape is { } shape && shape != preset.Shape)
        {
            series.Shape = null;
        }

        if (preset.Kind == ChartGroupKind.Bubble)
        {
            series.Bubble3D = preset.IsBubble3D;
        }
    }

    /// <summary>
    /// Gives a group new axes at the usual sides, with major gridlines at the values and without tick marks. That there are none is declared, because a file without the elements
    /// means cross (spec 16 section 6.8).
    /// </summary>
    /// <param name="plotArea">The plot area.</param>
    /// <param name="preset">The configuration of the group.</param>
    /// <returns>The IDs of the axes.</returns>
    public static ImmutableArray<uint> AddAxes(PlotArea plotArea, ChartPreset preset)
    {
        if (!preset.HasAxes)
        {
            return [];
        }

        if (preset.Layout is { } layout)
        {
            return AddExtendedAxes(plotArea, layout);
        }

        uint categoryId = ChartIdAllocator.GetAxisId(plotArea);
        var category = new ChartAxis(categoryId, preset.IsXy ? AxisKind.Value : AxisKind.Category)
        {
            CrossAxisId = categoryId + 1,
            MajorTickMark = TickMark.None,
            MinorTickMark = TickMark.None,
        };
        var value = new ChartAxis(categoryId + 1, AxisKind.Value) { CrossAxisId = categoryId, MajorTickMark = TickMark.None, MinorTickMark = TickMark.None };
        plotArea.AxisList.AttachLast(category);
        plotArea.AxisList.AttachLast(value);
        value.SetGridlines(major: true, minor: false);
        if (preset.IsXy)
        {
            category.NumberFormat = new AxisNumberFormat("General", SourceLinked: true);
        }

        value.NumberFormat = new AxisNumberFormat("General", SourceLinked: true);
        SetSides(category, value, preset);
        ImmutableArray<uint> ids = [categoryId, categoryId + 1];
        return preset.HasSeriesAxis ? [.. ids, AddSeriesAxis(plotArea, categoryId)] : ids;
    }

    // As in the files of T16.14.01, which PowerPoint opens. A funnel has no value axis, and the line of a Pareto chart has one of its own for the shares.
    private static ImmutableArray<uint> AddExtendedAxes(PlotArea plotArea, ExtendedChartLayout layout)
    {
        uint id = ChartIdAllocator.GetAxisId(plotArea);
        plotArea.AxisList.AttachLast(new ChartAxis(id, AxisKind.Category)
        {
            Position = layout == ExtendedChartLayout.Funnel ? AxisPosition.Left : AxisPosition.Bottom,
            MajorTickMark = TickMark.None,
            MinorTickMark = TickMark.None,
            CategoryGapWidth = layout switch
            {
                ExtendedChartLayout.Funnel => FunnelGapWidth,
                ExtendedChartLayout.Histogram or ExtendedChartLayout.Pareto => 0,
                _ => ExtendedGapWidth,
            },
        });
        if (layout == ExtendedChartLayout.Funnel)
        {
            return [id];
        }

        var value = new ChartAxis(id + 1, AxisKind.Value) { Position = AxisPosition.Left, MajorTickMark = TickMark.None, MinorTickMark = TickMark.None };
        value.SetGridlines(major: true, minor: false);
        plotArea.AxisList.AttachLast(value);
        if (layout != ExtendedChartLayout.Pareto)
        {
            return [id, id + 1];
        }

        plotArea.AxisList.AttachLast(new ChartAxis(id + 2, AxisKind.Value)
        {
            Position = AxisPosition.Right,
            MajorTickMark = TickMark.None,
            MinorTickMark = TickMark.None,
            Scaling = new AxisScaling(Minimum: 0, Maximum: 1),
            DisplayUnits = new DisplayUnits(BuiltInDisplayUnit.Percentage, showLabel: false),
        });
        return [id, id + 1, id + 2];
    }

    // The axis has the tick marks of the axis that it crosses.
    public static uint AddSeriesAxis(PlotArea plotArea, uint categoryId)
    {
        uint id = ChartIdAllocator.GetAxisId(plotArea);
        ChartAxis? category = plotArea.FindAxis(categoryId);
        plotArea.AxisList.AttachLast(new ChartAxis(id, AxisKind.Series)
        {
            CrossAxisId = categoryId,
            Position = AxisPosition.Bottom,
            MajorTickMark = category?.MajorTickMark ?? TickMark.None,
            MinorTickMark = category?.MinorTickMark ?? TickMark.None,
        });
        return id;
    }

    /// <summary>Puts axes to the sides of the direction of a configuration.</summary>
    /// <param name="category">The category or X axis.</param>
    /// <param name="value">The value axis.</param>
    /// <param name="preset">The configuration.</param>
    public static void SetSides(ChartAxis category, ChartAxis value, ChartPreset preset)
    {
        bool isHorizontal = preset.Direction == BarDirection.Bar;
        category.Position = isHorizontal ? AxisPosition.Left : AxisPosition.Bottom;
        value.Position = isHorizontal ? AxisPosition.Bottom : AxisPosition.Left;
        value.CrossBetween = GetCrossBetween(preset.Kind);
        if (preset.IsXy)
        {
            category.CrossBetween = CrossBetween.MidpointOfCategory;
        }
    }

    public static CrossBetween GetCrossBetween(ChartGroupKind kind)
    {
        return kind is ChartGroupKind.Area or ChartGroupKind.Area3D or ChartGroupKind.Scatter or ChartGroupKind.Bubble or ChartGroupKind.Surface or ChartGroupKind.Surface3D
            ? CrossBetween.MidpointOfCategory
            : CrossBetween.Between;
    }

    /// <summary>Sets what a new chart starts with (spec 16 section 6.8).</summary>
    /// <param name="chart">The chart.</param>
    /// <param name="type">Its type.</param>
    /// <param name="seriesCount">The number of its series.</param>
    public static void ApplyDefaults(Chart chart, ChartType type, int seriesCount)
    {
        ChartPreset preset = Find(type)!;
        _ = chart.ShowAutomaticTitle();
        chart.RoundedCorners = false;
        chart.PlotVisibleOnly = true;
        chart.DisplayBlanksAs = BlanksDisplay.Gap;
        if (seriesCount > 1 || ChartKindCapabilities.IsPieFamily(preset.Kind))
        {
            _ = chart.ShowLegend(LegendPosition.Bottom);
        }
        else
        {
            chart.HideLegend();
        }

        ApplyView(chart, preset);
    }

    /// <summary>Lets a contour be seen from above.</summary>
    /// <param name="chart">The chart.</param>
    /// <param name="preset">The configuration.</param>
    public static void ApplyView(Chart chart, ChartPreset preset)
    {
        if (preset.Kind == ChartGroupKind.Surface)
        {
            chart.View3D.RotationX = 90;
            chart.View3D.RotationY = 0;
            chart.View3D.Perspective = 0;
            chart.View3D.RightAngleAxes = false;
        }
    }

    /// <summary>Fills a new chart: groups, axes, defaults, workbook and caches.</summary>
    /// <param name="chart">The chart, which must be empty.</param>
    /// <param name="type">The type, of the kind of the chart.</param>
    /// <param name="data">The data.</param>
    public static void FillNew(Chart chart, ChartType type, NewChartData data)
    {
        ChartDataEditor.Run(chart, editor =>
        {
            for (int index = 0; index < data.Series.Count; index++)
            {
                (string name, IReadOnlyList<double?> values, IReadOnlyList<double?>? sizes) = data.Series[index];
                ChartSeries series = chart.Data.AddSeries(name, values, index > 0 ? null : chart.Kind == ChartKind.Extended ? type : ChartType.ClusteredColumn);
                if (sizes is not null)
                {
                    ChartWriteSizes(editor, chart, series, sizes);
                }
            }

            data.ApplyCategories(chart);
            if (chart.Kind == ChartKind.Extended)
            {
                ShowLabels(chart, type);
            }
            else
            {
                _ = ChartTypeChanger.Change(chart, type, new ChartTypeChangeOptions());
            }

            ApplyDefaults(chart, type, data.Series.Count);
        });

        // A new chart declares the formatting of its style, as charts of Office do (FR-CHM-203). What the preset declared stays. An extended chart has its look in its style part.
        if (chart.Kind == ChartKind.Classic)
        {
            ChartStyleApplier.Apply(chart, chart.Style, palette: null, keepOverrides: true);
        }
    }

    // Tiles, rings and stages have no axis that names them or tells their values.
    private static void ShowLabels(Chart chart, ChartType type)
    {
        bool showsNames = type is ChartType.Treemap or ChartType.Sunburst;
        if (!showsNames && type is not (ChartType.Waterfall or ChartType.Funnel))
        {
            return;
        }

        foreach (ChartSeries series in chart.Series)
        {
            DataLabelSettings labels = series.GetOrCreateDataLabels();
            labels.ShowSeriesName = false;
            labels.ShowCategoryName = showsNames;
            labels.ShowValue = !showsNames;
        }
    }

    // The sizes stand in the column behind the values.
    private static void ChartWriteSizes(ChartDataEditor editor, Chart chart, ChartSeries series, IReadOnlyList<double?> sizes)
    {
        DataBlock values = DataBlock.Parse(series.Values.Formula)!.Value;
        PlotBy by = editor.By;
        int line = values.FirstLine(by) + 1;
        for (int index = 0; index < sizes.Count; index++)
        {
            ChartDataEditor.SetNumber(editor.GetCell(values, line, values.First(by) + index), sizes[index]);
        }

        editor.Refer(series.GetOrCreateDimension(ChartDimension.BubbleSizes), values.WithLines(by, line, line));
    }

    private static ImmutableArray<ChartPreset?> CreateAll()
    {
        var all = new Dictionary<ChartType, ChartPreset>();
        AddBars(ChartType.ClusteredColumn, BarDirection.Column, is3D: false, BarShape.Box);
        AddBars(ChartType.ClusteredColumn3D, BarDirection.Column, is3D: true, BarShape.Box);
        AddBars(ChartType.ClusteredCylinder, BarDirection.Column, is3D: true, BarShape.Cylinder);
        AddBars(ChartType.ClusteredCone, BarDirection.Column, is3D: true, BarShape.Cone);
        AddBars(ChartType.ClusteredPyramid, BarDirection.Column, is3D: true, BarShape.Pyramid);
        AddBars(ChartType.ClusteredBar, BarDirection.Bar, is3D: false, BarShape.Box);
        AddBars(ChartType.ClusteredBar3D, BarDirection.Bar, is3D: true, BarShape.Box);
        AddBars(ChartType.ClusteredHorizontalCylinder, BarDirection.Bar, is3D: true, BarShape.Cylinder);
        AddBars(ChartType.ClusteredHorizontalCone, BarDirection.Bar, is3D: true, BarShape.Cone);
        AddBars(ChartType.ClusteredHorizontalPyramid, BarDirection.Bar, is3D: true, BarShape.Pyramid);
        foreach (LineGrouping grouping in (LineGrouping[])[LineGrouping.Standard, LineGrouping.Stacked, LineGrouping.PercentStacked])
        {
            Add(new ChartPreset(ChartType.Line + (int)grouping, ChartGroupKind.Line) { LineGrouping = grouping, HasMarkers = false });
            Add(new ChartPreset(ChartType.LineWithMarkers + (int)grouping, ChartGroupKind.Line) { LineGrouping = grouping });
            Add(new ChartPreset(ChartType.Area + (int)grouping, ChartGroupKind.Area) { LineGrouping = grouping });
            Add(new ChartPreset(ChartType.Area3D + (int)grouping, ChartGroupKind.Area3D) { LineGrouping = grouping });
        }

        Add(new ChartPreset(ChartType.Line3D, ChartGroupKind.Line3D) { LineGrouping = LineGrouping.Standard });
        Add(new ChartPreset(ChartType.Pie, ChartGroupKind.Pie));
        Add(new ChartPreset(ChartType.Pie3D, ChartGroupKind.Pie3D));
        Add(new ChartPreset(ChartType.PieOfPie, ChartGroupKind.OfPie) { OfPieType = OfPieType.Pie });
        Add(new ChartPreset(ChartType.BarOfPie, ChartGroupKind.OfPie) { OfPieType = OfPieType.Bar });
        Add(new ChartPreset(ChartType.ExplodedPie, ChartGroupKind.Pie) { IsExploded = true });
        Add(new ChartPreset(ChartType.ExplodedPie3D, ChartGroupKind.Pie3D) { IsExploded = true });
        Add(new ChartPreset(ChartType.Doughnut, ChartGroupKind.Doughnut));
        Add(new ChartPreset(ChartType.ExplodedDoughnut, ChartGroupKind.Doughnut) { IsExploded = true });
        Add(new ChartPreset(ChartType.ScatterWithMarkers, ChartGroupKind.Scatter) { HasLines = false });
        Add(new ChartPreset(ChartType.ScatterWithStraightLinesAndMarkers, ChartGroupKind.Scatter));
        Add(new ChartPreset(ChartType.ScatterWithStraightLines, ChartGroupKind.Scatter) { HasMarkers = false });
        Add(new ChartPreset(ChartType.ScatterWithSmoothLinesAndMarkers, ChartGroupKind.Scatter) { IsSmooth = true });
        Add(new ChartPreset(ChartType.ScatterWithSmoothLines, ChartGroupKind.Scatter) { IsSmooth = true, HasMarkers = false });
        Add(new ChartPreset(ChartType.HighLowClose, ChartGroupKind.Stock) { StockSeries = 3 });
        Add(new ChartPreset(ChartType.OpenHighLowClose, ChartGroupKind.Stock) { StockSeries = 4 });
        Add(new ChartPreset(ChartType.VolumeHighLowClose, ChartGroupKind.Stock) { StockSeries = 3, HasVolume = true });
        Add(new ChartPreset(ChartType.VolumeOpenHighLowClose, ChartGroupKind.Stock) { StockSeries = 4, HasVolume = true });
        Add(new ChartPreset(ChartType.Surface3D, ChartGroupKind.Surface3D));
        Add(new ChartPreset(ChartType.WireframeSurface3D, ChartGroupKind.Surface3D) { IsWireframe = true });
        Add(new ChartPreset(ChartType.Contour, ChartGroupKind.Surface));
        Add(new ChartPreset(ChartType.WireframeContour, ChartGroupKind.Surface) { IsWireframe = true });
        Add(new ChartPreset(ChartType.Bubble, ChartGroupKind.Bubble));
        Add(new ChartPreset(ChartType.BubbleWith3D, ChartGroupKind.Bubble) { IsBubble3D = true });
        Add(new ChartPreset(ChartType.Radar, ChartGroupKind.Radar) { HasMarkers = false });
        Add(new ChartPreset(ChartType.RadarWithMarkers, ChartGroupKind.Radar));
        Add(new ChartPreset(ChartType.FilledRadar, ChartGroupKind.Radar) { IsFilled = true });
        AddExtended(ChartType.Treemap, ExtendedChartLayout.Treemap);
        AddExtended(ChartType.Sunburst, ExtendedChartLayout.Sunburst);
        AddExtended(ChartType.Histogram, ExtendedChartLayout.Histogram);
        AddExtended(ChartType.Pareto, ExtendedChartLayout.Pareto);
        AddExtended(ChartType.BoxAndWhisker, ExtendedChartLayout.BoxWhisker);
        AddExtended(ChartType.Waterfall, ExtendedChartLayout.Waterfall);
        AddExtended(ChartType.Funnel, ExtendedChartLayout.Funnel);
        AddExtended(ChartType.RegionMap, ExtendedChartLayout.RegionMap);
        return [.. System.Enum.GetValues<ChartType>().Select(type => all.GetValueOrDefault(type))];

        void Add(ChartPreset preset)
        {
            all.Add(preset.Type, preset);
        }

        void AddBars(ChartType clustered, BarDirection direction, bool is3D, BarShape shape)
        {
            // Only 3D columns can stand behind each other.
            int count = is3D && direction == BarDirection.Column ? 4 : 3;
            for (int grouping = 0; grouping < count; grouping++)
            {
                Add(new ChartPreset(clustered + grouping, is3D ? ChartGroupKind.Bar3D : ChartGroupKind.Bar) { Direction = direction, BarGrouping = (BarGrouping)grouping, Shape = shape });
            }
        }

        void AddExtended(ChartType type, ExtendedChartLayout layout)
        {
            Add(new ChartPreset(type, ChartGroupKind.Extended) { Layout = layout });
        }
    }
}
