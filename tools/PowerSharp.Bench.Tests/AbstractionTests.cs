// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Bench.Tests;

[TestClass]
public sealed class AbstractionTests
{
    [TestMethod]
    public void ABenchmarkRunsThroughTheAbstraction()
    {
        FakeClock clock = new();
        IBenchmarkRunner[] runners = [new BenchmarkRunner(new RunnerOptions { Clock = clock }, () => Fake.Environment)];
        IBenchmark benchmark = new FakeBenchmark(clock, _ => 100);

        BenchmarkResult result = runners[0].Run(benchmark);

        Assert.AreEqual("fake.one", result.Id);
        Assert.AreEqual(100.0, result.MedianMs, 1e-9);
    }
}
