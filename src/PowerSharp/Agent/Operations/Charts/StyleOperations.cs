// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.Charts;
using static PowerSharp.AgentInterface.Operations.Charts.ChartOperationChecks;

namespace PowerSharp.AgentInterface.Operations.Charts;

/// <summary>Applies a numbered chart style and a color palette (spec 16 section 12.3).</summary>
public sealed record SetChartStyleOperation() : DeckOperation("setChartStyle")
{
    /// <summary>Gets the ref of the chart.</summary>
    public required string Target { get; init; }

    /// <summary>Gets the number of the style, 1 to 48; the style of the chart when left out.</summary>
    public int? Style { get; init; }

    /// <summary>Gets the name of a palette for the colors of series and points, such as <c>Accessible1</c>.</summary>
    public string? Palette { get; init; }

    /// <summary>Gets a value indicating whether fills and lines that are declared already stay.</summary>
    public bool KeepOverrides { get; init; }
}

internal static class StyleOperations
{
    public static void Validate(SetChartStyleOperation operation, ValidationContext context)
    {
        if (TryPath(context, operation.Target) is not { } path || !Is<Chart>(context, path, operation.Target, "a chart"))
        {
            return;
        }

        if (operation.Style is null && operation.Palette is null)
        {
            Report(context, ChartErrorCodes.DataShapeInvalid, "", "Give a style, a palette or both.", operation.Target);
            return;
        }

        if (operation.Style is < 1 or > 48)
        {
            Report(context, ChartErrorCodes.UnknownStyleOrPalette, "/style", "There is no chart style of that number.", operation.Target, Say($"{operation.Style}"), "1 to 48");
            return;
        }

        if (operation.Palette is { } palette && !ChartPalettes.Names.Contains(palette, StringComparer.OrdinalIgnoreCase))
        {
            string names = string.Join(", ", ChartPalettes.Names);
            Report(context, ChartErrorCodes.UnknownStyleOrPalette, "/palette", "There is no palette of that name.", operation.Target, palette, names, "The palettes are " + names + ".");
            return;
        }

        _ = Trial(context, path, operation.Target, (chart, _, _) => Edit(operation, chart));
    }

    public static void Apply(SetChartStyleOperation operation, ApplyContext context)
    {
        _ = Run(context, operation.Target, (chart, _, _) => Edit(operation, chart));
    }

    private static void Edit(SetChartStyleOperation operation, Chart chart)
    {
        chart.ApplyStyle(operation.Style is { } number ? new ChartStyle(number) : chart.Style, operation.Palette, operation.KeepOverrides);
    }
}
