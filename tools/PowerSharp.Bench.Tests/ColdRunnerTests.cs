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

    /// <summary>A server waits for more input after its answer; it ends when its input is closed.</summary>
    [TestMethod]
    [OSCondition(ConditionMode.Exclude, OperatingSystems.Windows)]
    public void Run_WithInput_StopsAtTheAnswerAndClosesTheInput()
    {
        IReadOnlyList<ColdSample> samples = ColdRunner.Run(
            () => new ProcessStartInfo("sh", ["-c", "echo log; read line; echo \"{got $line}\"; cat > /dev/null"]), stop: new ColdStop("{", "question\n"));

        Assert.HasCount(10, samples);
        Assert.IsTrue(samples.All(static sample => sample.MarkerText == "got question}"));
    }

    [TestMethod]
    [OSCondition(ConditionMode.Exclude, OperatingSystems.Windows)]
    public void Run_AtExit_TimesTheWholeProcess()
    {
        IReadOnlyList<ColdSample> samples = ColdRunner.Run(() => new ProcessStartInfo("sh", ["-c", "echo out; sleep 0.05"]), stop: ColdStop.AtExit);

        Assert.IsTrue(samples.All(static sample => sample.StartToMarkerMs >= 50));
        Assert.ThrowsExactly<InvalidOperationException>(() => ColdRunner.Run(() => new ProcessStartInfo("sh", ["-c", "exit 3"]), stop: ColdStop.AtExit));
    }

    [TestMethod]
    public void Publish_BuildsTheExternalCommand()
    {
        IReadOnlyList<string> arguments = StartupPublisher.PublishArguments(StartupPublisher.Project, "linux-x64", nativeAot: true, "out");

        Assert.Contains("-p:PowerSharpStartupAot=true", arguments);
        Assert.Contains("-p:PowerSharpSampleAot=true", arguments);
    }

    [TestMethod]
    public void StartupScenarios_MeasureEveryStartupBudget()
    {
        string[] budgets = [.. StartupPublisher.Scenarios.SelectMany(static scenario => scenario.Budgets).Distinct()];

        CollectionAssert.AreEqual(new[] { "NFR-NFR-130", "NFR-NFR-131", "NFR-NFR-132", "NFR-NFR-133" }, budgets);
        Assert.HasCount(StartupPublisher.Scenarios.Count, StartupPublisher.Scenarios.Select(static scenario => scenario.Id).Distinct());
    }

    [TestMethod]
    public void StartupResult_HasTheTimeFromTheStartOfTheProcess()
    {
        BenchmarkDescriptor scenario = StartupPublisher.Scenarios.Single(static scenario => scenario.Id == "startup.discover.aot");
        ColdSample[] samples = [.. Enumerable.Range(1, 11).Select(static ms => new ColdSample(ms, "an answer"))];

        BenchmarkResult result = StartupPublisher.Summarize(scenario, samples);

        Assert.AreEqual("startup.discover.aot", result.Id);
        Assert.AreEqual(6.0, result.MedianMs);
        Assert.AreEqual("NFR-NFR-132", result.Budgets.Single());
        Assert.IsTrue(result.Environment.NativeAot);
    }
}
