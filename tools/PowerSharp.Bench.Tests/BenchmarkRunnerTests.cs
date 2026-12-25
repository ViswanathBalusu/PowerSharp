// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Bench.Tests;

[TestClass]
public sealed class BenchmarkRunnerTests
{
    private static BenchmarkRunner Runner(FakeClock clock, RunnerOptions? options = null)
    {
        return new((options ?? new RunnerOptions()) with { Clock = clock }, () => Fake.Environment);
    }

    [TestMethod]
    public void Run_SteadyWorkload_WarmsUpFiveSecondsAndTimesOnlyTheOperation()
    {
        FakeClock clock = new();
        FakeBenchmark benchmark = new(clock, _ => 10);

        BenchmarkResult result = Runner(clock).Run(benchmark);

        // 100 ms iterations of 10 ms each: 50 iterations are 5 s, the least warm-up time and also the cap.
        Assert.AreEqual(50, result.WarmupIterations);
        Assert.AreEqual(15, result.Iterations);
        Assert.AreEqual(10.0, result.MedianMs, 1e-9);
        Assert.AreEqual(10.0, result.P95Ms, 1e-9);
        Assert.AreEqual(10.0, result.MinMs, 1e-9);
        Assert.AreEqual((50 + 15) * 10, benchmark.Runs);
        Assert.AreEqual(1, benchmark.Setups);
        Assert.AreEqual(1, benchmark.Teardowns);
    }

    [TestMethod]
    public void Run_SlowOperation_EndsWarmupWhenStableAfterTheMinimumTime()
    {
        FakeClock clock = new();

        BenchmarkResult result = Runner(clock).Run(new FakeBenchmark(clock, _ => 1000));

        Assert.AreEqual("stable", result.WarmupEnd);
        Assert.AreEqual(5, result.WarmupIterations);
        Assert.AreEqual(15, result.Iterations);
    }

    [TestMethod]
    public void Run_SlowStart_DoesNotMeasureTheWarmup()
    {
        FakeClock clock = new();

        // The first eight runs are slow and steady, as code before the last JIT tier is: stable after five, but not yet after five seconds.
        BenchmarkResult result = Runner(clock).Run(new FakeBenchmark(clock, run => run <= 8 ? 400 : 100));

        Assert.AreEqual(100.0, result.MinMs, 1e-9);
        Assert.AreEqual(100.0, result.P95Ms, 1e-9);
        Assert.AreEqual(26, result.WarmupIterations);
    }

    [TestMethod]
    public void Run_UnstableWorkload_StopsAtFiftyWarmupIterations()
    {
        FakeClock clock = new();

        BenchmarkResult result = Runner(clock).Run(new FakeBenchmark(clock, run => run % 2 == 0 ? 200 : 400));

        Assert.AreEqual(50, result.WarmupIterations);
        Assert.AreEqual("max-iterations", result.WarmupEnd);
    }

    [TestMethod]
    public void Run_QuickMode_EndsAnUnstableWarmupAfterFiveSeconds()
    {
        FakeClock clock = new();

        BenchmarkResult result = Runner(clock, BenchmarkCatalog.Quick(new RunnerOptions())).Run(new FakeBenchmark(clock, run => run % 2 == 0 ? 400 : 800));

        Assert.AreEqual("max-time", result.WarmupEnd);
        Assert.AreEqual(9, result.WarmupIterations);
        Assert.AreEqual(15, result.Iterations);
    }

    [TestMethod]
    public void Run_FastOperation_MeasuresAtLeastOneSecond()
    {
        FakeClock clock = new();
        RunnerOptions options = new() { IterationTime = TimeSpan.Zero, MinWarmupTime = TimeSpan.Zero };

        BenchmarkResult result = Runner(clock, options).Run(new FakeBenchmark(clock, _ => 1));

        Assert.AreEqual(1000, result.Iterations);
        Assert.AreEqual(5, result.WarmupIterations);
    }

    [TestMethod]
    public void Run_Parallel_RunsEveryWorkerInEachRound()
    {
        FakeClock clock = new();
        RunnerOptions options = new() { DegreeOfParallelism = 4, IterationTime = TimeSpan.Zero, MinWarmupTime = TimeSpan.Zero, MinMeasureTime = TimeSpan.Zero };
        FakeBenchmark benchmark = new(clock, _ => 5);

        BenchmarkResult result = Runner(clock, options).Run(benchmark);

        Assert.AreEqual(4, result.DegreeOfParallelism);
        Assert.AreEqual((5 + 15) * 4, benchmark.Runs);
        Assert.AreEqual(20.0, result.MedianMs, 1e-9);
    }

    [TestMethod]
    public void Run_FailingWorker_ThrowsAndTearsDown()
    {
        FakeClock clock = new();
        FakeBenchmark benchmark = new(clock, _ => throw new InvalidOperationException("boom"));

        Assert.ThrowsExactly<InvalidOperationException>(() => Runner(clock, new RunnerOptions { DegreeOfParallelism = 2 }).Run(benchmark));
        Assert.AreEqual(1, benchmark.Teardowns);
    }
}
