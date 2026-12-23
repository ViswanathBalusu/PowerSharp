// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Charts;

namespace PowerSharp.Rendering.Charts;

/// <summary>Computes quartiles, whiskers and outliers (T17.20.04, spec 17 section 6.11.4).</summary>
internal static class BoxStatisticsCalculator
{
    // How many box heights a value can be away from the box before it is an outlier.
    private const double WhiskerReach = 1.5;

    internal static BoxStatistics Compute(ReadOnlySpan<double> values, QuartileMethod method)
    {
        if (method is not (QuartileMethod.Exclusive or QuartileMethod.Inclusive))
        {
            throw new ArgumentOutOfRangeException(nameof(method), method, "The value is not a member of QuartileMethod.");
        }

        double[] sorted = new double[values.Length];
        int n = 0;
        double mean = 0;
        foreach (double value in values)
        {
            if (double.IsFinite(value))
            {
                sorted[n++] = value;
                mean += (value - mean) / n;
            }
        }

        if (n == 0)
        {
            return new BoxStatistics(0, double.NaN, double.NaN, double.NaN, double.NaN, double.NaN, double.NaN, [], []);
        }

        Array.Resize(ref sorted, n);
        Array.Sort(sorted);
        double lower = Quantile(sorted, 0.25, method);
        double upper = Quantile(sorted, 0.75, method);
        double reach = WhiskerReach * (upper - lower);

        // The values between the quartiles are never outliers, so that there is a first and a last other one.
        int first = Array.FindIndex(sorted, value => value >= lower - reach);
        int last = Array.FindLastIndex(sorted, value => value <= upper + reach);
        (first, last) = first < 0 || last < first ? (0, n - 1) : (first, last);
        var inner = new List<double>();
        var outliers = new List<double>();
        for (int i = 0; i < n; i++)
        {
            if (i < first || i > last)
            {
                outliers.Add(sorted[i]);
            }
            else if (sorted[i] > sorted[first] && sorted[i] < sorted[last])
            {
                inner.Add(sorted[i]);
            }
        }

        return new BoxStatistics(n, sorted[first], lower, Quantile(sorted, 0.5, method), upper, sorted[last], mean, inner.AsReadOnly(), outliers.AsReadOnly());
    }

    // Definitions 6 and 7 of Hyndman and Fan (1996).
    private static double Quantile(double[] sorted, double share, QuartileMethod method)
    {
        double rank = Math.Clamp(method == QuartileMethod.Exclusive ? (sorted.Length + 1) * share : ((sorted.Length - 1) * share) + 1, 1, sorted.Length);
        int whole = (int)rank;
        double fraction = rank - whole;
        return fraction == 0 ? sorted[whole - 1] : sorted[whole - 1] + (fraction * (sorted[whole] - sorted[whole - 1]));
    }
}
