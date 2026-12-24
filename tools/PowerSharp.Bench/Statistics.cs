// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Bench;

/// <summary>The statistics of spec 35 sections 6.1 and 6.2.</summary>
public static class Statistics
{
    public const int Resamples = 2000;

    public const ulong BootstrapSeed = 0x5053_4245_4E43_4831;

    public static double Median(IReadOnlyCollection<double> values)
    {
        return Percentile(values, 0.5);
    }

    /// <summary>The percentile with linear interpolation between the two nearest ranks.</summary>
    public static double Percentile(IReadOnlyCollection<double> values, double fraction)
    {
        double[] sorted = Sorted(values);
        return PercentileOfSorted(sorted, fraction);
    }

    /// <summary>The sample standard deviation divided by the mean; 0 for fewer than two values or a mean of 0.</summary>
    public static double CoefficientOfVariation(IReadOnlyCollection<double> values)
    {
        ArgumentNullException.ThrowIfNull(values);
        if (values.Count < 2)
        {
            return 0;
        }

        double mean = values.Average();
        if (mean == 0)
        {
            return 0;
        }

        double squares = values.Sum(value => (value - mean) * (value - mean));
        return Math.Sqrt(squares / (values.Count - 1)) / mean;
    }

    /// <summary>
    /// The 95% confidence interval of median(candidate) / median(baseline), by bootstrap with a fixed seed: the same samples always give
    /// the same interval.
    /// </summary>
    public static (double Lower, double Upper) BootstrapRatioInterval(IReadOnlyList<double> baseline, IReadOnlyList<double> candidate)
    {
        ArgumentNullException.ThrowIfNull(baseline);
        ArgumentNullException.ThrowIfNull(candidate);
        ArgumentOutOfRangeException.ThrowIfZero(baseline.Count);
        ArgumentOutOfRangeException.ThrowIfZero(candidate.Count);
        ulong state = BootstrapSeed;
        double[] ratios = new double[Resamples];
        double[] first = new double[baseline.Count];
        double[] second = new double[candidate.Count];
        for (int i = 0; i < Resamples; i++)
        {
            Resample(baseline, first, ref state);
            Resample(candidate, second, ref state);
            ratios[i] = PercentileOfSorted(second, 0.5) / PercentileOfSorted(first, 0.5);
        }

        Array.Sort(ratios);
        return (PercentileOfSorted(ratios, 0.025), PercentileOfSorted(ratios, 0.975));
    }

    private static void Resample(IReadOnlyList<double> source, double[] target, ref ulong state)
    {
        for (int i = 0; i < target.Length; i++)
        {
            target[i] = source[(int)(Next(ref state) % (ulong)source.Count)];
        }

        Array.Sort(target);
    }

    // SplitMix64: the sequence is part of the contract, so it does not depend on the runtime's Random.
    private static ulong Next(ref ulong state)
    {
        ulong value = state += 0x9E37_79B9_7F4A_7C15;
        value = (value ^ (value >> 30)) * 0xBF58_476D_1CE4_E5B9;
        value = (value ^ (value >> 27)) * 0x94D0_49BB_1331_11EB;
        return value ^ (value >> 31);
    }

    private static double[] Sorted(IReadOnlyCollection<double> values)
    {
        ArgumentNullException.ThrowIfNull(values);
        ArgumentOutOfRangeException.ThrowIfZero(values.Count);
        double[] sorted = [.. values];
        Array.Sort(sorted);
        return sorted;
    }

    private static double PercentileOfSorted(double[] sorted, double fraction)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(fraction);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(fraction, 1);
        double rank = fraction * (sorted.Length - 1);
        int low = (int)rank;
        int high = Math.Min(low + 1, sorted.Length - 1);
        return sorted[low] + ((sorted[high] - sorted[low]) * (rank - low));
    }
}
