// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using PowerSharp.Benchmarks.DocumentModel;
using PowerSharp.Benchmarks.Formatting;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Benchmarks;

/// <summary>
/// Runs the benchmarks of paints, image effects and 3D on small sizes, so that they keep working (T10.24.02 to T10.24.04). With the environment
/// variable <c>POWERSHARP_BENCHMARK</c> set it runs them at the sizes of the budgets, writes each result and asserts the budgets.
/// </summary>
[TestClass]
[DoNotParallelize]
[TestCategory(TestCategories.Unit)]
public sealed class FormattingBenchmarkTests
{
    private static readonly string? s_output = Environment.GetEnvironmentVariable("POWERSHARP_BENCHMARK");

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [Timeout(600_000)]
    public void Paints_AreMeasured()
    {
        bool full = s_output is not null;
        PaintResult paints = full ? PaintConstructionBenchmarks.Paints() : PaintConstructionBenchmarks.Paints(20, 1);
        BudgetResult dashes = full ? PaintConstructionBenchmarks.Dashes() : PaintConstructionBenchmarks.Dashes(200, 1);
        BudgetResult page = full ? PaintConstructionBenchmarks.DashedArrowedPage() : PaintConstructionBenchmarks.DashedArrowedPage(200, 1);
        Report(paints.ToString());
        Report(dashes.ToString());
        Report(page.ToString());

        // The 4 patterns repeat over the shapes, so that the page keeps few tiles, not one per shape; a paint is per shape, because it places the tile.
        Assert.IsLessThan(20, paints.SubLists, paints.ToString());
        AssertBudgets(paints.Time.WithinBudget && dashes.WithinBudget && page.WithinBudget, paints + "; " + dashes + "; " + page);
    }

    [TestMethod]
    [Timeout(600_000)]
    public void ImageEffects_AreMeasured()
    {
        IReadOnlyList<BudgetResult> results = s_output is null ? ImageEffectBenchmarks.Measure(64, 1) : ImageEffectBenchmarks.Measure();
        foreach (BudgetResult result in results)
        {
            Report(result.ToString());
        }

        Assert.HasCount(17, results);
        AssertBudgets(results.All(static result => result.WithinBudget), string.Join("; ", results.Where(static result => !result.WithinBudget)));
    }

    [TestMethod]
    [Timeout(600_000)]
    public void ThreeD_IsMeasured()
    {
        BudgetResult result = s_output is null ? ThreeDBenchmarks.Approximate(36, 1) : ThreeDBenchmarks.Approximate();
        Report(result.ToString());
        Assert.AreEqual(ThreeDBenchmarks.BudgetMilliseconds, result.BudgetMilliseconds);
        AssertBudgets(result.WithinBudget, result.ToString());
    }

    // Times are asserted in the performance job only: the load of another test machine is unknown.
    private static void AssertBudgets(bool within, string results)
    {
        if (s_output is not null)
        {
            Assert.IsTrue(within, results);
        }
    }

    private void Report(string text)
    {
        TestContext.WriteLine(text);
        if (s_output is not null)
        {
            File.AppendAllText(s_output, text + "\n");
        }
    }
}
