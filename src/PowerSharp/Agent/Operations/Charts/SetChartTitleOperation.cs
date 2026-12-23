// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.AgentInterface.Operations.Text;
using PowerSharp.Charts;
using static PowerSharp.AgentInterface.Operations.Charts.ChartOperationChecks;

namespace PowerSharp.AgentInterface.Operations.Charts;

/// <summary>Sets or removes the title of a chart or of an axis (spec 16 section 12.3).</summary>
public sealed record SetChartTitleOperation() : DeckOperation("setChartTitle")
{
    /// <summary>Gets the ref of the chart or of the axis.</summary>
    public required string Target { get; init; }

    /// <summary>Gets the text: a string, a list of runs, <c>auto</c>, or <see langword="null"/> to remove the title.</summary>
    [JsonConverter(typeof(ChartElementOrNullConverter))]
    public JsonElement? Text { get; init; }

    /// <summary>Gets a value indicating whether the title lies over the plot area.</summary>
    public bool? Overlay { get; init; }

    /// <summary>Gets the font size in points.</summary>
    public double? FontSize { get; init; }

    /// <summary>Gets a value indicating whether the title is bold.</summary>
    public bool? Bold { get; init; }

    /// <summary>Gets the color of the text.</summary>
    public ColorValueJson? Color { get; init; }
}

internal static class SetChartTitleOperations
{
    public static void Validate(SetChartTitleOperation operation, ValidationContext context)
    {
        if (TryPath(context, operation.Target) is { } path)
        {
            if (path.Node is not (Chart or ChartAxis or ChartTitle))
            {
                _ = Is<Chart>(context, path, operation.Target, "a chart or an axis");
                return;
            }

            _ = Trial(context, path, operation.Target, (chart, at, fault) => Edit(operation, chart, at, fault));
        }
    }

    public static void Apply(SetChartTitleOperation operation, ApplyContext context)
    {
        ChartPath path = Run(context, operation.Target, (chart, at, fault) => Edit(operation, chart, at, fault));
        if (operation.Text is { ValueKind: JsonValueKind.Array } given && ChartTextSupport.TryRead(given, out _, out IReadOnlyList<TextRunJson>? runs)
            && TitleOf(path.Chart, path) is { Text.Rich: { } body })
        {
            ChartTextSupport.WriteRuns(body, runs!);
        }
    }

    private static ChartTitle? TitleOf(Chart chart, ChartPath path)
    {
        return path.Axis is { } role ? chart.PlotArea.GetAxis(role)?.Title : chart.Title;
    }

    private static void Edit(SetChartTitleOperation operation, Chart chart, ChartPath path, ChartFault fault)
    {
        JsonElement value = operation.Text ?? default;
        ChartAxis? axis = path.Axis is { } role ? chart.PlotArea.GetAxis(role) : null;
        if (!ChartTextSupport.CheckSize(operation.FontSize, "/fontSize", fault))
        {
            return;
        }

        switch (value.ValueKind)
        {
            case JsonValueKind.Undefined:
                break;
            case JsonValueKind.Null:
                if (axis is null)
                {
                    chart.RemoveTitle();
                }
                else
                {
                    axis.RemoveTitle();
                }

                return;
            case JsonValueKind.String when value.GetString() == "auto":
                if (axis is not null)
                {
                    fault(ChartErrorCodes.NotSupportedByKind, "/text", "An axis has no automatic title.", "a text");
                    return;
                }

                _ = chart.ShowAutomaticTitle();
                break;
            default:
                if (!ChartTextSupport.TryRead(value, out string text, out _))
                {
                    fault(ChartErrorCodes.DataShapeInvalid, "/text", "The text is a string, a list of runs with a text each, auto or null.", "a string or runs", value.ValueKind.ToString());
                    return;
                }

                if (axis is null)
                {
                    _ = chart.SetTitle(text);
                }
                else
                {
                    _ = axis.SetTitle(text);
                }

                break;
        }

        if ((axis is null ? chart.Title : axis.Title) is not { } title)
        {
            fault(ChartErrorCodes.NotSupportedByKind, "/text", "There is no title to format; give a text.", "a title");
            return;
        }

        if (operation.Overlay is { } overlay)
        {
            title.Overlay = overlay;
        }

        _ = ChartTextSupport.Format(title, new RunFormatJson { Size = operation.FontSize, Bold = operation.Bold, Color = operation.Color });
    }
}
