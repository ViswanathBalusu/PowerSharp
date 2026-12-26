// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Eng.Budgets;
using PowerSharp.Eng.Tests.Support;
using PowerSharp.Eng.Workflows;

namespace PowerSharp.Eng.Tests.Workflows;

/// <summary>The nightly jobs that measure and keep the results (T02.09.02, T02.10.04, T35.09.06): what one of them uploads is what the trend store downloads.</summary>
[TestClass]
public sealed class NightlyTrendJobTests
{
    private static readonly string s_nightly = Read("nightly.yml");

    [TestMethod]
    [DataRow("nightly.yml")]
    [DataRow("perf-nightly.yml")]
    public void Workflow_PassesTheLint(string file)
    {
        Assert.IsEmpty(WorkflowLint.CheckText(".github/workflows/" + file, Read(file)));
    }

    [TestMethod]
    public void TrendStore_WaitsForEveryMeasurement_AndTakesItsArtifact()
    {
        string job = Job("trend-store");

        Assert.Contains("\n    needs: [harness-benchmarks, startup-benchmarks, clean-build, performance]\n", job);
        Assert.Contains("for name in benchmarks-harness benchmarks-startup clean-build benchmarks-r1; do", job);
        Assert.Contains("\n          name: benchmarks-harness\n", Job("harness-benchmarks"));
        Assert.Contains("\n          name: benchmarks-startup\n", Job("startup-benchmarks"));
        Assert.Contains("\n          name: clean-build\n", Job("clean-build"));
        Assert.Contains("\n          name: benchmarks-r1\n", Read("perf-nightly.yml"));
        Assert.Contains("--workflow nightly.yml --branch main ", job);
        Assert.Contains("--branch \"$GITHUB_REF_NAME\"", job);
    }

    [TestMethod]
    [DataRow("harness-benchmarks")]
    [DataRow("startup-benchmarks")]
    [DataRow("clean-build")]
    public void MeasuringJob_NamesItsComputer(string job)
    {
        Assert.Contains("\n      POWERSHARP_BENCH_MACHINE: R2\n", Job(job));
    }

    [TestMethod]
    public void CleanBuild_StopsTheBuildServersAndCleansBeforeTheClock_AndUsesABudgetOfTheFile()
    {
        string job = Job("clean-build");

        Assert.IsLessThan(job.IndexOf("start=$(date", StringComparison.Ordinal), job.IndexOf("dotnet build-server shutdown\n          git clean -xdfq\n", StringComparison.Ordinal));
        Assert.Contains("measure build.clean ", job);
        Assert.Contains(static budget => budget.Id == "build.clean", BuildBudgets.Parse(File.ReadAllText(RepoPaths.Combine("eng", "build-budgets.json"))));
    }

    [TestMethod]
    public void PerformanceWorkflow_IsCalledByTheNight_AndHasNoScheduleOfItsOwn()
    {
        Assert.Contains("\n    uses: ./.github/workflows/perf-nightly.yml\n", Job("performance"));
        Assert.Contains("\n  workflow_call:\n", Read("perf-nightly.yml"));
        Assert.DoesNotContain("\n  schedule:", Read("perf-nightly.yml"));
    }

    private static string Read(string file)
    {
        return File.ReadAllText(RepoPaths.Combine(".github", "workflows", file)).Replace("\r\n", "\n", StringComparison.Ordinal);
    }

    // From the key of the job to the next key at the same depth.
    private static string Job(string name)
    {
        string[] lines = s_nightly[(s_nightly.IndexOf($"\n  {name}:\n", StringComparison.Ordinal) + 1)..].Split('\n');
        return "\n" + string.Join('\n', lines.Take(1).Concat(lines.Skip(1).TakeWhile(static line => !(line.StartsWith("  ", StringComparison.Ordinal) && line.Length > 2 && char.IsAsciiLetter(line[2]))))) + "\n";
    }
}
