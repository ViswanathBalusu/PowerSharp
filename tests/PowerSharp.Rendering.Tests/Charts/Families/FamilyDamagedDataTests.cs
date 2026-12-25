// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;

namespace PowerSharp.Rendering.Tests.Charts.Families;

/// <summary>Values and settings that no program writes: whatever a file says, every coordinate is a number and nothing throws.</summary>
[TestClass]
public sealed class FamilyDamagedDataTests
{
    private static readonly double?[][] s_values =
    [
        [],
        [null],
        [0],
        [null, null, null],
        [1e308, 1e308, -1e308, -1e308],
        [5e-324, 1e-320, 0, -5e-324],
        [1e300, 5, 1e-300, null, -7],
        [double.NaN, double.PositiveInfinity, double.NegativeInfinity, 3],
    ];

    [TestMethod]
    [DataRow("barStacked")]
    [DataRow("barPercent")]
    [DataRow("line")]
    [DataRow("lineStacked")]
    [DataRow("linePercent")]
    [DataRow("lineDate")]
    [DataRow("area")]
    [DataRow("areaStacked")]
    [DataRow("areaPercent")]
    [DataRow("scatter")]
    [DataRow("stock")]
    [DataRow("pie")]
    [DataRow("doughnut")]
    [DataRow("pieOfPie")]
    [DataRow("barOfPie")]
    [DataRow("bar")]
    [DataRow("radar")]
    [DataRow("radarFilled")]
    [DataRow("bubble")]
    [DataRow("contour")]
    [DataRow("contourLines")]
    [DataRow("bar3d")]
    [DataRow("bar3dRows")]
    [DataRow("bar3dStacked")]
    [DataRow("bar3dPercent")]
    [DataRow("line3d")]
    [DataRow("area3d")]
    [DataRow("area3dStacked")]
    [DataRow("pie3d")]
    [DataRow("surface3d")]
    [DataRow("surface3dLines")]
    public void Draw_DamagedValues_AreFinite(string kind)
    {
        for (int i = 0; i < s_values.Length; i++)
        {
            // Every list once with fixed and once with automatic axes, beside another list each time.
            foreach (bool isAutomatic in new[] { false, true })
            {
                double?[] first = s_values[i];
                double?[] second = s_values[(i + (isAutomatic ? 1 : 4)) % s_values.Length];
                using var deck = new ChartTestDeck();
                ChartGroup group = Add(deck, kind);
                if (isAutomatic)
                {
                    foreach (ChartAxis axis in deck.Slide.Shapes.Shapes.OfType<ChartFrame>().Single().Chart.PlotArea.Axes)
                    {
                        axis.Scaling = new AxisScaling();
                    }
                }

                foreach (double?[] values in new[] { first, second })
                {
                    ChartSeries series = FamilyTestChart.AddSeries(group, 1, 2, values);
                    AddAnalysis(series);
                    if (kind == "bubble")
                    {
                        series.GetOrCreateDimension(ChartDimension.BubbleSizes).SetContent(ChartTestDeck.Numbers(first));
                    }

                    if (kind is "scatter" or "bubble")
                    {
                        series.XValues.SetContent(ChartTestDeck.Numbers(second));
                    }

                    if (kind is "line" or "scatter")
                    {
                        series.Smooth = true;
                    }
                }

                string[] items = FamilyTestChart.List(deck.Build());
                Assert.IsFalse(items.Any(static item => item.Contains("NaN", StringComparison.Ordinal) || item.Contains("Infinity", StringComparison.Ordinal)), string.Join('\n', items));
            }
        }
    }

    // Labels, trendlines and error bars of every type, with numbers that no program writes. A kind that has none of them ignores them.
    private static void AddAnalysis(ChartSeries series)
    {
        DataLabelSettings labels = series.GetOrCreateDataLabels();
        (labels.ShowValue, labels.ShowPercentage, labels.ShowLegendKey, labels.ShowLeaderLines) = (true, true, true, true);
        DataLabel label = labels.GetOrCreateLabel(0);
        label.ShowValue = true;
        label.CalloutShape = Shapes.Geometry.PresetShape.WedgeEllipseCallout;
        label.Layout = new ManualLayout(LayoutTarget.Outer, LayoutMode.Factor, LayoutMode.Factor, LayoutMode.Factor, LayoutMode.Factor, 1e300, -1e300, null, null);
        foreach (TrendlineType type in Enum.GetValues<TrendlineType>())
        {
            var line = new Trendline(type) { Order = 6, Forward = 1.5, Backward = 1e300, DisplayEquation = true, DisplayRSquared = true };
            series.TrendlineList.AttachLast(line);
        }

        foreach (ErrorBarValueType type in Enum.GetValues<ErrorBarValueType>())
        {
            var bars = new ErrorBars(type == ErrorBarValueType.Fixed ? ErrorBarDirection.X : ErrorBarDirection.Y) { ValueType = type, Value = 1e300 };
            series.ErrorBarList.AttachLast(bars);
        }
    }

    // The smallest and the largest numbers that a view may have.
    [TestMethod]
    [DataRow("bar3dRows")]
    [DataRow("bar3dStacked")]
    [DataRow("line3d")]
    [DataRow("area3d")]
    [DataRow("pie3d")]
    [DataRow("surface3d")]
    public void Draw_ExtremeViews_AreFinite(string kind)
    {
        foreach ((int elevation, int rotation, int perspective, int height, int depth) in new[] { (-90, 0, 0, 5, 2000), (90, 360, 240, 500, 20), (0, 90, 240, 5, 20), (0, 180, 0, 500, 2000), (45, 270, 1, 100, 100) })
        {
            foreach (bool isRightAngle in new[] { false, true })
            {
                using var deck = new ChartTestDeck();
                ChartGroup group = Add(deck, kind);
                _ = FamilyTestChart.AddSeries(group, 1, 2, 4, -3, 12);
                _ = FamilyTestChart.AddSeries(group, 1, 2, 2, 9);
                Chart chart = deck.Slide.Shapes.Shapes.OfType<ChartFrame>().Single().Chart;
                (chart.View3D.RotationX, chart.View3D.RotationY, chart.View3D.Perspective) = (elevation, rotation, perspective);
                (chart.View3D.HeightPercent, chart.View3D.DepthPercent, chart.View3D.RightAngleAxes) = (height, depth, isRightAngle);
                (chart.Floor.Thickness, chart.SideWall.Thickness, chart.BackWall.Thickness) = (int.MaxValue, 0, 100);
                chart.Floor.Format.Fill = ChartTestDeck.Solid(3);

                string[] items = FamilyTestChart.List(deck.Build());

                Assert.IsFalse(items.Any(static item => item.Contains("NaN", StringComparison.Ordinal) || item.Contains("Infinity", StringComparison.Ordinal)), string.Join('\n', items));
            }
        }
    }

    private static ChartGroup Add(ChartTestDeck deck, string kind)
    {
        switch (kind)
        {
            case "bar3d" or "bar3dRows" or "bar3dStacked" or "bar3dPercent":
                BarChartGroup solids = FamilyTestChart.Add(deck, new BarChartGroup(is3D: true));
                solids.Grouping = kind == "bar3d" ? BarGrouping.Clustered : kind == "bar3dRows" ? BarGrouping.Standard : kind == "bar3dStacked" ? BarGrouping.Stacked : BarGrouping.PercentStacked;
                solids.Shape = kind == "bar3d" ? BarShape.Box : kind == "bar3dRows" ? BarShape.ConeToMax : BarShape.Pyramid;
                return solids;
            case "line3d":
                return FamilyTestChart.Add(deck, new LineChartGroup(is3D: true));
            case "area3d" or "area3dStacked":
                AreaChartGroup sheets = FamilyTestChart.Add(deck, new AreaChartGroup(is3D: true), between: CrossBetween.MidpointOfCategory);
                sheets.Grouping = kind == "area3d" ? LineGrouping.Standard : LineGrouping.Stacked;
                return sheets;
            case "pie3d":
                return FamilyTestChart.AddRound(deck, new PieChartGroup(is3D: true));
            case "surface3d" or "surface3dLines":
                SurfaceChartGroup relief = FamilyTestChart.Add(deck, new SurfaceChartGroup(is3D: true));
                relief.Wireframe = kind == "surface3dLines";
                return relief;
            case "bar" or "barStacked" or "barPercent":
                BarChartGroup bar = FamilyTestChart.Add(deck, new BarChartGroup(is3D: false));
                bar.Grouping = kind == "bar" ? BarGrouping.Clustered : kind == "barStacked" ? BarGrouping.Stacked : BarGrouping.PercentStacked;
                if (kind != "bar")
                {
                    _ = bar.ShowSeriesLines();
                }

                return bar;
            case "line" or "lineStacked" or "linePercent" or "lineDate":
                LineChartGroup line = FamilyTestChart.Add(deck, new LineChartGroup(is3D: false), categories: kind == "lineDate" ? AxisKind.Date : AxisKind.Category);
                line.Grouping = kind == "lineStacked" ? LineGrouping.Stacked : kind == "linePercent" ? LineGrouping.PercentStacked : LineGrouping.Standard;
                _ = line.ShowDropLines();
                _ = line.ShowHighLowLines();
                _ = line.ShowUpDownBars();
                return line;
            case "area" or "areaStacked" or "areaPercent":
                AreaChartGroup area = FamilyTestChart.Add(deck, new AreaChartGroup(is3D: false));
                area.Grouping = kind == "area" ? LineGrouping.Standard : kind == "areaStacked" ? LineGrouping.Stacked : LineGrouping.PercentStacked;
                _ = area.ShowDropLines();
                return area;
            case "radar" or "radarFilled":
                RadarChartGroup radar = FamilyTestChart.Add(deck, new RadarChartGroup());
                radar.Style = kind == "radar" ? RadarStyle.Marker : RadarStyle.Filled;
                return radar;
            case "bubble":
                BubbleChartGroup bubbles = FamilyTestChart.Add(deck, new BubbleChartGroup(), categories: AxisKind.Value);
                bubbles.ShowNegativeBubbles = true;
                return bubbles;
            case "contour" or "contourLines":
                SurfaceChartGroup surface = FamilyTestChart.Add(deck, new SurfaceChartGroup(is3D: false));
                surface.Wireframe = kind == "contourLines";
                return surface;
            case "scatter":
                return FamilyTestChart.Add(deck, new ScatterChartGroup(), categories: AxisKind.Value);
            case "stock":
                StockChartGroup stock = FamilyTestChart.Add(deck, new StockChartGroup());
                _ = stock.ShowHighLowLines();
                _ = stock.ShowUpDownBars();
                return stock;
            case "pie":
                return FamilyTestChart.AddRound(deck, new PieChartGroup(is3D: false));
            case "doughnut":
                return FamilyTestChart.AddRound(deck, new DoughnutChartGroup());
            default:
                OfPieChartGroup pie = FamilyTestChart.AddRound(deck, new OfPieChartGroup());
                pie.OfPieType = kind == "barOfPie" ? OfPieType.Bar : OfPieType.Pie;
                _ = pie.ShowSeriesLines();
                return pie;
        }
    }
}
