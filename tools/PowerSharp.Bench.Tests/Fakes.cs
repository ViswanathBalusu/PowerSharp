// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

global using Microsoft.VisualStudio.TestTools.UnitTesting;

[assembly: Parallelize(Scope = ExecutionScope.ClassLevel)]

namespace PowerSharp.Bench.Tests;

/// <summary>A clock that only the workload advances; one tick is 100 nanoseconds.</summary>
internal sealed class FakeClock : TimeProvider
{
    private long _ticks;

    public override long TimestampFrequency => TimeSpan.TicksPerSecond;

    public override long GetTimestamp()
    {
        return Interlocked.Read(ref _ticks);
    }

    public override DateTimeOffset GetUtcNow()
    {
        return new(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);
    }

    public void Advance(double milliseconds)
    {
        Interlocked.Add(ref _ticks, (long)(milliseconds * TimeSpan.TicksPerMillisecond));
    }
}

/// <summary>A benchmark whose operation takes what the test says; setup takes long and must not be counted.</summary>
internal sealed class FakeBenchmark(FakeClock clock, Func<int, double> milliseconds, string id = "fake.one") : IBenchmark
{
    private int _runs;

    public BenchmarkDescriptor Descriptor { get; init; } = new(id, "fake", "S", "input-1", "aa", ["NFR-NFR-001"]);

    public int Runs => _runs;

    public int Setups { get; private set; }

    public int Teardowns { get; private set; }

    public void Setup(int degreeOfParallelism)
    {
        Setups++;
    }

    public void IterationSetup(int worker)
    {
        clock.Advance(1000);
    }

    public void Run(int worker)
    {
        int run = Interlocked.Increment(ref _runs);
        clock.Advance(milliseconds(run));
    }

    public void IterationTeardown(int worker)
    {
        clock.Advance(1000);
    }

    public void Teardown()
    {
        Teardowns++;
    }
}

internal static class Fake
{
    public static EnvironmentProbeResult Environment { get; } = new(
        new EnvironmentInfo("R2", "cpu", 4, 4, 16, "os", "linux-x64", "10.0.0", "concurrent", false, true, false, false), "abc");

    public static BenchmarkResult Result(string id, IReadOnlyList<double> samples, long allocated = 1000, string hash = "aa")
    {
        return new(
            id, ["NFR-NFR-001"], "load", "S", "input-1", hash, Environment.Environment, Statistics.Median([.. samples]), samples.Max(), samples.Min(),
            samples.Count, allocated, 1, 2, 0, 0, 0, "managed", "abc", new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero))
        {
            SampleMs = samples,
            WarmupIterations = 5,
            WarmupEnd = "stable",
        };
    }

    public static BenchmarkRun Run(params BenchmarkResult[] results)
    {
        return new(BenchmarkRun.CurrentSchemaVersion, results);
    }
}
