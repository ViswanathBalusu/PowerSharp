// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Charts;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Tests.Charts;

[TestClass]
public sealed class ChartRecommenderTests
{
    private static string Ranking(ChartDataShape shape, ChartRecommendationOptions? options = null)
    {
        return string.Join(" ", ChartRecommender.Recommend(shape, options).Select(static item => item.Type + ":" + item.Score.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)));
    }

    [TestMethod]
    public void EveryRowOfTheRuleTable()
    {
        ChartDataShape empty = new() { SeriesCount = 1, PointCount = 3 };
        ChartDataShape texts = empty with { CategoryKind = ChartCategoryKind.Text, AverageLabelCharacters = 4 };
        Assert.AreEqual("Treemap:0.9 Sunburst:0.8", Ranking(empty with { HierarchyDepth = 2 }));
        Assert.AreEqual("Histogram:0.9 BoxAndWhisker:0.7", Ranking(empty with { IsDistribution = true }));
        Assert.AreEqual("Bubble:0.95", Ranking(empty with { HasXYPairs = true, HasSizes = true }));
        Assert.AreEqual("ScatterWithMarkers:0.9", Ranking(empty with { HasXYPairs = true }));
        Assert.AreEqual("ScatterWithMarkers:0.9 ScatterWithStraightLines:0.7", Ranking(empty with { HasXYPairs = true, IsXSorted = true }));
        Assert.AreEqual("Line:0.9 Area:0.6", Ranking(empty with { CategoryKind = ChartCategoryKind.Date, PointCount = 7 }));
        Assert.AreEqual("", Ranking(empty with { CategoryKind = ChartCategoryKind.Date, PointCount = 6 }));
        Assert.AreEqual("Pie:0.8 Doughnut:0.7", Ranking(empty with { IsPartToWhole = true, PointCount = 7 }));
        Assert.AreEqual("StackedColumn:0.8 PercentStackedColumn:0.7", Ranking(empty with { IsPartToWhole = true, SeriesCount = 3 }));
        Assert.AreEqual("ClusteredBar:0.85", Ranking(texts with { AverageLabelCharacters = 16 }));
        Assert.AreEqual("ClusteredColumn:0.85 ClusteredBar:0.7", Ranking(texts));
        Assert.AreEqual("Waterfall:0.9 ClusteredColumn:0.85 ClusteredBar:0.7", Ranking(texts with { IsCumulative = true }));
        Assert.AreEqual("ClusteredColumn:0.85 Funnel:0.8 ClusteredBar:0.7", Ranking(texts with { IsDecreasingStages = true }));
        Assert.AreEqual("Combination:0.6", Ranking(empty with { SeriesCount = 2, MagnitudeRatio = 101 }));
    }

    [TestMethod]
    public void TiesFollowTheTypeOrderAndTheCountIsLimited()
    {
        // Pie at 0.8 and ScatterWithMarkers tie with nothing; Line and ScatterWithMarkers both score 0.9 and Line is the earlier type.
        ChartDataShape shape = new() { SeriesCount = 1, PointCount = 8, CategoryKind = ChartCategoryKind.Date, HasXYPairs = true };
        Assert.AreEqual("Line:0.9 ScatterWithMarkers:0.9 Area:0.6", Ranking(shape));
        Assert.AreEqual("Line:0.9", Ranking(shape, new ChartRecommendationOptions { MaxResults = 1 }));
    }

    [TestMethod]
    public void AScorerWeighsTheCandidates()
    {
        var shape = ChartDataShape.FromValues(["a", "b"], [[1, 2]]);
        var scorer = new BarsWin();
        Assert.AreEqual("ClusteredBar:0.7 ClusteredColumn:0.43", Ranking(shape, new ChartRecommendationOptions { Readability = scorer }));
        Assert.AreEqual(2, scorer.Points);
    }

    [TestMethod]
    public void NoThreeDimensionalTypeIsProposed()
    {
        Assert.IsFalse(ChartRecommendationTypes().Any(static type => ChartTypes.GetTraits(type).Is3D));
    }

    private static System.Collections.Generic.IEnumerable<ChartType> ChartRecommendationTypes()
    {
        return ChartRecommendationRules.Table.SelectMany(static rule => rule.Candidates).Select(static candidate => candidate.Type).Where(static type => type != ChartType.Combination);
    }

    private sealed class BarsWin : IChartReadabilityScorer
    {
        public int Points { get; private set; }

        public double Score(ChartSpec candidate, Size2D bounds)
        {
            Points = candidate.Data!.Series[0].Values!.Count;
            return candidate.Type == ChartType.ClusteredBar ? 1 : 0.5;
        }
    }
}
