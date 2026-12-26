// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using PowerSharp.Charts;
using PowerSharp.Testing;
using PowerSharp.Tests.Charts.Data;

namespace PowerSharp.Tests.Charts;

/// <summary>The configurations of the types, the defaults of new charts and their samples (T16.18.03).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHM-231")]
[Requirement("FR-CHM-237")]
public sealed class ChartPresetTests
{
    public static IEnumerable<object[]> Classic => ChartTypes.All.Where(static type => ChartPresets.Find(type) is { Kind: not ChartGroupKind.Extended }).Select(static type => new object[] { type });

    [TestMethod]
    [DynamicData(nameof(Classic))]
    public void NewChart_HasItsType_AlsoAfterASave(ChartType type)
    {
        Chart chart = DataCharts.New(type);
        NewChartData sample = ChartSampleData.Get(type);
        Assert.AreEqual(type, chart.Type);
        Assert.HasCount(sample.Series.Count, chart.Series);
        Assert.IsNotNull(chart.Data.GetDataRange());

        Chart again = DataCharts.Reload(chart);

        Assert.AreEqual(type, again.Type);
        Assert.AreEqual((DataCharts.Refs(chart), DataCharts.Values(chart)), (DataCharts.Refs(again), DataCharts.Values(again)));
        for (int index = 0; index < sample.Series.Count; index++)
        {
            Assert.AreEqual(sample.Series[index].Name, again.Series[index].Name.PlainText);
            CollectionAssert.AreEqual(sample.Series[index].Values.ToArray(), Enumerable.Range(0, again.Series[index].Values.PointCount).Select(point => (double?)again.Series[index].Values[point].Number).ToArray());
        }

        // Spec 16 section 6.8.
        Assert.IsTrue(again.Title is { Text: null } or { Text.Kind: ChartTextKind.None });
        Assert.AreEqual(sample.Series.Count > 1 || ChartTypes.GetTraits(type).Family is ChartFamily.Pie or ChartFamily.Doughnut ? LegendPosition.Bottom : null, again.Legend?.Position);
        Assert.AreEqual((false, BlanksDisplay.Gap), (again.RoundedCorners, again.DisplayBlanksAs));
        Assert.AreEqual(ChartTypes.GetTraits(type).HasAxes, again.PlotArea.Axes.Any(static axis => axis is { Kind: AxisKind.Value, MajorGridlines: not null }));
        Assert.AreEqual(again.PlotArea.Axes.Count, again.PlotArea.Axes.Select(static axis => axis.Id).Distinct().Count());
    }

    [TestMethod]
    [DataRow(ChartType.ClusteredColumn, "Category Bottom, Value Left")]
    [DataRow(ChartType.ClusteredBar, "Category Left, Value Bottom")]
    [DataRow(ChartType.Column3D, "Category Bottom, Value Left, Series Bottom")]
    [DataRow(ChartType.Area3D, "Category Bottom, Value Left, Series Bottom")]
    [DataRow(ChartType.StackedArea3D, "Category Bottom, Value Left")]
    [DataRow(ChartType.Contour, "Category Bottom, Value Left, Series Bottom")]
    [DataRow(ChartType.ScatterWithMarkers, "Value Bottom, Value Left")]
    [DataRow(ChartType.HighLowClose, "Date Bottom, Value Left")]
    [DataRow(ChartType.VolumeHighLowClose, "Date Bottom, Value Left, Date Bottom deleted, Value Right")]
    [DataRow(ChartType.Doughnut, "")]
    public void Axes_OfAType(ChartType type, string expected)
    {
        Assert.AreEqual(expected, string.Join(", ", DataCharts.New(type).PlotArea.Axes.Select(static axis => axis.Kind + " " + axis.Position + (axis.IsDeleted ? " deleted" : ""))));
    }

    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    [Requirement("FR-CHM-230")]
    public void AddChart_EveryType_DeclaresThatThereAreNoTickMarks()
    {
        foreach (ChartType type in ChartTypes.All.Where(static type => type < ChartType.Combination))
        {
            Chart chart = DataCharts.New(type);

            foreach (Chart read in new[] { chart, DataCharts.Reload(chart) })
            {
                Assert.AreEqual(ChartTypes.GetTraits(type).HasAxes, read.PlotArea.Axes.Count > 0, type.ToString());
                Assert.IsTrue(read.PlotArea.Axes.All(static axis => axis is { MajorTickMark: TickMark.None, MinorTickMark: TickMark.None }), type.ToString());
            }

            if (chart.Kind == ChartKind.Classic)
            {
                string written = PowerSharp.Tests.Formats.Pptx.Charts.ChartWriting.Write(chart);
                Assert.AreEqual(chart.PlotArea.Axes.Count, written.Split("<c:majorTickMark val=\"none\"").Length - 1, type.ToString());
                Assert.AreEqual(chart.PlotArea.Axes.Count, written.Split("<c:minorTickMark val=\"none\"").Length - 1, type.ToString());
            }
        }
    }

    [TestMethod]
    [DataRow(TickMark.None)]
    [DataRow(TickMark.Outside)]
    public void SecondaryAxis_New_HasTheTickMarksOfThePrimaryOne(TickMark ticks)
    {
        Chart chart = DataCharts.New(ChartType.ClusteredColumn);
        chart.PlotArea.Axes.Single(static axis => axis.Kind == AxisKind.Value).MajorTickMark = ticks;

        chart.Series[1].SetAxisGroup(AxisGroup.Secondary);

        ChartAxis secondary = chart.PlotArea.Axes.Last(static axis => axis.Kind == AxisKind.Value);
        Assert.AreEqual((AxisPosition.Right, ticks, TickMark.None), (secondary.Position, secondary.MajorTickMark, secondary.MinorTickMark));
    }

    // PowerPoint takes a missing c:rAngAx as 1, which draws a contour from the side, and gives all bands of a surface the format of its first series.
    [TestMethod]
    [DataRow(ChartType.Contour, true)]
    [DataRow(ChartType.WireframeContour, true)]
    [DataRow(ChartType.Surface3D, false)]
    public void Surface_New_LeavesTheColorsToItsBands(ChartType type, bool isFromAbove)
    {
        Chart chart = DataCharts.Reload(DataCharts.New(type));

        Assert.IsTrue(!isFromAbove || chart.View3D is { RotationX: 90, RightAngleAxes: false });
        Assert.IsTrue(chart.Series.All(static series => series.Format.Fill is null && series.Format.Line is null));
    }

    [TestMethod]
    public void Settings_OfTheTable()
    {
        Assert.AreEqual((219, -27), Bar(ChartType.ClusteredColumn));
        Assert.AreEqual((219, 100), Bar(ChartType.PercentStackedBar));
        Assert.AreEqual(50, ((DoughnutChartGroup)DataCharts.New(ChartType.Doughnut).PlotArea.Groups[0]).HoleSize);
        Assert.IsTrue(DataCharts.New(ChartType.Pie).PlotArea.Groups[0].VaryColors);
        View3D view = DataCharts.New(ChartType.WireframeContour).View3D;
        Assert.AreEqual((90, 0, 0), ((int)view.RotationX!, (int)view.RotationY!, (int)view.Perspective!));
        var stock = (StockChartGroup)DataCharts.New(ChartType.OpenHighLowClose).PlotArea.Groups[0];
        Assert.IsTrue(stock.HighLowLines is not null && stock.UpDownBars is not null);
        CollectionAssert.AreEqual(
            new[] { ChartGroupKind.Bar, ChartGroupKind.Stock }, DataCharts.New(ChartType.VolumeOpenHighLowClose).PlotArea.Groups.Select(static group => group.Kind).ToArray());

        static (int?, int?) Bar(ChartType type)
        {
            var bar = (BarChartGroup)DataCharts.New(type).PlotArea.Groups[0];
            return (bar.GapWidth, bar.Overlap);
        }
    }

    [TestMethod]
    [Requirement("SR-CHM-031")]
    public void Bubbles3D_AreAFlagOfTheSeries_BecausePowerPointOpensNoOtherFile()
    {
        Chart chart = DataCharts.New(ChartType.Bubble);
        ((BubbleChartGroup)chart.PlotArea.Groups[0]).Bubble3D = true;

        foreach (Chart bubbles in new[] { chart, DataCharts.New(ChartType.BubbleWith3D) })
        {
            string written = PowerSharp.Tests.Formats.Pptx.Charts.ChartWriting.Write(bubbles);
            Assert.AreEqual(1, written.Split("<c:bubble3D val=\"1\"").Length - 1);
            Assert.IsLessThan(written.IndexOf("</c:ser>", System.StringComparison.Ordinal), written.IndexOf("<c:bubble3D", System.StringComparison.Ordinal));
            Assert.AreEqual(ChartType.BubbleWith3D, DataCharts.Reload(bubbles).Type);
        }
    }

    [TestMethod]
    public void EverySample_FitsItsType()
    {
        foreach (ChartType type in ChartTypes.All.Where(static type => type < ChartType.Combination))
        {
            NewChartData sample = ChartSampleData.Get(type);
            ChartTypeTraits traits = ChartTypes.GetTraits(type);
            Assert.IsTrue(sample.Series.Count >= traits.MinSeries && sample.Series.Count <= traits.MaxSeries, type.ToString());
            int points = sample.Series[0].Values.Count;
            Assert.IsTrue(sample.Series.All(series => series.Values.Count == points && (series.Sizes is null || series.Sizes.Count == points)), type.ToString());
            Assert.AreEqual(traits.UsesBubbleSizes, sample.Series[0].Sizes is not null);
            Assert.AreEqual(traits.UsesXValues, sample.XValues?.Count == points);
            Assert.AreEqual(traits.UsesCategories, sample.Levels?.All(level => level.Count == points) ?? sample.Dates?.Count == points);
        }

        // The high price is the largest and the low one the smallest of a day.
        IReadOnlyList<NewChartSeries> prices = ChartSampleData.Get(ChartType.OpenHighLowClose).Series;
        for (int day = 0; day < prices[0].Values.Count; day++)
        {
            Assert.AreEqual((prices.Max(series => series.Values[day]), prices.Min(series => series.Values[day])), (prices[1].Values[day], prices[2].Values[day]));
        }
    }
}
