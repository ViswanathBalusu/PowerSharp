// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Primitives;
using PowerSharp.Rendering.Charts;
using PowerSharp.Rendering.Tests.Charts.Families;
using PowerSharp.Rendering.Tests.Charts.Labels;

namespace PowerSharp.Rendering.Tests.Charts;

/// <summary>T17.22.03: the topmost element at a point.</summary>
[TestClass]
public sealed class ChartHitTesterTests
{
    private static string? Hit(ChartLayout layout, double x, double y)
    {
        return layout.HitTest(Length.FromPoints(x), Length.FromPoints(y)) is { } hit ? string.Join('/', hit.Steps) : null;
    }

    private static string? HitMiddle(ChartLayout layout, ChartBox box)
    {
        return Hit(layout, box.X.ToPoints() + (box.Width.ToPoints() / 2), box.Y.ToPoints() + (box.Height.ToPoints() / 2));
    }

    // The columns are at 80 to 120, 180 to 220 and so on, 24 points high for each unit.
    [TestMethod]
    [DataRow(100, 250, "chart/series:0/point:0")]
    [DataRow(200, 200, "chart/series:0/point:1")]
    [DataRow(200, 157, "chart/series:0/point:1/dataLabels")]
    [DataRow(150, 100, "chart/plotArea")]
    [DataRow(10, 10, "chart")]
    [DataRow(-1, 10, null)]
    [DataRow(10, 301, null)]
    public void Columns_AreBelowTheirLabels(double x, double y, string? expected)
    {
        using var deck = new ChartTestDeck();
        BarChartGroup group = FamilyTestChart.Add(deck, new BarChartGroup(is3D: false));
        _ = LabelTestChart.ShowValues(FamilyTestChart.AddSeries(group, 1, null, 2, 5, 3, 4), DataLabelPosition.InsideEnd);

        Assert.AreEqual(expected, Hit(deck.GetLayout(group.Chart!), x, y));
    }

    [TestMethod]
    public void Frame_HasStepsThatResolve()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns(series: 2);
        _ = chart.SetTitle("Sales");
        _ = chart.ShowLegend(LegendPosition.Right);
        _ = chart.PlotArea.Axes[0].SetTitle("Year");

        ChartLayout layout = deck.GetLayout(chart);

        LegendEntryLayout entry = layout.Legend!.Entries[1];
        Assert.AreEqual("chart/legend/legendEntry:" + entry.EntryIndex, HitMiddle(layout, entry.Text.Bounds));
        Assert.AreEqual("chart/title", HitMiddle(layout, layout.Title!.Bounds));
        Assert.AreEqual("chart/axis:category", HitMiddle(layout, layout.Axes[0].TickLabels[1].Bounds));
        Assert.AreEqual("chart/axis:category/title", HitMiddle(layout, layout.Axes[0].Title!.Bounds));
        Assert.AreEqual("chart/axis:value", HitMiddle(layout, layout.Axes[1].TickLabels[1].Bounds));
        Assert.AreEqual("chart/series:1/point:2", HitMiddle(layout, layout.Series[1].Points[2].Bounds));
    }

    // 40 points for each unit across and 24 up; the point (5, 5) is at (250, 150).
    [TestMethod]
    [DataRow(250, 150, "chart/series:0/point:1")]
    [DataRow(252, 151, "chart/series:0/point:1")]
    [DataRow(200, 150, "chart/series:0")]
    [DataRow(200, 170, "chart/plotArea")]
    public void Lines_AreFoundBetweenTheirPoints(double x, double y, string expected)
    {
        using var deck = new ChartTestDeck();
        ScatterChartGroup group = FamilyTestChart.Add(deck, new ScatterChartGroup(), categories: AxisKind.Value);
        ChartSeries series = FamilyTestChart.AddSeries(group, null, 1, 5, 5);
        series.XValues.SetContent(ChartTestDeck.Numbers(1, 5));

        Assert.AreEqual(expected, Hit(deck.GetLayout(group.Chart!), x, y));
    }

    // Quarters from the top; the corner of the box of a slice is outside of it.
    [TestMethod]
    public void Slices_AreFoundInTheirOutline()
    {
        using var deck = new ChartTestDeck();
        PieChartGroup group = FamilyTestChart.AddRound(deck, new PieChartGroup(is3D: false));
        _ = FamilyTestChart.AddSeries(group, 1, null, 1, 1, 1, 1);
        ChartLayout layout = deck.GetLayout(group.Chart!);

        Assert.AreEqual("chart/series:0/point:0", Hit(layout, 260, 140));
        Assert.AreEqual("chart/series:0/point:1", Hit(layout, 260, 160));
        Assert.AreEqual("chart/series:0/point:2", Hit(layout, 240, 160));
        Assert.AreEqual("chart/series:0/point:3", Hit(layout, 240, 140));
        Assert.AreEqual("chart/plotArea", Hit(layout, 368, 32));
    }

    // Of two solid columns behind each other, the one of the first series is in front.
    [TestMethod]
    public void Solids_InFrontAreFoundFirst()
    {
        using var deck = new ChartTestDeck();
        BarChartGroup group = FamilyTestChart.Add(deck, new BarChartGroup(is3D: true));
        group.Grouping = BarGrouping.Standard;
        _ = FamilyTestChart.AddSeries(group, 1, null, 5, 5);
        _ = FamilyTestChart.AddSeries(group, 2, null, 5, 5);
        ChartLayout layout = deck.GetLayout(group.Chart!);

        Assert.AreEqual("chart/series:0/point:0", HitMiddle(layout, layout.Series[0].Points[0].Bounds));
    }

    [TestMethod]
    public void TrendlinesAndAreas_AreFound()
    {
        using var deck = new ChartTestDeck();
        AreaChartGroup group = FamilyTestChart.Add(deck, new AreaChartGroup(is3D: false), between: CrossBetween.MidpointOfCategory);
        ChartSeries series = FamilyTestChart.AddSeries(group, 1, null, 2, 8);
        _ = series.AddTrendline(TrendlineType.Linear);
        ChartLayout layout = deck.GetLayout(group.Chart!);

        // The line and the edge of the area are the same, from (50, 222) to (450, 78).
        Assert.AreEqual("chart/series:0/trendline:0", Hit(layout, 250, 150));
        Assert.AreEqual("chart/series:0", Hit(layout, 250, 200));
        Assert.AreEqual("chart/plotArea", Hit(layout, 250, 100));
    }
}
