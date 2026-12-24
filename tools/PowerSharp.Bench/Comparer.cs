// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;

namespace PowerSharp.Bench;

public enum ComparisonVerdict
{
    Unchanged,
    Regression,
    Improvement,

    /// <summary>Only in the candidate, or the input changed (FR-NFR-052): there is nothing to compare with.</summary>
    NewBaseline,

    /// <summary>Only in the baseline.</summary>
    Missing,

    /// <summary>Another machine or RID, another degree of parallelism, or fewer than 15 samples on a side.</summary>
    NotComparable,
}

/// <summary>One benchmark in both runs. Ratios are candidate over baseline.</summary>
public sealed record ComparisonEntry(
    string Id,
    ComparisonVerdict Verdict,
    double TimeRatio,
    double LowerBound,
    double UpperBound,
    long AllocationDelta,
    string Reason);

/// <summary>Compares two runs (FR-NFR-023, TR-NFR-002); entries are in ordinal order of the ID.</summary>
public static class Comparer
{
    public const double DefaultTimeThreshold = 0.10;
    public const double DefaultAllocationThreshold = 0.02;
    public const int MinSamples = 15;

    public static IReadOnlyList<ComparisonEntry> Compare(
        BenchmarkRun baseline,
        BenchmarkRun candidate,
        double timeThreshold = DefaultTimeThreshold,
        double allocationThreshold = DefaultAllocationThreshold)
    {
        ArgumentNullException.ThrowIfNull(baseline);
        ArgumentNullException.ThrowIfNull(candidate);
        var before = baseline.Results.ToDictionary(result => result.Id, StringComparer.Ordinal);
        var after = candidate.Results.ToDictionary(result => result.Id, StringComparer.Ordinal);
        List<ComparisonEntry> entries = [];
        foreach (string id in before.Keys.Union(after.Keys, StringComparer.Ordinal).Order(StringComparer.Ordinal))
        {
            if (!after.TryGetValue(id, out BenchmarkResult? now))
            {
                entries.Add(new ComparisonEntry(id, ComparisonVerdict.Missing, 0, 0, 0, 0, "not in the candidate run"));
            }
            else if (!before.TryGetValue(id, out BenchmarkResult? then))
            {
                entries.Add(new ComparisonEntry(id, ComparisonVerdict.NewBaseline, 0, 0, 0, 0, "not in the baseline run"));
            }
            else
            {
                entries.Add(Judge(then, now, timeThreshold, allocationThreshold));
            }
        }

        return entries;
    }

    public static string ToMarkdown(IReadOnlyList<ComparisonEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        StringBuilder text = new("## Benchmark comparison\n\n| Benchmark | Verdict | Time ratio | 95% interval | Allocated B/op | Reason |\n|---|---|---:|---|---:|---|\n");
        foreach (ComparisonEntry entry in entries)
        {
            text.Append(CultureInfo.InvariantCulture, $"| {entry.Id} | {entry.Verdict} | {entry.TimeRatio:0.###} | {entry.LowerBound:0.###} to {entry.UpperBound:0.###} | {entry.AllocationDelta:+0;-0;0} | {entry.Reason} |\n");
        }

        return text.ToString();
    }

    private static ComparisonEntry Judge(BenchmarkResult then, BenchmarkResult now, double timeThreshold, double allocationThreshold)
    {
        string id = now.Id;
        if (then.InputId != now.InputId || then.InputSha256 != now.InputSha256)
        {
            return new ComparisonEntry(id, ComparisonVerdict.NewBaseline, 0, 0, 0, 0, "the input changed");
        }

        if (then.Environment.Machine != now.Environment.Machine || then.Environment.Rid != now.Environment.Rid
            || then.Backend != now.Backend || then.DegreeOfParallelism != now.DegreeOfParallelism)
        {
            return new ComparisonEntry(id, ComparisonVerdict.NotComparable, 0, 0, 0, 0, "another machine, RID, backend or degree of parallelism");
        }

        // Allocation is deterministic for an input and a runtime, so it is compared as it is (section 6.1).
        long delta = now.AllocatedBytesPerOp - then.AllocatedBytesPerOp;
        bool moreAllocation = delta > then.AllocatedBytesPerOp * allocationThreshold;
        bool lessAllocation = -delta > then.AllocatedBytesPerOp * allocationThreshold;

        if (then.SampleMs.Count < MinSamples || now.SampleMs.Count < MinSamples)
        {
            return moreAllocation
                ? new ComparisonEntry(id, ComparisonVerdict.Regression, 0, 0, 0, delta, "allocations")
                : new ComparisonEntry(id, ComparisonVerdict.NotComparable, 0, 0, 0, delta, "fewer than 15 samples");
        }

        double ratio = Statistics.Median([.. now.SampleMs]) / Statistics.Median([.. then.SampleMs]);
        (double lower, double upper) = Statistics.BootstrapRatioInterval(then.SampleMs, now.SampleMs);
        bool slower = lower > 1 + timeThreshold;
        bool faster = upper < 1 - timeThreshold;
        (ComparisonVerdict verdict, string reason) = (slower, moreAllocation) switch
        {
            (true, true) => (ComparisonVerdict.Regression, "time and allocations"),
            (true, false) => (ComparisonVerdict.Regression, "time"),
            (false, true) => (ComparisonVerdict.Regression, "allocations"),
            _ when faster => (ComparisonVerdict.Improvement, "time"),
            _ when lessAllocation => (ComparisonVerdict.Improvement, "allocations"),
            _ => (ComparisonVerdict.Unchanged, string.Empty),
        };
        return new ComparisonEntry(id, verdict, ratio, lower, upper, delta, reason);
    }
}
