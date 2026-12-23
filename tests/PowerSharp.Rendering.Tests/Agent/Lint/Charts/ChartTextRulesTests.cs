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
/// <summary>PSL1706 to PSL1708, and that the rules for all text leave charts to them (T17.25.04).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHR-175")]
[Requirement("FR-CHR-176")]
[Requirement("FR-CHR-178")]
public sealed class ChartTextRulesTests
{
    [TestMethod]
    public void OrdinaryChart_HasNoFindings()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns(2);
        _ = chart.SetTitle("Sales");
        _ = chart.ShowLegend(LegendPosition.Bottom);

        Assert.IsEmpty(Find(deck, "PSL1706"));
        Assert.IsEmpty(Find(deck, "PSL1707"));
    }

    [TestMethod]
    public void SmallText_IsReportedForItsElementOnly()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns();
        chart.PlotArea.Axes[1].TextFormat.DefaultRun.Size = Length.FromPoints(7);

        LintFinding finding = Single(deck, "PSL1706");

        Assert.AreEqual("/axis:value", PartOf(finding.Ref));
        Assert.AreEqual(7, NumberOf(finding, "size"));
        Assert.AreEqual("setChartText", Apply(deck, finding));
        Assert.AreEqual(9, chart.PlotArea.Axes[1].TextFormat.DefaultRun.Size!.Value.ToPoints());
        Assert.IsEmpty(Find(deck, "PSL1706"));
        Assert.HasCount(2, Find(deck, "PSL1706", ("minChartTextSize", 11)), "The labels of both axes.");
    }

    [TestMethod]
    public void PaleText_IsReported_AndGetsTheDarkColor()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns(points: 2);
        _ = chart.SetTitle("Sales");
        chart.Title!.TextFormat.DefaultRun.Fill = Fill.Solid(ColorSpec.FromSrgb(200, 200, 200));
        chart.Format.Fill = Fill.Solid(ColorSpec.FromSrgb(255, 255, 255));

        LintFinding finding = Single(deck, "PSL1707");

        // Relative luminance 0.578 against 1: 1.05 / 0.628.
        Assert.AreEqual("/title", PartOf(finding.Ref));
        Assert.AreEqual(1.67, NumberOf(finding, "ratio"), 0.01);
        Assert.AreEqual("setChartText", Apply(deck, finding));
        Assert.IsEmpty(Find(deck, "PSL1707"));
    }

    [TestMethod]
    public void LabelsInDarkColumns_AreMeasuredOnTheColumns()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns(points: 3);
        chart.Series[0].Format.Fill = Fill.Solid(ColorSpec.FromSrgb(20, 20, 60));
        DataLabelSettings labels = chart.PlotArea.Groups[0].GetOrCreateDataLabels();
        (labels.ShowValue, labels.Position) = (true, DataLabelPosition.Center);
        labels.TextFormat.DefaultRun.Fill = Fill.Solid(ColorSpec.FromSrgb(60, 60, 60));

        LintFinding finding = Single(deck, "PSL1707");

        Assert.AreEqual("/series:0/dataLabels", PartOf(finding.Ref));
        Assert.AreEqual("setChartText", Apply(deck, finding));
        Assert.IsEmpty(Find(deck, "PSL1707"));
    }

    [TestMethod]
    public void RulesForAllText_LeaveChartsOut()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns();
        chart.PlotArea.Axes[1].TextFormat.DefaultRun.Size = Length.FromPoints(7);
        chart.PlotArea.Axes[1].TextFormat.DefaultRun.Fill = Fill.Solid(ColorSpec.FromSrgb(250, 250, 250));

        _ = Single(deck, "PSL1706");
        _ = Single(deck, "PSL1707");
        Assert.IsEmpty(Find(deck, "PSL3823"));
        Assert.IsEmpty(Find(deck, "PSL3824"));
    }

    [TestMethod]
    public void PaleColumns_AreReported_AndGetAnOutline()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns(series: 2);
        chart.Series[0].Format.Fill = Fill.Solid(ColorSpec.FromSrgb(230, 230, 230));
        chart.Series[1].Format.Fill = Fill.Solid(ColorSpec.FromSrgb(20, 20, 60));

        LintFinding finding = Single(deck, "PSL1708");

        Assert.AreEqual("/series:0", PartOf(finding.Ref));
        Assert.AreEqual(3, NumberOf(finding, "count"));
        Assert.AreEqual("setSeriesFormat", Apply(deck, finding));
        Assert.IsEmpty(Find(deck, "PSL1708"));
    }
}
