// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Charts;
using PowerSharp.Charts;
using PowerSharp.Rendering.Charts;

namespace PowerSharp.Rendering.Lint.Charts;

/// <summary>PSL1702: labels of categories that are left out because they have no room (T17.25.02).</summary>
internal sealed class SkippedCategoryLabelsRule(ILayoutMeasurement measurement) : ChartLayoutRule(
    "PSL1702", measurement, new LintThreshold(MinSkip, 2, 2, 1000, "The distance between shown labels, in categories, that is reported."))
{
    private const string MinSkip = "minSkip";

    internal override void Check(ChartLintContext chart)
    {
        foreach (AxisLayout axis in chart.Layout.Axes)
        {
            // A date axis has labels at its units, and a declared distance is meant.
            if (axis.Role is not (AxisRole.PrimaryCategory or AxisRole.SecondaryCategory) || axis.HiddenTickLabelCount == 0 || axis.TickLabelSkip < chart.GetThreshold(MinSkip)
                || chart.Input.FindAxis(axis.Role) is not { LabelSkip: null, Kind: AxisKind.Category } input)
            {
                continue;
            }

            int count = axis.TickLabels.Count + axis.HiddenTickLabelCount;
            chart.Report(
                chart.At(axis.Role),
                "One of {skip} labels is shown; {hidden} are hidden.",
                [new LintValue("skip", axis.TickLabelSkip), new LintValue("hidden", axis.HiddenTickLabelCount)],
                chart.FindDecision(ChartDecisionKind.LabelStrategy, ChartLintContext.ToStep(axis.Role)),
                chart.TurnIntoBars(count, input.Text.Size) ?? (DeckOperation?)ChartLintContext.Shrink(chart.At(axis.Role), input.Text.Size));
        }
    }
}

/// <summary>PSL1703: labels of categories that are turned by a right angle or broken into many lines (T17.25.02).</summary>
internal sealed class TurnedCategoryLabelsRule(ILayoutMeasurement measurement) : ChartLayoutRule(
    "PSL1703", measurement, new LintThreshold(MaxLines, 3, 2, 100, "The number of lines of a label that is reported."))
{
    private const string MaxLines = "maxLines";
    private const double Suggested = -45;

    internal override void Check(ChartLintContext chart)
    {
        foreach (AxisLayout axis in chart.Layout.Axes)
        {
            bool isTurned = Math.Abs(Math.Abs(axis.TickLabelRotation.Degrees) - 90) < 0.5;
            if (axis.Role is not (AxisRole.PrimaryCategory or AxisRole.SecondaryCategory) || axis.TickLabels.Count == 0 || chart.Input.FindAxis(axis.Role) is not { IsHorizontal: true } input
                || !(isTurned || axis.TickLabelLines >= chart.GetThreshold(MaxLines)))
            {
                continue;
            }

            chart.Report(
                chart.At(axis.Role),
                isTurned ? "The labels are turned by {rotation} degrees." : "The labels have up to {lines} lines.",
                [isTurned ? new LintValue("rotation", Round(axis.TickLabelRotation.Degrees)) : new LintValue("lines", axis.TickLabelLines)],
                chart.FindDecision(ChartDecisionKind.LabelStrategy, ChartLintContext.ToStep(axis.Role)),
                chart.TurnIntoBars(axis.TickLabels.Count + axis.HiddenTickLabelCount, input.Text.Size)
                    ?? (DeckOperation)new SetAxisOperation { Target = chart.At(axis.Role).ToString(), LabelRotation = Suggested });
        }
    }
}
