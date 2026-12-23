// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Diagnostics.CodeAnalysis;
using PowerSharp.Charts;

namespace PowerSharp.AgentInterface;

/// <summary>What the canonical form of a chart ref needs beyond the steps: a point is a view of its series, so it has no parent of its own.</summary>
internal static class ChartRefFormatter
{
    public static string NameOf(AxisRole role)
    {
        return role switch
        {
            AxisRole.PrimaryCategory => "category",
            AxisRole.PrimaryValue => "value",
            AxisRole.SecondaryCategory => "secondaryCategory",
            AxisRole.SecondaryValue => "secondaryValue",
            _ => "series",
        };
    }

    public static AxisRole RoleOf(string name)
    {
        return name switch
        {
            "category" => AxisRole.PrimaryCategory,
            "value" => AxisRole.PrimaryValue,
            "secondaryCategory" => AxisRole.SecondaryCategory,
            "secondaryValue" => AxisRole.SecondaryValue,
            _ => AxisRole.Series,
        };
    }

    public static LegendEntry? FindEntry(Legend legend, int index)
    {
        foreach (LegendEntry entry in legend.Overrides)
        {
            if (entry.Index == index)
            {
                return entry;
            }
        }

        return null;
    }

    /// <summary>The up and down bars of the first group that has them.</summary>
    public static UpDownBars? FindBars(Chart chart)
    {
        foreach (ChartGroup group in chart.PlotArea.Groups)
        {
            UpDownBars? bars = group switch
            {
                LineChartGroup line => line.UpDownBars,
                StockChartGroup stock => stock.UpDownBars,
                _ => null,
            };
            if (bars is not null)
            {
                return bars;
            }
        }

        return null;
    }

    /// <summary>The ref of a point, of the label of a point or of the format of a point.</summary>
    public static bool TryCreate(RefResolver resolver, object node, [NotNullWhen(true)] out ElementRef? reference, out bool handled)
    {
        reference = null;
        (ChartSeries? series, int index, bool isLabel) = node switch
        {
            ChartDataPoint point => (point.Series, point.Index, false),
            DataLabel { Parent: not null } label when SeriesOf(label) is { } owner => (owner, label.Index, true),
            DataPointFormat format when SeriesOf(format) is { } owner => (owner, format.Index, false),
            _ => (null, 0, false),
        };
        handled = series is not null;
        if (series is null || !resolver.TryOf(series, out ElementRef? of))
        {
            return false;
        }

        reference = of.Append(RefStep.WithIndex(RefStepKind.Point, index));
        if (isLabel)
        {
            reference = reference.Append(RefStep.Create(RefStepKind.DataLabels));
        }

        return true;
    }

    private static ChartSeries? SeriesOf(object node)
    {
        for (ModelNode? current = (node as ModelNode)?.Parent; current is not null; current = current.Parent)
        {
            if (current is ChartSeries series)
            {
                return series;
            }
        }

        return null;
    }
}
