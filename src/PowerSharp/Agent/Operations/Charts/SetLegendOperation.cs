// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Text.Json.Serialization;
using PowerSharp.AgentInterface.Operations.Text;
using PowerSharp.Charts;
using static PowerSharp.AgentInterface.Operations.Charts.ChartOperationChecks;

namespace PowerSharp.AgentInterface.Operations.Charts;

/// <summary>Shows, hides and changes the legend (spec 16 section 12.3).</summary>
public sealed record SetLegendOperation() : DeckOperation("setLegend")
{
    /// <summary>Gets the ref of the chart.</summary>
    public required string Target { get; init; }

    /// <summary>Gets a value indicating whether there is a legend.</summary>
    public bool? Visible { get; init; }

    /// <summary>Gets where the legend is.</summary>
    [JsonConverter(typeof(ChartLegendPositionConverter))]
    public LegendPosition? Position { get; init; }

    /// <summary>Gets a value indicating whether the legend lies over the plot area.</summary>
    public bool? Overlay { get; init; }

    /// <summary>Gets the font size in points.</summary>
    public double? FontSize { get; init; }

    /// <summary>Gets the entries to hide, by their index.</summary>
    public IReadOnlyList<int>? HiddenEntries { get; init; }

    /// <summary>Gets the entries to show again, by their index.</summary>
    public IReadOnlyList<int>? ShownEntries { get; init; }
}

internal static class SetLegendOperations
{
    public static void Validate(SetLegendOperation operation, ValidationContext context)
    {
        if (TryPath(context, operation.Target) is { } path && (path.Node is Legend || Is<Chart>(context, path, operation.Target, "a chart or its legend")))
        {
            _ = Trial(context, path, operation.Target, (chart, _, fault) => Edit(operation, chart, fault));
        }
    }

    public static void Apply(SetLegendOperation operation, ApplyContext context)
    {
        _ = Run(context, operation.Target, (chart, _, fault) => Edit(operation, chart, fault));
    }

    private static void Edit(SetLegendOperation operation, Chart chart, ChartFault fault)
    {
        if (!ChartTextSupport.CheckSize(operation.FontSize, "/fontSize", fault))
        {
            return;
        }

        if (operation.Visible == false)
        {
            chart.HideLegend();
            return;
        }

        Legend? legend = chart.Legend;
        if (legend is null)
        {
            if (operation.Visible != true)
            {
                fault(ChartErrorCodes.NotSupportedByKind, "/target", "The chart has no legend; set visible to true.", "a chart with a legend");
                return;
            }

            legend = chart.ShowLegend(operation.Position ?? LegendPosition.Right);
        }

        if (operation.Position is { } position)
        {
            legend.Position = position;
        }

        if (operation.Overlay is { } overlay)
        {
            legend.Overlay = overlay;
        }

        _ = ChartTextSupport.Format(legend, new RunFormatJson { Size = operation.FontSize });
        foreach ((IReadOnlyList<int>? indices, bool hide, string name) in new[] { (operation.HiddenEntries, true, "/hiddenEntries"), (operation.ShownEntries, false, "/shownEntries") })
        {
            for (int i = 0; i < (indices?.Count ?? 0); i++)
            {
                int count = legend.GetEntries().Count;
                int index = indices![i];
                if (hide && (index < 0 || index >= count))
                {
                    fault(ChartErrorCodes.IndexOutOfRange, Say($"{name}/{i}"), "The legend has no such entry.", Say($"0 to {count - 1}"), Say($"{index}"));
                    return;
                }

                if (hide)
                {
                    legend.HideEntry(index);
                }
                else
                {
                    legend.ShowEntry(index);
                }
            }
        }
    }
}
