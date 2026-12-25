// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Benchmarks.Animation;
using PowerSharp.Benchmarks.DocumentModel;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Benchmarks;

/// <summary>
/// Runs the animation benchmarks (T20.29.01 to 03, TR-ANI-012). With the environment variable <c>POWERSHARP_BENCHMARK</c> set, as in the nightly workflow, it runs them at the sizes of their budgets and adds each result
/// to that file; times are never asserted, because the load of the test machine is unknown.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-ANI-012")]
public sealed class AnimationBenchmarkTests
{
    private static readonly string? s_output = Environment.GetEnvironmentVariable("POWERSHARP_BENCHMARK");

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [Timeout(600_000)]
    public void EveryBenchmark_RunsAndReportsItsResult()
    {
        bool isFull = s_output is not null;
        int effects = isFull ? 200 : 20;
        int runs = isFull ? 30 : 1;
        List<BudgetResult> results =
        [
            TimingReadWriteBenchmarks.Read(effects, runs),
            TimingReadWriteBenchmarks.Write(effects, runs),
            TimelineBenchmarks.Compile(effects, runs),
            TimelineBenchmarks.Evaluate(effects, runs),
            isFull ? TimelineBenchmarks.Enumerate() : TimelineBenchmarks.Enumerate(10, 1, 60),
            TransitionBenchmarks.InitializeCatalog(),
            .. TransitionBenchmarks.Compose(runs),
        ];

        foreach (BudgetResult result in results)
        {
            TestContext.WriteLine(result.ToString());
            if (s_output is not null)
            {
                File.AppendAllText(s_output, result + "\n");
            }
        }

        Assert.HasCount(62, results);
    }
}
