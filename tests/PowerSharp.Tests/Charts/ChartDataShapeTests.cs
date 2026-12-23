// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Charts;
using PowerSharp.Tests.Charts.Data;

namespace PowerSharp.Tests.Charts;

[TestClass]
public sealed class ChartDataShapeTests
{
    [TestMethod]
    public void FromValues()
    {
        var shape = ChartDataShape.FromValues(["2026-01-01", "2026-02-01"], [[-1, 2], [300, 500]], isCumulative: true);
        Assert.AreEqual((2, 2, ChartCategoryKind.Date, true, 1), (shape.SeriesCount, shape.PointCount, shape.CategoryKind, shape.HasNegativeValues, shape.HierarchyDepth));
        Assert.AreEqual((-1.0, 500.0, 250.0), (shape.Minimum, shape.Maximum, shape.MagnitudeRatio));
        Assert.IsTrue(shape.IsCumulative);
        Assert.IsFalse(shape.IsPartToWhole);
    }

    [TestMethod]
    public void SharesStagesDistributionsAndNumbers()
    {
        Assert.IsTrue(ChartDataShape.FromValues(["a", "b"], [[40, 60]]).IsPartToWhole);
        Assert.IsTrue(ChartDataShape.FromValues(["a", "b"], [[0.25, 0.5], [0.75, 0.5]]).IsPartToWhole);
        Assert.IsFalse(ChartDataShape.FromValues(["a", "b"], [[40, 61]]).IsPartToWhole);
        Assert.IsTrue(ChartDataShape.FromValues(["seen", "tried", "bought"], [[9, 5, 2]]).IsDecreasingStages);
        var distribution = ChartDataShape.FromValues(null, [new double?[21]]);
        Assert.IsFalse(distribution.IsDistribution, "Blanks are not values.");
        double?[] values = new double?[21];
        System.Array.Fill(values, 3);
        Assert.IsTrue(ChartDataShape.FromValues(null, [values]).IsDistribution);
        var xy = ChartDataShape.FromValues(["1", "2.5"], [[1, 2]]);
        Assert.AreEqual((ChartCategoryKind.Number, true, true), (xy.CategoryKind, xy.HasXYPairs, xy.IsXSorted));
    }

    [TestMethod]
    public void FromCsvAndFromChart()
    {
        var csv = ChartDataShape.FromCsv("q,a\nSouthern region,1\nNorthern region,2");
        Assert.AreEqual((ChartCategoryKind.Text, 15.0), (csv.CategoryKind, csv.AverageLabelCharacters));
        _ = Assert.Throws<System.ArgumentException>(static () => ChartDataShape.FromCsv("q,a\nx,many"));
        var chart = ChartDataShape.FromChart(DataCharts.New(ChartType.Bubble));
        Assert.AreEqual((true, true, DataCharts.New(ChartType.Bubble).Series.Count), (chart.HasXYPairs, chart.HasSizes, chart.SeriesCount));
    }
}
