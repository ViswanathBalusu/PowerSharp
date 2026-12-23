// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.AgentInterface.Operations.Text;
using PowerSharp.Charts;
using PowerSharp.RichText;
using static PowerSharp.AgentInterface.Operations.Charts.ChartOperationChecks;

namespace PowerSharp.AgentInterface.Operations.Charts;

/// <summary>Places a part of a chart, or gives it back to the automatic layout (spec 16 section 12.3).</summary>
public sealed record SetChartLayoutOperation() : DeckOperation("setChartLayout")
{
    /// <summary>Gets the ref of the plot area, a title, the legend, the data label of a point or a trendline.</summary>
    public required string Target { get; init; }

    /// <summary>Gets <c>auto</c>, or <c>{x, y, width, height, mode, target}</c> in fractions of the chart.</summary>
    public required JsonElement Layout { get; init; }
}

/// <summary>Sets the font of a chart or of one part with text (spec 16 section 12.3).</summary>
public sealed record SetChartTextOperation() : DeckOperation("setChartText")
{
    /// <summary>Gets the ref of the chart or of a part with text.</summary>
    public required string Target { get; init; }

    /// <summary>Gets the font.</summary>
    public string? FontFamily { get; init; }

    /// <summary>Gets the font size in points, from 1 to 400.</summary>
    public double? FontSize { get; init; }

    /// <summary>Gets the color.</summary>
    public ColorValueJson? Color { get; init; }

    /// <summary>Gets a value indicating whether the text is bold.</summary>
    public bool? Bold { get; init; }

    /// <summary>Gets a value indicating whether the text is italic.</summary>
    public bool? Italic { get; init; }

    /// <summary>Gets a value indicating whether the parts lose their own settings of the same properties.</summary>
    public bool ClearOverrides { get; init; }
}

/// <summary>Sets options of a chart and of one of its chart groups (spec 16 section 12.3).</summary>
public sealed record SetChartOptionsOperation() : DeckOperation("setChartOptions")
{
    /// <summary>Gets the ref of the chart.</summary>
    public required string Target { get; init; }

    /// <summary>Gets the chart group from 0.</summary>
    public int Group { get; init; }

    /// <summary>Gets what blank cells show.</summary>
    [JsonConverter(typeof(ChartBlanksDisplayConverter))]
    public BlanksDisplay? DisplayBlanksAs { get; init; }

    /// <summary>Gets a value indicating whether hidden cells are left out.</summary>
    public bool? PlotVisibleOnly { get; init; }

    /// <summary>Gets a value indicating whether the border has rounded corners.</summary>
    public bool? RoundedCorners { get; init; }

    /// <summary>Gets a value indicating whether labels of values beyond the axis maximum show.</summary>
    public bool? ShowDataLabelsOverMax { get; init; }

    /// <summary>Gets a value indicating whether the points have colors of their own.</summary>
    public bool? VaryColors { get; init; }

    /// <summary>Gets the gap between categories of bars, from 0 to 500.</summary>
    public int? GapWidth { get; init; }

    /// <summary>Gets the overlap of bars, from -100 to 100.</summary>
    public int? Overlap { get; init; }

    /// <summary>Gets the gap in depth, from 0 to 500.</summary>
    public int? GapDepth { get; init; }

    /// <summary>Gets the size of the hole of a doughnut, from 1 to 90.</summary>
    public int? HoleSize { get; init; }

    /// <summary>Gets the angle of the first slice, from 0 to 360.</summary>
    public int? FirstSliceAngle { get; init; }

    /// <summary>Gets the scale of bubbles, from 0 to 300.</summary>
    public int? BubbleScale { get; init; }

    /// <summary>Gets a value indicating whether bubbles of negative sizes show.</summary>
    public bool? ShowNegativeBubbles { get; init; }

    /// <summary>Gets what the size of a bubble stands for.</summary>
    [JsonConverter(typeof(ChartBubbleSizeConverter))]
    public BubbleSizeRepresents? SizeRepresents { get; init; }

    /// <summary>Gets the settings of a pie of pie or bar of pie.</summary>
    public ChartOfPieJson? OfPie { get; init; }

    /// <summary>Gets the style of a radar chart.</summary>
    [JsonConverter(typeof(ChartRadarStyleConverter))]
    public RadarStyle? RadarStyle { get; init; }

    /// <summary>Gets the style of a scatter chart.</summary>
    [JsonConverter(typeof(ChartScatterStyleConverter))]
    public ScatterStyle? ScatterStyle { get; init; }

    /// <summary>Gets a value indicating whether a surface is a wireframe.</summary>
    public bool? Wireframe { get; init; }
}

/// <summary>The settings of the second plot of a pie of pie or bar of pie.</summary>
public sealed record ChartOfPieJson
{
    /// <summary>Gets what the second plot is.</summary>
    [JsonConverter(typeof(ChartOfPieTypeConverter))]
    public OfPieType? Type { get; init; }

    /// <summary>Gets how the points are split.</summary>
    [JsonConverter(typeof(ChartOfPieSplitConverter))]
    public OfPieSplitType? SplitType { get; init; }

    /// <summary>Gets the position, value or percentage of the split.</summary>
    public double? SplitPosition { get; init; }

    /// <summary>Gets the size of the second plot, from 5 to 200.</summary>
    public int? SecondPieSize { get; init; }
}

internal static class LayoutOptionOperations
{
    public static void Validate(SetChartLayoutOperation operation, ValidationContext context)
    {
        if (TryPath(context, operation.Target) is { } path)
        {
            _ = Trial(context, path, operation.Target, (chart, at, fault) => Edit(operation, chart, at, fault));
        }
    }

    public static void Apply(SetChartLayoutOperation operation, ApplyContext context)
    {
        _ = Run(context, operation.Target, (chart, at, fault) => Edit(operation, chart, at, fault));
    }

    public static void Validate(SetChartTextOperation operation, ValidationContext context)
    {
        if (TryPath(context, operation.Target) is { } path)
        {
            _ = Trial(context, path, operation.Target, (chart, at, fault) => Edit(operation, chart, at, fault));
        }
    }

    public static void Apply(SetChartTextOperation operation, ApplyContext context)
    {
        _ = Run(context, operation.Target, (chart, at, fault) => Edit(operation, chart, at, fault));
    }

    public static void Validate(SetChartOptionsOperation operation, ValidationContext context)
    {
        if (TryPath(context, operation.Target) is { } path && Is<Chart>(context, path, operation.Target, "a chart"))
        {
            _ = Trial(context, path, operation.Target, (chart, _, fault) => Edit(operation, chart, fault));
        }
    }

    public static void Apply(SetChartOptionsOperation operation, ApplyContext context)
    {
        _ = Run(context, operation.Target, (chart, _, fault) => Edit(operation, chart, fault));
    }

    private static void Edit(SetChartLayoutOperation operation, Chart chart, ChartPath path, ChartFault fault)
    {
        ManualLayout? layout = null;
        bool isPlotArea = path.Node is PlotArea;
        JsonElement value = operation.Layout;
        if (!(value.ValueKind == JsonValueKind.String && value.GetString() == "auto"))
        {
            if (value.ValueKind != JsonValueKind.Object || !TryLayout(value, isPlotArea, out layout))
            {
                fault(
                    ChartErrorCodes.InvalidManualLayout, "/layout", "A layout is auto, or finite fractions x, y, width, height with the mode factor or edge; only the plot area has a target.",
                    "auto or a layout object", value.ToString());
                return;
            }
        }

        switch (path.Node)
        {
            case PlotArea:
                chart.PlotArea.Layout = layout;
                return;
            case ChartTitle when path.Axis is { } role:
                chart.PlotArea.GetAxis(role)!.Title!.Layout = layout;
                return;
            case ChartTitle:
                chart.Title!.Layout = layout;
                return;
            case Legend:
                chart.Legend!.Layout = layout;
                return;
            case ChartDataPoint or DataLabel:
                SeriesOf(chart, path).GetOrCreateDataLabels().GetOrCreateLabel(path.Point).Layout = layout;
                return;
            case Trendline:
                SeriesOf(chart, path).Trendlines[path.Index].GetOrCreateLabel().Layout = layout;
                return;
            default:
                fault(ChartErrorCodes.NotSupportedByKind, "/target", "The target has no layout.", "the plot area, a title, the legend, a data label or a trendline");
                return;
        }
    }

    private static bool TryLayout(JsonElement value, bool isPlotArea, out ManualLayout? layout)
    {
        layout = null;
        var result = new ManualLayout(isPlotArea ? LayoutTarget.Inner : LayoutTarget.Outer);
        LayoutMode mode = LayoutMode.Factor;
        if (value.TryGetProperty("mode", out JsonElement given))
        {
            if (given.ValueKind != JsonValueKind.String || given.GetString() is not ("factor" or "edge"))
            {
                return false;
            }

            mode = given.GetString() == "edge" ? LayoutMode.Edge : LayoutMode.Factor;
        }

        foreach (JsonProperty member in value.EnumerateObject())
        {
            if (member.Name == "mode")
            {
                continue;
            }

            if (member.Name == "target")
            {
                if (!isPlotArea || member.Value.ValueKind != JsonValueKind.String || member.Value.GetString() is not ("inner" or "outer"))
                {
                    return false;
                }

                result = result with { Target = member.Value.GetString() == "inner" ? LayoutTarget.Inner : LayoutTarget.Outer };
                continue;
            }

            if (member.Value.ValueKind != JsonValueKind.Number || !double.IsFinite(member.Value.GetDouble()) || Math.Abs(member.Value.GetDouble()) > 1)
            {
                return false;
            }

            double number = member.Value.GetDouble();
            switch (member.Name)
            {
                case "x":
                    result = result with { X = number, XMode = mode };
                    break;
                case "y":
                    result = result with { Y = number, YMode = mode };
                    break;
                case "width":
                    result = result with { Width = number, WidthMode = mode };
                    break;
                case "height":
                    result = result with { Height = number, HeightMode = mode };
                    break;
                default:
                    return false;
            }
        }

        layout = result;
        return true;
    }

    private static void Edit(SetChartTextOperation operation, Chart chart, ChartPath path, ChartFault fault)
    {
        var format = new RunFormatJson { Font = operation.FontFamily, Size = operation.FontSize, Color = operation.Color, Bold = operation.Bold, Italic = operation.Italic };
        if (!ChartTextSupport.CheckSize(operation.FontSize, "/fontSize", fault))
        {
            return;
        }

        if (format.IsEmpty)
        {
            fault(ChartErrorCodes.DataShapeInvalid, "", "Give a font, size, color, bold or italic.");
            return;
        }

        if (path.Node is Chart)
        {
            var properties = new RunProperties();
            format.ApplyTo(properties);
            chart.SetTextProperties(properties, operation.ClearOverrides);
            return;
        }

        object? element = path.Node switch
        {
            ChartTitle when path.Axis is { } role => chart.PlotArea.GetAxis(role)!.Title,
            ChartTitle => chart.Title,
            ChartAxis axis => chart.PlotArea.GetAxis(axis.Role),
            Legend => chart.Legend,
            ChartSeries => SeriesOf(chart, path).GetOrCreateDataLabels(),
            ChartDataPoint or DataLabel => SeriesOf(chart, path).GetOrCreateDataLabels().GetOrCreateLabel(path.Point),
            ChartDataTable => chart.PlotArea.DataTable,
            _ => null,
        };
        if (element is null || !ChartTextSupport.Format(element, format))
        {
            fault(ChartErrorCodes.NotSupportedByKind, "/target", "The target has no text.", "the chart, a title, an axis, the legend, labels or the data table");
        }
    }

    private static void Edit(SetChartOptionsOperation operation, Chart chart, ChartFault fault)
    {
        chart.DisplayBlanksAs = operation.DisplayBlanksAs ?? chart.DisplayBlanksAs;
        chart.PlotVisibleOnly = operation.PlotVisibleOnly ?? chart.PlotVisibleOnly;
        chart.RoundedCorners = operation.RoundedCorners ?? chart.RoundedCorners;
        chart.ShowDataLabelsOverMaximum = operation.ShowDataLabelsOverMax ?? chart.ShowDataLabelsOverMaximum;

        bool needsGroup = operation.VaryColors is not null || operation.GapWidth is not null || operation.Overlap is not null || operation.GapDepth is not null || operation.HoleSize is not null
            || operation.FirstSliceAngle is not null || operation.BubbleScale is not null || operation.ShowNegativeBubbles is not null || operation.SizeRepresents is not null
            || operation.OfPie is not null || operation.RadarStyle is not null || operation.ScatterStyle is not null || operation.Wireframe is not null;
        if (!needsGroup)
        {
            return;
        }

        if (operation.Group < 0 || operation.Group >= chart.PlotArea.Groups.Count)
        {
            fault(ChartErrorCodes.IndexOutOfRange, "/group", "The chart has no such group.", Say($"0 to {chart.PlotArea.Groups.Count - 1}"), Say($"{operation.Group}"));
            return;
        }

        ChartGroup group = chart.PlotArea.Groups[operation.Group];
        group.VaryColors = operation.VaryColors ?? group.VaryColors;
        _ = Number(operation.GapWidth, 0, 500, "/gapWidth", fault, group switch
        {
            BarChartGroup bar => value => bar.GapWidth = value,
            OfPieChartGroup ofPie => value => ofPie.GapWidth = value,
            _ => null,
        })
        && Number(operation.Overlap, -100, 100, "/overlap", fault, group is BarChartGroup overlapped ? value => overlapped.Overlap = value : null)
        && Number(operation.GapDepth, 0, 500, "/gapDepth", fault, group switch
        {
            BarChartGroup bar => value => bar.GapDepth = value,
            LineChartGroup line => value => line.GapDepth = value,
            AreaChartGroup area => value => area.GapDepth = value,
            _ => null,
        })
        && Number(operation.HoleSize, 1, 90, "/holeSize", fault, group is DoughnutChartGroup doughnut ? value => doughnut.HoleSize = value : null)
        && Number(operation.FirstSliceAngle, 0, 360, "/firstSliceAngle", fault, group switch
        {
            PieChartGroup pie => value => pie.FirstSliceAngle = value,
            DoughnutChartGroup ring => value => ring.FirstSliceAngle = value,
            _ => null,
        })
        && Number(operation.BubbleScale, 0, 300, "/bubbleScale", fault, group is BubbleChartGroup scaled ? value => scaled.BubbleScale = value : null)
        && Kind(operation, group, fault);
    }

    private static bool Number(int? value, int minimum, int maximum, string pointer, ChartFault fault, Action<int>? set)
    {
        if (value is not { } number)
        {
            return true;
        }

        if (set is null)
        {
            fault(ChartErrorCodes.NotSupportedByKind, pointer, "The option does not apply to this kind of chart group.", "another kind of chart group");
            return false;
        }

        if (number < minimum || number > maximum)
        {
            fault(ChartErrorCodes.OutOfRange, pointer, "The value is outside its range.", Say($"{minimum} to {maximum}"), Say($"{number}"));
            return false;
        }

        set(number);
        return true;
    }

    private static bool Kind(SetChartOptionsOperation operation, ChartGroup group, ChartFault fault)
    {
        string? wrong = null;
        if ((operation.ShowNegativeBubbles is not null || operation.SizeRepresents is not null) && group is not BubbleChartGroup)
        {
            wrong = operation.ShowNegativeBubbles is not null ? "/showNegativeBubbles" : "/sizeRepresents";
        }
        else if (operation.OfPie is not null && group is not OfPieChartGroup)
        {
            wrong = "/ofPie";
        }
        else if (operation.RadarStyle is not null && group is not RadarChartGroup)
        {
            wrong = "/radarStyle";
        }
        else if (operation.ScatterStyle is not null && group is not ScatterChartGroup)
        {
            wrong = "/scatterStyle";
        }
        else if (operation.Wireframe is not null && group is not SurfaceChartGroup)
        {
            wrong = "/wireframe";
        }

        if (wrong is not null)
        {
            fault(ChartErrorCodes.NotSupportedByKind, wrong, "The option does not apply to this kind of chart group.", "another kind of chart group");
            return false;
        }

        switch (group)
        {
            case BubbleChartGroup bubble:
                bubble.ShowNegativeBubbles = operation.ShowNegativeBubbles ?? bubble.ShowNegativeBubbles;
                bubble.SizeRepresents = operation.SizeRepresents ?? bubble.SizeRepresents;
                return true;
            case RadarChartGroup radar:
                radar.Style = operation.RadarStyle ?? radar.Style;
                return true;
            case ScatterChartGroup scatter:
                scatter.Style = operation.ScatterStyle ?? scatter.Style;
                return true;
            case SurfaceChartGroup surface:
                surface.Wireframe = operation.Wireframe ?? surface.Wireframe;
                return true;
            case OfPieChartGroup ofPie when operation.OfPie is { } given:
                if (given.SecondPieSize is < 5 or > 200)
                {
                    fault(ChartErrorCodes.OutOfRange, "/ofPie/secondPieSize", "The size of the second plot is from 5 to 200.", "5 to 200", Say($"{given.SecondPieSize}"));
                    return false;
                }

                ofPie.OfPieType = given.Type ?? ofPie.OfPieType;
                ofPie.SplitType = given.SplitType ?? ofPie.SplitType;
                ofPie.SplitPosition = given.SplitPosition ?? ofPie.SplitPosition;
                ofPie.SecondPieSize = given.SecondPieSize ?? ofPie.SecondPieSize;
                return true;
            default:
                return true;
        }
    }
}
