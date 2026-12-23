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
/// <summary>PSL1701 (T17.25.01).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHR-175")]
[Requirement("FR-CHR-176")]
[Requirement("FR-CHR-177")]
public sealed class DataLabelOverlapRuleTests
{
    private static Chart AddLabeled(ChartTestDeck deck, int series, int points, double width, double height = 300)
    {
        Chart chart = deck.AddColumns(series, points, width, height);
        chart.PlotArea.Groups[0].GetOrCreateDataLabels().ShowValue = true;
        return chart;
    }

    [TestMethod]
    public void LabelsWithRoom_AreNotReported()
    {
        using var deck = new ChartTestDeck();
        _ = AddLabeled(deck, 1, 3, 400);
        _ = deck.AddColumns(2, 40, 200);

        Assert.IsEmpty(Find(deck, "PSL1701"));
    }

    [TestMethod]
    public void ManyFields_AreReported_AndFewerOverlapLess()
    {
        using var deck = new ChartTestDeck();
        Chart chart = AddLabeled(deck, 1, 10, 300, 80);
        chart.PlotArea.Groups[0].GetOrCreateDataLabels().ShowSeriesName = true;
        chart.PlotArea.Groups[0].GetOrCreateDataLabels().ShowCategoryName = true;

        LintFinding finding = Single(deck, "PSL1701");

        Assert.AreEqual("/series:0", PartOf(finding.Ref));
        Assert.AreEqual(NumberOf(finding, "overlaps"), NumberOf(finding, "pairs"));
        Assert.AreEqual("setDataLabels", Apply(deck, finding));
        Assert.IsEmpty(Find(deck, "PSL1701"));
        Assert.AreEqual("1", deck.GetLayout(chart).Series[0].Points[0].Label!.Text.Text);
    }

    [TestMethod]
    public void LabelsWithOneField_GetSmallerText()
    {
        using var deck = new ChartTestDeck();
        Chart chart = AddLabeled(deck, 3, 5, 487);
        chart.PlotArea.Groups[0].GetOrCreateDataLabels().NumberFormat = new AxisNumberFormat("0.0", false);
        LintFinding finding = Single(deck, "PSL1701", ("maxOverlap", 0.0));

        Assert.AreEqual("", PartOf(finding.Ref), "Labels of several series.");
        Assert.AreEqual("setChartText|setChartText|setChartText", Apply(deck, finding));
        LintFinding[] after = Find(deck, "PSL1701", ("maxOverlap", 0.0));
        Assert.IsTrue(after.Length == 0 || NumberOf(after[0], "overlaps") < NumberOf(finding, "overlaps"));
    }

    [TestMethod]
    public void LabelUnderTheTitle_IsReportedAtItsPoint()
    {
        using var deck = new ChartTestDeck();
        Chart chart = AddLabeled(deck, 1, 3, 300);
        chart.PlotArea.Axes[1].Scaling = chart.PlotArea.Axes[1].Scaling with { Maximum = 3.05 };
        _ = chart.SetTitle("A title that is as wide as the chart is here");
        chart.Title!.Overlay = true;

        LintFinding finding = Single(deck, "PSL1701");

        Assert.AreEqual(0, NumberOf(finding, "pairs"));
        StringAssert.StartsWith(PartOf(finding.Ref), "/series:0/point:");
    }

    [TestMethod]
    public void LabelsOfAPie_AreMovedToTheirBestPlaces()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddChart(300, 200);
        PieChartGroup group = ChartTestDeck.AddGroup(chart, new PieChartGroup(is3D: false));
        _ = ChartTestDeck.AddSeries(group, 0, "S", [.. Enumerable.Repeat((double?)1000, 24)]);
        DataLabelSettings labels = group.GetOrCreateDataLabels();
        (labels.ShowValue, labels.Position) = (true, DataLabelPosition.Center);
        LintFinding finding = Single(deck, "PSL1701");

        Assert.AreEqual("setDataLabels", Apply(deck, finding));

        Assert.AreEqual(DataLabelPosition.BestFit, ((SetDataLabelsOperation)finding.SuggestedOps[0]).Position);
        LintFinding[] after = Find(deck, "PSL1701");
        Assert.IsTrue(after.Length == 0 || NumberOf(after[0], "overlaps") < NumberOf(finding, "overlaps"));
    }
}
