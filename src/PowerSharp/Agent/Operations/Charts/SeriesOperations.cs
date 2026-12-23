// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Text.Json.Serialization;
using PowerSharp.Charts;
using static PowerSharp.AgentInterface.Operations.Charts.ChartOperationChecks;

namespace PowerSharp.AgentInterface.Operations.Charts;

/// <summary>Adds a series (spec 16 section 12.3).</summary>
public sealed record AddSeriesOperation() : DeckOperation("addSeries")
{
    /// <summary>Gets the ref of the chart.</summary>
    public required string Target { get; init; }

    /// <summary>Gets the name.</summary>
    public required string Name { get; init; }

    /// <summary>Gets the values; <see langword="null"/> is a blank.</summary>
    public required IReadOnlyList<double?> Values { get; init; }

    /// <summary>Gets the X values of a scatter or bubble series.</summary>
    public IReadOnlyList<double?>? XValues { get; init; }

    /// <summary>Gets the sizes of the bubbles.</summary>
    public IReadOnlyList<double?>? BubbleSizes { get; init; }

    /// <summary>Gets the chart type of the series, for a combination.</summary>
    public string? Type { get; init; }

    /// <summary>Gets the axis group.</summary>
    [JsonConverter(typeof(ChartAxisGroupConverter))]
    public AxisGroup? AxisGroup { get; init; }

    /// <summary>Gets the position from 0; at the end when left out.</summary>
    public int? Position { get; init; }
}

/// <summary>Deletes a series (spec 16 section 12.3).</summary>
public sealed record DeleteSeriesOperation() : DeckOperation("deleteSeries")
{
    /// <summary>Gets the ref of the series.</summary>
    public required string Target { get; init; }

    /// <summary>Gets a value indicating whether the cells of the series are cleared too.</summary>
    public bool ClearCells { get; init; }

    /// <summary>Gets the name that the series is expected to have, or its beginning (FR-CHM-430).</summary>
    public string? ExpectText { get; init; }
}

/// <summary>Moves a series in the plot order (spec 16 section 12.3).</summary>
public sealed record MoveSeriesOperation() : DeckOperation("moveSeries")
{
    /// <summary>Gets the ref of the series.</summary>
    public required string Target { get; init; }

    /// <summary>Gets the new position from 0.</summary>
    public required int Position { get; init; }

    /// <summary>Gets the name that the series is expected to have, or its beginning (FR-CHM-430).</summary>
    public string? ExpectText { get; init; }
}

internal static class SeriesOperations
{
    public static void Validate(AddSeriesOperation operation, ValidationContext context)
    {
        if (TryPath(context, operation.Target) is { } path && Is<Chart>(context, path, operation.Target, "a chart"))
        {
            _ = Trial(context, path, operation.Target, (chart, _, fault) => Add(operation, chart, fault));
        }
    }

    public static void Apply(AddSeriesOperation operation, ApplyContext context)
    {
        ChartSeries? added = null;
        _ = Run(context, operation.Target, (chart, _, fault) => added = Add(operation, chart, fault));
        context.ReportCreated(added!.Ref);
    }

    public static void Validate(DeleteSeriesOperation operation, ValidationContext context)
    {
        if (TrySeries(context, operation.Target, operation.ExpectText) is { } path)
        {
            _ = Trial(context, path, operation.Target, (chart, at, _) => chart.Data.RemoveSeries(SeriesOf(chart, at), operation.ClearCells));
        }
    }

    public static void Apply(DeleteSeriesOperation operation, ApplyContext context)
    {
        var reference = ElementRef.Of(context.ResolveTarget<ChartSeries>(operation.Target));
        _ = Run(context, operation.Target, (chart, at, _) => chart.Data.RemoveSeries(SeriesOf(chart, at), operation.ClearCells));
        context.ReportDeleted(reference);
    }

    public static void Validate(MoveSeriesOperation operation, ValidationContext context)
    {
        if (TrySeries(context, operation.Target, operation.ExpectText) is not { } path)
        {
            return;
        }

        if (operation.Position < 0 || operation.Position >= path.Chart.Series.Count)
        {
            Report(context, ChartErrorCodes.IndexOutOfRange, "/position", "The position is outside the series.", operation.Target, Say($"{operation.Position}"), Say($"0 to {path.Chart.Series.Count - 1}"));
            return;
        }

        _ = Trial(context, path, operation.Target, (chart, at, _) => chart.Data.MoveSeries(SeriesOf(chart, at), operation.Position));
    }

    public static void Apply(MoveSeriesOperation operation, ApplyContext context)
    {
        _ = Run(context, operation.Target, (chart, at, _) => chart.Data.MoveSeries(SeriesOf(chart, at), operation.Position));
    }

    private static ChartPath? TrySeries(ValidationContext context, string target, string? expectText)
    {
        return TryPath(context, target) is { } path && Is<ChartSeries>(context, path, target, "a series")
            && context.CheckExpectText(expectText, SeriesOf(path.Chart, path).GetEffectiveName(), "/expectText", target)
            ? path
            : null;
    }

    private static ChartSeries? Add(AddSeriesOperation operation, Chart chart, ChartFault fault)
    {
        int count = chart.Series.Count;
        int position = operation.Position ?? count;
        if (count >= SetChartDataOperations.MaxSeries)
        {
            fault(ChartErrorCodes.LimitExceeded, "", "A chart has at most 255 series.", "fewer than 255 series", Say($"{count}"));
            return null;
        }

        if (position < 0 || position > count)
        {
            fault(ChartErrorCodes.IndexOutOfRange, "/position", "The position is outside the series.", Say($"0 to {count}"), Say($"{position}"));
            return null;
        }

        if (!SetChartDataOperations.TryType(operation.Type, "/type", fault, out ChartType? type))
        {
            return null;
        }

        ChartSeries series = chart.Data.InsertSeries(position, operation.Name, operation.Values, type);
        var rest = new ChartSeriesDataJson { XValues = operation.XValues, BubbleSizes = operation.BubbleSizes, AxisGroup = operation.AxisGroup };
        return SetChartDataOperations.Write(chart, series, rest, "", fault) ? series : null;
    }
}
