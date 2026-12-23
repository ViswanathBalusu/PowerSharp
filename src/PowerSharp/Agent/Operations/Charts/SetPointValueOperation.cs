// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using static PowerSharp.AgentInterface.Operations.Charts.ChartOperationChecks;

namespace PowerSharp.AgentInterface.Operations.Charts;

/// <summary>Writes the value of one point (spec 16 section 12.3).</summary>
public sealed record SetPointValueOperation() : DeckOperation("setPointValue")
{
    /// <summary>Gets the ref of the point.</summary>
    public required string Target { get; init; }

    /// <summary>Gets the value; <see langword="null"/> makes the point blank.</summary>
    public required double? Value { get; init; }

    /// <summary>Gets the X value of a scatter or bubble point.</summary>
    public double? XValue { get; init; }

    /// <summary>Gets the size of the bubble.</summary>
    public double? BubbleSize { get; init; }

    /// <summary>Gets the value that the point is expected to hold; another one rejects the operation (FR-CHM-430).</summary>
    public GuardValue? ExpectValue { get; init; }
}

internal static class SetPointValueOperations
{
    public static void Validate(SetPointValueOperation operation, ValidationContext context)
    {
        if (TryPath(context, operation.Target) is not { } path || !Is<ChartDataPoint>(context, path, operation.Target, "a point"))
        {
            return;
        }

        ChartValue current = SeriesOf(path.Chart, path).Values[path.Point];
        if (context.CheckExpectValue(
            operation.ExpectValue,
            current.Kind == ChartValueKind.Number ? GuardValue.FromNumber(current.Number) : current.Kind == ChartValueKind.Blank ? GuardValue.Null : GuardValue.FromText(current.Text),
            "/expectValue",
            operation.Target))
        {
            _ = Trial(context, path, operation.Target, (chart, at, fault) => Edit(operation, chart, at, fault));
        }
    }

    public static void Apply(SetPointValueOperation operation, ApplyContext context)
    {
        _ = Run(context, operation.Target, (chart, at, fault) => Edit(operation, chart, at, fault));
    }

    private static void Edit(SetPointValueOperation operation, Chart chart, ChartPath path, ChartFault fault)
    {
        ChartSeries series = SeriesOf(chart, path);
        ChartData.SetPoint(chart, series.Values, path.Point, operation.Value);
        if (operation.XValue is { } x)
        {
            if (series.Group.Kind is not (ChartGroupKind.Scatter or ChartGroupKind.Bubble))
            {
                fault(ChartErrorCodes.NotSupportedByKind, "/xValue", "Only scatter and bubble points have an X value.", "a scatter or bubble point");
                return;
            }

            ChartData.SetPoint(chart, series.XValues, path.Point, x);
        }

        if (operation.BubbleSize is { } size)
        {
            if (series.BubbleSizes is not { } bubbles)
            {
                fault(ChartErrorCodes.NotSupportedByKind, "/bubbleSize", "Only bubble points have a size.", "a bubble point");
                return;
            }

            ChartData.SetPoint(chart, bubbles, path.Point, size);
        }
    }
}
