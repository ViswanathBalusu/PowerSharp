// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Rendering.Charts;
using PowerSharp.Rendering.Tests.Charts.Families;
using static PowerSharp.Charts.DataLabelPosition;

namespace PowerSharp.Rendering.Tests.Charts.Labels;

/// <summary>
/// T17.17.01: the places of labels. The plot area is 50 to 450 and 30 to 270. Measured in PowerPoint 16.0 build 20625: 3 points between a label and a bar or
/// symbol, and half of a symbol of 5 points where there is none.
/// </summary>
[TestClass]
public sealed class DataLabelPlacerTests
{
    // 12 points for each unit; the base is at 150, and the two columns are around 150 and 350.
    [TestMethod]
    [DataRow(null, "5@144.5,72|-5@342,213")]
    [DataRow(OutsideEnd, "5@144.5,72|-5@342,213")]
    [DataRow(InsideEnd, "5@144.5,93|-5@342,192")]
    [DataRow(InsideBase, "5@144.5,132|-5@342,153")]
    [DataRow(Center, "5@144.5,112.5|-5@342,172.5")]
    public void Place_Columns_NegativeOnesAreMirrored(DataLabelPosition? position, string expected)
    {
        using var deck = new ChartTestDeck();
        BarChartGroup group = FamilyTestChart.Add(deck, new BarChartGroup(is3D: false), -10, 10);
        _ = LabelTestChart.ShowValues(FamilyTestChart.AddSeries(group, 1, null, 5, -5), position);

        Assert.AreEqual(expected, LabelTestChart.List(LabelTestChart.Place(deck, group)));
    }

    // The second bar of a stack begins at the end of the first: 150, 90 and 54, and below the axis 150, 210 and 246.
    [TestMethod]
    [DataRow(null, "5@144.5,112.5|-5@342,172.5|3@144.5,64.5|-3@342,220.5")]
    [DataRow(Center, "5@144.5,112.5|-5@342,172.5|3@144.5,64.5|-3@342,220.5")]
    [DataRow(InsideEnd, "5@144.5,93|-5@342,192|3@144.5,57|-3@342,228")]
    [DataRow(InsideBase, "5@144.5,132|-5@342,153|3@144.5,72|-3@342,213")]
    [DataRow(OutsideEnd, "5@144.5,112.5|-5@342,172.5|3@144.5,64.5|-3@342,220.5")]
    public void Place_StackedColumns_AreInTheirOwnPart(DataLabelPosition? position, string expected)
    {
        using var deck = new ChartTestDeck();
        BarChartGroup group = FamilyTestChart.Add(deck, new BarChartGroup(is3D: false) { Grouping = BarGrouping.Stacked, Overlap = 100 }, -10, 10);
        _ = LabelTestChart.ShowValues(FamilyTestChart.AddSeries(group, 1, null, 5, -5), position);
        _ = LabelTestChart.ShowValues(FamilyTestChart.AddSeries(group, 2, null, 3, -3), position);

        Assert.AreEqual(expected, LabelTestChart.List(LabelTestChart.Place(deck, group)));
    }

    // 20 points for each unit; the base is at 250. The first bar is the lower one.
    [TestMethod]
    [DataRow(null, "5@353,202.5|-5@131,82.5")]
    [DataRow(InsideEnd, "5@336,202.5|-5@153,82.5")]
    [DataRow(InsideBase, "5@253,202.5|-5@231,82.5")]
    [DataRow(Center, "5@294.5,202.5|-5@192,82.5")]
    public void Place_HorizontalBars_AreTurned(DataLabelPosition? position, string expected)
    {
        using var deck = new ChartTestDeck();
        BarChartGroup group = FamilyTestChart.Add(deck, new BarChartGroup(is3D: false), -10, 10, isHorizontal: true);
        group.Direction = BarDirection.Bar;
        _ = LabelTestChart.ShowValues(FamilyTestChart.AddSeries(group, 1, null, 5, -5), position);

        Assert.AreEqual(expected, LabelTestChart.List(LabelTestChart.Place(deck, group)));
    }

    [TestMethod]
    [DataRow(null, "5@255.5,142.5")]
    [DataRow(Right, "5@255.5,142.5")]
    [DataRow(Left, "5@233.5,142.5")]
    [DataRow(Top, "5@244.5,129.5")]
    [DataRow(Bottom, "5@244.5,155.5")]
    [DataRow(Center, "5@244.5,142.5")]
    public void Place_LinesAndPoints_AreAroundTheSymbol(DataLabelPosition? position, string expected)
    {
        foreach (ChartGroupKind kind in new[] { ChartGroupKind.Line, ChartGroupKind.Scatter, ChartGroupKind.Stock })
        {
            using var deck = new ChartTestDeck();
            ChartGroup group = kind == ChartGroupKind.Scatter ? FamilyTestChart.Add(deck, new ScatterChartGroup(), categories: AxisKind.Value)
                : FamilyTestChart.Add<ChartGroup>(deck, kind == ChartGroupKind.Stock ? new StockChartGroup() : new LineChartGroup(is3D: false));
            ChartSeries series = FamilyTestChart.AddSeries(group, null, 1, 5);
            if (kind == ChartGroupKind.Scatter)
            {
                series.XValues.SetContent(ChartTestDeck.Numbers(5));
            }

            FamilyTestChart.HideMarkers(group);
            _ = LabelTestChart.ShowValues(series, position);

            Assert.AreEqual(expected, LabelTestChart.List(LabelTestChart.Place(deck, group)));
        }
    }

    // The largest bubble has the diameter (240 + 12) / (1 + 10 / 3) = 58.15, and labels are 5.5 points away.
    [TestMethod]
    [DataRow(null, "5@284.6,142.5")]
    [DataRow(Top, "5@244.5,100.4")]
    [DataRow(Center, "5@244.5,142.5")]
    [DataRow(Right, "5@284.6,142.5")]
    [DataRow(Left, "5@204.4,142.5")]
    [DataRow(Bottom, "5@244.5,184.6")]
    public void Place_Bubbles_AreAtTheEdge(DataLabelPosition? position, string expected)
    {
        using var deck = new ChartTestDeck();
        BubbleChartGroup group = FamilyTestChart.Add(deck, new BubbleChartGroup(), categories: AxisKind.Value);
        ChartSeries series = FamilyTestChart.AddSeries(group, 1, null, 5);
        series.XValues.SetContent(ChartTestDeck.Numbers(5));
        series.GetOrCreateDimension(ChartDimension.BubbleSizes).SetContent(ChartTestDeck.Numbers(9));
        _ = LabelTestChart.ShowValues(series, position);

        Assert.AreEqual(expected, LabelTestChart.List(LabelTestChart.Place(deck, group)));
    }

    // In the middle of the area below the point, from 150 to 270.
    [TestMethod]
    public void Place_Area_IsInTheMiddle()
    {
        using var deck = new ChartTestDeck();
        AreaChartGroup group = FamilyTestChart.Add(deck, new AreaChartGroup(is3D: false));
        _ = LabelTestChart.ShowValues(FamilyTestChart.AddSeries(group, 1, null, 5, 5));

        Assert.AreEqual("5@144.5,202.5|5@344.5,202.5", LabelTestChart.List(LabelTestChart.Place(deck, group)));
    }

    // Four quarters of a circle around (250, 150) with a radius of 120: the middle of the first is at 45 degrees. Inside, that line leaves the box at
    // 26 / 27 of the radius: 115.56 / √2 from the middle, and the center is half of the box nearer in the narrower direction, which is 5.5 points.
    [TestMethod]
    [DataRow(Center, "1@286.9,100.1")]
    [DataRow(InsideEnd, "1@320.7,66.3")]
    [DataRow(OutsideEnd, "1@339.1,46.8")]
    public void Place_Pie_FollowsTheSlice(DataLabelPosition position, string first)
    {
        using var deck = new ChartTestDeck();
        PieChartGroup group = FamilyTestChart.AddRound(deck, new PieChartGroup(is3D: false));
        _ = LabelTestChart.ShowValues(FamilyTestChart.AddSeries(group, 1, null, 1, 1, 1, 1), position);

        PlacedDataLabels labels = LabelTestChart.Place(deck, group);

        Assert.StartsWith(first + "|", LabelTestChart.List(labels));
        Assert.HasCount(4, labels.Labels);
        Assert.AreEqual(500, labels.Labels[0].Bounds.CenterX + labels.Labels[2].Bounds.CenterX, 0.01, "Opposite slices mirror each other.");
    }

    // The ring is 60 to 120 points from the middle.
    [TestMethod]
    public void Place_Doughnut_IsInTheMiddleOfTheRing()
    {
        using var deck = new ChartTestDeck();
        DoughnutChartGroup group = FamilyTestChart.AddRound(deck, new DoughnutChartGroup());
        group.HoleSize = 50;
        _ = LabelTestChart.ShowValues(FamilyTestChart.AddSeries(group, 1, null, 1, 1, 1, 1));

        Assert.StartsWith("1@308.1,78.9|", LabelTestChart.List(LabelTestChart.Place(deck, group)));
    }

    // The web has a radius of 120; a label is a fifth of it farther from the middle than its point.
    [TestMethod]
    public void Place_Radar_IsOutsideOfThePoint()
    {
        using var deck = new ChartTestDeck();
        RadarChartGroup group = FamilyTestChart.Add(deck, new RadarChartGroup());
        _ = LabelTestChart.ShowValues(FamilyTestChart.AddSeries(group, null, 1, 5, 5, 5, 5));

        Assert.AreEqual("5@244.5,58.5|5@328.5,142.5|5@244.5,226.5|5@160.5,142.5", LabelTestChart.List(LabelTestChart.Place(deck, group)));
    }

    [TestMethod]
    public void Draw_InvalidPosition_IsTheUsualOneAndReported()
    {
        using var deck = new ChartTestDeck();
        BarChartGroup group = FamilyTestChart.Add(deck, new BarChartGroup(is3D: false));
        _ = LabelTestChart.ShowValues(FamilyTestChart.AddSeries(group, 1, null, 5), Right);

        Assert.AreEqual("5@244.5,132", LabelTestChart.List(LabelTestChart.Place(deck, group)));
        _ = deck.Build();
        Assert.AreEqual("PS1704", deck.Sink.Diagnostics.Single().Code.ToString());
    }

    // The table of spec 17 section 6.6.2: the positions of each kind, the usual one first. PowerPoint knows no others, and a label with one is at the usual place.
    [TestMethod]
    [DataRow("column", new[] { OutsideEnd, Center, InsideBase, InsideEnd })]
    [DataRow("stacked column", new[] { Center, InsideBase, InsideEnd })]
    [DataRow("100% column", new[] { Center, InsideBase, InsideEnd })]
    [DataRow("column in space", new DataLabelPosition[0])]
    [DataRow("line", new[] { Right, Center, Left, Top, Bottom })]
    [DataRow("stacked line", new[] { Right, Center, Left, Top, Bottom })]
    [DataRow("line in space", new DataLabelPosition[0])]
    [DataRow("scatter", new[] { Right, Center, Left, Top, Bottom })]
    [DataRow("stock", new[] { Right, Center, Left, Top, Bottom })]
    [DataRow("bubble", new[] { Right, Center, Left, Top, Bottom })]
    [DataRow("area", new DataLabelPosition[0])]
    [DataRow("area in space", new DataLabelPosition[0])]
    [DataRow("radar", new DataLabelPosition[0])]
    [DataRow("doughnut", new DataLabelPosition[0])]
    [DataRow("pie", new[] { BestFit, Center, InsideEnd, OutsideEnd })]
    [DataRow("pie in space", new[] { BestFit, Center, InsideEnd, OutsideEnd })]
    [DataRow("pie of pie", new[] { BestFit, Center, InsideEnd, OutsideEnd })]
    [DataRow("bar of pie", new[] { BestFit, Center, InsideEnd, OutsideEnd })]
    public void Place_EveryKindAndPosition_FollowsTheTable(string kind, DataLabelPosition[] valid)
    {
        (string usual, DataLabelPosition? position, int notes) = Place(kind, null);
        Assert.AreNotEqual(string.Empty, usual);
        Assert.AreEqual(valid.Length == 0 ? null : valid[0], position);
        Assert.AreEqual(0, notes);
        var places = new HashSet<string>();
        foreach (DataLabelPosition declared in Enum.GetValues<DataLabelPosition>())
        {
            (string actual, position, notes) = Place(kind, declared);
            if (valid.Contains(declared))
            {
                Assert.AreEqual(declared, position);
                Assert.AreEqual(0, notes, $"{declared}");
                Assert.IsTrue(declared == BestFit || places.Add(actual), $"{declared} has a place of its own.");
            }
            else
            {
                Assert.AreEqual(usual, actual, $"{declared}");
                Assert.IsGreaterThan(0, notes, $"{declared}");
            }
        }
    }

    // A long text breaks at a fifth of the chart: 94 points for the characters, which are 5 points wide.
    [TestMethod]
    public void Place_LongText_Breaks()
    {
        using var deck = new ChartTestDeck();
        BarChartGroup group = FamilyTestChart.Add(deck, new BarChartGroup(is3D: false));
        ChartSeries series = ChartTestDeck.AddSeries(group, 0, "twelve chars twelve chars twelve", 5);
        DataLabelSettings labels = series.GetOrCreateDataLabels();
        labels.ShowSeriesName = true;

        PlacedDataLabel label = LabelTestChart.Place(deck, group).Labels.Single();

        Assert.AreEqual(3, label.Text.Text.LineCount);
        Assert.IsLessThanOrEqualTo(100.001, label.Text.Bounds.Width);
        Assert.AreEqual(39, label.Text.Bounds.Height, 0.01);
    }

    private static (string Places, DataLabelPosition? Position, int Notes) Place(string kind, DataLabelPosition? position)
    {
        using var deck = new ChartTestDeck();
        ChartGroup group = kind switch
        {
            "column" => FamilyTestChart.Add(deck, new BarChartGroup(is3D: false)),
            "stacked column" => FamilyTestChart.Add(deck, new BarChartGroup(is3D: false) { Grouping = BarGrouping.Stacked }),
            "100% column" => FamilyTestChart.Add(deck, new BarChartGroup(is3D: false) { Grouping = BarGrouping.PercentStacked }, 0, 1),
            "column in space" => FamilyTestChart.Add(deck, new BarChartGroup(is3D: true)),
            "line" => FamilyTestChart.Add(deck, new LineChartGroup(is3D: false)),
            "stacked line" => FamilyTestChart.Add(deck, new LineChartGroup(is3D: false) { Grouping = LineGrouping.Stacked }),
            "line in space" => FamilyTestChart.Add(deck, new LineChartGroup(is3D: true)),
            "scatter" => FamilyTestChart.Add(deck, new ScatterChartGroup(), categories: AxisKind.Value),
            "stock" => FamilyTestChart.Add(deck, new StockChartGroup()),
            "bubble" => FamilyTestChart.Add(deck, new BubbleChartGroup(), categories: AxisKind.Value),
            "area" => FamilyTestChart.Add(deck, new AreaChartGroup(is3D: false)),
            "area in space" => FamilyTestChart.Add(deck, new AreaChartGroup(is3D: true)),
            "radar" => FamilyTestChart.Add(deck, new RadarChartGroup()),
            "doughnut" => FamilyTestChart.AddRound(deck, new DoughnutChartGroup()),
            "pie" => FamilyTestChart.AddRound(deck, new PieChartGroup(is3D: false)),
            "pie in space" => FamilyTestChart.AddRound(deck, new PieChartGroup(is3D: true)),
            _ => FamilyTestChart.AddRound(deck, new OfPieChartGroup { OfPieType = kind == "bar of pie" ? OfPieType.Bar : OfPieType.Pie }),
        };
        ChartSeries series = FamilyTestChart.AddSeries(group, 1, 1, 5, 4, 6);
        if (group.Kind is ChartGroupKind.Scatter or ChartGroupKind.Bubble)
        {
            series.XValues.SetContent(ChartTestDeck.Numbers(3, 5, 7));
        }

        if (group.Kind == ChartGroupKind.Bubble)
        {
            series.GetOrCreateDimension(ChartDimension.BubbleSizes).SetContent(ChartTestDeck.Numbers(9, 9, 9));
        }

        _ = LabelTestChart.ShowValues(series, position);
        PlacedDataLabels labels = LabelTestChart.Place(deck, group);
        return (LabelTestChart.List(labels), labels.Labels[0].Label.Position, labels.Notes.Count);
    }
}
