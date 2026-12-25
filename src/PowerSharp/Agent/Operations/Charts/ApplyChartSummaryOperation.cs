// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using static PowerSharp.AgentInterface.Operations.Charts.ChartOperationChecks;

namespace PowerSharp.AgentInterface.Operations.Charts;

/// <summary>Writes the alternative text of the summary of a chart into its frame (spec 16 section 12.3, FR-CHM-393).</summary>
public sealed record ApplyChartSummaryOperation() : DeckOperation("applyChartSummary")
{
    /// <summary>Gets the ref of the chart.</summary>
    public required string Target { get; init; }

    /// <summary>Gets a value indicating whether a text that is there is replaced.</summary>
    public bool Overwrite { get; init; }

    /// <summary>Gets a value indicating whether the title of the alternative text is written too: the title of the chart, or its type.</summary>
    public bool IncludeTitle { get; init; }
}

internal static class ApplyChartSummaryOperations
{
    public static void Validate(ApplyChartSummaryOperation operation, ValidationContext context)
    {
        if (TryPath(context, operation.Target) is { } path)
        {
            _ = Is<Chart>(context, path, operation.Target, "a chart");
        }
    }

    public static void Apply(ApplyChartSummaryOperation operation, ApplyContext context)
    {
        _ = Run(context, operation.Target, (chart, path, fault) =>
        {
            ChartFrame frame = chart.Frame;
            bool writeText = operation.Overwrite || string.IsNullOrWhiteSpace(frame.AltText);
            bool writeTitle = operation.IncludeTitle && (operation.Overwrite || string.IsNullOrWhiteSpace(frame.AltTextTitle));
            if (!writeText && !writeTitle)
            {
                return;
            }

            ChartSummary summary = chart.CreateSummary();
            if (writeText)
            {
                frame.AltText = summary.AltText;
            }

            if (writeTitle)
            {
                frame.AltTextTitle = summary.Title ?? summary.TypePhrase;
            }
        });
    }
}
