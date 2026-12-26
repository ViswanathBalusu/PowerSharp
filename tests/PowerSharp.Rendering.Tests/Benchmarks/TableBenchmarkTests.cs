// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using PowerSharp.Benchmarks.DocumentModel;
using PowerSharp.Benchmarks.Tables;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Benchmarks;

/// <summary>
/// Runs the benchmarks of tables once, so that they keep working (T13.17.01 to T13.17.03). With the environment variable <c>POWERSHARP_BENCHMARK</c> set, as in the nightly workflow, it runs them at full length, writes
/// each result and asserts the budgets.
/// </summary>
[TestClass]
[DoNotParallelize]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-TBL-013")]
public sealed class TableBenchmarkTests
{
    private static readonly string? s_output = Environment.GetEnvironmentVariable("POWERSHARP_BENCHMARK");

    public TestContext TestContext { get; set; } = null!;

    // Before some seconds of the same work the code still runs with the counters of the JIT.
    private static (int Warmup, int Iterations) Runs => s_output is null ? (0, 1) : (300, 101);

    [TestMethod]
    [Timeout(600_000)]
    [Requirement("NFR-TBL-001")]
    [Requirement("NFR-TBL-004")]
    public void ModelAndMapping_AreMeasured()
    {
        Check([.. TableMappingBenchmarks.Measure(Runs.Warmup, Runs.Iterations).Budgets], count: 6);
    }

    [TestMethod]
    [Timeout(600_000)]
    [Requirement("NFR-TBL-002")]
    [Requirement("NFR-TBL-003")]
    public void FormatsAndLayout_AreMeasured()
    {
        Check([.. TableLayoutBenchmarks.Measure(Runs.Warmup, Runs.Iterations).Budgets], count: 2);
    }

    [TestMethod]
    [Timeout(600_000)]
    [Requirement("NFR-TBL-005")]
    public void Scene_IsMeasured()
    {
        Check([TableSceneBenchmarks.Measure(Runs.Warmup, Runs.Iterations)], count: 1);
    }

    // Times are asserted in the performance job only: the load of another test machine is unknown.
    private void Check(BudgetResult[] results, int count)
    {
        Assert.HasCount(count, results);
        foreach (BudgetResult result in results)
        {
            TestContext.WriteLine(result.ToString());
            Assert.IsGreaterThan(0, result.BudgetMilliseconds);
            if (s_output is not null)
            {
                File.AppendAllText(s_output, result + "\n");
            }
        }

        if (s_output is not null)
        {
            Assert.IsEmpty(results.Where(static result => !result.WithinBudget));
        }
    }
}
