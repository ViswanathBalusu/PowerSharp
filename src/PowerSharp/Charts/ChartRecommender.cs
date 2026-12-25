// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Charts;

/// <summary>A chart type that suits some data.</summary>
/// <param name="Type">The type; <see cref="ChartType.Combination"/> is a column and a line chart on two axis groups.</param>
/// <param name="Score">From 0 to 1.</param>
/// <param name="Reasons">Why.</param>
public sealed record ChartRecommendation(ChartType Type, double Score, IReadOnlyList<string> Reasons);

/// <summary>How recommendations are made.</summary>
public sealed record ChartRecommendationOptions
{
    /// <summary>Gets the scorer that weighs the candidates by how readable they are drawn.</summary>
    public IChartReadabilityScorer? Readability { get; init; }

    /// <summary>Gets the size the chart is drawn at; 8 by 4.5 inches when <see langword="null"/>.</summary>
    public Size2D? TargetBounds { get; init; }

    /// <summary>Gets the largest number of recommendations.</summary>
    public int MaxResults { get; init; } = 5;
}

/// <summary>Ranks chart types for data by a fixed table of rules (spec 16 section 6.17). No 3D type is ever proposed.</summary>
public static class ChartRecommender
{
    /// <summary>Ranks the types.</summary>
    /// <param name="shape">The shape of the data.</param>
    /// <param name="options">Options.</param>
    /// <returns>The best first; equal scores are in the order of <see cref="ChartType"/>. Empty when no rule matches.</returns>
    public static IReadOnlyList<ChartRecommendation> Recommend(ChartDataShape shape, ChartRecommendationOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(shape);
        options ??= new ChartRecommendationOptions();
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxResults, nameof(options));
        SortedDictionary<ChartType, (double Score, List<string> Reasons)> found = [];
        foreach (ChartRecommendationRule rule in ChartRecommendationRules.Table)
        {
            if (!rule.Matches(shape))
            {
                continue;
            }

            foreach ((ChartType type, double score) in rule.Candidates)
            {
                (double Score, List<string> Reasons) entry = found.TryGetValue(type, out (double, List<string>) old) ? old : (0, []);
                entry.Reasons.Add(rule.Reason);
                found[type] = (Math.Min(entry.Score + score, 1), entry.Reasons);
            }
        }

        Size2D bounds = options.TargetBounds ?? new Size2D(Length.FromInches(8), Length.FromInches(4.5));
        return [.. found
            .Select(pair => new ChartRecommendation(pair.Key, Weigh(pair.Key, pair.Value.Score, shape, options.Readability, bounds), pair.Value.Reasons))
            .OrderByDescending(static item => item.Score)
            .ThenBy(static item => item.Type)
            .Take(options.MaxResults)];
    }

    private static double Weigh(ChartType type, double score, ChartDataShape shape, IChartReadabilityScorer? scorer, Size2D bounds)
    {
        if (scorer is null)
        {
            return score;
        }

        double readability = scorer.Score(new ChartSpec { Type = type, Data = shape.Data }, bounds);
        return double.IsNaN(readability) ? 0 : score * Math.Clamp(readability, 0, 1);
    }
}
