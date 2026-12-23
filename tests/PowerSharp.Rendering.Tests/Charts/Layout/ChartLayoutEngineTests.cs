// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Rendering.Charts;

namespace PowerSharp.Rendering.Tests.Charts.Layout;

[TestClass]
public sealed class ChartLayoutEngineTests
{
    private static readonly ChartRect s_outer = new(10, 10, 200, 100);

    [TestMethod]
    public void FindInnerArea_ConstantBands_NeedsTwoPasses()
    {
        InnerAreaResult result = ChartLayoutEngine.FindInnerArea(s_outer, static _ => s_outer.Deflate(new ChartInsets(20, 0, 0, 15)), new ChartLayoutParameters());

        ChartTestDeck.AssertRect(result.Area, 30, 10, 180, 85);
        Assert.IsTrue(result.Converged);
        Assert.AreEqual(2, result.Passes);
    }

    // Labels need a second line as soon as the area is narrower than 190.
    [TestMethod]
    public void FindInnerArea_BandThatGrowsOnce_Settles()
    {
        InnerAreaResult result = ChartLayoutEngine.FindInnerArea(s_outer, static inner => s_outer.Deflate(new ChartInsets(20, 0, 0, inner.Width < 190 ? 30 : 15)), new ChartLayoutParameters());

        ChartTestDeck.AssertRect(result.Area, 30, 10, 180, 70);
        Assert.IsTrue(result.Converged);
        Assert.AreEqual(3, result.Passes);
    }

    [TestMethod]
    public void FindInnerArea_BandsThatChangeEachPass_StopAtTheLimit()
    {
        int calls = 0;
        InnerAreaResult result = ChartLayoutEngine.FindInnerArea(s_outer, _ => s_outer.Deflate(new ChartInsets(++calls % 2 == 0 ? 10 : 30, 0, 0, 0)), new ChartLayoutParameters { MaxLayoutIterations = 4 });

        Assert.IsFalse(result.Converged);
        Assert.AreEqual(4, result.Passes);
        Assert.AreEqual(4, calls);
    }

    [TestMethod]
    [DataRow(0.2, 2)]
    [DataRow(0.3, 3)]
    public void FindInnerArea_ChangeBelowTheTolerance_IsNoChange(double step, int passes)
    {
        // Each pass moves the edge by the step up to the third one.
        int calls = 0;
        InnerAreaResult result = ChartLayoutEngine.FindInnerArea(s_outer, _ => s_outer.Deflate(new ChartInsets(20 + (Math.Min(calls++, 1) * step), 0, 0, 0)), new ChartLayoutParameters { ConvergenceTolerance = 0.25 });

        Assert.AreEqual(passes, result.Passes);
        Assert.IsTrue(result.Converged);
    }

    [TestMethod]
    public void Draw_WithoutConvergence_IsReported()
    {
        using var deck = new ChartTestDeck();
        _ = deck.AddColumns();
        var part = new Rendering.Scene.ChartFrameSceneBuilder(new ChartRenderSettings { Parameters = new ChartRenderParameters { Layout = new ChartLayoutParameters { MaxLayoutIterations = 1 } } });
        ScenePage page = deck.Build(part);

        deck.Sink.AssertCount("PS1701", 1);
        Assert.IsNotNull(page);
    }

    // Values of 1 to 3: labels of 3 characters ("0.5"), so 15 + 1.5 + 9.333 pt at the left, of which 6 pt reach over the outer area.
    [TestMethod]
    public void Layout_Columns_LeavesTheMeasuredBands()
    {
        using var deck = new ChartTestDeck();
        ChartFrameLayout layout = deck.LayOut(deck.AddColumns());

        ChartTestDeck.AssertRect(layout.PlotOuter, 11, 11, 478, 278);
        Assert.AreEqual(289 - (20.167 - 6), layout.PlotInner.Bottom, 0.02);
        Assert.AreEqual(11 + 25.833 - 6, layout.PlotInner.X, 0.02);
        Assert.AreEqual(489, layout.PlotInner.Right, 0.02);
        Assert.AreEqual(11, layout.PlotInner.Y, 0.02);
        Assert.IsTrue(layout.Converged);
    }

    // The highest label is centered on the end of its axis: with 20 pt, 12 pt are above it.
    [TestMethod]
    public void Layout_LargeLabels_OverhangTheEndOfTheAxis()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns();
        chart.PlotArea.GetAxis(AxisRole.PrimaryValue)!.TextFormat.DefaultRun.Size = Primitives.Length.FromPoints(20);

        Assert.AreEqual(11 + 6, deck.LayOut(chart).PlotInner.Y, 0.02);
    }

    [TestMethod]
    [DataRow(TickLabelPosition.NextTo, false)]
    [DataRow(TickLabelPosition.Low, false)]
    [DataRow(TickLabelPosition.High, true)]
    public void Layout_LabelPosition_ChoosesTheSide(TickLabelPosition position, bool isRight)
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns();
        chart.PlotArea.GetAxis(AxisRole.PrimaryValue)!.TickLabelPosition = position;

        ChartRect inner = deck.LayOut(chart).PlotInner;

        Assert.AreEqual(isRight ? 11 : 30.833, inner.X, 0.02);
        Assert.AreEqual(isRight ? 489 - 19.833 : 489, inner.Right, 0.02);
    }

    [TestMethod]
    public void Layout_AxisWithoutLabels_HasNoBand()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns();
        chart.PlotArea.GetAxis(AxisRole.PrimaryValue)!.TickLabelPosition = TickLabelPosition.None;

        Assert.AreEqual(11, deck.LayOut(chart).PlotInner.X, 0.02);
    }

    // The category axis runs through the plot at 0, whose labels then lie in it.
    [TestMethod]
    public void Layout_NegativeValues_NeedNoBandBelow()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddChart();
        BarChartGroup group = ChartTestDeck.AddGroup(chart, new BarChartGroup(is3D: false), 1, 2);
        _ = ChartTestDeck.AddAxis(chart, 1, AxisKind.Category, 2, AxisPosition.Bottom);
        _ = ChartTestDeck.AddAxis(chart, 2, AxisKind.Value, 1, AxisPosition.Left);
        _ = ChartTestDeck.AddSeries(group, 0, "A", -5, 5);

        Assert.AreEqual(289, deck.LayOut(chart).PlotInner.Bottom, 0.02);
    }

    // A title of 10 pt with 2 characters: 12 + 3 pt at the edge, then the whole band.
    [TestMethod]
    public void Layout_AxisTitles_AreAtTheEdge()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns();
        SetTitle(chart, AxisRole.PrimaryCategory);
        SetTitle(chart, AxisRole.PrimaryValue);

        ChartFrameLayout layout = deck.LayOut(chart);

        ChartRect below = layout.AxisTitles.Single(static item => item.Role == AxisRole.PrimaryCategory).Title.Bounds;
        ChartRect left = layout.AxisTitles.Single(static item => item.Role == AxisRole.PrimaryValue).Title.Bounds;
        Assert.AreEqual(289, below.Bottom, 0.02);
        Assert.AreEqual(15, below.Height, 0.02);
        Assert.AreEqual(layout.PlotInner.CenterX, below.CenterX, 0.02);
        Assert.AreEqual(289 - 15 - 20.167, layout.PlotInner.Bottom, 0.02);

        // The title of the vertical axis reads from below.
        ChartTestDeck.AssertRect(left, 11, layout.PlotInner.CenterY - 8, 15, 16);
        Assert.AreEqual(11 + 15 + 25.833, layout.PlotInner.X, 0.02);
    }

    private static void SetTitle(Chart chart, AxisRole role)
    {
        RichText.RunProperties run = chart.PlotArea.GetAxis(role)!.SetTitle("ab").Text!.Rich!.Paragraphs[0].Items.OfType<RichText.Run>().Single().Properties;
        run.Size = Primitives.Length.FromPoints(10);
        run.Bold = false;
    }

    [TestMethod]
    [DataRow(1.0, 1.0)]
    [DataRow(20.0, 300.0)]
    [DataRow(500.0, 12.0)]
    public void Layout_TinyFrame_HasNoNegativeSize(double width, double height)
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns(series: 3, width: width, height: height);
        _ = chart.SetTitle("A title that is much too long");
        _ = chart.ShowLegend();
        _ = chart.PlotArea.ShowDataTable();

        ChartRect inner = deck.LayOut(chart).PlotInner;

        Assert.IsGreaterThanOrEqualTo(0, inner.Width);
        Assert.IsGreaterThanOrEqualTo(0, inner.Height);
        Assert.IsTrue(double.IsFinite(inner.X + inner.Y));
    }
}
