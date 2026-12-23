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
/// <summary>PSL1704 (T17.25.02).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHR-175")]
[Requirement("FR-CHR-176")]
public sealed class LegendTruncatedRuleTests
{
    [TestMethod]
    public void LegendWithoutRoom_IsReported_AndBelowHasMore()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns(series: 20, points: 1, width: 600, height: 150);
        foreach (ChartSeries series in chart.Series)
        {
            series.Name.SetLiteral("A name");
        }

        _ = chart.ShowLegend(LegendPosition.Right);
        LintFinding finding = Single(deck, "PSL1704");

        Assert.AreEqual("/legend", PartOf(finding.Ref));
        Assert.AreEqual(deck.GetLayout(chart).Legend!.TruncatedEntryCount, NumberOf(finding, "count"));
        Assert.AreEqual(chart.Series.Count, NumberOf(finding, "all"));
        Assert.AreEqual("setLegend|setChartText", Apply(deck, finding));
        Assert.AreEqual(LegendPosition.Bottom, chart.Legend!.Position);
        Assert.IsLessThan(NumberOf(finding, "count"), deck.GetLayout(chart).Legend!.TruncatedEntryCount);
    }

    [TestMethod]
    public void WideLegendBelow_IsNotMovedToASideWithLessRoom()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns(series: 200, points: 1, width: 600, height: 200);
        _ = chart.ShowLegend(LegendPosition.Bottom);

        LintFinding finding = Single(deck, "PSL1704");

        Assert.AreEqual("setChartText", Apply(deck, finding));
        LintFinding[] after = Find(deck, "PSL1704");
        Assert.IsTrue(after.Length == 0 || NumberOf(after[0], "count") < NumberOf(finding, "count"));
    }

    [TestMethod]
    public void LegendWithRoom_AndNoLegend_AreNotReported()
    {
        using var deck = new ChartTestDeck();
        _ = deck.AddColumns(3).ShowLegend(LegendPosition.Right);
        _ = deck.AddColumns(80);

        Assert.IsEmpty(Find(deck, "PSL1704"));
    }
}
