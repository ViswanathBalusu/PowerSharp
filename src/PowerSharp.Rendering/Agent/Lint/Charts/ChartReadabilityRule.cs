// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Charts;
using PowerSharp.Charts;
using PowerSharp.Rendering.Charts;

namespace PowerSharp.Rendering.Lint.Charts;

/// <summary>PSL1713: a chart that is hard to read for several reasons together (T17.32.04, FR-CHR-202).</summary>
internal sealed class ChartReadabilityRule(ILayoutMeasurement measurement) : ChartLayoutRule(
    "PSL1713", measurement, new LintThreshold(Minimum, 60, 0, 100, "The readability score that a chart needs."))
{
    private const string Minimum = "minReadabilityScore";

    // How many points better another type has to be.
    private const int MinGain = 15;

    private readonly ILayoutMeasurement _measurement = measurement;

    internal override void Check(ChartLintContext chart)
    {
        if (!chart.Input.IsDrawn)
        {
            return;
        }

        ChartReadabilityScore score = ChartReadability.Evaluate(chart.Layout);
        if (score.Score >= chart.GetThreshold(Minimum))
        {
            return;
        }

        ReadabilityFactor[] factors = [.. score.Factors.Where(static factor => factor.Penalty > 0).OrderByDescending(static factor => factor.Penalty)];
        List<DeckOperation> fixes = [.. factors.Select(factor => GetRule(factor.Name) is { } rule ? chart.GetFixes(rule) : []).FirstOrDefault(static found => found.Count > 0) ?? []];
        LintValue[] values = [new LintValue("score", score.Score), .. factors.Select(static factor => new LintValue(factor.Name, Round(factor.Penalty)))];
        string detail = "The score is {score}; it loses " + string.Join(", ", factors.Select(static factor => "{" + factor.Name + "} for " + factor.Name)) + ".";
        if (FindBetterType(chart, score.Score) is { } better)
        {
            // Of two types the one that suits the data counts.
            _ = fixes.RemoveAll(static fix => fix is SetChartTypeOperation);
            fixes.Add(new SetChartTypeOperation { Target = chart.Ref.ToString(), Type = JsonNamingPolicy.CamelCase.ConvertName(better.Type.ToString()) });
            chart.Report(chart.Ref, detail + " The type {betterType} would have {betterScore}.", [.. values, new LintValue("betterType", better.Type.ToString()), new LintValue("betterScore", better.Score)], [.. fixes]);
            return;
        }

        chart.Report(chart.Ref, detail, values, [.. fixes]);
    }

    private ChartLayoutRule? GetRule(string factor)
    {
        return factor switch
        {
            ChartReadability.LabelOverlap => new DataLabelOverlapRule(_measurement),
            ChartReadability.HiddenCategoryLabels => new SkippedCategoryLabelsRule(_measurement),
            ChartReadability.LabelRotation => new TurnedCategoryLabelsRule(_measurement),
            ChartReadability.LegendTruncation => new LegendTruncatedRule(_measurement),
            ChartReadability.ColorDistinctness => new SeriesColorDistinctnessRule(_measurement),
            ChartReadability.SmallText => new SmallChartTextRule(_measurement),
            ChartReadability.TextContrast => new ChartTextContrastRule(_measurement),
            ChartReadability.PlotAreaFraction => new SmallPlotAreaRule(_measurement),
            _ => null,
        };
    }

    // The first recommendation for the data that is another type, when it is drawn clearly better.
    private static (ChartType Type, int Score)? FindBetterType(ChartLintContext chart, int score)
    {
        ChartDataShape shape;
        try
        {
            shape = ChartDataShape.FromChart(chart.Chart);
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException)
        {
            return null;
        }

        ChartReadabilityScorer scorer = chart.CreateScorer();
        var options = new ChartRecommendationOptions { Readability = scorer, TargetBounds = new(chart.Layout.ChartArea.Width, chart.Layout.ChartArea.Height) };
        ChartRecommendation? best = ChartRecommender.Recommend(shape, options).FirstOrDefault(item => item.Type != chart.Chart.Type && item.Type != ChartType.Combination);
        if (best is null)
        {
            return null;
        }

        int reached = (int)Math.Round(scorer.Score(new ChartSpec { Type = best.Type, Data = shape.Data }, options.TargetBounds.Value) * 100);
        return reached >= score + MinGain ? (best.Type, reached) : null;
    }
}
