// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Bench;

namespace PowerSharp.Benchmarks.Harness;

/// <summary>
/// Cases whose input is built in code and has no content hash (FR-NFR-052). An operation of a few nanoseconds is measured as a loop of
/// <see cref="Batch"/> calls, so the median and the allocation of a benchmark whose ID ends in <c>.x1000</c> are those of one call times 1,000.
/// </summary>
internal static class Micro
{
    public const int Batch = 1000;

    public static IBenchmark Of(string id, string category, Action run, params string[] budgets)
    {
        return Of(id, category, static () => new object(), _ => run(), budgets);
    }

    public static IBenchmark Of<TState>(string id, string category, Func<TState> create, Action<TState> run, params string[] budgets)
        where TState : class
    {
        return new Case<TState>(() => Describe(id, category, budgets), create, run);
    }

    public static BenchmarkDescriptor Describe(string id, string category, params string[] budgets)
    {
        return new BenchmarkDescriptor(id, category, "none", "built:" + id, "not-hashed", budgets);
    }
}
