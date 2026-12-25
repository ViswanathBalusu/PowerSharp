// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Benchmarks.DocumentModel;
using PowerSharp.Benchmarks.Formatting;
using PowerSharp.Benchmarks.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Benchmarks;

/// <summary>
/// Runs the benchmarks of shapes and of format resolution on small sizes, so that they keep working (T09.24.01, T09.24.03, T09.25.06, T10.24.01). With the
/// environment variable <c>POWERSHARP_BENCHMARK</c> set, as in the performance job, it runs them at the sizes of the budgets, writes each result and
/// fails when a budget is exceeded.
/// </summary>
[TestClass]
[DoNotParallelize]
[TestCategory(TestCategories.Unit)]
public sealed class ShapeBenchmarkTests
{
    private static readonly string? s_output = Environment.GetEnvironmentVariable("POWERSHARP_BENCHMARK");

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [Timeout(600_000)]
    public void Geometry_IsMeasured()
    {
        PresetTimings presets = s_output is null ? GeometryEvaluationBenchmarks.MeasurePresets(samples: 2, warmup: 0) : GeometryEvaluationBenchmarks.MeasurePresets();
        BudgetResult slide = s_output is null ? GeometryEvaluationBenchmarks.Slide(200, 1) : GeometryEvaluationBenchmarks.Slide();
        foreach (PresetTiming preset in presets.Presets)
        {
            Report(preset.ToString());
        }

        Report(presets.ToString());
        Report(slide.ToString());
        Assert.HasCount(187, presets.Presets);
        Assert.IsLessThanOrEqualTo(GeometryEvaluationBenchmarks.BytesPerCallBudget, presets.MaxExtraBytes, presets.ToString());
        AssertBudgets(presets.WithinBudget && slide.WithinBudget, presets + "; " + slide);
    }

    [TestMethod]
    [Timeout(600_000)]
    public void TreesAndArrangement_AreMeasured()
    {
        bool full = s_output is not null;
        BudgetResult[] results =
        [
            full ? ShapeTreeBenchmarks.Build() : ShapeTreeBenchmarks.Build(50, 1),
            full ? ArrangementBenchmarks.Align() : ArrangementBenchmarks.Align(20, 1),
            full ? ArrangementBenchmarks.Distribute() : ArrangementBenchmarks.Distribute(20, 1),
            full ? ArrangementBenchmarks.SmartGuideQuery() : ArrangementBenchmarks.SmartGuideQuery(20, 1),
        ];
        RepairScaling repair = full ? ShapeTreeBenchmarks.Repair() : ShapeTreeBenchmarks.Repair(20, 1);
        foreach (BudgetResult result in results)
        {
            Report(result.ToString());
        }

        Report(repair.ToString());
        AssertBudgets(results.All(static result => result.WithinBudget) && repair.WithinBudget, string.Join("; ", results.Select(static result => result.ToString())) + "; " + repair);
    }

    [TestMethod]
    [Timeout(600_000)]
    [Requirement("NFR-SHP-006")]
    public void Routes_AreMeasured()
    {
        bool full = s_output is not null;
        BudgetResult smart = full ? RoutingBenchmarks.Smart() : RoutingBenchmarks.Smart(20, 1);
        BudgetResult elbow = full ? RoutingBenchmarks.Elbow() : RoutingBenchmarks.Elbow(20, 1);
        Report(smart.ToString());
        Report(elbow.ToString());
        AssertBudgets(smart.WithinBudget && elbow.WithinBudget, smart + "; " + elbow);
    }

    [TestMethod]
    [Timeout(600_000)]
    [Requirement("NFR-SHP-004")]
    public void TreeOfAThousandShapes_StaysWithinItsMemory()
    {
        BudgetResult tree = ShapeTreeBenchmarks.Build(runs: 3);
        Report(tree.ToString());
        Assert.IsLessThanOrEqualTo(tree.BudgetBytes, tree.Bytes, tree.ToString());
    }

    [TestMethod]
    [Timeout(600_000)]
    public void FormatResolution_IsMeasured()
    {
        ResolutionResult resolution = s_output is null ? FormatResolutionBenchmarks.Resolve(20, 1) : FormatResolutionBenchmarks.Resolve();
        BudgetResult references = FormatResolutionBenchmarks.SharedReferences(s_output is null ? 50 : 1000);
        Report(resolution.ToString());
        Report(references.ToString());
        Assert.AreEqual(s_output is null ? 20 : 1000, resolution.Shapes);
        Assert.IsLessThanOrEqualTo(references.BudgetBytes, references.Bytes, references.ToString());
        AssertBudgets(resolution.WithinBudget && references.WithinBudget, resolution + "; " + references);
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
