// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Charts;
using PowerSharp.Charts;
using PowerSharp.Rendering.Charts;

namespace PowerSharp.Rendering.Lint.Charts;

/// <summary>PSL1712: parts of a chart that are not drawn: trendlines, unknown kinds, maps, and what is beyond a limit (T17.25.05).</summary>
internal sealed class ChartElementNotDrawnRule(ILayoutMeasurement measurement) : ChartLayoutRule("PSL1712", measurement)
{
    internal override void Check(ChartLintContext chart)
    {
        foreach (ChartLayoutNote note in chart.Layout.Notes)
        {
            if (note.Kind is ChartLayoutNoteKind.KindNotDrawn or ChartLayoutNoteKind.MapNotDrawn or ChartLayoutNoteKind.LimitReached)
            {
                chart.Report(chart.Ref, "{code}: {reason}", [new LintValue("code", note.Code!), new LintValue("reason", note.Message)]);
            }
        }

        foreach (ChartGroupRun group in chart.Run.Groups)
        {
            foreach ((int index, int line) in group.Analysis?.FailedTrendlines ?? [])
            {
                PlottedSeries series = group.Group.Series[index];
                ElementRef target = chart.AtSeries(series.Position).Append(RefStep.WithIndex(RefStepKind.Trendline, line));
                TrendlineType type = chart.Chart.Series[series.Position].Trendlines[line].Type;
                DeckOperation fix = type != TrendlineType.Linear && HasLine(series)
                    ? new SetTrendlineOperation { Target = target.ToString(), Type = TrendlineType.Linear }
                    : new RemoveTrendlineOperation { Target = target.ToString() };
                chart.Report(target, "{code}: a trendline of the type {type} cannot be computed from the values.", [new LintValue("code", "PS1703"), new LintValue("type", type.ToString())],
                    chart.FindDecision(ChartDecisionKind.TrendlineSkipped, RefStep.WithIndex(RefStepKind.Series, series.Position), RefStep.WithIndex(RefStepKind.Trendline, line)), fix);
            }
        }
    }

    // A straight line needs two different places on the X axis; the places of categories are always different.
    private static bool HasLine(PlottedSeries series)
    {
        return Enumerable.Range(0, series.Values.Length).Where(i => double.IsFinite(series.Values.Span[i]) && (series.X.IsEmpty || double.IsFinite(series.X.Span[i])))
            .Select(i => series.X.IsEmpty ? i : series.X.Span[i]).Distinct().Take(2).Count() == 2;
    }
}
