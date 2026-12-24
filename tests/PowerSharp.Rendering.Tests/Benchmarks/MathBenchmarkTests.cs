// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Benchmarks.DocumentModel;
using PowerSharp.Benchmarks.Equations;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Benchmarks;

/// <summary>
/// Runs the math benchmarks (T19.23.01 to 03, TR-MTH-011). With the environment variable <c>POWERSHARP_BENCHMARK</c> set, as in the nightly workflow, it runs them at the sizes of their budgets and adds each result to that
/// file; times are never asserted, because the load of the test machine is unknown.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-MTH-011")]
public sealed class MathBenchmarkTests
{
    private static readonly string? s_output = Environment.GetEnvironmentVariable("POWERSHARP_BENCHMARK");

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [Timeout(600_000)]
    public void EveryBenchmark_RunsAndReportsItsResult()
    {
        bool isFull = s_output is not null;
        List<BudgetResult> results =
        [
            .. isFull ? MathConversionBenchmarks.Measure() : MathConversionBenchmarks.Measure(1, 1, 1024),
            isFull ? MathLayoutBenchmarks.Measure() : MathLayoutBenchmarks.Measure(1, 1),
            isFull ? MathIoBenchmarks.Read() : MathIoBenchmarks.Read(20, 1),
            isFull ? MathIoBenchmarks.Write() : MathIoBenchmarks.Write(20, 1),
            .. isFull ? MathIoBenchmarks.NodeSizes() : MathIoBenchmarks.NodeSizes(200),
            isFull ? MathIoBenchmarks.FallbackPicture() : MathIoBenchmarks.FallbackPicture(1),
        ];

        foreach (BudgetResult result in results)
        {
            TestContext.WriteLine(result.ToString());
            if (s_output is not null)
            {
                File.AppendAllText(s_output, result + "\n");
            }
        }

        Assert.HasCount(10, results);
    }

    [TestMethod]
    public void TheFormulas_HaveTheSizesOfTheBudgets()
    {
        Assert.AreEqual(200, MathBenchmarkFormulas.Typical.Length);
        Assert.AreEqual(MathConversionBenchmarks.LongLength, MathBenchmarkFormulas.OfLength(MathConversionBenchmarks.LongLength).Length);
    }
}
