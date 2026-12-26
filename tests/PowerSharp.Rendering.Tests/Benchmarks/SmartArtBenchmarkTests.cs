// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using PowerSharp.Benchmarks.DocumentModel;
using PowerSharp.Benchmarks.SmartArt;
using PowerSharp.SmartArt;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Benchmarks;

/// <summary>
/// Runs the benchmarks of SmartArt on small sizes, so that they keep working (T18.29.01 to T18.29.04). With the environment variable <c>POWERSHARP_BENCHMARK</c> set it runs them at the sizes of the budgets, writes each
/// result and asserts the budgets.
/// </summary>
[TestClass]
[DoNotParallelize]
[TestCategory(TestCategories.Unit)]
public sealed class SmartArtBenchmarkTests
{
    private static readonly string? s_output = Environment.GetEnvironmentVariable("POWERSHARP_BENCHMARK");

    public TestContext TestContext { get; set; } = null!;

    private static bool IsFull => s_output is not null;

    [TestMethod]
    [Timeout(600_000)]
    [Requirement("NFR-SMA-002")]
    [DataRow(SmartArtLayout.BasicBlockList)]
    [DataRow(SmartArtLayout.VerticalBulletList)]
    [DataRow(SmartArtLayout.BasicProcess)]
    [DataRow(SmartArtLayout.BasicChevronProcess)]
    [DataRow(SmartArtLayout.OrganizationChart)]
    public void Build_IsMeasured(SmartArtLayout layout)
    {
        Check(IsFull ? BuildBenchmarks.Measure(layout) : BuildBenchmarks.Measure(layout, 1, 10), BuildBenchmarks.BudgetMilliseconds);
    }

    [TestMethod]
    [Timeout(600_000)]
    [Requirement("NFR-SMA-003")]
    [DataRow(SmartArtLayout.BasicBlockList)]
    [DataRow(SmartArtLayout.VerticalBulletList)]
    [DataRow(SmartArtLayout.BasicProcess)]
    [DataRow(SmartArtLayout.BasicChevronProcess)]
    [DataRow(SmartArtLayout.OrganizationChart)]
    public void Layout_IsMeasured(SmartArtLayout layout)
    {
        Check(IsFull ? LayoutBenchmarks.Measure(layout) : LayoutBenchmarks.Measure(layout, 1, 8), layout == SmartArtLayout.OrganizationChart ? 150 : 25);
    }

    [TestMethod]
    [Timeout(600_000)]
    [Requirement("NFR-SMA-004")]
    public void FreshDrawings_AreMeasured()
    {
        BudgetResult result = RenderBenchmarks.Measure(IsFull ? 50 : 1);

        Check(result, result.BudgetMilliseconds);
    }

    [TestMethod]
    [Timeout(600_000)]
    [Requirement("NFR-SMA-005")]
    public void Library_IsMeasured()
    {
        BudgetResult result = LibraryBenchmarks.Measure(static () => new SmartArtLibrary(), IsFull ? 20 : 1);

        // Bytes do not depend on the machine.
        Assert.IsLessThan(LibraryBenchmarks.BudgetBytes, result.Bytes);
        Check(result, LibraryBenchmarks.BudgetMilliseconds);
    }

    // Times are asserted in the performance job only: the load of another test machine is unknown.
    private void Check(BudgetResult result, double budget)
    {
        TestContext.WriteLine(result.ToString());
        Assert.AreEqual(budget, result.BudgetMilliseconds);
        if (s_output is not null)
        {
            File.AppendAllText(s_output, result + "\n");
            Assert.IsTrue(result.WithinBudget, result.ToString());
        }
    }
}
