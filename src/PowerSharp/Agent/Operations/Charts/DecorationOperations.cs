// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.AgentInterface.Operations.Text;
using PowerSharp.Charts;
using static PowerSharp.AgentInterface.Operations.Charts.ChartOperationChecks;

namespace PowerSharp.AgentInterface.Operations.Charts;

/// <summary>The up and down bars of a line or stock chart.</summary>
public sealed record ChartUpDownBarsJson
{
    /// <summary>Gets a value indicating whether there are up and down bars.</summary>
    public bool? Visible { get; init; }

    /// <summary>Gets the gap between the bars, from 0 to 500 percent of their width.</summary>
    public int? GapWidth { get; init; }

    /// <summary>Gets the fill of the bars that go up.</summary>
    public FillSpecJson? UpFill { get; init; }

    /// <summary>Gets the fill of the bars that go down.</summary>
    public FillSpecJson? DownFill { get; init; }
}

/// <summary>Shows or hides drop lines, high-low lines, series lines and up and down bars (spec 16 section 12.3).</summary>
public sealed record SetChartLinesOperation() : DeckOperation("setChartLines")
{
    /// <summary>Gets the ref of the chart.</summary>
    public required string Target { get; init; }

    /// <summary>Gets the chart group from 0.</summary>
    public int Group { get; init; }

    /// <summary>Gets the drop lines: a boolean, or a line.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public JsonElement DropLines { get; init; }

    /// <summary>Gets the high-low lines: a boolean, or a line.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public JsonElement HighLowLines { get; init; }

    /// <summary>Gets the series lines: a boolean, or a line.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public JsonElement SeriesLines { get; init; }

    /// <summary>Gets the up and down bars.</summary>
    public ChartUpDownBarsJson? UpDownBars { get; init; }
}

/// <summary>Shows, hides and formats the data table (spec 16 section 12.3).</summary>
public sealed record SetDataTableOperation() : DeckOperation("setDataTable")
{
    /// <summary>Gets the ref of the chart.</summary>
    public required string Target { get; init; }

    /// <summary>Gets a value indicating whether there is a data table; <see langword="true"/> when left out.</summary>
    public bool? Visible { get; init; }

    /// <summary>Gets a value indicating whether there are horizontal borders.</summary>
    public bool? HorizontalBorder { get; init; }

    /// <summary>Gets a value indicating whether there are vertical borders.</summary>
    public bool? VerticalBorder { get; init; }

    /// <summary>Gets a value indicating whether there is an outline.</summary>
    public bool? Outline { get; init; }

    /// <summary>Gets a value indicating whether the legend keys show.</summary>
    public bool? LegendKeys { get; init; }

    /// <summary>Gets the font size in points.</summary>
    public double? FontSize { get; init; }
}

/// <summary>Turns and scales a 3-D chart (spec 16 section 12.3).</summary>
public sealed record SetView3DOperation() : DeckOperation("setView3D")
{
    /// <summary>Gets the ref of the chart.</summary>
    public required string Target { get; init; }

    /// <summary>Gets the elevation from -90 to 90 degrees.</summary>
    public int? RotX { get; init; }

    /// <summary>Gets the rotation from 0 to 360 degrees.</summary>
    public int? RotY { get; init; }

    /// <summary>Gets the perspective from 0 to 240.</summary>
    public int? Perspective { get; init; }

    /// <summary>Gets the depth from 20 to 2000 percent of the width.</summary>
    public int? DepthPercent { get; init; }

    /// <summary>Gets the height from 5 to 500 percent of the width, or <c>auto</c>.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public JsonElement HeightPercent { get; init; }

    /// <summary>Gets a value indicating whether the axes keep right angles.</summary>
    public bool? RightAngleAxes { get; init; }
}

internal static class DecorationOperations
{
    private sealed record Lines(LineRequest? Drop, LineRequest? HighLow, LineRequest? Series, FillRequest? Up, FillRequest? Down);

    private static readonly ConditionalWeakTable<SetChartLinesOperation, Lines> s_lines = [];

    public static void Validate(SetChartLinesOperation operation, ValidationContext context)
    {
        int errors = context.Errors.Count;
        var reader = new SpecReader(context);
        var parsed = new Lines(
            Read(reader, operation.DropLines, "/dropLines"),
            Read(reader, operation.HighLowLines, "/highLowLines"),
            Read(reader, operation.SeriesLines, "/seriesLines"),
            operation.UpDownBars?.UpFill is { } up ? FillRequest.Parse(reader, up.Value, "/upDownBars/upFill", FillUse.Line) : null,
            operation.UpDownBars?.DownFill is { } down ? FillRequest.Parse(reader, down.Value, "/upDownBars/downFill", FillUse.Line) : null);
        if (context.Errors.Count != errors)
        {
            return;
        }

        s_lines.AddOrUpdate(operation, parsed);
        if (TryPath(context, operation.Target) is { } path && Is<Chart>(context, path, operation.Target, "a chart"))
        {
            _ = Trial(context, path, operation.Target, (chart, _, fault) => Edit(operation, parsed, chart, fault));
        }
    }

    public static void Apply(SetChartLinesOperation operation, ApplyContext context)
    {
        Lines parsed = s_lines.TryGetValue(operation, out Lines? found) ? found : throw new InvalidOperationException("The lines were not parsed.");
        _ = Run(context, operation.Target, (chart, _, fault) => Edit(operation, parsed, chart, fault));
    }

    public static void Validate(SetDataTableOperation operation, ValidationContext context)
    {
        if (TryPath(context, operation.Target) is { } path && (path.Node is ChartDataTable || Is<Chart>(context, path, operation.Target, "a chart or its data table")))
        {
            _ = Trial(context, path, operation.Target, (chart, _, fault) => Edit(operation, chart, fault));
        }
    }

    public static void Apply(SetDataTableOperation operation, ApplyContext context)
    {
        _ = Run(context, operation.Target, (chart, _, fault) => Edit(operation, chart, fault));
    }

    public static void Validate(SetView3DOperation operation, ValidationContext context)
    {
        if (TryPath(context, operation.Target) is { } path && Is<Chart>(context, path, operation.Target, "a chart"))
        {
            _ = Trial(context, path, operation.Target, (chart, _, fault) => Edit(operation, chart, fault));
        }
    }

    public static void Apply(SetView3DOperation operation, ApplyContext context)
    {
        _ = Run(context, operation.Target, (chart, _, fault) => Edit(operation, chart, fault));
    }

    private static LineRequest? Read(SpecReader reader, JsonElement value, string pointer)
    {
        return value.ValueKind is JsonValueKind.Undefined or JsonValueKind.True or JsonValueKind.False ? null : LineRequest.Parse(reader, value, pointer);
    }

    private static void Edit(SetChartLinesOperation operation, Lines parsed, Chart chart, ChartFault fault)
    {
        if (operation.Group < 0 || operation.Group >= chart.PlotArea.Groups.Count)
        {
            fault(ChartErrorCodes.IndexOutOfRange, "/group", "The chart has no such group.", Say($"0 to {chart.PlotArea.Groups.Count - 1}"), Say($"{operation.Group}"));
            return;
        }

        ChartGroup group = chart.PlotArea.Groups[operation.Group];
        _ = Toggle(operation.DropLines, parsed.Drop, "/dropLines", fault, group switch
        {
            LineChartGroup line => (line.ShowDropLines, line.HideDropLines),
            AreaChartGroup area => (area.ShowDropLines, area.HideDropLines),
            StockChartGroup stock => (stock.ShowDropLines, stock.HideDropLines),
            _ => null,
        })
        && Toggle(operation.HighLowLines, parsed.HighLow, "/highLowLines", fault, group switch
        {
            LineChartGroup line => (line.ShowHighLowLines, line.HideHighLowLines),
            StockChartGroup stock => (stock.ShowHighLowLines, stock.HideHighLowLines),
            _ => null,
        })
        && Toggle(operation.SeriesLines, parsed.Series, "/seriesLines", fault, group switch
        {
            BarChartGroup bar => (bar.ShowSeriesLines, bar.HideSeriesLines),
            OfPieChartGroup ofPie => (ofPie.ShowSeriesLines, ofPie.HideSeriesLines),
            _ => null,
        })
        && Bars(operation.UpDownBars, parsed, group, fault);
    }

    private static bool Toggle(JsonElement value, LineRequest? line, string pointer, ChartFault fault, (Func<ChartLines> Show, Action Hide)? lines)
    {
        if (value.ValueKind == JsonValueKind.Undefined)
        {
            return true;
        }

        if (lines is not { } members)
        {
            fault(ChartErrorCodes.NotSupportedByKind, pointer, "The chart group has no such lines.", "a chart group with these lines");
            return false;
        }

        if (value.ValueKind == JsonValueKind.False)
        {
            members.Hide();
            return true;
        }

        ChartElementFormat format = members.Show().Format;
        if (line is not null)
        {
            format.Line = line.Change(format.Line);
        }

        return true;
    }

    private static bool Bars(ChartUpDownBarsJson? given, Lines parsed, ChartGroup group, ChartFault fault)
    {
        if (given is null)
        {
            return true;
        }

        if (group is not (LineChartGroup or StockChartGroup))
        {
            fault(ChartErrorCodes.NotSupportedByKind, "/upDownBars", "Only line and stock groups have up and down bars.", "a line or stock group");
            return false;
        }

        if (given.Visible == false)
        {
            if (group is LineChartGroup hidden)
            {
                hidden.HideUpDownBars();
            }
            else
            {
                ((StockChartGroup)group).HideUpDownBars();
            }

            return true;
        }

        UpDownBars bars = group is LineChartGroup line ? line.ShowUpDownBars() : ((StockChartGroup)group).ShowUpDownBars();
        if (given.GapWidth is { } gap)
        {
            if (gap is < 0 or > 500)
            {
                fault(ChartErrorCodes.OutOfRange, "/upDownBars/gapWidth", "The gap width is from 0 to 500.", "0 to 500", Say($"{gap}"));
                return false;
            }

            bars.GapWidth = gap;
        }

        if (parsed.Up is not null)
        {
            bars.UpBars.Fill = parsed.Up.Fill;
        }

        if (parsed.Down is not null)
        {
            bars.DownBars.Fill = parsed.Down.Fill;
        }

        return true;
    }

    private static void Edit(SetDataTableOperation operation, Chart chart, ChartFault fault)
    {
        if (!ChartTextSupport.CheckSize(operation.FontSize, "/fontSize", fault))
        {
            return;
        }

        if (operation.Visible == false)
        {
            chart.PlotArea.HideDataTable();
            return;
        }

        if (chart.PlotArea.Axes.Count == 0)
        {
            fault(ChartErrorCodes.NotSupportedByKind, "/target", "A chart without axes has no data table.", "a chart with a category axis");
            return;
        }

        ChartDataTable table = chart.PlotArea.ShowDataTable();
        table.ShowHorizontalBorder = operation.HorizontalBorder ?? table.ShowHorizontalBorder;
        table.ShowVerticalBorder = operation.VerticalBorder ?? table.ShowVerticalBorder;
        table.ShowOutline = operation.Outline ?? table.ShowOutline;
        table.ShowLegendKeys = operation.LegendKeys ?? table.ShowLegendKeys;
        _ = ChartTextSupport.Format(table, new RunFormatJson { Size = operation.FontSize });
    }

    private static bool Range(int? value, int minimum, int maximum, string pointer, ChartFault fault)
    {
        if (value is { } number && (number < minimum || number > maximum))
        {
            fault(ChartErrorCodes.OutOfRange, pointer, "The value is outside its range.", Say($"{minimum} to {maximum}"), Say($"{number}"));
            return false;
        }

        return true;
    }

    private static void Edit(SetView3DOperation operation, Chart chart, ChartFault fault)
    {
        if (!chart.Traits.Is3D)
        {
            fault(ChartErrorCodes.NotSupportedByKind, "/target", "Only a 3-D chart has a 3-D view.", "a 3-D chart", hint: "Change the type with setChartType first.");
            return;
        }

        if (!Range(operation.RotX, -90, 90, "/rotX", fault) || !Range(operation.RotY, 0, 360, "/rotY", fault) || !Range(operation.Perspective, 0, 240, "/perspective", fault)
            || !Range(operation.DepthPercent, 20, 2000, "/depthPercent", fault))
        {
            return;
        }

        View3D view = chart.View3D;
        JsonElement height = operation.HeightPercent;
        if (height.ValueKind == JsonValueKind.String && height.GetString() == "auto")
        {
            view.HeightPercent = null;
        }
        else if (height.ValueKind != JsonValueKind.Undefined)
        {
            if (height.ValueKind != JsonValueKind.Number || !height.TryGetInt32(out int percent) || percent is < 5 or > 500)
            {
                fault(ChartErrorCodes.OutOfRange, "/heightPercent", "The height is from 5 to 500 percent, or auto.", "5 to 500 or auto", height.ToString());
                return;
            }

            view.HeightPercent = percent;
        }

        view.RotationX = operation.RotX ?? view.RotationX;
        view.RotationY = operation.RotY ?? view.RotationY;
        view.Perspective = operation.Perspective ?? view.Perspective;
        view.DepthPercent = operation.DepthPercent ?? view.DepthPercent;
        view.RightAngleAxes = operation.RightAngleAxes ?? view.RightAngleAxes;
    }
}
