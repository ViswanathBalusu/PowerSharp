// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Benchmarks.DocumentModel;
using PowerSharp.Benchmarks.Imaging;
using PowerSharp.Testing;

namespace PowerSharp.Imaging.Tests.Benchmarks;

/// <summary>
/// The benchmarks of the codecs, the materializer and the interpreters (T14.28.01, T14.28.02, TR-IMG-020). A normal run makes sure that they work. With the environment variable
/// <c>POWERSHARP_BENCHMARK</c> set, as in the nightly job, the times are written to that file and have to be within their budgets.
/// </summary>
[TestClass]
[DoNotParallelize]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-IMG-020")]
public sealed class ImagingBenchmarkTests
{
    private static readonly string? s_output = Environment.GetEnvironmentVariable("POWERSHARP_BENCHMARK");

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    [Requirement("NFR-IMG-001")]
    [Requirement("NFR-IMG-002")]
    [Requirement("NFR-IMG-003")]
    [Requirement("NFR-IMG-004")]
    [Requirement("NFR-IMG-007")]
    [Requirement("NFR-IMG-008")]
    [Requirement("NFR-IMG-014")]
    public void Codecs_StayWithinTheirBudgets()
    {
        Report(s_output is null ? CodecBenchmarks.Measure(runs: 1, scale: 8) : CodecBenchmarks.Measure());
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    [Requirement("NFR-IMG-009")]
    public void Materializer_StaysWithinItsBudget()
    {
        Report([ProcessingBenchmarks.Measure(s_output is null ? 1 : 20)]);
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    [Requirement("NFR-IMG-006")]
    public void Interpreters_StayWithinTheirBudgets()
    {
        Report(InterpreterBenchmarks.Measure(s_output is null ? 1 : 20));
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    [Requirement("NFR-IMG-006")]
    public void InterpreterInputs_AreDrawnCompletely()
    {
        byte[] metafile = InterpreterBenchmarks.CreateMetafile(1_002);
        byte[] svg = InterpreterBenchmarks.CreateSvg(10_000);

        // Of ten records one is a rectangle, one a polyline, and three lines make one path or three.
        Assert.IsGreaterThanOrEqualTo(300, InterpreterBenchmarks.PlayMetafile(metafile));
        Assert.IsGreaterThanOrEqualTo(80, InterpreterBenchmarks.PlaySvg(svg));
    }

    // The times of a machine that does other work at the same time say nothing, so only the run that was asked for has to stay within the budgets.
    private void Report(IReadOnlyList<BudgetResult> results)
    {
        foreach (BudgetResult result in results)
        {
            TestContext.WriteLine(result.ToString());
        }

        if (s_output is not null)
        {
            File.AppendAllLines(s_output, results.Select(static result => result.ToString()));
            Assert.IsTrue(results.All(static result => result.WithinBudget), string.Join("\n", results.Where(static result => !result.WithinBudget)));
        }
    }
}
