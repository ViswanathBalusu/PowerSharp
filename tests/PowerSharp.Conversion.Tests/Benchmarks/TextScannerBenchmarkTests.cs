// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Benchmarks.Pptx;
using PowerSharp.Testing;

namespace PowerSharp.Conversion.Tests.Benchmarks;

/// <summary>Runs the benchmark of the text scanner (T21.13.03). The bytes do not depend on the load of the machine, so they are asserted; the time is only reported.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("NFR-PPTX-005")]
public sealed class TextScannerBenchmarkTests
{
    public TestContext TestContext { get; set; } = null!;

    // The benchmark counts the allocations of the process; other tests run at the same time, so those of this thread are counted here, on which the extraction runs.
    [TestMethod]
    [Timeout(60_000)]
    public void Extract_FiveHundredSlides_AllocatesWithinTheBudget()
    {
        byte[] deck = TextScannerBenchmarks.CreateDeck();
        long least = long.MaxValue;
        for (int run = 0; run < 6; run++)
        {
            using var stream = new MemoryStream(deck, writable: false);
            long before = GC.GetAllocatedBytesForCurrentThread();
            TextScannerBenchmarks.Extract(stream);
            least = Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - before);
        }

        TestContext.WriteLine(FormattableString.Invariant($"{least} bytes of {TextScannerBenchmarks.BudgetAllocatedBytes}"));
        Assert.IsLessThan(TextScannerBenchmarks.BudgetAllocatedBytes, least);
    }
}
