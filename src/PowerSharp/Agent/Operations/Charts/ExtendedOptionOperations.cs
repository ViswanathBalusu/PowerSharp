// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

#pragma warning disable PSR003 // The width of a bin is a number of the data, not a length.
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.Charts;
using static PowerSharp.AgentInterface.Operations.Charts.ChartOperationChecks;

namespace PowerSharp.AgentInterface.Operations.Charts;

/// <summary>How a histogram or Pareto chart puts values into bins.</summary>
public sealed record ChartBinningJson
{
    /// <summary>Gets how the bins are made.</summary>
    [JsonConverter(typeof(ChartBinModeConverter))]
    public HistogramBinMode? Mode { get; init; }

    /// <summary>Gets the width of a bin.</summary>
    public double? BinWidth { get; init; }

    /// <summary>Gets the number of bins.</summary>
    public int? BinCount { get; init; }

    /// <summary>Gets the end of a bin that belongs to it: <c>left</c> or <c>right</c>.</summary>
    [JsonConverter(typeof(ChartBinClosureConverter))]
    public BinIntervalClosure? IntervalClosed { get; init; }

    /// <summary>Gets the limit under which values share a bin: <c>none</c>, <c>auto</c> or a number.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public JsonElement Underflow { get; init; }

    /// <summary>Gets the limit over which values share a bin: <c>none</c>, <c>auto</c> or a number.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public JsonElement Overflow { get; init; }
}

/// <summary>Sets the options of an extended chart, such as a histogram or a waterfall (spec 16 section 12.3).</summary>
public sealed record SetChartExOptionsOperation() : DeckOperation("setChartExOptions")
{
    /// <summary>Gets the ref of the chart, which means its first series, or of a series.</summary>
    public required string Target { get; init; }

    /// <summary>Gets the bins of a histogram or Pareto chart.</summary>
    public ChartBinningJson? Binning { get; init; }

    /// <summary>Gets how the quartiles of a box and whisker chart are computed.</summary>
    [JsonConverter(typeof(ChartQuartileConverter))]
    public QuartileMethod? QuartileMethod { get; init; }

    /// <summary>Gets a value indicating whether a line connects the means.</summary>
    public bool? ShowMeanLine { get; init; }

    /// <summary>Gets a value indicating whether the means are marked.</summary>
    public bool? ShowMeanMarkers { get; init; }

    /// <summary>Gets a value indicating whether the points inside the whiskers show.</summary>
    public bool? ShowInnerPoints { get; init; }

    /// <summary>Gets a value indicating whether the outliers show.</summary>
    public bool? ShowOutliers { get; init; }

    /// <summary>Gets how the labels of parents of a treemap are laid out.</summary>
    [JsonConverter(typeof(ChartParentLabelConverter))]
    public ParentLabelLayout? ParentLabelLayout { get; init; }

    /// <summary>Gets the indices of the points of a waterfall that are totals; the others are not.</summary>
    public IReadOnlyList<int>? Subtotals { get; init; }

    /// <summary>Gets a value indicating whether lines connect the columns of a waterfall.</summary>
    public bool? ShowConnectorLines { get; init; }

    /// <summary>Gets which labels of regions show.</summary>
    [JsonConverter(typeof(ChartRegionLabelConverter))]
    public RegionLabelLayout? RegionLabels { get; init; }

    /// <summary>Gets the projection of a map.</summary>
    [JsonConverter(typeof(ChartProjectionConverter))]
    public RegionMapProjection? Projection { get; init; }

    /// <summary>Gets the part of the world that a map shows.</summary>
    [JsonConverter(typeof(ChartMapAreaConverter))]
    public RegionMapArea? Area { get; init; }
}

internal static class ExtendedOptionOperations
{
    private const int MaxBins = 1000;

    public static void Validate(SetChartExOptionsOperation operation, ValidationContext context)
    {
        if (TryPath(context, operation.Target) is not { } path)
        {
            return;
        }

        if (path.Node is not (Chart or ChartSeries))
        {
            _ = Is<Chart>(context, path, operation.Target, "a chart or a series");
            return;
        }

        _ = Trial(context, path, operation.Target, (chart, at, fault) => Edit(operation, chart, at, fault));
    }

    public static void Apply(SetChartExOptionsOperation operation, ApplyContext context)
    {
        _ = Run(context, operation.Target, (chart, at, fault) => Edit(operation, chart, at, fault));
    }

    private static void Edit(SetChartExOptionsOperation operation, Chart chart, ChartPath path, ChartFault fault)
    {
        ChartSeries? series = path.Series >= 0 ? SeriesOf(chart, path) : chart.Series.Count > 0 ? chart.Series[0] : null;
        if (series?.Extended is not { } settings)
        {
            fault(ChartErrorCodes.NotSupportedByKind, "/target", "Only an extended chart has these options.", "a treemap, sunburst, histogram, Pareto, box and whisker, waterfall, funnel or map chart");
            return;
        }

        if (operation.Binning is { } binning)
        {
            HistogramBinning? target = settings as HistogramBinning ?? (settings as ParetoSettings)?.Binning;
            if (target is null)
            {
                Refuse(fault, "/binning", "a histogram or Pareto series", settings);
                return;
            }

            if (!Bins(target, binning, fault))
            {
                return;
            }
        }

        if (operation.QuartileMethod is not null || operation.ShowMeanLine is not null || operation.ShowMeanMarkers is not null || operation.ShowInnerPoints is not null || operation.ShowOutliers is not null)
        {
            if (settings is not BoxWhiskerSettings box)
            {
                Refuse(fault, "/quartileMethod", "a box and whisker series", settings);
                return;
            }

            box.QuartileMethod = operation.QuartileMethod ?? box.QuartileMethod;
            box.ShowMeanLine = operation.ShowMeanLine ?? box.ShowMeanLine;
            box.ShowMeanMarkers = operation.ShowMeanMarkers ?? box.ShowMeanMarkers;
            box.ShowInnerPoints = operation.ShowInnerPoints ?? box.ShowInnerPoints;
            box.ShowOutliers = operation.ShowOutliers ?? box.ShowOutliers;
        }

        if (operation.ParentLabelLayout is { } parents)
        {
            if (settings is not TreemapSettings treemap)
            {
                Refuse(fault, "/parentLabelLayout", "a treemap series", settings);
                return;
            }

            treemap.ParentLabelLayout = parents;
        }

        if (operation.Subtotals is not null || operation.ShowConnectorLines is not null)
        {
            if (settings is not WaterfallSettings waterfall)
            {
                Refuse(fault, "/subtotals", "a waterfall series", settings);
                return;
            }

            waterfall.ShowConnectorLines = operation.ShowConnectorLines ?? waterfall.ShowConnectorLines;
            if (operation.Subtotals is { } totals)
            {
                int points = series.Values.PointCount;
                if (totals.FirstOrDefault(index => index < 0 || index >= points, int.MinValue) is var bad && bad != int.MinValue)
                {
                    fault(ChartErrorCodes.IndexOutOfRange, "/subtotals", "The series has no such point.", Say($"0 to {points - 1}"), Say($"{bad}"));
                    return;
                }

                foreach (int index in waterfall.Subtotals.Except(totals).ToList())
                {
                    waterfall.SetSubtotal(index, false);
                }

                foreach (int index in totals)
                {
                    waterfall.SetSubtotal(index, true);
                }
            }
        }

        if (operation.RegionLabels is not null || operation.Projection is not null || operation.Area is not null)
        {
            if (settings is not RegionMapSettings map)
            {
                Refuse(fault, "/projection", "a map series", settings);
                return;
            }

            map.RegionLabels = operation.RegionLabels ?? map.RegionLabels;
            map.Projection = operation.Projection ?? map.Projection;
            map.Area = operation.Area ?? map.Area;
        }
    }

    private static void Refuse(ChartFault fault, string pointer, string wanted, ExtendedSeriesSettings found)
    {
        fault(ChartErrorCodes.NotSupportedByKind, pointer, "Only " + wanted + " has this option.", wanted, found.Layout.ToString());
    }

    private static bool Bins(HistogramBinning target, ChartBinningJson binning, ChartFault fault)
    {
        if (binning.BinWidth is <= 0)
        {
            fault(ChartErrorCodes.OutOfRange, "/binning/binWidth", "The width of a bin is greater than 0.", "greater than 0", Say($"{binning.BinWidth}"));
            return false;
        }

        if (binning.BinCount is < 1 or > MaxBins)
        {
            fault(ChartErrorCodes.OutOfRange, "/binning/binCount", "A histogram has 1 to 1000 bins.", "1 to 1000", Say($"{binning.BinCount}"));
            return false;
        }

        if (binning.Mode is { } mode)
        {
            target.Mode = mode;
        }

        if (binning.BinWidth is { } width)
        {
            target.BinWidth = width;
        }

        if (binning.BinCount is { } count)
        {
            target.BinCount = count;
        }

        target.Closure = binning.IntervalClosed ?? target.Closure;
        if (!TryLimit(binning.Underflow, "/binning/underflow", fault, out BinLimit? under) || !TryLimit(binning.Overflow, "/binning/overflow", fault, out BinLimit? over))
        {
            return false;
        }

        target.Underflow = under ?? target.Underflow;
        target.Overflow = over ?? target.Overflow;
        return true;
    }

    private static bool TryLimit(JsonElement value, string pointer, ChartFault fault, out BinLimit? limit)
    {
        limit = value.ValueKind switch
        {
            JsonValueKind.Number => new BinLimit(BinLimitKind.Value, value.GetDouble()),
            JsonValueKind.String when value.ValueEquals("none"u8) => new BinLimit(BinLimitKind.None, 0),
            JsonValueKind.String when value.ValueEquals("auto"u8) => new BinLimit(BinLimitKind.Automatic, 0),
            _ => null,
        };
        if (limit is null && value.ValueKind != JsonValueKind.Undefined)
        {
            fault(ChartErrorCodes.DataShapeInvalid, pointer, "A limit is \"none\", \"auto\" or a number.", "none, auto or a number", value.ToString());
            return false;
        }

        return true;
    }
}
