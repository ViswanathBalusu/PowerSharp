// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations.Charts;
using PowerSharp.Charts;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Tests.Charts;
using PowerSharp.Testing;
using static PowerSharp.Rendering.Tests.Agent.Lint.Charts.ChartLintDeck;

namespace PowerSharp.Rendering.Tests.Agent.Lint.Charts;
/// <summary>PSL1712 (T17.25.05).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHR-175")]
[Requirement("FR-CHR-176")]
public sealed class ChartElementNotDrawnRuleTests
{
    [TestMethod]
    public void TrendlineThatCannotBeComputed_IsMadeStraight()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns();
        ChartSeries series = ChartTestDeck.AddSeries(chart.PlotArea.Groups[0], 1, "B", -1, 2, 3);
        _ = series.AddTrendline(TrendlineType.Linear);
        _ = series.AddTrendline(TrendlineType.Exponential);

        LintFinding finding = Single(deck, "PSL1712");

        Assert.AreEqual("/series:1/trendline:1", PartOf(finding.Ref));
        Assert.AreEqual("PS1703", finding.Values.Single(static value => value.Name == "code").Text);
        Assert.AreEqual("setTrendline", Apply(deck, finding));
        Assert.AreEqual(TrendlineType.Linear, series.Trendlines[1].Type);
        Assert.IsEmpty(Find(deck, "PSL1712"));
    }

    [TestMethod]
    public void TrendlineOfOneValue_IsRemoved()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns(points: 1);
        _ = chart.Series[0].AddTrendline(TrendlineType.Linear);

        LintFinding finding = Single(deck, "PSL1712");

        Assert.AreEqual("removeTrendline", Apply(deck, finding));
        Assert.IsEmpty(chart.Series[0].Trendlines);
        Assert.IsEmpty(Find(deck, "PSL1712"));
    }

    [TestMethod]
    public void MapsAndContentBeyondALimit_AreReportedWithoutOperations()
    {
        using var deck = new ChartTestDeck();
        _ = deck.Slide.Shapes.Shapes.AddChart(ChartType.RegionMap, Tests.Text.FitTestDeck.Bounds(100, 50, 300, 200));

        LintFinding finding = Single(deck, "PSL1712");

        Assert.AreEqual("", PartOf(finding.Ref));
        Assert.IsEmpty(finding.SuggestedOps);

        using var limited = new ChartTestDeck();
        _ = limited.AddColumns(series: 3);
        using var measurement = new PowerSharp.Rendering.Lint.LayoutMeasurement(new RenderOptions { ChartLimits = new PowerSharp.Rendering.Charts.ChartRenderLimits { MaxSeriesPerChart = 2 } }, limited.Fonts);
        LintReport report = new DeckLinter(new LintRuleRegistryBuilder().Add(new PowerSharp.Rendering.Lint.RenderingLintModule(measurement)).Build()).Lint(limited.Presentation);
        StringAssert.Contains(report.Findings.Single(static item => item.RuleId == "PSL1712").Message, "PS1707: The chart has more content than MaxSeriesPerChart (2)");
    }
}
