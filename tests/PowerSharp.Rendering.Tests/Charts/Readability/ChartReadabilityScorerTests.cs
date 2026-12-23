// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Charts;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Charts;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Charts.Readability;

/// <summary>The scorer of the recommender (T17.32.05).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHR-201")]
public sealed class ChartReadabilityScorerTests
{
    private static readonly Size2D s_bounds = new(Length.FromPoints(400), Length.FromPoints(320));

    private static ChartDataShape CreateShape(int categories = 14)
    {
        return ChartDataShape.FromValues([.. Enumerable.Range(1, categories).Select(static i => "Department with number " + i)], [[.. Enumerable.Range(1, categories).Select(static i => (double?)(i * 7))]]);
    }

    [TestMethod]
    public void LongNames_AreMoreReadableBesideBars()
    {
        using var deck = new ChartTestDeck();
        var scorer = new ChartReadabilityScorer(deck.Fonts);
        ChartDataShape shape = CreateShape();

        double columns = scorer.Score(new ChartSpec { Type = ChartType.ClusteredColumn, Data = shape.Data }, s_bounds);
        double bars = scorer.Score(new ChartSpec { Type = ChartType.ClusteredBar, Data = shape.Data }, s_bounds);
        IReadOnlyList<ChartRecommendation> ranked = ChartRecommender.Recommend(shape, new ChartRecommendationOptions { Readability = scorer, TargetBounds = s_bounds, MaxResults = 50 });

        Assert.IsGreaterThan(columns, bars);
        ChartType[] types = [.. ranked.Select(static item => item.Type)];
        Assert.IsGreaterThanOrEqualTo(0, Array.IndexOf(types, ChartType.ClusteredBar));
        Assert.IsLessThan(Array.IndexOf(types, ChartType.ClusteredColumn) is >= 0 and var at ? at : types.Length, Array.IndexOf(types, ChartType.ClusteredBar));
    }

    [TestMethod]
    public void Scores_AreFrom0To1()
    {
        using var deck = new ChartTestDeck();
        var scorer = new ChartReadabilityScorer(deck.Fonts);
        ChartSpecData data = CreateShape(4).Data!;

        foreach (ChartType type in Enum.GetValues<ChartType>().Where(static type => type != ChartType.Unknown))
        {
            double score = scorer.Score(new ChartSpec { Type = type, Data = data }, s_bounds);
            Assert.IsTrue(score is >= 0 and <= 1, type.ToString());
        }

        Assert.AreEqual(0, scorer.Score(new ChartSpec { Type = ChartType.ScatterWithMarkers, Data = data }, s_bounds), "There are no X values.");
        Assert.AreEqual(0, scorer.Score(new ChartSpec { Type = ChartType.Pie, Data = data }, default));
        Assert.AreEqual(1, scorer.Score(new ChartSpec { Type = ChartType.Pie }, s_bounds));
    }

    [TestMethod]
    public void Scoring_LeavesThePresentationAsItIs()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns();
        long version = deck.Presentation.Version;

        _ = ChartRecommender.Recommend(ChartDataShape.FromChart(chart), new ChartRecommendationOptions { Readability = new ChartReadabilityScorer(deck.Fonts), TargetBounds = s_bounds });

        Assert.AreEqual(version, deck.Presentation.Version);
        Assert.HasCount(1, deck.Slide.Shapes.Shapes.OfType<ChartFrame>());
    }

    [TestMethod]
    public void Services_HaveTheScorer()
    {
        using var deck = new ChartTestDeck();

        Assert.IsInstanceOfType<ChartReadabilityScorer>(RenderingLayoutServices.Default.ChartReadability);
        Assert.IsInstanceOfType<ChartReadabilityScorer>(RenderingLayoutServices.Create(deck.Fonts).ChartReadability);
    }
}
