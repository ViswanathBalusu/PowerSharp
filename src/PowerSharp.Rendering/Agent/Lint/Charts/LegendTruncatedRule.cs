// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations.Charts;
using PowerSharp.Charts;
using PowerSharp.Rendering.Charts;

namespace PowerSharp.Rendering.Lint.Charts;

/// <summary>PSL1704: a legend without room for all entries (T17.25.02).</summary>
internal sealed class LegendTruncatedRule(ILayoutMeasurement measurement) : ChartLayoutRule("PSL1704", measurement)
{
    internal override void Check(ChartLintContext chart)
    {
        if (chart.Layout.Legend is not { TruncatedEntryCount: > 0 } legend)
        {
            return;
        }

        ElementRef target = chart.At(RefStep.Create(RefStepKind.Legend));
        LegendPosition other = legend.Flow == LegendFlow.Horizontal ? LegendPosition.Right : LegendPosition.Bottom;
        chart.Report(
            target,
            "Entries left out: {count} of {all}.",
            [new LintValue("count", legend.TruncatedEntryCount), new LintValue("all", legend.Entries.Count + legend.TruncatedEntryCount)],
            chart.FindDecision(ChartDecisionKind.LegendTruncated, RefStep.Create(RefStepKind.Legend)),
            HasMoreRoom(chart, legend, other) ? new SetLegendOperation { Target = target.ToString(), Position = other } : null,
            ChartLintContext.Shrink(target, chart.Input.Legend!.Text.Size));
    }

    private static bool HasMoreRoom(ChartLintContext chart, LegendLayout legend, LegendPosition position)
    {
        ChartFrameLayout tried = chart.Try(chart.Input with { Legend = chart.Input.Legend! with { Position = position } });
        return tried.Legend is { } moved && moved.Entries.Length > legend.Entries.Count;
    }
}
