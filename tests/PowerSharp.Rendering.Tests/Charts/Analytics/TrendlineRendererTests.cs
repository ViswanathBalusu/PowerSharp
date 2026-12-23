// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.Charts;
using PowerSharp.Formatting;
using PowerSharp.Rendering.Charts;
using PowerSharp.Rendering.Charts.Axes;
using PowerSharp.Rendering.Tests.Charts.Families;
using PowerSharp.Rendering.Tests.Charts.Labels;

namespace PowerSharp.Rendering.Tests.Charts.Analytics;

/// <summary>T17.18.04. The plot area is 50 to 450 and 30 to 270.</summary>
[TestClass]
public sealed class TrendlineRendererTests
{
    private static (ScatterChartGroup Group, ChartSeries Series) AddScatter(ChartTestDeck deck, double?[] x, double?[] y)
    {
        ScatterChartGroup group = FamilyTestChart.Add(deck, new ScatterChartGroup(), categories: AxisKind.Value);
        ChartSeries series = FamilyTestChart.AddSeries(group, null, null, y);
        series.XValues.SetContent(ChartTestDeck.Numbers(x));
        FamilyTestChart.HideMarkers(group);
        return (group, series);
    }

    private static PlottedTrendline[] Place(ChartTestDeck deck, ChartGroup group)
    {
        ChartFamilyContext context = LabelTestChart.NewContext(deck, group);
        int failures = 0;
        return [.. TrendlineRenderer.Create(context, 0, context.Group.Renderer!.Locate(context)!, ref failures)];
    }

    [TestMethod]
    public void Create_StraightLine_HasTwoPoints()
    {
        using var deck = new ChartTestDeck();
        (ScatterChartGroup group, ChartSeries series) = AddScatter(deck, [2, 4], [2, 4]);
        Trendline line = series.AddTrendline(TrendlineType.Linear);
        (line.Forward, line.Backward) = (1, 2);

        Vector2[] points = Place(deck, group).Single().Line.Points.ToArray();

        // From (0, 0) to (5, 5), with 40 and 24 points for each unit.
        Assert.HasCount(2, points);
        Assert.IsLessThan(0.01, Vector2.Distance(new(50, 270), points[0]));
        Assert.IsLessThan(0.01, Vector2.Distance(new(250, 150), points[1]));
    }

    // Six units of 40 points are 240 parts of one point.
    [TestMethod]
    public void Create_Curve_HasAPointForEachPoint()
    {
        using var deck = new ChartTestDeck();
        (ScatterChartGroup group, ChartSeries series) = AddScatter(deck, [2, 4, 8], [2, 4, 3]);
        _ = series.AddTrendline(TrendlineType.Polynomial);

        Vector2[] points = Place(deck, group).Single().Line.Points.ToArray();

        Assert.HasCount(241, points);
        Assert.IsLessThan(0.01, Vector2.Distance(new(130, 222), points[0]));
        Assert.IsLessThan(0.01, Vector2.Distance(new(210, 174), points[80]));
        Assert.IsLessThan(0.01, Vector2.Distance(new(370, 198), points[^1]));
    }

    [TestMethod]
    public void Create_EndlessDomain_StaysNearThePlotArea()
    {
        using var deck = new ChartTestDeck();
        (ScatterChartGroup group, ChartSeries series) = AddScatter(deck, [2, 4, 8], [2, 4, 3]);
        Trendline line = series.AddTrendline(TrendlineType.Polynomial);
        (line.Forward, line.Backward) = (1e12, 1e12);

        Vector2[] points = Place(deck, group).Single().Line.Points.ToArray();

        Assert.IsLessThanOrEqualTo(TrendlineRenderer.MaxSamples, points.Length);
        Assert.AreEqual(30, points[0].X, 0.01);
        Assert.AreEqual(470, points[^1].X, 0.01);
    }

    // A straight line is a curve there. It starts at the least number of the axis, because 0 has no place.
    [TestMethod]
    public void Create_LogarithmicAxis_StartsAtItsLeastNumber()
    {
        using var deck = new ChartTestDeck();
        (ScatterChartGroup group, ChartSeries series) = AddScatter(deck, [10, 100], [2, 4]);
        group.Chart.PlotArea.Axes[0].Scaling = new AxisScaling(Minimum: 1, Maximum: 100, LogBase: 10);
        series.AddTrendline(TrendlineType.Linear).Backward = 50;

        Vector2[] points = Place(deck, group).Single().Line.Points.ToArray();

        Assert.HasCount(401, points);
        Assert.AreEqual(50, points[0].X, 0.01);
        Assert.AreEqual(450, points[^1].X, 0.01);
        Assert.AreEqual(250, points[200].X, 0.01);
        Assert.AreEqual(222, points[200].Y, 0.01);
        Assert.IsTrue(points.All(static point => float.IsFinite(point.X) && float.IsFinite(point.Y)));
    }

    // Measured: the label ends 6 points before the line and has its middle there, but starts at least 6 points below the top of the plot area.
    [TestMethod]
    [DataRow(4.0, 244.0, 160.0)]
    [DataRow(9.9, 244.0, 36.0)]
    public void Create_Label_IsAtTheEndOfTheLine(double end, double right, double top)
    {
        using var deck = new ChartTestDeck();
        (ScatterChartGroup group, ChartSeries series) = AddScatter(deck, [2, 5], [2, end]);
        Trendline line = series.AddTrendline(TrendlineType.Linear);
        (line.DisplayEquation, line.DisplayRSquared) = (true, true);

        ChartRect box = Place(deck, group).Single().Label!.Bounds;

        // Two lines of 12 points and 3 points.
        Assert.AreEqual(27, box.Height, 0.01);
        Assert.AreEqual(right, box.Right, 0.01);
        Assert.AreEqual(top, box.Y, 0.51);
    }

    [TestMethod]
    public void Create_ManualLabel_IsMoved()
    {
        using var deck = new ChartTestDeck();
        (ScatterChartGroup group, ChartSeries series) = AddScatter(deck, [2, 5], [2, 4]);
        Trendline line = series.AddTrendline(TrendlineType.Linear);
        line.DisplayEquation = true;
        ChartRect automatic = Place(deck, group).Single().Label!.Bounds;
        line.GetOrCreateLabel().Layout = new ManualLayout(LayoutTarget.Outer, LayoutMode.Factor, LayoutMode.Factor, LayoutMode.Factor, LayoutMode.Factor, 0.1, -0.1, null, null);

        ChartRect moved = Place(deck, group).Single().Label!.Bounds;

        ChartTestDeck.AssertRect(moved, automatic.X + 50, automatic.Y - 30, automatic.Width, automatic.Height);
    }

    // The categories that a trendline adds: more than half a one after the last, and whole ones before the first. Measured in PowerPoint 16.0 build 20625.
    [TestMethod]
    [DataRow(0.5, 0.9, 0, 0)]
    [DataRow(0.6, 1.0, 1, 1)]
    [DataRow(2.2, 2.5, 2, 2)]
    [DataRow(1e300, 0.0, 1_048_572 / 2, 0)]
    public void Build_LongerLine_AddsCategories(double forward, double backward, int after, int before)
    {
        using var deck = new ChartTestDeck();
        BarChartGroup group = FamilyTestChart.Add(deck, new BarChartGroup(is3D: false));
        Trendline line = FamilyTestChart.AddSeries(group, 1, null, 1, 2, 3, 4).AddTrendline(TrendlineType.Linear);
        (line.Forward, line.Backward) = (forward, backward);

        Assert.AreEqual((before, after), ChartRenderInputBuilder.Build(group.Chart).ExtraCategories);
    }

    // Four categories, one before and one after: each is 400 / 6 wide.
    [TestMethod]
    public void Draw_LongerLine_MovesTheColumns()
    {
        using var deck = new ChartTestDeck();
        BarChartGroup group = FamilyTestChart.Add(deck, new BarChartGroup(is3D: false));
        group.GapWidth = 0;
        Trendline line = FamilyTestChart.AddSeries(group, 1, null, 1, 2, 3, 4).AddTrendline(TrendlineType.Linear);
        line.Format.Line = FamilyTestChart.Line(9);
        (line.Forward, line.Backward) = (1, 1);

        FamilyTestChart.AssertDrawn(
            deck,
            "fill 010000 R 116.67 246 66.67 24 R 183.33 222 66.67 48 R 250 198 66.67 72 R 316.67 174 66.67 96",
            "line 1 090000 M83.33,270 L416.67,150");
    }

    // As in PowerPoint 16.0 build 20625: the interval counts from the first category with points, not from the one that the line adds before it.
    [TestMethod]
    [DataRow(null, 1.0, "C1|C2|C3|C4")]
    [DataRow(2, 1.0, "C1|C3")]
    [DataRow(3, 1.0, "C1|C4")]
    [DataRow(2, 2.0, "C1|C3")]
    [DataRow(3, 2.0, "C1|C4")]
    public void Draw_ExtraCategories_HaveNoLabels(int? skip, double backward, string expected)
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns(points: 4);
        chart.PlotArea.Axes[0].TickLabelSkip = skip;
        chart.PlotArea.Axes[1].IsDeleted = true;
        Trendline line = chart.PlotArea.Groups[0].Series[0].AddTrendline(TrendlineType.Linear);
        (line.Forward, line.Backward) = (1, backward);

        ChartTestDeck.AssertItems(expected, ChartTestDeck.Texts(deck.Build()));
    }

    // One category before and none after: each is 80 points wide, and C1 begins at 130. PowerPoint has the same marks.
    [TestMethod]
    [DataRow(1, "50|130|210|290|370|450")]
    [DataRow(2, "130|290|450")]
    [DataRow(3, "130|370")]
    public void LayOut_ExtraCategories_KeepTheTickMarks(int skip, string expected)
    {
        using var deck = new ChartTestDeck();
        BarChartGroup group = FamilyTestChart.Add(deck, new BarChartGroup(is3D: false));
        ChartAxis axis = group.Chart.PlotArea.Axes[0];
        (axis.IsDeleted, axis.TickMarkSkip) = (false, skip);
        FamilyTestChart.AddSeries(group, 1, null, 1, 2, 3, 4).AddTrendline(TrendlineType.Linear).Backward = 1;

        ChartFrameLayout layout = LabelTestChart.NewContext(deck, group).Layout;

        ChartPlacedAxis placed = layout.PlacedAxes.Single(static item => item.Axis.Role == AxisRole.PrimaryCategory);
        ChartTestDeck.AssertItems(expected, placed.Mapper.GetMajorMarks(skip).Select(position => Math.Round(layout.PlotInner.X + position, 2)));
    }

    // The groups move with their categories.
    [TestMethod]
    public void Build_ExtraCategories_MoveTheLevels()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns(points: 4);
        ChartSeries series = chart.PlotArea.Groups[0].Series[0];
        series.Categories.SetContent(ChartValueContent.OfTexts("Sheet1!$A$2:$B$5", 4, ["C1", "C2", "C3", "C4"], ["Left", null, "Right", null]));
        Trendline line = series.AddTrendline(TrendlineType.Linear);
        (line.Forward, line.Backward) = (1, 2);

        ChartRenderInput input = ChartRenderInputBuilder.Build(chart);

        ChartTestDeck.AssertItems("||C1|C2|C3|C4|", input.Categories);
        ChartTestDeck.AssertItems("Left 2+2|Right 4+2", input.CategoryLevels.Single().Select(static group => $"{group.Label} {group.Start}+{group.Count}"));
    }

    [TestMethod]
    public void Draw_NoLogarithm_IsReportedOnce()
    {
        using var deck = new ChartTestDeck();
        BarChartGroup group = FamilyTestChart.Add(deck, new BarChartGroup(is3D: false));
        ChartSeries series = FamilyTestChart.AddSeries(group, 1, null, 1, -2, 3);
        series.AddTrendline(TrendlineType.Exponential).DisplayEquation = true;
        _ = series.AddTrendline(TrendlineType.Power);

        ScenePage page = deck.Build();

        Assert.HasCount(1, FamilyTestChart.List(page));
        Assert.AreEqual("PS1703", deck.Sink.Diagnostics.Single().Code.ToString());
    }

    [TestMethod]
    public void Build_TooManyLines_AreCutAndReported()
    {
        using var deck = new ChartTestDeck();
        ChartSeries series = FamilyTestChart.AddSeries(FamilyTestChart.Add(deck, new BarChartGroup(is3D: false)), 1, null, 1, 2);
        for (int i = 0; i <= ChartAnalysisReader.MaxPerSeries; i++)
        {
            _ = series.AddTrendline(TrendlineType.Linear);
        }

        ChartRenderInput input = ChartRenderInputBuilder.Build(series.Chart);

        Assert.HasCount(64, input.Groups[0].Series[0].Trendlines);
        Assert.IsTrue(input.IsLimited);
    }

    // PowerPoint draws only the label of a level curve, but a level straight line.
    [TestMethod]
    [DataRow(TrendlineType.Polynomial, 0)]
    [DataRow(TrendlineType.Linear, 1)]
    public void Draw_LevelLine_IsDrawnWhenItIsStraight(TrendlineType type, int lines)
    {
        using var deck = new ChartTestDeck();
        (ScatterChartGroup group, ChartSeries series) = AddScatter(deck, [1, 2, 3, 4], [5, 5, 5, 5]);
        Trendline line = series.AddTrendline(type);
        line.Format.Line = FamilyTestChart.Line(9);
        line.DisplayEquation = true;

        Assert.HasCount(lines, FamilyTestChart.List(deck.Build()).Where(static item => item.Contains(" 090000 ", StringComparison.Ordinal)).ToArray());
        Assert.IsNotNull(Place(deck, group).Single().Label);
    }
}
