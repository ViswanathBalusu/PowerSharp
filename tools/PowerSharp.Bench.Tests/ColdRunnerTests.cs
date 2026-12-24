// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics;

namespace PowerSharp.Bench.Tests;

[TestClass]
public sealed class ColdRunnerTests
{
    [TestMethod]
    public void Run_StartsTenProcessesAndTimesEachToTheMarker()
    {
        int started = 0;

        IReadOnlyList<ColdSample> samples = ColdRunner.Run(() =>
        {
            started++;
            return new ProcessStartInfo("dotnet", [Path.Combine(AppContext.BaseDirectory, "powersharp-bench.dll"), "marker"]);
        });

        Assert.AreEqual(10, started);
        Assert.HasCount(10, samples);
        Assert.IsTrue(samples.All(sample => sample.StartToMarkerMs > 0 && sample.MarkerText == "1 0"));
        BenchmarkResult result = ColdRunner.Summarize(new BenchmarkDescriptor("a", "c", "S", "i", "h", []), samples, Fake.Environment, default);
        Assert.AreEqual("a.cold", result.Id);
        Assert.AreEqual(1.0, result.MedianMs);
        Assert.AreEqual(10, result.Iterations);
    }

    [TestMethod]
    public void Run_WithoutAMarker_Fails()
    {
        Assert.ThrowsExactly<InvalidOperationException>(() => ColdRunner.Run(() => new ProcessStartInfo("dotnet", ["--version"])));
    }

    [TestMethod]
    public void RunChild_PrintsTimeAndAllocationOfTheFirstRun()
    {
        FakeClock clock = new();
        FakeBenchmark benchmark = new(clock, _ => 1);
        using StringWriter output = new();

        ColdRunner.RunChild(benchmark, output);

        Assert.StartsWith(ColdRunner.Marker + " ", output.ToString());
        Assert.AreEqual(1, benchmark.Runs);
        Assert.AreEqual(1, benchmark.Teardowns);
    }

    [TestMethod]
    public void TraceAndPublish_BuildTheExternalCommands()
    {
        ProcessStartInfo trace = TraceCapture.CreateStartInfo("a.nettrace", ["dotnet", "x.dll"]);

        Assert.AreEqual("dotnet-trace", trace.FileName);
        CollectionAssert.AreEqual(
            new[] { "collect", "--providers", TraceCapture.Providers, "--output", "a.nettrace", "--", "dotnet", "x.dll" },
            trace.ArgumentList.ToArray());
        Assert.Contains("-p:PowerSharpStartupAot=true", StartupPublisher.PublishArguments("linux-x64", nativeAot: true, "out"));
    }
}
