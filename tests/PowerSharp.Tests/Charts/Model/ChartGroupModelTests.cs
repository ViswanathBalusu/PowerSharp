// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Testing;
using static PowerSharp.Tests.Charts.Model.ChartFixtures;

namespace PowerSharp.Tests.Charts.Model;

/// <summary>Tests of the plot area, the groups and the capability table (T16.01.03).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHM-020")]
[Requirement("FR-CHM-021")]
[Requirement("FR-CHM-022")]
[Requirement("FR-CHM-023")]
[Requirement("FR-CHM-024")]
[Requirement("FR-CHM-025")]
[Requirement("FR-CHM-026")]
[Requirement("FR-CHM-028")]
[Requirement("FR-CHM-029")]
[Requirement("FR-CHM-031")]
public sealed class ChartGroupModelTests
{
    [TestMethod]
    public void Groups_HaveTheDefaultsOfTheFormat()
    {
        var bar = new BarChartGroup(is3D: false);
        var bar3D = new BarChartGroup(is3D: true);
        var ofPie = new OfPieChartGroup();
        var bubble = new BubbleChartGroup();

        Assert.AreEqual((BarDirection.Column, BarGrouping.Clustered, 150, 0), (bar.Direction, bar.Grouping, bar.GapWidth, bar.Overlap));
        Assert.AreEqual((150, BarShape.Box), (bar3D.GapDepth, bar3D.Shape));
        Assert.AreEqual((OfPieType.Pie, OfPieSplitType.Auto, null, 75, 150), (ofPie.OfPieType, ofPie.SplitType, ofPie.SplitPosition, ofPie.SecondPieSize, ofPie.GapWidth));
        Assert.AreEqual((false, 100, false, BubbleSizeRepresents.Area), (bubble.Bubble3D, bubble.BubbleScale, bubble.ShowNegativeBubbles, bubble.SizeRepresents));
        Assert.AreEqual((0, 10), (new DoughnutChartGroup().FirstSliceAngle, new DoughnutChartGroup().HoleSize));
        Assert.IsTrue(new LineChartGroup(is3D: false).ShowMarkers);
        Assert.IsFalse(new LineChartGroup(is3D: true).ShowMarkers);
        Assert.AreEqual(RadarStyle.Standard, new RadarChartGroup().Style);
        Assert.AreEqual(ScatterStyle.Marker, new ScatterChartGroup().Style);
        Assert.IsFalse(new SurfaceChartGroup(is3D: true).Wireframe);
        Assert.IsNull(bar.VaryColors);
    }

    [TestMethod]
    public void Setters_RefuseValuesOutOfRange()
    {
        var bar = new BarChartGroup(is3D: false);
        var bar3D = new BarChartGroup(is3D: true);
        var doughnut = new DoughnutChartGroup();
        var ofPie = new OfPieChartGroup();
        var bubble = new BubbleChartGroup();
        (Action<int> Set, int Minimum, int Maximum)[] rows =
        [
            (value => bar.GapWidth = value, 0, 500),
            (value => bar.Overlap = value, -100, 100),
            (value => bar3D.GapDepth = value, 0, 500),
            (value => doughnut.HoleSize = value, 1, 90),
            (value => doughnut.FirstSliceAngle = value, 0, 360),
            (value => ofPie.SecondPieSize = value, 5, 200),
            (value => ofPie.GapWidth = value, 0, 500),
            (value => bubble.BubbleScale = value, 0, 300),
        ];
        foreach ((Action<int> set, int minimum, int maximum) in rows)
        {
            set(minimum);
            set(maximum);
            _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => set(minimum - 1));
            _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => set(maximum + 1));
        }

        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => bar.Direction = (BarDirection)2);
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ofPie.SplitPosition = double.NaN);
    }

    [TestMethod]
    public void Setters_NameTheKindThatHasNoSuchMember()
    {
        var bar = new BarChartGroup(is3D: false);
        var bar3D = new BarChartGroup(is3D: true);
        var line3D = new LineChartGroup(is3D: true);
        Action[] refused =
        [
            () => bar.GapDepth = 1,
            () => bar.Shape = BarShape.Cone,
            () => bar.Grouping = BarGrouping.Standard,
            () => bar.ShowSeriesLines(),
            () => bar3D.Overlap = 1,
            () => line3D.ShowMarkers = true,
            () => line3D.ShowHighLowLines(),
            () => line3D.ShowUpDownBars(),
            () => new PieChartGroup(is3D: true).FirstSliceAngle = 1,
        ];
        string[] kinds = ["Bar", "Bar", "Bar", "Bar", "Bar3D", "Line3D", "Line3D", "Line3D", "Pie3D"];
        for (int i = 0; i < refused.Length; i++)
        {
            Assert.Contains(" " + kinds[i] + " ", Assert.ThrowsExactly<InvalidOperationException>(refused[i]).Message);
        }

        bar.Grouping = BarGrouping.Stacked;
        Assert.AreSame(bar.ShowSeriesLines(), bar.SeriesLines);
        bar.HideSeriesLines();
        Assert.IsNull(bar.SeriesLines);
    }

    [TestMethod]
    public void VaryColors_HasThreeStates()
    {
        var group = new PieChartGroup(is3D: false);
        Assert.IsTrue(group.VariesColors);
        group.VaryColors = false;
        Assert.IsFalse(group.VariesColors);
        group.VaryColors = null;
        Assert.IsNull(group.VaryColors);
    }

    [TestMethod]
    public void AxisGroup_IsThatOfThePair()
    {
        Chart chart = NewChart();
        PieChartGroup pie = chart.AddGroup(new PieChartGroup(is3D: false));
        BarChartGroup bars = chart.AddGroup(new BarChartGroup(is3D: false), 1, 2);
        AreaChartGroup areas = chart.AddGroup(new AreaChartGroup(is3D: false), 1, 2);
        LineChartGroup lines = chart.AddGroup(new LineChartGroup(is3D: false), 3, 4);
        ChartAxis[] axes =
        [
            chart.AddAxis(1, AxisKind.Category, 2),
            chart.AddAxis(2, AxisKind.Value, 1, AxisPosition.Left),
            chart.AddAxis(4, AxisKind.Value, 3, AxisPosition.Right),
            chart.AddAxis(3, AxisKind.Date, 4),
        ];

        Assert.AreEqual(AxisGroup.Primary, pie.AxisGroup);
        Assert.IsEmpty(pie.Axes);
        Assert.AreEqual(AxisGroup.Primary, bars.AxisGroup);
        Assert.AreEqual(AxisGroup.Primary, areas.AxisGroup);
        Assert.AreEqual(AxisGroup.Secondary, lines.AxisGroup);
        CollectionAssert.AreEqual(new[] { axes[3], axes[2] }, lines.Axes.ToArray());
        Assert.AreSame(axes[0], chart.PlotArea.GetAxis(AxisRole.PrimaryCategory));
        Assert.AreSame(axes[1], chart.PlotArea.GetAxis(AxisRole.PrimaryValue));
        Assert.AreSame(axes[3], chart.PlotArea.GetAxis(AxisRole.SecondaryCategory));
        Assert.AreSame(axes[2], chart.PlotArea.GetAxis(AxisRole.SecondaryValue));
        Assert.IsNull(chart.PlotArea.GetAxis(AxisRole.Series));
        Assert.AreSame(axes[2], axes[3].CrossAxis);
    }

    [TestMethod]
    public void ScatterAxes_TakeTheirRoleFromTheirPosition()
    {
        Chart chart = NewChart();
        _ = chart.AddGroup(new ScatterChartGroup(), 1, 2);
        ChartAxis vertical = chart.AddAxis(1, AxisKind.Value, 2, AxisPosition.Left);
        ChartAxis horizontal = chart.AddAxis(2, AxisKind.Value, 1);

        Assert.AreEqual(AxisRole.PrimaryValue, vertical.Role);
        Assert.AreEqual(AxisRole.PrimaryCategory, horizontal.Role);

        horizontal.Position = AxisPosition.Right;

        Assert.AreEqual(AxisRole.PrimaryCategory, vertical.Role);
        Assert.AreEqual(AxisRole.PrimaryValue, horizontal.Role);
    }

    [TestMethod]
    [DataRow(ChartGroupKind.Bar, 2, 2)]
    [DataRow(ChartGroupKind.Bar3D, 2, 3)]
    [DataRow(ChartGroupKind.Line3D, 3, 3)]
    [DataRow(ChartGroupKind.Area3D, 2, 3)]
    [DataRow(ChartGroupKind.Surface, 2, 3)]
    [DataRow(ChartGroupKind.Surface3D, 3, 3)]
    [DataRow(ChartGroupKind.Doughnut, 0, 0)]
    [DataRow(ChartGroupKind.Scatter, 2, 2)]
    public void AxisCount_IsThatOfTheKind(ChartGroupKind kind, int minimum, int maximum)
    {
        Assert.AreEqual((minimum, maximum), ChartKindCapabilities.GetAxisCount(kind));
    }

    [TestMethod]
    [DataRow(ChartGroupKind.Bar, false, "Center InsideEnd InsideBase OutsideEnd")]
    [DataRow(ChartGroupKind.Bar, true, "Center InsideEnd InsideBase")]
    [DataRow(ChartGroupKind.Line, false, "Center Left Right Top Bottom")]
    [DataRow(ChartGroupKind.Scatter, false, "Center Left Right Top Bottom")]
    [DataRow(ChartGroupKind.Bubble, false, "Center Left Right Top Bottom")]
    [DataRow(ChartGroupKind.Pie, false, "BestFit Center InsideEnd OutsideEnd")]
    [DataRow(ChartGroupKind.Area, false, "")]
    [DataRow(ChartGroupKind.Doughnut, false, "")]
    [DataRow(ChartGroupKind.Radar, false, "")]
    [DataRow(ChartGroupKind.Surface, false, "")]
    [DataRow(ChartGroupKind.Bar3D, false, "")]
    [DataRow(ChartGroupKind.Pie3D, false, "BestFit Center InsideEnd OutsideEnd")]
    [DataRow(ChartGroupKind.Extended, false, "")]
    public void LabelPositions_AreThoseOfTheKind(ChartGroupKind kind, bool isStacked, string expected)
    {
        Assert.AreEqual(expected, string.Join(' ', ChartKindCapabilities.GetLabelPositions(kind, isStacked)));
    }

    [TestMethod]
    public void Types_AreDerivedFromGroupAndSeries()
    {
        (ChartGroup Group, Action<ChartSeries>? Change, ChartType Type)[] rows =
        [
            (new BarChartGroup(false) { Grouping = BarGrouping.PercentStacked }, null, ChartType.PercentStackedColumn),
            (new BarChartGroup(false) { Direction = BarDirection.Bar }, null, ChartType.ClusteredBar),
            (new BarChartGroup(true) { Grouping = BarGrouping.Standard }, null, ChartType.Column3D),
            (new BarChartGroup(true) { Grouping = BarGrouping.Stacked, Shape = BarShape.Cylinder }, null, ChartType.StackedCylinder),
            (new BarChartGroup(true) { Direction = BarDirection.Bar }, series => series.Shape = BarShape.PyramidToMax, ChartType.ClusteredHorizontalPyramid),
            (new LineChartGroup(false) { Grouping = LineGrouping.Stacked }, null, ChartType.StackedLineWithMarkers),
            (new LineChartGroup(false), series => series.GetOrCreateMarker().Symbol = MarkerSymbol.None, ChartType.Line),
            (new LineChartGroup(true), null, ChartType.Line3D),
            (new AreaChartGroup(true) { Grouping = LineGrouping.PercentStacked }, null, ChartType.PercentStackedArea3D),
            (new PieChartGroup(false), series => series.Explosion = 10, ChartType.ExplodedPie),
            (new OfPieChartGroup { OfPieType = OfPieType.Bar }, null, ChartType.BarOfPie),
            (new RadarChartGroup { Style = RadarStyle.Filled }, null, ChartType.FilledRadar),
            (new ScatterChartGroup { Style = ScatterStyle.LineMarker }, series => series.Smooth = true, ChartType.ScatterWithSmoothLinesAndMarkers),
            (new SurfaceChartGroup(false) { Wireframe = true }, null, ChartType.WireframeContour),
            (new BubbleChartGroup { Bubble3D = true }, null, ChartType.BubbleWith3D),
            (new ExtendedChartGroup(ExtendedChartLayout.Funnel), null, ChartType.Funnel),
        ];
        foreach ((ChartGroup group, Action<ChartSeries>? change, ChartType type) in rows)
        {
            Chart chart = NewChart();
            ChartSeries series = chart.AddGroup(group).AddSeries(0);
            change?.Invoke(series);
            Assert.AreEqual(type, series.Type);
            Assert.AreEqual(type, chart.Type);
        }
    }

    [TestMethod]
    public void Type_OfSeveralGroups()
    {
        Chart chart = NewChart();
        _ = chart.AddGroup(new BarChartGroup(is3D: false)).AddSeries(0);
        StockChartGroup stock = chart.AddGroup(new StockChartGroup());
        for (int index = 1; index <= 3; index++)
        {
            _ = stock.AddSeries(index);
        }

        Assert.AreEqual(ChartType.VolumeHighLowClose, chart.Type);
        _ = stock.AddSeries(4);
        Assert.AreEqual(ChartType.VolumeOpenHighLowClose, chart.Type);
        _ = chart.AddGroup(new LineChartGroup(is3D: false)).AddSeries(5);
        Assert.AreEqual(ChartType.Combination, chart.Type);
    }
}
