// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics;
using System.Globalization;

namespace PowerSharp.Bench;

/// <summary>One cold sample: from process start to the marker line, and what the child printed after the marker.</summary>
public readonly record struct ColdSample(double StartToMarkerMs, string MarkerText);

/// <summary>
/// Fresh-process measurements (FR-NFR-003, FR-NFR-026): each sample starts the program anew and reads its standard output until a line
/// begins with the marker.
/// </summary>
public static class ColdRunner
{
    /// <summary>The line a child prints when it reached the point that is timed.</summary>
    public const string Marker = "POWERSHARP-MARK";

    public const int MinSamples = 10;

    public static IReadOnlyList<ColdSample> Run(Func<ProcessStartInfo> start, int samples = MinSamples, TimeSpan? timeout = null)
    {
        ArgumentNullException.ThrowIfNull(start);
        ArgumentOutOfRangeException.ThrowIfLessThan(samples, MinSamples);
        TimeSpan limit = timeout ?? TimeSpan.FromMinutes(1);
        List<ColdSample> results = [];
        for (int i = 0; i < samples; i++)
        {
            results.Add(Sample(start(), limit));
        }

        return results;
    }

    /// <summary>The cold result of a benchmark: each child prints its own time and allocation of the first run after the marker.</summary>
    public static BenchmarkResult Summarize(BenchmarkDescriptor descriptor, IReadOnlyList<ColdSample> samples, EnvironmentProbeResult environment, DateTimeOffset timestamp)
    {
        ArgumentNullException.ThrowIfNull(descriptor);
        ArgumentNullException.ThrowIfNull(samples);
        ArgumentNullException.ThrowIfNull(environment);
        List<double> times = [];
        List<double> allocations = [];
        foreach (ColdSample sample in samples)
        {
            string[] parts = sample.MarkerText.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            times.Add(double.Parse(parts[0], CultureInfo.InvariantCulture));
            allocations.Add(long.Parse(parts[1], CultureInfo.InvariantCulture));
        }

        return new BenchmarkResult(
            descriptor.Id + ".cold", descriptor.Budgets, descriptor.Category, descriptor.SizeClass, descriptor.InputId, descriptor.InputSha256,
            environment.Environment, Statistics.Median(times), Statistics.Percentile(times, 0.95), times.Min(), times.Count,
            (long)Statistics.Median(allocations), 0, 0, 0, 0, 0, descriptor.Backend, environment.CommitSha, timestamp)
        {
            SampleMs = times,
        };
    }

    /// <summary>What a child does: set up, time the first run, and print the marker line.</summary>
    public static void RunChild(IBenchmark benchmark, TextWriter output)
    {
        ArgumentNullException.ThrowIfNull(benchmark);
        ArgumentNullException.ThrowIfNull(output);
        benchmark.Setup(1);
        benchmark.IterationSetup(0);
        long bytes = GC.GetAllocatedBytesForCurrentThread();
        long start = Stopwatch.GetTimestamp();
        benchmark.Run(0);
        double elapsed = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        bytes = GC.GetAllocatedBytesForCurrentThread() - bytes;
        output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{Marker} {elapsed:R} {bytes}"));
        output.Flush();
        benchmark.IterationTeardown(0);
        benchmark.Teardown();
    }

    private static ColdSample Sample(ProcessStartInfo info, TimeSpan timeout)
    {
        info.RedirectStandardOutput = true;
        info.UseShellExecute = false;
        long start = Stopwatch.GetTimestamp();
        using Process process = Process.Start(info) ?? throw new InvalidOperationException($"'{info.FileName}' did not start.");
        using Timer watchdog = new(_ => process.Kill(entireProcessTree: true), null, timeout, Timeout.InfiniteTimeSpan);
        ColdSample? sample = null;
        while (process.StandardOutput.ReadLine() is { } line)
        {
            if (sample is null && line.StartsWith(Marker, StringComparison.Ordinal))
            {
                sample = new ColdSample(Stopwatch.GetElapsedTime(start).TotalMilliseconds, line[Marker.Length..].Trim());
            }
        }

        process.WaitForExit();
        if (process.ExitCode != 0 || sample is null)
        {
            throw new InvalidOperationException($"'{info.FileName}' ended with exit code {process.ExitCode.ToString(CultureInfo.InvariantCulture)} {(sample is null ? "without" : "after")} the marker line.");
        }

        return sample.Value;
    }
}
