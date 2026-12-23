// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations.Charts;
using PowerSharp.Charts;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Charts;
using PowerSharp.Rendering.Tests.Charts;
using PowerSharp.Testing;
using static PowerSharp.Rendering.Tests.Agent.Lint.Charts.ChartLintDeck;

namespace PowerSharp.Rendering.Tests.Agent.Lint.Charts;
/// <summary>PSL1702 and PSL1703 (T17.25.02).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHR-175")]
[Requirement("FR-CHR-176")]
public sealed class CategoryLabelRulesTests
{
    [TestMethod]
    public void HiddenLabels_AreReported_AndBarsShowThemAll()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns(points: 20, width: 200);

        LintFinding finding = Single(deck, "PSL1702");

        Assert.AreEqual("/axis:category", PartOf(finding.Ref));
        Assert.AreEqual(20 - deck.GetLayout(chart).Axes[0].TickLabels.Count, NumberOf(finding, "hidden"));

        // The finding cites the decision of the layout (FR-CHR-211).
        ChartLayoutDecision decision = deck.GetLayout(chart, new ChartLayoutOptions { IncludeTrace = true }).Trace.Single(static item => item.Kind == ChartDecisionKind.LabelStrategy);
        Assert.AreEqual("labelStrategy", finding.Values.Single(static value => value.Name == "decision").Text);
        StringAssert.Contains(finding.Message, decision.Reason);
        Assert.AreEqual("setChartType", Apply(deck, finding));
        Assert.AreEqual(ChartType.ClusteredBar, chart.Type);
        Assert.IsEmpty(Find(deck, "PSL1702"));
    }

    [TestMethod]
    public void HiddenLabelsOfTooManyCategories_GetSmallerText()
    {
        using var deck = new ChartTestDeck();
        _ = deck.AddColumns(points: 45, width: 480);

        LintFinding finding = Single(deck, "PSL1702");

        Assert.AreEqual("setChartText", Apply(deck, finding));
        LintFinding[] after = Find(deck, "PSL1702");
        Assert.IsTrue(after.Length == 0 || NumberOf(after[0], "hidden") <= NumberOf(finding, "hidden"));
    }

    [TestMethod]
    public void DeclaredDistance_IsMeant()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns(points: 20, width: 200);
        chart.PlotArea.Axes[0].TickLabelSkip = 4;

        Assert.IsEmpty(Find(deck, "PSL1702"));
    }

    [TestMethod]
    public void TurnedLabels_AreReported_AndBarsHaveThemLevel()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns(points: 6, width: 300);
        chart.PlotArea.Axes[0].TickLabelRotation = Angle.FromDegrees(-90);

        LintFinding finding = Single(deck, "PSL1703");

        Assert.AreEqual(-90, NumberOf(finding, "rotation"));
        Assert.AreEqual("setChartType", Apply(deck, finding));
        Assert.IsEmpty(Find(deck, "PSL1703"));
    }

    [TestMethod]
    public void TurnedLabelsOfALine_AreSlanted()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddChart(300, 200);
        LineChartGroup group = ChartTestDeck.AddGroup(chart, new LineChartGroup(is3D: false), 1, 2);
        ChartTestDeck.AddAxis(chart, 1, AxisKind.Category, 2, AxisPosition.Bottom).TickLabelRotation = Angle.FromDegrees(90);
        _ = ChartTestDeck.AddAxis(chart, 2, AxisKind.Value, 1, AxisPosition.Left);
        _ = ChartTestDeck.AddSeries(group, 0, "S", 1, 2, 3);

        LintFinding finding = Single(deck, "PSL1703");

        Assert.AreEqual(90, NumberOf(finding, "rotation"));
        Assert.AreEqual("setAxis", Apply(deck, finding));
        Assert.AreEqual(-45, chart.PlotArea.Axes[0].TickLabelRotation!.Value.Degrees);
        Assert.IsEmpty(Find(deck, "PSL1703"));
    }

    [TestMethod]
    public void BrokenLabels_AreReportedWithTheirLines()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns(points: 3, width: 260);
        chart.PlotArea.Groups[0].Series[0].Categories.SetContent(ChartValueContent.OfTexts("Sheet1!$A$2:$A$4", 3, ["aaaaaa bbbbbb cccccc dddddd", "a", "b"]));

        LintFinding finding = Single(deck, "PSL1703", ("maxLines", 2));

        Assert.IsGreaterThan(1, NumberOf(finding, "lines"));
        Assert.AreEqual("setChartType", finding.SuggestedOps.Single().Op);
        _ = deck.AddColumns();
        _ = Single(deck, "PSL1703", ("maxLines", 2));
    }
}
