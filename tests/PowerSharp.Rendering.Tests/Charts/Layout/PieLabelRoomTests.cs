// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Rendering.Charts;

namespace PowerSharp.Rendering.Tests.Charts.Layout;

/// <summary>The room that an automatic plot area leaves for the labels around a pie, as measured in PowerPoint 16.0 build 20625 (spec 17 section 6.9.4).</summary>
[TestClass]
public sealed class PieLabelRoomTests
{
    // The area of the pie in charts with labels at the outside end: a sixteenth of the size is free at each side, and 11 points of padding.
    [TestMethod]
    [DataRow(500.0, 300.0, 415.5, 240.5)]
    [DataRow(250.0, 320.0, 196.75, 258.0)]
    [DataRow(160.0, 120.0, 118.0, 83.0)]
    public void Layout_LabelsOutside_MakeTheAreaSmaller(double width, double height, double plotWidth, double plotHeight)
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddChart(width, height);
        ChartSeries series = Add(chart, new PieChartGroup(is3D: true));
        Show(series, DataLabelPosition.OutsideEnd);

        ChartTestDeck.AssertRect(deck.LayOut(chart).PlotOuter, (width - plotWidth) / 2, (height - plotHeight) / 2, plotWidth, plotHeight);
    }

    [TestMethod]
    [DataRow("pie")]
    [DataRow("pie3D")]
    [DataRow("ofPie")]
    [DataRow("doughnut")]
    public void Layout_LabelsWithoutAPosition_MakeTheAreaSmaller(string kind)
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddChart();
        Show(Add(chart, NewGroup(kind)), null);

        Assert.AreEqual(415.5, deck.LayOut(chart).PlotOuter.Width, 0.02);
    }

    [TestMethod]
    [DataRow(DataLabelPosition.Center)]
    [DataRow(DataLabelPosition.InsideEnd)]
    public void Layout_LabelsInside_LeaveTheArea(DataLabelPosition position)
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddChart();
        Show(Add(chart, new PieChartGroup(is3D: false)), position);

        Assert.AreEqual(478, deck.LayOut(chart).PlotOuter.Width, 0.02);
    }

    // One label inside is enough to keep the size, also one that shows nothing; the other way round one outside changes nothing.
    [TestMethod]
    [DataRow(DataLabelPosition.OutsideEnd, DataLabelPosition.Center, false, 478.0)]
    [DataRow(DataLabelPosition.Center, DataLabelPosition.OutsideEnd, false, 478.0)]
    [DataRow(DataLabelPosition.OutsideEnd, DataLabelPosition.InsideEnd, true, 415.5)]
    [DataRow(DataLabelPosition.OutsideEnd, DataLabelPosition.BestFit, false, 415.5)]
    public void Layout_OneLabelWithAPlaceOfItsOwn_Decides(DataLabelPosition common, DataLabelPosition own, bool isDeleted, double width)
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddChart();
        ChartSeries series = Add(chart, new PieChartGroup(is3D: false));
        Show(series, common);
        DataLabel label = series.GetOrCreateDataLabels().GetOrCreateLabel(1);
        (label.ShowValue, label.Position) = (true, own);
        label.IsDeleted = isDeleted;

        Assert.AreEqual(width, deck.LayOut(chart).PlotOuter.Width, 0.02);
    }

    [TestMethod]
    public void Layout_NoVisibleLabel_LeavesTheArea()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddChart();
        ChartSeries series = Add(chart, new PieChartGroup(is3D: false));
        series.GetOrCreateDataLabels().ShowValue = false;

        Assert.AreEqual(478, deck.LayOut(chart).PlotOuter.Width, 0.02);
    }

    [TestMethod]
    [DataRow(LayoutTarget.Inner)]
    [DataRow(LayoutTarget.Outer)]
    public void Layout_DeclaredArea_StaysAsItIs(LayoutTarget target)
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddChart();
        Show(Add(chart, new PieChartGroup(is3D: false)), DataLabelPosition.OutsideEnd);
        chart.PlotArea.Layout = new ManualLayout(target, LayoutMode.Edge, LayoutMode.Edge, LayoutMode.Factor, LayoutMode.Factor, 0.2, 0.2, 0.5, 0.5);

        ChartTestDeck.AssertRect(deck.LayOut(chart).PlotOuter, 100, 60, 250, 150);
    }

    private static ChartGroup NewGroup(string kind)
    {
        return kind switch
        {
            "pie" => new PieChartGroup(is3D: false),
            "pie3D" => new PieChartGroup(is3D: true),
            "ofPie" => new OfPieChartGroup(),
            _ => new DoughnutChartGroup(),
        };
    }

    private static ChartSeries Add(Chart chart, ChartGroup group)
    {
        return ChartTestDeck.AddSeries(ChartTestDeck.AddGroup(chart, group), 0, "A", 4, 3, 2, 1);
    }

    private static void Show(ChartSeries series, DataLabelPosition? position)
    {
        DataLabelSettings labels = series.GetOrCreateDataLabels();
        labels.ShowValue = true;
        if (position is not null)
        {
            labels.Position = position;
        }
    }
}
