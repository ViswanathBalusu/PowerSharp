// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Formatting;
using PowerSharp.Rendering.Tests.Scene.Testing;

namespace PowerSharp.Rendering.Tests.Charts.Families;

[TestClass]
public sealed class LineFamilyTests
{
    [TestMethod]
    [DataRow(BlanksDisplay.Gap, "M250,126 L350,174")]
    [DataRow(BlanksDisplay.Span, "M50,222 L250,126 L350,174")]
    [DataRow(BlanksDisplay.Zero, "M50,222 L150,270 L250,126 L350,174 L450,270")]
    public void Draw_Blanks_FollowTheSetting(BlanksDisplay blanks, string line)
    {
        using var deck = new ChartTestDeck();
        LineChartGroup group = FamilyTestChart.Add(deck, new LineChartGroup(is3D: false), between: CrossBetween.MidpointOfCategory);
        Chart(deck).DisplayBlanksAs = blanks;
        _ = FamilyTestChart.AddSeries(group, null, 1, 2, null, 6, 4, null);
        FamilyTestChart.HideMarkers(group);

        FamilyTestChart.AssertDrawn(deck, "line 1 010000 " + line);
    }

    [TestMethod]
    [DataRow(BlanksDisplay.Gap)]
    [DataRow(BlanksDisplay.Span)]
    [DataRow(BlanksDisplay.Zero)]
    public void Draw_BlanksWithMarkers_IsTheCommittedList(BlanksDisplay blanks)
    {
        using var deck = new ChartTestDeck();
        LineChartGroup group = FamilyTestChart.Add(deck, new LineChartGroup(is3D: false));
        Chart(deck).DisplayBlanksAs = blanks;
        _ = FamilyTestChart.AddSeries(group, null, 1, 2, null, 6, 4, null);
        FamilyTestChart.AddSeries(group, null, 2, 5, 7, null, 1, 3).Smooth = true;

        TestSceneEnvironment.AssertSnapshot(deck.Build(), "blanks" + blanks);
    }

    // The symbols of a series without a line are drawn after the lines of all series.
    [TestMethod]
    public void Draw_SeriesWithoutALine_HasSymbols()
    {
        using var deck = new ChartTestDeck();
        LineChartGroup group = FamilyTestChart.Add(deck, new LineChartGroup(is3D: false));
        ChartSeries points = FamilyTestChart.AddSeries(group, null, null, 5, 10);
        points.Format.Line = new LineProperties(fill: Fill.None);
        SetMarker(points, 9);
        _ = FamilyTestChart.AddSeries(group, null, 1, 0, 5);
        group.Series[1].GetOrCreateMarker().Symbol = MarkerSymbol.None;

        FamilyTestChart.AssertDrawn(deck, "line 1 010000 M150,270 L350,150", "fill 090000 R 146 146 8 8", "fill 090000 R 346 26 8 8");
        TestSceneEnvironment.AssertSnapshot(deck.Build(), "noLine");
    }

    // The plot area cuts lines; a symbol on its edge is whole, and one beyond it is not drawn.
    [TestMethod]
    public void Draw_PointsBeyondTheAxis_HaveNoSymbol()
    {
        using var deck = new ChartTestDeck();
        LineChartGroup group = FamilyTestChart.Add(deck, new LineChartGroup(is3D: false));
        SetMarker(FamilyTestChart.AddSeries(group, null, 1, 10, 15), 9);

        FamilyTestChart.AssertDrawn(deck, "line 1 010000 M150,30 L350,-90", "fill 090000 R 146 26 8 8");
    }

    [TestMethod]
    [DataRow(LineGrouping.Stacked, "M150,222 L350,246", "M150,198 L350,246")]
    [DataRow(LineGrouping.PercentStacked, "M150,254 L350,246", "M150,246 L350,246")]
    public void Draw_Stacked_CountsBlanksAsZero(LineGrouping grouping, string first, string second)
    {
        using var deck = new ChartTestDeck();
        bool isPercent = grouping == LineGrouping.PercentStacked;
        LineChartGroup group = FamilyTestChart.Add(deck, new LineChartGroup(is3D: false), max: 10);
        group.Grouping = grouping;
        if (isPercent)
        {
            // A tenth of the height for each full stack.
            Chart(deck).PlotArea.Axes[1].Scaling = new AxisScaling(Minimum: 0, Maximum: 10);
        }

        _ = FamilyTestChart.AddSeries(group, null, 1, 2, 1);
        _ = FamilyTestChart.AddSeries(group, null, 2, 1, null);
        FamilyTestChart.HideMarkers(group);

        FamilyTestChart.AssertDrawn(deck, "line 1 010000 " + first, "line 1 020000 " + second);
    }

    [TestMethod]
    public void Draw_DateAxis_SortsThePoints()
    {
        using var deck = new ChartTestDeck();
        LineChartGroup group = FamilyTestChart.Add(deck, new LineChartGroup(is3D: false), categories: AxisKind.Date);
        FamilyTestChart.AddSeries(group, null, 1, 1, 2, 3).Categories.SetContent(ChartTestDeck.Numbers(45_003, 45_000, 45_001));
        FamilyTestChart.HideMarkers(group);

        FamilyTestChart.AssertDrawn(deck, "line 1 010000 M100,222 L200,198 L400,246");
    }

    // The part of a line that ends at a point has the format of that point.
    [TestMethod]
    public void Draw_PointFormat_IsThatOfTheSegmentBefore()
    {
        using var deck = new ChartTestDeck();
        LineChartGroup group = FamilyTestChart.Add(deck, new LineChartGroup(is3D: false), between: CrossBetween.MidpointOfCategory);
        ChartSeries series = FamilyTestChart.AddSeries(group, null, 1, 0, 0, 5, 5, 0);
        series.GetOrCreatePointFormat(2).Format.Line = FamilyTestChart.Line(7, 3);
        FamilyTestChart.HideMarkers(group);

        FamilyTestChart.AssertDrawn(deck, "line 1 010000 M50,270 L150,270", "line 3 070000 M150,270 L250,150", "line 1 010000 M250,150 L350,150 L450,270");
    }

    internal static void SetMarker(ChartSeries series, byte red)
    {
        Marker marker = series.GetOrCreateMarker();
        (marker.Symbol, marker.Size) = (MarkerSymbol.Square, 8);
        marker.Format.Fill = ChartTestDeck.Solid(red);
        marker.Format.Line = new LineProperties(fill: Fill.None);
    }

    private static Chart Chart(ChartTestDeck deck)
    {
        return deck.Slide.Shapes.Shapes.OfType<ChartFrame>().Single().Chart;
    }
}
