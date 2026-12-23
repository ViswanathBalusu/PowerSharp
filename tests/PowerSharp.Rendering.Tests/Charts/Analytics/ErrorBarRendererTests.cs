// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Rendering.Tests.Charts.Families;
using PowerSharp.Rendering.Tests.Scene.Testing;

namespace PowerSharp.Rendering.Tests.Charts.Analytics;

/// <summary>T17.18.06. The plot area is 50 to 450 and 30 to 270; a cap is 4.5 points long, as measured in PowerPoint 16.0 build 20625.</summary>
[TestClass]
public sealed class ErrorBarRendererTests
{
    private static ErrorBars Add(ChartSeries series, ErrorBarValueType type, double value, ErrorBarDirection direction = ErrorBarDirection.Y)
    {
        ErrorBars bars = series.SetErrorBars(direction, type, value);
        bars.Format.Line = FamilyTestChart.Line(9);
        return bars;
    }

    [TestMethod]
    [DataRow(ErrorBarType.Both, "M250,150 L250,198 M250,150 L250,102 M247.75,198 L252.25,198 M247.75,102 L252.25,102")]
    [DataRow(ErrorBarType.Plus, "M250,150 L250,102 M247.75,102 L252.25,102")]
    [DataRow(ErrorBarType.Minus, "M250,150 L250,198 M247.75,198 L252.25,198")]
    public void Draw_Column_HasTheSidesOfItsType(ErrorBarType type, string expected)
    {
        using var deck = new ChartTestDeck();
        BarChartGroup group = FamilyTestChart.Add(deck, new BarChartGroup(is3D: false));
        Add(FamilyTestChart.AddSeries(group, 1, null, 5), ErrorBarValueType.Fixed, 2).Type = type;

        FamilyTestChart.AssertDrawn(deck, "fill 010000 R 170 150 160 120", "line 1 090000 " + expected);
    }

    [TestMethod]
    public void Draw_NoEndCap_IsALineOnly()
    {
        using var deck = new ChartTestDeck();
        BarChartGroup group = FamilyTestChart.Add(deck, new BarChartGroup(is3D: false));
        Add(FamilyTestChart.AddSeries(group, 1, null, 5), ErrorBarValueType.Fixed, 2).NoEndCap = true;

        FamilyTestChart.AssertDrawn(deck, "fill 010000 R 170 150 160 120", "line 1 090000 M250,150 L250,198 M250,150 L250,102");
    }

    [TestMethod]
    public void Draw_Columns_AreTheCommittedList()
    {
        using var deck = new ChartTestDeck();
        BarChartGroup group = FamilyTestChart.Add(deck, new BarChartGroup(is3D: false), -10, 10);
        _ = Add(FamilyTestChart.AddSeries(group, 1, null, 4, -5, 8), ErrorBarValueType.Percentage, 25);
        _ = Add(FamilyTestChart.AddSeries(group, 2, null, 6, 2, null), ErrorBarValueType.StandardDeviation, 1);

        TestSceneEnvironment.AssertSnapshot(deck.Build(), "columns");
        deck.Sink.AssertNone();
    }

    [TestMethod]
    public void Draw_HorizontalBars_AreTheCommittedList()
    {
        using var deck = new ChartTestDeck();
        BarChartGroup group = FamilyTestChart.Add(deck, new BarChartGroup(is3D: false), isHorizontal: true);
        group.Direction = BarDirection.Bar;
        _ = Add(FamilyTestChart.AddSeries(group, 1, null, 4, 5, 8), ErrorBarValueType.StandardError, 1);

        TestSceneEnvironment.AssertSnapshot(deck.Build(), "bars");
        deck.Sink.AssertNone();
    }

    [TestMethod]
    public void Draw_ScatterWithBothDirections_IsTheCommittedList()
    {
        using var deck = new ChartTestDeck();
        ScatterChartGroup group = FamilyTestChart.Add(deck, new ScatterChartGroup(), categories: AxisKind.Value);
        ChartSeries series = FamilyTestChart.AddSeries(group, null, 1, 4, 5, 8);
        series.XValues.SetContent(ChartTestDeck.Numbers(1, 4, 9.5));
        ErrorBars custom = Add(series, ErrorBarValueType.Fixed, 1);
        custom.SetCustomValues([1, null, 3], [0.5]);
        _ = Add(series, ErrorBarValueType.Fixed, 1, ErrorBarDirection.X);

        TestSceneEnvironment.AssertSnapshot(deck.Build(), "scatter");
        deck.Sink.AssertNone();
    }

    // The axis runs from 1 to 100. The side below 0 has no place and is only a cap at the point, as in PowerPoint.
    [TestMethod]
    public void Draw_LogarithmicAxis_HasOnlyACapBelowZero()
    {
        using var deck = new ChartTestDeck();
        BarChartGroup group = FamilyTestChart.Add(deck, new BarChartGroup(is3D: false));
        group.Chart.PlotArea.Axes[1].Scaling = new AxisScaling(Minimum: 1, Maximum: 100, LogBase: 10);
        _ = Add(FamilyTestChart.AddSeries(group, 1, null, 10), ErrorBarValueType.Fixed, 90);

        FamilyTestChart.AssertDrawn(deck, "fill 010000 R 170 150 160 120", "line 1 090000 M250,150 L250,150 M250,150 L250,30 M247.75,150 L252.25,150 M247.75,30 L252.25,30");
    }

    [TestMethod]
    public void Draw_Pie_HasNone()
    {
        using var deck = new ChartTestDeck();
        PieChartGroup group = FamilyTestChart.AddRound(deck, new PieChartGroup(is3D: false));
        ChartSeries series = FamilyTestChart.AddSeries(group, 1, null, 5);
        var bars = new ErrorBars(ErrorBarDirection.Y);
        series.ErrorBarList.AttachLast(bars);

        Assert.HasCount(1, FamilyTestChart.List(deck.Build()));
    }
}
