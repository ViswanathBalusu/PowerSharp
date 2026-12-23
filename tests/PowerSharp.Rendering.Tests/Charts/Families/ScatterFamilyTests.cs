// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Formatting;

namespace PowerSharp.Rendering.Tests.Charts.Families;

[TestClass]
public sealed class ScatterFamilyTests
{
    private const string Line = "line 1 010000 M90,222 L170,174 L130,126";
    private const string Marker = "fill 090000 R 86 218 8 8|fill 090000 R 166 170 8 8|fill 090000 R 126 122 8 8";

    // The style is a hint for applications: whatever it says, PowerPoint draws what the series declares. Lines run in the order of the data.
    [TestMethod]
    [DataRow(ScatterStyle.None)]
    [DataRow(ScatterStyle.Line)]
    [DataRow(ScatterStyle.LineMarker)]
    [DataRow(ScatterStyle.Marker)]
    [DataRow(ScatterStyle.Smooth)]
    [DataRow(ScatterStyle.SmoothMarker)]
    public void Draw_EveryStyle_FollowsTheFormatOfTheSeries(ScatterStyle style)
    {
        AssertDrawn(style, static _ => { }, Line, Marker);
        AssertDrawn(style, static series => series.GetOrCreateMarker().Symbol = MarkerSymbol.None, Line);
        AssertDrawn(style, static series => series.Format.Line = new LineProperties(fill: Fill.None), Marker);
    }

    [TestMethod]
    public void Draw_Smooth_IsACurve()
    {
        using var deck = new ChartTestDeck();
        ChartSeries series = Add(deck, ScatterStyle.Line);
        series.Smooth = true;
        series.GetOrCreateMarker().Symbol = MarkerSymbol.None;

        string item = FamilyTestChart.List(deck.Build()).Single();
        Assert.AreEqual(3, item.Split('C').Length);
        Assert.DoesNotContain("L", item);
    }

    [TestMethod]
    [DataRow(true, "line 1 010000 M90,222 L130,198 L170,174")]
    [DataRow(false, "line 1 010000 M130,198 L170,174")]
    public void Draw_WithoutX_CountsThePoints(bool hasNoX, string expected)
    {
        using var deck = new ChartTestDeck();
        ScatterChartGroup group = FamilyTestChart.Add(deck, new ScatterChartGroup(), categories: AxisKind.Value);
        ChartSeries series = FamilyTestChart.AddSeries(group, null, 1, 2, 3, 4);
        series.GetOrCreateMarker().Symbol = MarkerSymbol.None;
        if (hasNoX)
        {
            series.XValues.SetContent(ChartValueContent.Empty);
        }
        else
        {
            // A blank X has no place.
            series.XValues.SetContent(ChartTestDeck.Numbers(null, 2, 3));
        }

        FamilyTestChart.AssertDrawn(deck, expected);
    }

    private static void AssertDrawn(ScatterStyle style, Action<ChartSeries> change, params string[] expected)
    {
        using var deck = new ChartTestDeck();
        change(Add(deck, style));
        FamilyTestChart.AssertDrawn(deck, [.. expected.SelectMany(static item => item.Split('|'))]);
    }

    private static ChartSeries Add(ChartTestDeck deck, ScatterStyle style)
    {
        ScatterChartGroup group = FamilyTestChart.Add(deck, new ScatterChartGroup(), categories: AxisKind.Value);
        group.Style = style;
        ChartSeries series = FamilyTestChart.AddSeries(group, null, 1, 2, 4, 6);
        series.XValues.SetContent(ChartTestDeck.Numbers(1, 3, 2));
        LineFamilyTests.SetMarker(series, 9);
        return series;
    }
}
