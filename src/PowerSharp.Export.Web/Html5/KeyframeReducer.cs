// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;

namespace PowerSharp.Export.Web.Html5;

/// <summary>A value of a track: numbers in a form. A browser goes evenly from one value to the next when the form is the same.</summary>
/// <param name="Form">What the numbers are for.</param>
/// <param name="Numbers">The numbers.</param>
internal sealed record TrackValue(string Form, params double[] Numbers)
{
    /// <summary>Tells whether two values are the same.</summary>
    public bool Equals(TrackValue? other)
    {
        return other is not null && Form == other.Form && Numbers.AsSpan().SequenceEqual(other.Numbers);
    }

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Form, StringComparer.Ordinal);
        foreach (double number in Numbers)
        {
            hash.Add(number);
        }

        return hash.ToHashCode();
    }
}

/// <summary>Leaves out the samples that lie on the line between others (T30.15.03, FR-WEB-163): the method of Ramer, Douglas and Peucker over time.</summary>
internal static class KeyframeReducer
{
    /// <summary>Gets the samples that stay.</summary>
    /// <param name="times">The times, which do not fall. Two samples of one time are a jump, and both stay.</param>
    /// <param name="values">The values.</param>
    /// <param name="tolerances">How far each number may be from its line; the last one counts for the numbers after it.</param>
    /// <returns>The indexes, in order, with the first and the last sample.</returns>
    public static IReadOnlyList<int> Reduce(IReadOnlyList<double> times, IReadOnlyList<TrackValue> values, params ReadOnlySpan<double> tolerances)
    {
        ArgumentOutOfRangeException.ThrowIfNotEqual(values.Count, times.Count);
        if (times.Count == 0)
        {
            return [];
        }

        var kept = new SortedSet<int> { 0, times.Count - 1 };
        var open = new Stack<(int First, int Last)>();
        int start = 0;
        for (int i = 1; i < times.Count; i++)
        {
            if (times[i] < times[i - 1])
            {
                throw new ArgumentException("The times fall.", nameof(times));
            }

            // Between two forms, and at a jump, there is no line.
            if (times[i] == times[i - 1] || values[i].Form != values[i - 1].Form)
            {
                _ = kept.Add(i - 1);
                _ = kept.Add(i);
                open.Push((start, i - 1));
                start = i;
            }
        }

        open.Push((start, times.Count - 1));
        while (open.TryPop(out (int First, int Last) part))
        {
            int worst = -1;
            double most = 1;
            for (int i = part.First + 1; i < part.Last; i++)
            {
                double distance = GetDistance(times, values, part.First, part.Last, i, tolerances);
                if (distance > most)
                {
                    (worst, most) = (i, distance);
                }
            }

            if (worst >= 0)
            {
                _ = kept.Add(worst);
                open.Push((part.First, worst));
                open.Push((worst, part.Last));
            }
        }

        return [.. kept];
    }

    // The largest distance of a number from its line, in tolerances.
    private static double GetDistance(IReadOnlyList<double> times, IReadOnlyList<TrackValue> values, int first, int last, int index, ReadOnlySpan<double> tolerances)
    {
        double part = (times[index] - times[first]) / (times[last] - times[first]);
        double[] a = values[first].Numbers;
        double[] b = values[last].Numbers;
        double[] own = values[index].Numbers;
        double most = 0;
        for (int i = 0; i < own.Length; i++)
        {
            double tolerance = tolerances[Math.Min(i, tolerances.Length - 1)];
            most = Math.Max(most, Math.Abs(own[i] - (a[i] + ((b[i] - a[i]) * part))) / tolerance);
        }

        return most;
    }
}
