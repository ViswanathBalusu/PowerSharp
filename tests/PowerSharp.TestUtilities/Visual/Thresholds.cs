// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Testing.Visual;

/// <summary>What the comparisons must reach (FR-TST-144, goal G3).</summary>
public sealed record Thresholds
{
    /// <summary>Gets the thresholds from the second milestone on: a median of 0.95 against PowerPoint.</summary>
    public static Thresholds Milestone2 { get; } = new() { TruthMedian = 0.95 };

    /// <summary>Gets the thresholds of version 1.0: a median of 0.97 and a fifth percentile of 0.92 against PowerPoint.</summary>
    public static Thresholds Release { get; } = new() { TruthMedian = 0.97, TruthFifthPercentile = 0.92 };

    /// <summary>Gets the lowest median SSIM of the subset against truth baselines.</summary>
    public required double TruthMedian { get; init; }

    /// <summary>Gets the lowest fifth percentile of the SSIM against truth baselines, or <see langword="null"/> when there is none yet.</summary>
    public double? TruthFifthPercentile { get; init; }

    /// <summary>Gets the lowest SSIM of a page against its regression baseline.</summary>
    public double RegressionSsim { get; init; } = 0.999;

    /// <summary>Gets the largest share of the pixels of a page that may differ from its regression baseline by more than 2/255.</summary>
    public double RegressionShareAbove2 { get; init; } = 0.001;

    /// <summary>Gets the median: the mean of the two middle values when their number is even.</summary>
    /// <param name="values">The values, at least one.</param>
    /// <returns>The median.</returns>
    public static double Median(IEnumerable<double> values)
    {
        double[] sorted = [.. values.Order()];
        ArgumentOutOfRangeException.ThrowIfZero(sorted.Length, nameof(values));
        return (sorted[(sorted.Length - 1) / 2] + sorted[sorted.Length / 2]) / 2;
    }

    /// <summary>Gets the fifth percentile by the nearest-rank method: the smallest value that at least 5% of the values do not exceed.</summary>
    /// <param name="values">The values, at least one.</param>
    /// <returns>The percentile.</returns>
    public static double FifthPercentile(IEnumerable<double> values)
    {
        double[] sorted = [.. values.Order()];
        ArgumentOutOfRangeException.ThrowIfZero(sorted.Length, nameof(values));
        return sorted[((sorted.Length + 19) / 20) - 1];
    }
}
