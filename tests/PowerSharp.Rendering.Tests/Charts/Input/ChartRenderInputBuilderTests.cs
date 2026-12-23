// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Rendering.Charts;

namespace PowerSharp.Rendering.Tests.Charts.Input;

[TestClass]
public sealed class ChartRenderInputBuilderTests
{
    private const ChartPointState V = ChartPointState.Value;
    private const ChartPointState Z = ChartPointState.Zero;
    private const ChartPointState G = ChartPointState.Gap;
    private const ChartPointState B = ChartPointState.Bridge;

    [TestMethod]
    [DataRow(BlanksDisplay.Gap, false, "Value Gap Value", double.NaN)]
    [DataRow(BlanksDisplay.Zero, false, "Value Zero Value", 0.0)]
    [DataRow(BlanksDisplay.Span, false, "Value Bridge Value", double.NaN)]
    [DataRow(BlanksDisplay.Gap, true, "Value Gap Value", double.NaN)]
    [DataRow(BlanksDisplay.Zero, true, "Value Zero Value", 0.0)]
    [DataRow(BlanksDisplay.Span, true, "Value Zero Value", 0.0)]
    public void Build_Blank_FollowsModeAndKind(BlanksDisplay mode, bool isArea, string expected, double value)
    {
        Chart chart = NewChart(isArea ? new AreaChartGroup(is3D: false) : new LineChartGroup(is3D: false), out ChartGroup group);
        chart.DisplayBlanksAs = mode;
        _ = ChartTestDeck.AddSeries(group, 0, "A", 1, null, 3);

        ChartRenderInput input = ChartRenderInputBuilder.Build(chart);

        PlottedSeries series = input.Groups.Single().Series.Single();
        Assert.AreEqual(expected, string.Join(' ', series.States));
        CollectionAssert.AreEqual(new[] { 1, value, 3 }, series.Values.ToArray());
        Assert.AreEqual(1, input.BlankCount);
    }

    [TestMethod]
    [DataRow(BlanksDisplay.Span)]
    [DataRow(BlanksDisplay.Gap)]
    public void Build_BlankColumn_WithSpan_IsZero(BlanksDisplay mode)
    {
        Chart chart = NewChart(new BarChartGroup(is3D: false), out ChartGroup group);
        chart.DisplayBlanksAs = mode;
        _ = ChartTestDeck.AddSeries(group, 0, "A", 1, null);

        Assert.AreEqual(mode == BlanksDisplay.Span ? Z : G, ChartRenderInputBuilder.Build(chart).Groups[0].Series[0].States[1]);
    }

    [TestMethod]
    [DataRow(null, BlanksDisplay.Gap, B)]
    [DataRow(false, BlanksDisplay.Zero, B)]
    [DataRow(true, BlanksDisplay.Gap, G)]
    [DataRow(true, BlanksDisplay.Zero, Z)]
    public void Build_NotAvailable_IsBridgedUnlessItCountsAsBlank(bool? asBlank, BlanksDisplay mode, object expected)
    {
        Chart chart = NewChart(new LineChartGroup(is3D: false), out ChartGroup group);
        chart.DisplayBlanksAs = mode;
        chart.DisplayNotAvailableAsBlank = asBlank;
        ChartSeries series = ChartTestDeck.AddSeries(group, 0, "A", 1);
        var numbers = new NumericValueStore();
        _ = numbers.TryAdd(0, 1);
        _ = numbers.TryAddError(1, "#N/A");
        _ = numbers.TryAdd(2, 3);
        series.Values.SetContent(ChartValueContent.OfNumbers("Sheet1!$B$2:$B$4", "General", 3, numbers));

        CollectionAssert.AreEqual(new[] { V, (ChartPointState)expected, V }, ChartRenderInputBuilder.Build(chart).Groups[0].Series[0].States);
    }

    [TestMethod]
    public void Build_HiddenSeries_IsLeftOut()
    {
        Chart chart = NewChart(new BarChartGroup(is3D: false), out ChartGroup group);
        _ = ChartTestDeck.AddSeries(group, 0, "A", 1);
        _ = ChartTestDeck.AddSeries(group, 1, "B", 2);
        group.Series[0].SetIsFiltered(true);

        Assert.AreEqual("B", ChartRenderInputBuilder.Build(chart).Groups[0].Series.Single().Name);
    }

    [TestMethod]
    public void Build_ValueThatCannotBeDrawn_IsCounted()
    {
        Chart chart = NewChart(new LineChartGroup(is3D: false), out ChartGroup group);
        _ = ChartTestDeck.AddSeries(group, 0, "A", 1, 1e308, -1e308);

        ChartRenderInput input = ChartRenderInputBuilder.Build(chart);

        Assert.AreEqual(2, input.NonFiniteCount);
        Assert.AreEqual(0, input.BlankCount);
        CollectionAssert.AreEqual(new[] { V, G, G }, input.Groups[0].Series[0].States);
    }

    // Measured in PowerPoint: the size is 3 and twice the width of the line, and symbols made of strokes have no fill of their own. Their line is the
    // first one of the theme, and without a theme that of a line without a width.
    [TestMethod]
    [DataRow(0, null, MarkerSymbol.Diamond, 7, true)]
    [DataRow(3, null, MarkerSymbol.X, 7, false)]
    [DataRow(7, null, MarkerSymbol.Dot, 7, true)]
    [DataRow(8, null, MarkerSymbol.Dash, 7, true)]
    [DataRow(0, MarkerSymbol.Plus, MarkerSymbol.Plus, 5, false)]
    [DataRow(3, MarkerSymbol.Circle, MarkerSymbol.Circle, 5, true)]
    public void Build_Marker_IsThatOfPowerPoint(int index, MarkerSymbol? declared, MarkerSymbol symbol, int size, bool isFilled)
    {
        Chart chart = NewChart(new LineChartGroup(is3D: false) { ShowMarkers = declared is null }, out ChartGroup group);
        ChartSeries series = ChartTestDeck.AddSeries(group, index, "A", 1);
        if (declared is { } value)
        {
            series.LoadMarker(new Marker { Symbol = value });
        }

        PlottedMarker marker = ChartRenderInputBuilder.Build(chart).Groups[0].Series[0].Marker!;

        Assert.AreEqual(symbol, marker.Symbol);
        Assert.AreEqual(size, marker.Size);
        Assert.AreEqual(isFilled, marker.Style.Fill is not null);
        Assert.AreEqual(0.75, marker.Style.Line!.Width!.Value.ToPoints(), 1e-9);
    }

    [TestMethod]
    [DataRow(false, null, 3)]
    [DataRow(false, false, 0)]
    [DataRow(true, null, 4)]
    public void Build_Pie_HasAColorForEachPointAndOneForTheOtherSlice(bool isOfPie, bool? varies, int expected)
    {
        Chart chart = NewChart(isOfPie ? new OfPieChartGroup() : new PieChartGroup(is3D: false), out ChartGroup group);
        group.VaryColors = varies;
        _ = ChartTestDeck.AddSeries(group, 0, "A", 1, 2, 3);

        Assert.HasCount(expected, ChartRenderInputBuilder.Build(chart).Groups[0].Series[0].Palette);
    }

    // Read from two charts that PowerPoint drew without the element crossBetween.
    [TestMethod]
    [DataRow(false, CrossBetween.MidpointOfCategory)]
    [DataRow(true, CrossBetween.Between)]
    public void Build_AreasWithoutACrossing_ReachTheEdges(bool hasColumns, CrossBetween expected)
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddChart();
        _ = ChartTestDeck.AddSeries(ChartTestDeck.AddGroup(chart, new AreaChartGroup(is3D: false), 1, 2), 0, "A", 1, 2);
        if (hasColumns)
        {
            _ = ChartTestDeck.AddSeries(ChartTestDeck.AddGroup(chart, new BarChartGroup(is3D: false), 1, 2), 1, "B", 1, 2);
        }

        _ = ChartTestDeck.AddAxis(chart, 1, AxisKind.Category, 2, AxisPosition.Bottom);
        _ = ChartTestDeck.AddAxis(chart, 2, AxisKind.Value, 1, AxisPosition.Left);

        Assert.IsTrue(ChartRenderInputBuilder.Build(chart).Axes.All(axis => axis.CrossBetween == expected));
    }

    [TestMethod]
    public void Build_LaterChangeOfTheChart_DoesNotReachTheInput()
    {
        Chart chart = NewChart(new BarChartGroup(is3D: false), out ChartGroup group);
        ChartSeries series = ChartTestDeck.AddSeries(group, 0, "A", 1, 2);
        series.Format.Fill = ChartTestDeck.Solid(10);
        chart.TextFormat.DefaultRun.Size = Primitives.Length.FromPoints(12);
        _ = chart.ShowLegend();
        ChartRenderInput input = ChartRenderInputBuilder.Build(chart);

        series.Name.SetLiteral("changed");
        series.Values.SetContent(ChartTestDeck.Numbers(9, 9, 9));
        series.Format.Fill = ChartTestDeck.Solid(200);
        chart.TextFormat.DefaultRun.Size = Primitives.Length.FromPoints(40);
        chart.HideLegend();

        PlottedSeries plotted = input.Groups[0].Series[0];
        Assert.AreEqual("A", plotted.Name);
        ChartTestDeck.AssertItems("1|2", plotted.Values.ToArray());
        Assert.AreEqual(ChartTestDeck.Solid(10), plotted.Style.Fill);
        Assert.AreEqual(12, input.Legend!.Text.Size, 1e-9);
    }

    [TestMethod]
    public void Build_MoreThanTheLimits_IsCutAndNoted()
    {
        Chart chart = NewChart(new LineChartGroup(is3D: false), out ChartGroup group);
        _ = ChartTestDeck.AddSeries(group, 0, "A", 1, 2, 3);
        _ = ChartTestDeck.AddSeries(group, 1, "B", 1, 2, 3);

        ChartRenderInput points = ChartRenderInputBuilder.Build(chart, limits: new ChartRenderLimits { MaxPlottedPointsPerChart = 4 });
        ChartRenderInput series = ChartRenderInputBuilder.Build(chart, limits: new ChartRenderLimits { MaxSeriesPerChart = 1 });

        ChartTestDeck.AssertItems("3|1", points.Groups[0].Series.Select(static item => item.Values.Length));
        Assert.IsTrue(points.IsLimited);
        Assert.HasCount(1, series.Groups[0].Series);
        Assert.IsTrue(series.IsLimited);
        Assert.IsFalse(ChartRenderInputBuilder.Build(chart).IsLimited);
    }

    [TestMethod]
    public void Build_LongLabel_IsCutBetweenCharacters()
    {
        Chart chart = NewChart(new BarChartGroup(is3D: false), out ChartGroup group);
        _ = ChartTestDeck.AddSeries(group, 0, "abc\U0001F600def", 1);

        Assert.AreEqual("abc\u2026", ChartRenderInputBuilder.Build(chart, limits: new ChartRenderLimits { MaxLabelTextLength = 5 }).Groups[0].Series[0].Name);
    }

    [TestMethod]
    public void Build_Cancelled_Throws()
    {
        Chart chart = NewChart(new BarChartGroup(is3D: false), out ChartGroup group);
        _ = ChartTestDeck.AddSeries(group, 0, "A", 1);

        _ = Assert.ThrowsExactly<OperationCanceledException>(() => ChartRenderInputBuilder.Build(chart, ct: new CancellationToken(true)));
    }

    [TestMethod]
    [DataRow(12.0, true, 14.4)]
    [DataRow(12.0, false, 14.4)]
    [DataRow(null, true, 18.0)]
    [DataRow(null, false, 10.0)]
    public void Build_AutomaticTitle_IsLargerThanTheTextOfTheChart(double? chartSize, bool hasOffice2010Style, double expected)
    {
        Chart chart = NewChart(new BarChartGroup(is3D: false), out ChartGroup group);
        _ = ChartTestDeck.AddSeries(group, 0, "Sales", 1);
        _ = chart.ShowAutomaticTitle();
        chart.HasOffice2010Style = hasOffice2010Style;
        chart.TextFormat.DefaultRun.Size = chartSize is { } size ? Primitives.Length.FromPoints(size) : null;

        ChartTextInput title = ChartRenderInputBuilder.Build(chart).Title!.Text;

        Assert.AreEqual("Sales", title.Text);
        Assert.AreEqual(expected, title.Style.Size, 0.01);
    }

    [TestMethod]
    public void Build_TitleOfSeveralSeries_ComesFromTheStrings()
    {
        Chart chart = NewChart(new BarChartGroup(is3D: false), out ChartGroup group);
        _ = ChartTestDeck.AddSeries(group, 0, "A", 1);
        _ = ChartTestDeck.AddSeries(group, 1, "B", 1);
        _ = chart.ShowAutomaticTitle();

        Assert.AreEqual("Diagrammtitel", ChartRenderInputBuilder.Build(chart, new ChartStrings { ChartTitle = "Diagrammtitel" }).Title!.Text.Text);
    }

    private static Chart NewChart(ChartGroup group, out ChartGroup added)
    {
        Chart chart = ChartTestDeck.NewFrame().Chart;
        added = ChartTestDeck.AddGroup(chart, group, 1, 2);
        return chart;
    }
}
