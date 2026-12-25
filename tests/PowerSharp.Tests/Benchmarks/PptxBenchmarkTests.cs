// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Benchmarks.DocumentModel;
using PowerSharp.Benchmarks.Pptx;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Benchmarks;

/// <summary>
/// Runs the load and save benchmarks of PPTX once, so that they keep working (T21.19.01, T21.19.02, TR-PPTX-014). With the environment variable <c>POWERSHARP_BENCHMARK</c> set it measures several
/// rounds and writes the best of each next to its budget; times are never asserted, because the load of the test machine is unknown.
/// </summary>
[TestClass]
[DoNotParallelize] // It counts what the process allocates, to which other tests must not add.
[TestCategory(TestCategories.Unit)]
[Requirement("TR-PPTX-014")]
public sealed class PptxBenchmarkTests
{
    private const int Rounds = 5;

    private static readonly string? s_results = Environment.GetEnvironmentVariable("POWERSHARP_BENCHMARK");

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [Timeout(600_000)]
    public void LoadAndSave_RunAndReportTheirResults()
    {
        (int rounds, int warmup, int iterations) = s_results is null ? (1, 0, 1) : (Rounds, 3, 9);
        LoadResult[] loads = [.. Enumerable.Range(0, rounds).Select(_ => LoadBenchmarks.Measure(warmup, iterations))];
        SaveResult[] saves = [.. Enumerable.Range(0, rounds).Select(_ => SaveBenchmarks.Measure(warmup, iterations))];
        ParseThroughputResult parse = Enumerable.Range(0, rounds).Select(_ => ParseThroughputBenchmarks.Measure(warmup, iterations)).MinBy(static r => r.Milliseconds);
        LoadResult load = loads.MinBy(static r => r.Milliseconds);

        BudgetResult[] results =
        [
            new("NFR-PPTX-001 load of 100 slides", load.Milliseconds, load.AllocatedBytes, LoadBenchmarks.BudgetMilliseconds, LoadBenchmarks.BudgetAllocatedBytes),
            new("NFR-PPTX-002 save, unchanged", saves.Min(static r => r.UnchangedMilliseconds), 0, SaveBenchmarks.UnchangedBudgetMilliseconds, 0),
            new("NFR-PPTX-002 save after an edit of one slide", saves.Min(static r => r.EditedMilliseconds), 0, SaveBenchmarks.EditedBudgetMilliseconds, 0),
            new("NFR-PPTX-007 parsing of the slide parts", parse.Milliseconds, parse.AllocatedBytes, parse.UncompressedBytes / 1000.0 / ParseThroughputBenchmarks.BudgetMegabytesPerSecond, 0),
        ];

        foreach (BudgetResult result in results)
        {
            TestContext.WriteLine(result.ToString());
            if (s_results is not null)
            {
                File.AppendAllText(s_results, result + "\n");
            }

            Assert.IsGreaterThan(0, result.Milliseconds);
        }
    }

    // The bytes do not depend on the load of the machine, so the budget of a diagram with 50 nodes is held here.
    [TestMethod]
    [Requirement("NFR-SMA-001")]
    public void ADiagram_IsLoadedWithinItsBudgetOfMemory()
    {
        PowerSharp.Benchmarks.SmartArt.DiagramLoadResult result = PowerSharp.Benchmarks.SmartArt.LoadBenchmarks.Measure(3, 5);
        TestContext.WriteLine(result.ToString());
        Assert.IsLessThan(PowerSharp.Benchmarks.SmartArt.LoadBenchmarks.BudgetAllocatedBytes, result.AllocatedBytes);
    }
}
