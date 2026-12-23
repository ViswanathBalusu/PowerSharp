// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.Charts;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Charts;
using PowerSharp.Rendering.Tests.Charts;
using PowerSharp.Testing;
using static PowerSharp.Rendering.Tests.Agent.Lint.Charts.ChartLintDeck;

namespace PowerSharp.Rendering.Tests.Agent.Lint.Charts;

/// <summary>PSL1713 (T17.32.04).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHR-202")]
public sealed class ChartReadabilityRuleTests
{
    private static Chart AddPoor(ChartTestDeck deck)
    {
        Chart chart = deck.AddColumns(series: 3, points: 40, width: 260, height: 160);
        chart.Format.Fill = Fill.Solid(ColorSpec.FromSrgb(255, 255, 255));
        foreach (ChartSeries series in chart.Series)
        {
            series.Format.Fill = Fill.Solid(ColorSpec.FromSrgb(0x20, 0x40, 0x80));
        }

        chart.PlotArea.Axes[0].TextFormat.DefaultRun.Size = Length.FromPoints(7);
        chart.PlotArea.Axes[1].TextFormat.DefaultRun.Fill = Fill.Solid(ColorSpec.FromSrgb(210, 210, 210));
        return chart;
    }

    [TestMethod]
    public void PoorChart_IsReportedWithItsFactors_AndImproves()
    {
        using var deck = new ChartTestDeck();
        Chart chart = AddPoor(deck);
        int before = ChartReadability.Evaluate(deck.GetLayout(chart)).Score;
        Assert.IsLessThan(60, before);

        LintFinding finding = Single(deck, "PSL1713");

        Assert.AreEqual("", PartOf(finding.Ref));
        Assert.AreEqual(before, NumberOf(finding, "score"));
        Assert.AreEqual(15, NumberOf(finding, "colorDistinctness"));
        Assert.AreEqual(10, NumberOf(finding, "smallText"));
        Assert.AreEqual(10, NumberOf(finding, "textContrast"));
        _ = Apply(deck, finding);
        Assert.IsGreaterThan(before, ChartReadability.Evaluate(deck.GetLayout(chart)).Score);
    }

    [TestMethod]
    public void GoodChart_IsNotReported()
    {
        using var deck = new ChartTestDeck();
        _ = deck.AddColumns();

        Assert.IsEmpty(Find(deck, "PSL1713"));
    }

    [TestMethod]
    public void Threshold_CanBeHigher()
    {
        using var deck = new ChartTestDeck();
        _ = deck.AddColumns(points: 40, width: 300);

        Assert.IsEmpty(Find(deck, "PSL1713"));
        LintFinding finding = Single(deck, "PSL1713", ("minReadabilityScore", 99));

        Assert.IsGreaterThan(0, NumberOf(finding, "hiddenCategoryLabels") + finding.Values.Where(static value => value.Name == "labelRotation").Sum(static value => value.Number!.Value));
        Assert.IsNotEmpty(finding.SuggestedOps);
    }

    [TestMethod]
    public void ClearlyBetterType_IsSuggested()
    {
        using var deck = new ChartTestDeck();
        Chart chart = AddPoor(deck);

        LintFinding finding = Single(deck, "PSL1713");

        LintValue? better = finding.Values.SingleOrDefault(static value => value.Name == "betterType");
        Assert.IsNotNull(better, finding.Message);
        Assert.IsGreaterThanOrEqualTo(NumberOf(finding, "score") + 15, NumberOf(finding, "betterScore"));
        Assert.AreEqual("setChartType", finding.SuggestedOps[^1].Op);
        _ = Apply(deck, finding);
        Assert.AreEqual(better.Text, chart.Type.ToString());
    }
}
