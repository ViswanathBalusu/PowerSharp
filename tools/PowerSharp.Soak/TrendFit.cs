// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Soak;

/// <summary>What the process holds at a time.</summary>
/// <param name="Elapsed">The time since the start.</param>
/// <param name="WorkingSet">The working set in bytes.</param>
/// <param name="ManagedHeap">The bytes on the managed heap.</param>
/// <param name="Handles">The open handles, or the open file descriptors on Linux and macOS.</param>
/// <param name="Threads">The threads.</param>
/// <param name="Rounds">The decks that were finished.</param>
internal sealed record SoakSample(TimeSpan Elapsed, long WorkingSet, long ManagedHeap, int Handles, int Threads, long Rounds);

/// <summary>A line through samples by least squares, over the time after the warm-up.</summary>
/// <param name="Start">The value of the line at the first sample.</param>
/// <param name="End">The value of the line at the last sample.</param>
internal readonly record struct Trend(double Start, double End)
{
    /// <summary>Gets how much the line rises, as a part of its start; negative when it falls.</summary>
    public double Growth => Start == 0 ? (End > 0 ? double.PositiveInfinity : 0) : (End - Start) / Start;

    /// <summary>Gets how much the line rises.</summary>
    public double Rise => End - Start;

    /// <summary>Fits the line.</summary>
    /// <param name="points">At least two points at different times.</param>
    /// <returns>The line between the first and the last time.</returns>
    /// <exception cref="ArgumentException">There are fewer than two times.</exception>
    public static Trend Fit(IReadOnlyList<(double Time, double Value)> points)
    {
        ArgumentNullException.ThrowIfNull(points);
        double first = points.Count == 0 ? 0 : points.Min(static point => point.Time);
        double last = points.Count == 0 ? 0 : points.Max(static point => point.Time);
        if (last <= first)
        {
            throw new ArgumentException("A trend needs samples at two times or more.", nameof(points));
        }

        double meanTime = points.Average(static point => point.Time);
        double meanValue = points.Average(static point => point.Value);
        double covariance = 0;
        double variance = 0;
        foreach ((double time, double value) in points)
        {
            covariance += (time - meanTime) * (value - meanValue);
            variance += (time - meanTime) * (time - meanTime);
        }

        double slope = covariance / variance;
        return new Trend(meanValue + (slope * (first - meanTime)), meanValue + (slope * (last - meanTime)));
    }
}

/// <summary>The judgement of a run (NFR-NFR-150).</summary>
/// <param name="WorkingSet">The trend of the working set.</param>
/// <param name="ManagedHeap">The trend of the managed heap; it is shown and not judged.</param>
/// <param name="Handles">The trend of the handles.</param>
/// <param name="Threads">The trend of the threads.</param>
/// <param name="Problems">What fails the run; empty when it passes.</param>
internal sealed record SoakVerdict(Trend WorkingSet, Trend ManagedHeap, Trend Handles, Trend Threads, IReadOnlyList<string> Problems)
{
    /// <summary>The growth of the working set that is allowed after the warm-up.</summary>
    public const double MaxGrowth = 0.05;

    /// <summary>
    /// The rise of the line of handles and threads that still is flat. The pool of the runtime adds and drops a thread now and then, and one that stays at the edge of the time that is looked at
    /// tilts the line by less than two; a leak of one handle in each round is far above that after minutes.
    /// </summary>
    public const double MaxCountRise = 2;

    /// <summary>The fewest samples after the warm-up that are judged.</summary>
    public const int MinSamples = 10;

    public bool Passed => Problems.Count == 0;

    /// <summary>Judges the samples after the warm-up.</summary>
    public static SoakVerdict Of(IReadOnlyList<SoakSample> samples, TimeSpan warmUp)
    {
        ArgumentNullException.ThrowIfNull(samples);
        SoakSample[] judged = [.. samples.Where(sample => sample.Elapsed >= warmUp)];
        if (judged.Length < MinSamples)
        {
            return new SoakVerdict(default, default, default, default, [FormattableString.Invariant($"Only {judged.Length} samples after the warm-up; {MinSamples} are needed.")]);
        }

        Trend workingSet = Fit(judged, static sample => sample.WorkingSet);
        Trend heap = Fit(judged, static sample => sample.ManagedHeap);
        Trend handles = Fit(judged, static sample => sample.Handles);
        Trend threads = Fit(judged, static sample => sample.Threads);
        List<string> problems = [];
        if (workingSet.Growth > MaxGrowth)
        {
            problems.Add(FormattableString.Invariant($"The working set grew by {workingSet.Growth:P1} after the warm-up; {MaxGrowth:P0} are allowed."));
        }

        if (handles.Rise > MaxCountRise)
        {
            problems.Add(FormattableString.Invariant($"The open handles rose from {handles.Start:F1} to {handles.End:F1}."));
        }

        if (threads.Rise > MaxCountRise)
        {
            problems.Add(FormattableString.Invariant($"The threads rose from {threads.Start:F1} to {threads.End:F1}."));
        }

        if (judged[^1].Rounds <= judged[0].Rounds)
        {
            problems.Add("No deck was finished after the warm-up.");
        }

        return new SoakVerdict(workingSet, heap, handles, threads, problems);
    }

    private static Trend Fit(SoakSample[] samples, Func<SoakSample, double> value)
    {
        return Trend.Fit([.. samples.Select(sample => (sample.Elapsed.TotalSeconds, value(sample)))]);
    }
}
