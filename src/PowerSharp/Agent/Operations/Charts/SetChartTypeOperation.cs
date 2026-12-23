// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json.Serialization;
using PowerSharp.Charts;
using static PowerSharp.AgentInterface.Operations.Charts.ChartOperationChecks;

namespace PowerSharp.AgentInterface.Operations.Charts;

/// <summary>Changes the type of a chart (spec 16 section 12.3).</summary>
public sealed record SetChartTypeOperation() : DeckOperation("setChartType")
{
    /// <summary>Gets the ref of the chart.</summary>
    public required string Target { get; init; }

    /// <summary>Gets the chart type, such as <c>clusteredColumn</c>.</summary>
    public required string Type { get; init; }

    /// <summary>Gets a value indicating whether formatting that fits the new type stays; <see langword="true"/> when left out.</summary>
    public bool? KeepFormatting { get; init; }
}

/// <summary>Changes the type or the axis group of one series (spec 16 section 12.3).</summary>
public sealed record SetSeriesTypeOperation() : DeckOperation("setSeriesType")
{
    /// <summary>Gets the ref of the series.</summary>
    public required string Target { get; init; }

    /// <summary>Gets the chart type of the series.</summary>
    public required string Type { get; init; }

    /// <summary>Gets the axis group; the one of the series when left out.</summary>
    [JsonConverter(typeof(ChartAxisGroupConverter))]
    public AxisGroup? AxisGroup { get; init; }
}

internal static class SetChartTypeOperations
{
    public static void Validate(SetChartTypeOperation operation, ValidationContext context)
    {
        if (TryPath(context, operation.Target) is { } path && Is<Chart>(context, path, operation.Target, "a chart"))
        {
            _ = Trial(context, path, operation.Target, (chart, _, fault) => Change(operation, chart, fault));
        }
    }

    public static void Apply(SetChartTypeOperation operation, ApplyContext context)
    {
        _ = Run(context, operation.Target, (chart, _, fault) => Change(operation, chart, fault));
    }

    private static void Change(SetChartTypeOperation operation, Chart chart, ChartFault fault)
    {
        if (SetChartDataOperations.TryType(operation.Type, "/type", fault, out ChartType? type))
        {
            if (ChartTypes.GetTraits(type!.Value).IsExtended || chart.Kind == ChartKind.Extended)
            {
                fault(ChartErrorCodes.ExtendedNotSupported, "/type", "A chart cannot be changed to or from an extended type.", "a classic chart type", operation.Type);
                return;
            }

            _ = chart.SetType(type.Value, new ChartTypeChangeOptions { KeepFormatting = operation.KeepFormatting ?? true });
        }
    }
}

internal static class SetSeriesTypeOperations
{
    public static void Validate(SetSeriesTypeOperation operation, ValidationContext context)
    {
        if (TryPath(context, operation.Target) is { } path && Is<ChartSeries>(context, path, operation.Target, "a series"))
        {
            _ = Trial(context, path, operation.Target, (chart, at, fault) => Change(operation, chart, at, fault));
        }
    }

    public static void Apply(SetSeriesTypeOperation operation, ApplyContext context)
    {
        _ = Run(context, operation.Target, (chart, at, fault) => Change(operation, chart, at, fault));
    }

    private static void Change(SetSeriesTypeOperation operation, Chart chart, ChartPath path, ChartFault fault)
    {
        if (SetChartDataOperations.TryType(operation.Type, "/type", fault, out ChartType? type))
        {
            ChartSeries series = SeriesOf(chart, path);
            series.SetType(type!.Value, operation.AxisGroup ?? series.Group.AxisGroup);
        }
    }
}
