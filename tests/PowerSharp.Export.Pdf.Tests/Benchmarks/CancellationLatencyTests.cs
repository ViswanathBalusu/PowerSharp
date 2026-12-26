// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Benchmarks.Cancellation;
using PowerSharp.Testing;

namespace PowerSharp.Export.Pdf.Tests.Benchmarks;

/// <summary>
/// Runs the cancellation latency benchmark (T05.14.03). With the environment variable <c>POWERSHARP_BENCHMARK</c> set, as in the nightly job, it
/// cancels a 500 MB load, a 4K render and a 200-page export 200 times each, writes the results and fails above 100 ms (NFR-DIA-003). Otherwise
/// it runs one small round, so that the benchmark keeps working.
/// </summary>
[TestClass]
[DoNotParallelize]
[TestCategory(TestCategories.Unit)]
[Requirement("NFR-DIA-003")]
public sealed class CancellationLatencyTests
{
    private static readonly string? s_output = Environment.GetEnvironmentVariable("POWERSHARP_BENCHMARK");

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [Timeout(2_700_000)]
    public void Cancellation_IsMeasured()
    {
        bool full = s_output is not null;
        IReadOnlyList<CancellationLatency> results = full
            ? CancellationLatencyBenchmarks.Measure()
            : CancellationLatencyBenchmarks.Measure(runs: 1, packageBytes: 1024 * 1024, pages: 2);
        foreach (CancellationLatency result in results)
        {
            string text = result.ToString();
            TestContext.WriteLine(text);
            if (s_output is not null)
            {
                File.AppendAllText(s_output, string.Create(CultureInfo.InvariantCulture, $"Cancellation {text}\n"));
            }
        }

        Assert.HasCount(3, results);
        if (full)
        {
            Assert.IsTrue(results.All(static r => r is { WithinBudget: true, Cancelled: 200 }), string.Join("; ", results));
        }
    }
}
