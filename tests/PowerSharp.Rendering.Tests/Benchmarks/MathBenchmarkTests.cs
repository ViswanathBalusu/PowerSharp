// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Benchmarks.DocumentModel;
using PowerSharp.Benchmarks.Equations;
using PowerSharp.Equations;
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

    // The bytes do not depend on the load of the machine, so they are held here; the time follows them. One equation took 131 KB at first, 61 KB with one reader for each part, 50 KB since the pieces of a part are read by the plain reader too, and
    // 43 KB since the hash of a block with an equation takes the text that was read and does not write it again (T19.23.05).
    [TestMethod]
    [Requirement("NFR-MTH-003")]
    public void AnEquation_IsReadWithinItsShareOfMemory()
    {
        const int Equations = 200;
        long bytes = MathIoBenchmarks.Read(Equations, 3).Bytes / Equations;
        TestContext.WriteLine(FormattableString.Invariant($"{bytes} bytes for each equation"));
        Assert.IsLessThan(48 * 1024, bytes);
    }

    // What a run and an equation take, counted as they are made: a run is within the 120 bytes of the budget, and an equation is mostly the arguments of its structures, each a node with a list.
    [TestMethod]
    [Requirement("NFR-MTH-005")]
    public void ARunAndAnEquation_TakeNoMoreThanTheyNeed()
    {
        MathContent equation = MathConverter.ParseLatex(MathBenchmarkFormulas.FiftyAtoms, display: false);
        GC.KeepAlive(new MathRun("x"));
        GC.KeepAlive(equation.Clone());

        long before = GC.GetAllocatedBytesForCurrentThread();
        var run = new MathRun("x");
        long afterRun = GC.GetAllocatedBytesForCurrentThread();
        MathContent copy = equation.Clone();
        long afterEquation = GC.GetAllocatedBytesForCurrentThread();
        GC.KeepAlive(run);
        GC.KeepAlive(copy);

        TestContext.WriteLine(FormattableString.Invariant($"{afterRun - before} bytes for a run, {(afterEquation - afterRun) / MathBenchmarkFormulas.FiftyAtomsNodes} for each node of an equation"));
        Assert.IsLessThan(120, afterRun - before);
        Assert.IsLessThan(240, (afterEquation - afterRun) / MathBenchmarkFormulas.FiftyAtomsNodes);
    }

    [TestMethod]
    public void TheFormulas_HaveTheSizesOfTheBudgets()
    {
        Assert.AreEqual(200, MathBenchmarkFormulas.Typical.Length);
        Assert.AreEqual(MathConversionBenchmarks.LongLength, MathBenchmarkFormulas.OfLength(MathConversionBenchmarks.LongLength).Length);
    }
}
