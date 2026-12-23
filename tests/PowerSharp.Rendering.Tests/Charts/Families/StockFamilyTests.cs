// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Formatting;
using PowerSharp.Rendering.Tests.Scene.Testing;

namespace PowerSharp.Rendering.Tests.Charts.Families;

[TestClass]
public sealed class StockFamilyTests
{
    private static readonly double?[] s_open = [4, 6, 5];
    private static readonly double?[] s_high = [8, 7, 9];
    private static readonly double?[] s_low = [2, 3, 4];
    private static readonly double?[] s_close = [6, 5, 5];

    [TestMethod]
    [DataRow(false, false, "highLowClose")]
    [DataRow(true, false, "openHighLowClose")]
    [DataRow(false, true, "volumeHighLowClose")]
    [DataRow(true, true, "volumeOpenHighLowClose")]
    public void Draw_Presets_AreTheCommittedLists(bool hasOpen, bool hasVolume, string name)
    {
        using var deck = new ChartTestDeck();
        Add(deck, hasOpen, hasVolume);

        TestSceneEnvironment.AssertSnapshot(deck.Build(), name);
    }

    [TestMethod]
    public void Draw_OpenHighLowClose_HasBarsFromOpenToClose()
    {
        using var deck = new ChartTestDeck();
        Add(deck, hasOpen: true, hasVolume: false);

        string[] items = FamilyTestChart.List(deck.Build());

        Assert.AreEqual("line 1 0b0000 M116.67,78 L116.67,222 M250,102 L250,198 M383.33,54 L383.33,174", items[0]);
        Assert.AreEqual("fill 0c0000 R 83.33 126 66.67 48", items[1]);

        // Equal values are a bar of no height that goes down.
        Assert.AreEqual("fill 0d0000 R 216.67 126 66.67 24 R 350 150 66.67 0", items[3]);
        Assert.HasCount(3, items.Where(static item => item.StartsWith("fill 090000", StringComparison.Ordinal)));
    }

    // The volume is on the primary axis, behind everything else.
    [TestMethod]
    public void Draw_Volume_IsColumns()
    {
        using var deck = new ChartTestDeck();
        Add(deck, hasOpen: false, hasVolume: true);

        string[] items = FamilyTestChart.List(deck.Build());

        Assert.AreEqual("fill 010000 R 63.33 246 106.67 24 R 196.67 222 106.67 48 R 330 198 106.67 72", items[0]);
        StringAssert.StartsWith(items[1], "line 1 0b0000 M116.67,78 L116.67,222");
    }

    private static void Add(ChartTestDeck deck, bool hasOpen, bool hasVolume)
    {
        StockChartGroup stock;
        if (hasVolume)
        {
            BarChartGroup volume = FamilyTestChart.Add(deck, new BarChartGroup(is3D: false), 0, 100);
            volume.GapWidth = 25;
            _ = FamilyTestChart.AddSeries(volume, 1, null, 10, 20, 30);
            Chart chart = deck.Slide.Shapes.Shapes.OfType<ChartFrame>().Single().Chart;
            stock = ChartTestDeck.AddGroup(chart, new StockChartGroup(), 3, 4);
            ChartTestDeck.AddAxis(chart, 3, AxisKind.Category, 4, AxisPosition.Bottom).IsDeleted = true;
            ChartAxis values = ChartTestDeck.AddAxis(chart, 4, AxisKind.Value, 3, AxisPosition.Right);
            values.Scaling = new AxisScaling(Minimum: 0, Maximum: 10);
            values.Crosses = AxisCrosses.Maximum;

            // A deleted secondary axis would put the prices on the primary scale; this one is only not seen.
            (values.MajorTickMark, values.TickLabelPosition) = (TickMark.None, TickLabelPosition.None);
            values.Format.Line = new LineProperties(fill: Fill.None);
        }
        else
        {
            stock = FamilyTestChart.Add(deck, new StockChartGroup());
        }

        stock.ShowHighLowLines().Format.Line = FamilyTestChart.Line(11);
        foreach (double?[] values in hasOpen ? [s_open, s_high, s_low, s_close] : new[] { s_high, s_low, s_close })
        {
            ChartSeries series = FamilyTestChart.AddSeries(stock, null, null, values);
            series.Format.Line = new LineProperties(fill: Fill.None);
            if (values == s_close)
            {
                LineFamilyTests.SetMarker(series, 9);
            }
            else
            {
                series.GetOrCreateMarker().Symbol = MarkerSymbol.None;
            }
        }

        if (hasOpen)
        {
            UpDownBars bars = stock.ShowUpDownBars();
            bars.GapWidth = 100;
            (bars.UpBars.Fill, bars.DownBars.Fill) = (ChartTestDeck.Solid(12), ChartTestDeck.Solid(13));
        }
    }
}
