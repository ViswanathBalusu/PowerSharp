// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Diagnostics;
using System.Globalization;

namespace PowerSharp.Benchmarks.DocumentModel;

/// <summary>A measured time and allocation next to the budget of a requirement.</summary>
/// <param name="Name">The requirement and what was measured.</param>
/// <param name="Milliseconds">The time of the best run.</param>
/// <param name="Bytes">The bytes allocated or held by that run.</param>
/// <param name="BudgetMilliseconds">The time budget, or 0 where there is none.</param>
/// <param name="BudgetBytes">The byte budget, or 0 where there is none.</param>
public sealed record BudgetResult(string Name, double Milliseconds, long Bytes, double BudgetMilliseconds, long BudgetBytes)
{
    /// <summary>Gets a value indicating whether both budgets are kept.</summary>
    public bool WithinBudget => (BudgetMilliseconds <= 0 || Milliseconds <= BudgetMilliseconds) && (BudgetBytes <= 0 || Bytes <= BudgetBytes);

    /// <inheritdoc/>
    public override string ToString()
    {
        return string.Create(
            CultureInfo.InvariantCulture,
            $"{Name}: {Milliseconds:0.000} ms (budget {BudgetMilliseconds:0.###}), {Bytes} bytes (budget {BudgetBytes}), {(WithinBudget ? "within" : "over")}");
    }

    /// <summary>Runs an action several times on fresh input and keeps the fastest run, which is the one the load of the machine disturbed least.</summary>
    /// <typeparam name="T">The input.</typeparam>
    /// <param name="runs">The number of runs; one more is done first and not counted.</param>
    /// <param name="setup">Builds the input, outside of the measurement.</param>
    /// <param name="action">What is measured.</param>
    /// <param name="dispose">Whether a disposable input is disposed after each run.</param>
    /// <returns>The time in milliseconds and the bytes that the thread allocated.</returns>
    public static (double Milliseconds, long Bytes) Best<T>(int runs, Func<T> setup, Action<T> action, bool dispose = true)
    {
        ArgumentNullException.ThrowIfNull(setup);
        ArgumentNullException.ThrowIfNull(action);
        double best = double.MaxValue;
        long bytes = 0;
        for (int run = 0; run <= runs; run++)
        {
            T input = setup();
            GC.Collect();
            long before = GC.GetAllocatedBytesForCurrentThread();
            long start = Stopwatch.GetTimestamp();
            action(input);
            double elapsed = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            if (dispose)
            {
                (input as IDisposable)?.Dispose();
            }

            if (run > 0 && elapsed < best)
            {
                (best, bytes) = (elapsed, allocated);
            }
        }

        return (best, bytes);
    }
}
