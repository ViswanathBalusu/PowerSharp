// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;

namespace PowerSharp.Rendering.Tests.Charts.Families;

[TestClass]
public sealed class LineDecorationsTests
{
    [TestMethod]
    [DataRow(2, "M150,150 L150,270 M350,78 L350,270", "M150,150 L150,222 M350,78 L350,198")]
    [DataRow(4, "M150,54 L150,270 M350,78 L350,270", "M150,54 L150,246 M350,78 L350,246")]
    public void Draw_AllDecorations_AreOverTheLines(int series, string drop, string highLow)
    {
        using var deck = new ChartTestDeck();
        LineChartGroup group = FamilyTestChart.Add(deck, new LineChartGroup(is3D: false));
        group.ShowDropLines().Format.Line = FamilyTestChart.Line(11);
        group.ShowHighLowLines().Format.Line = FamilyTestChart.Line(12);
        UpDownBars bars = group.ShowUpDownBars();
        bars.GapWidth = 100;
        (bars.UpBars.Fill, bars.DownBars.Fill) = (ChartTestDeck.Solid(13), ChartTestDeck.Solid(14));
        (bars.UpBars.Line, bars.DownBars.Line) = (FamilyTestChart.Line(15), FamilyTestChart.Line(15));

        // From the first to the last series: up from 2 to 5, down from 8 to 3. The series between them reach farther.
        _ = FamilyTestChart.AddSeries(group, null, 1, 2, 8);
        if (series == 4)
        {
            _ = FamilyTestChart.AddSeries(group, null, 2, 9, 1);
            _ = FamilyTestChart.AddSeries(group, null, 2, 1, 4);
        }

        _ = FamilyTestChart.AddSeries(group, null, 3, 5, 3);
        FamilyTestChart.HideMarkers(group);

        string[] items = FamilyTestChart.List(deck.Build());

        CollectionAssert.AreEqual(
            new[]
            {
                "line 1 0b0000 " + drop,
                "line 1 0c0000 " + highLow,
                "fill 0d0000 R 100 150 100 72",
                "line 1 0f0000 R 100 150 100 72",
                "fill 0e0000 R 300 78 100 120",
                "line 1 0f0000 R 300 78 100 120",
            },
            items[series..]);
    }

    [TestMethod]
    public void Draw_AutomaticFormats_AreThoseOfPowerPoint()
    {
        using var deck = new ChartTestDeck();
        LineChartGroup group = FamilyTestChart.Add(deck, new LineChartGroup(is3D: false));
        _ = group.ShowHighLowLines();
        _ = group.ShowUpDownBars();
        _ = FamilyTestChart.AddSeries(group, null, 1, 2, 8);
        _ = FamilyTestChart.AddSeries(group, null, 1, 5, 3);
        FamilyTestChart.HideMarkers(group);

        string[] items = FamilyTestChart.List(deck.Build());

        // Half a point of the text color, and two tints of it: with the black text of the Office theme F9F9F9 and 3F3F3F, here with 1C2230.
        ChartTestDeck.AssertItems("line 0.5 1c2230|fill f8f9fb R|line 0.5 1c2230|fill 435274 R|line 0.5 1c2230", items[2..].Select(static item => item[..(item[0] == 'f' ? 13 : 15)]));
    }

    // One series has nothing to join, and a blank at either end leaves out the bar.
    [TestMethod]
    [DataRow(1, 0)]
    [DataRow(2, 3)]
    public void Draw_MissingValues_HaveNoBars(int series, int shapes)
    {
        using var deck = new ChartTestDeck();
        LineChartGroup group = FamilyTestChart.Add(deck, new LineChartGroup(is3D: false));
        _ = group.ShowHighLowLines();
        _ = group.ShowUpDownBars();
        _ = FamilyTestChart.AddSeries(group, null, 1, 2, 8, 5);
        if (series == 2)
        {
            _ = FamilyTestChart.AddSeries(group, null, 1, 5, 3, null);
        }
        FamilyTestChart.HideMarkers(group);

        string[] items = FamilyTestChart.List(deck.Build());
        if (series == 1)
        {
            Assert.HasCount(1 + shapes, items);
            return;
        }

        Assert.AreEqual(2, items[2].Split('M').Length - 1);
        Assert.HasCount(2 + 5, items);
    }

    // As in PowerPoint, bars at the edge of the plot area move inside.
    [TestMethod]
    public void Draw_BarsAtTheEdge_MoveInside()
    {
        using var deck = new ChartTestDeck();
        LineChartGroup group = FamilyTestChart.Add(deck, new LineChartGroup(is3D: false), between: CrossBetween.MidpointOfCategory);
        group.ShowUpDownBars().GapWidth = 100;
        _ = FamilyTestChart.AddSeries(group, null, 1, 2, 3, 4);
        _ = FamilyTestChart.AddSeries(group, null, 1, 5, 5, 5);
        FamilyTestChart.HideMarkers(group);

        StringAssert.EndsWith(FamilyTestChart.List(deck.Build())[^1], " R 50 150 100 72 R 200 150 100 48 R 350 150 100 24");
    }
}
