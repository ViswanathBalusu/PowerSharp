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
/// <summary>PSL1709 to PSL1711 (T17.25.05).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHR-175")]
[Requirement("FR-CHR-176")]
public sealed class PlotAreaRulesTests
{
    [TestMethod]
    public void PlotAreaBesideAWideLegend_IsReported()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns(2, 3, 150, 150);
        chart.Series[0].Name.SetLiteral("A long name of a series");
        _ = chart.ShowLegend(LegendPosition.Right);
        _ = deck.AddColumns(2, 3);

        LintFinding finding = Single(deck, "PSL1709", ("minSide", 80));

        Assert.AreEqual("/plotArea", PartOf(finding.Ref));
        Assert.AreEqual(deck.GetLayout(chart).PlotAreaInner.Width.ToPoints(), NumberOf(finding, "width"), 0.06);
        Assert.AreEqual("setLegend", Apply(deck, finding));
        LintFinding[] after = Find(deck, "PSL1709", ("minSide", 80));
        Assert.IsTrue(after.Length == 0 || NumberOf(after[0], "width") > NumberOf(finding, "width"));
    }

    [TestMethod]
    public void SmallManualPlotArea_BecomesAutomatic()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns();
        chart.PlotArea.Layout = new ManualLayout(LayoutTarget.Inner, LayoutMode.Edge, LayoutMode.Edge, LayoutMode.Factor, LayoutMode.Factor, 0.4, 0.4, 0.3, 0.3);

        LintFinding finding = Single(deck, "PSL1709");

        // 150 x 90 of 500 x 300 points.
        Assert.AreEqual(9, NumberOf(finding, "percent"), 0.1);
        Assert.AreEqual("setChartLayout", Apply(deck, finding));
        Assert.IsNull(chart.PlotArea.Layout);
        Assert.IsEmpty(Find(deck, "PSL1709"));
    }

    [TestMethod]
    public void ValuesBeyondFixedBounds_AreCounted()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns(points: 5);
        chart.PlotArea.Axes[1].Scaling = chart.PlotArea.Axes[1].Scaling with { Maximum = 3 };
        _ = deck.AddColumns(points: 5);

        LintFinding finding = Single(deck, "PSL1710");

        Assert.AreEqual("/axis:value", PartOf(finding.Ref));
        Assert.AreEqual(2, NumberOf(finding, "count"));
        Assert.AreEqual("setAxis", Apply(deck, finding));
        Assert.IsNull(chart.PlotArea.Axes[1].Scaling.Maximum);
        Assert.IsEmpty(Find(deck, "PSL1710"));
    }

    [TestMethod]
    public void PointsBesideAScatterChart_AreCountedForTheirAxis()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddChart();
        ScatterChartGroup group = ChartTestDeck.AddGroup(chart, new ScatterChartGroup(), 1, 2);
        ChartAxis x = ChartTestDeck.AddAxis(chart, 1, AxisKind.Value, 2, AxisPosition.Bottom);
        ChartAxis y = ChartTestDeck.AddAxis(chart, 2, AxisKind.Value, 1, AxisPosition.Left);
        ChartTestDeck.AddSeries(group, 0, "S", 1, 2, 3, 40).XValues.SetContent(ChartTestDeck.Numbers(1, 20, 30, 4));
        x.Scaling = x.Scaling with { Maximum = 10 };
        y.Scaling = y.Scaling with { Maximum = 10 };

        LintFinding[] findings = Find(deck, "PSL1710");

        ChartTestDeck.AssertItems("/axis:category 2|/axis:value 1", findings.Select(static finding => PartOf(finding.Ref) + " " + NumberOf(finding, "count")));
        foreach (LintFinding finding in findings)
        {
            _ = Apply(deck, finding);
        }

        Assert.IsEmpty(Find(deck, "PSL1710"));
    }

    [TestMethod]
    public void ValuesThatALogarithmLoses_AreCounted()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns();
        _ = ChartTestDeck.AddSeries(chart.PlotArea.Groups[0], 1, "B", 0, -5, 100);
        chart.PlotArea.Axes[1].Scaling = chart.PlotArea.Axes[1].Scaling with { LogBase = 10 };

        LintFinding finding = Single(deck, "PSL1711");

        Assert.AreEqual("/axis:value", PartOf(finding.Ref));
        Assert.AreEqual(2, NumberOf(finding, "count"));
        Assert.AreEqual("setAxis", Apply(deck, finding));
        Assert.IsEmpty(Find(deck, "PSL1711"));
    }
}
