// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Bench;
using PowerSharp.Benchmarks.Harness;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Benchmarks.Limits;

/// <summary>
/// T05.14.01: 1,000 charges and checks of a budget, uncontended (under 20 ns each, NFR-DIA-002), and 1,000 charges on each of 16 threads of
/// one budget. The second is a wall time of 16,000 charges; scaling shows as a time that stays near that of one thread divided by the cores.
/// </summary>
internal static class BudgetBenchmarks
{
    private const int Threads = 16;

    public static IEnumerable<IBenchmark> Create()
    {
        yield return Micro.Of("diag.budget.charge.x1000", "diagnostics", Budget, static budget =>
        {
            for (int i = 0; i < Micro.Batch; i++)
            {
                budget.Charge(LimitIds.MaxTotalUncompressedBytes, 1);
            }
        }, "NFR-DIA-002");
        yield return Micro.Of("diag.budget.check.x1000", "diagnostics", Budget, static budget =>
        {
            for (int i = 0; i < Micro.Batch; i++)
            {
                _ = budget.Check(LimitIds.MaxTotalUncompressedBytes, i);
            }
        }, "NFR-DIA-002");
        yield return Micro.Of("diag.budget.charge.16threads.x16000", "diagnostics", Budget, static budget =>
        {
            var threads = new Thread[Threads];
            for (int t = 0; t < Threads; t++)
            {
                threads[t] = new Thread(() =>
                {
                    for (int i = 0; i < Micro.Batch; i++)
                    {
                        budget.Charge(LimitIds.MaxTotalUncompressedBytes, 1);
                    }
                });
                threads[t].Start();
            }

            foreach (Thread thread in threads)
            {
                thread.Join();
            }
        }, "NFR-DIA-002");
    }

    public static ResourceBudget Budget()
    {
        ResourceLimits limits = ResourceLimits.TrustedDesktop;
        return new ResourceBudget(limits, new DiagnosticsReporter(new CollectingDiagnosticsSink()), CancellationToken.None);
    }
}
