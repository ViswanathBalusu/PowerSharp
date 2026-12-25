// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics;
using System.Runtime.Intrinsics;
using PowerSharp.Benchmarks.DocumentModel;
using PowerSharp.Benchmarks.Imaging;
using PowerSharp.Imaging.Processing;
using PowerSharp.Imaging.Processing.Simd;
using PowerSharp.Testing;

namespace PowerSharp.Imaging.Tests.Benchmarks;

/// <summary>
/// The resize benchmark (T14.12.04, NFR-IMG-005). A normal run makes sure that it works. With the environment variable <c>POWERSHARP_BENCHMARK</c> set, as in the nightly job, the median time is written to
/// that file, and on a processor with 256-bit vectors, which the budget is for, it has to be within the budget.
/// </summary>
[TestClass]
[DoNotParallelize]
[TestCategory(TestCategories.Unit)]
[Requirement("NFR-IMG-005")]
public sealed class ResampleBenchmarkTests
{
    private static readonly string? s_output = Environment.GetEnvironmentVariable("POWERSHARP_BENCHMARK");

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void ResizeOfAFourKPicture_StaysWithinItsBudget()
    {
        double milliseconds = s_output is null ? ResampleBenchmarks.Measure(0, 1).Milliseconds : ResampleBenchmarks.Measure().Milliseconds;
        double budget = Vector256.IsHardwareAccelerated ? ResampleBenchmarks.TargetMilliseconds : 0;

        Report(new BudgetResult($"NFR-IMG-005 Lanczos3 3840 x 2160 to 1920 x 1080 ({SimdLevels.Best})", milliseconds, 0, budget, 0));
    }

    /// <summary>The scalar path takes at most four times as long as the vectors of the processor.</summary>
    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void ResizeWithoutVectors_IsAtMostFourTimesSlower()
    {
        using RasterImage source = ResampleBenchmarks.CreateSource();
        int runs = s_output is null ? 1 : 15;
        double vectors = Median(source, SimdLevels.Best, runs);
        double scalar = Median(source, SimdLevel.Scalar, runs);

        Report(new BudgetResult($"NFR-IMG-005 the same without vectors (with {SimdLevels.Best}: {FormattableString.Invariant($"{vectors:0.000}")} ms)", scalar, 0, Vector256.IsHardwareAccelerated ? 4 * vectors : 0, 0));
    }

    private static double Median(RasterImage source, SimdLevel level, int runs)
    {
        double[] times = new double[runs];
        for (int i = runs > 1 ? -3 : 0; i < runs; i++)
        {
            long start = Stopwatch.GetTimestamp();
            Resampler.Resample(source, 1920, 1080, ResampleFilter.Lanczos3, default, level).Dispose();
            times[Math.Max(i, 0)] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        }

        Array.Sort(times);
        return times[runs / 2];
    }

    // The times of a machine that does other work at the same time say nothing, so only the run that was asked for has to stay within the budget.
    private void Report(BudgetResult result)
    {
        TestContext.WriteLine(result.ToString());
        if (s_output is not null)
        {
            File.AppendAllText(s_output, result + "\n");
            Assert.IsTrue(result.WithinBudget, result.ToString());
        }
    }
}
