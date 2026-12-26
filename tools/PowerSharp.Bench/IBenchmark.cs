// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Bench;

/// <summary>What a benchmark measures (FR-NFR-027).</summary>
/// <param name="Id">Unique dotted name such as <c>load.pptx.M</c>.</param>
/// <param name="Category">The area, for example <c>load</c> or <c>render</c>.</param>
/// <param name="SizeClass">XS, S, M, L or XL of spec 35 section 3.3, or <c>none</c>.</param>
/// <param name="InputId">The corpus ID of the input (FR-NFR-052).</param>
/// <param name="InputSha256">The SHA-256 of the input; a changed hash starts a new baseline.</param>
/// <param name="Budgets">The requirement IDs this benchmark measures.</param>
public sealed record BenchmarkDescriptor(
    string Id,
    string Category,
    string SizeClass,
    string InputId,
    string InputSha256,
    IReadOnlyList<string> Budgets)
{
    /// <summary>Free tags for <c>--tag</c>.</summary>
    public IReadOnlyList<string> Tags { get; init; } = [];

    /// <summary><c>managed</c> or <c>native</c>.</summary>
    public string Backend { get; init; } = "managed";

    /// <summary>Whether the benchmark starts workers of its own and so runs with server GC (FR-NFR-007). The command line starts a process for these benchmarks.</summary>
    public bool ServerGc { get; init; }
}

/// <summary>
/// One operation to measure (FR-NFR-021). Only <see cref="Run"/> is timed and counted. <paramref name="worker"/> is 0 for a single-threaded
/// run and 0 to degree minus 1 for a parallel one; calls with different workers happen at the same time.
/// </summary>
public interface IBenchmark
{
    /// <summary>The identity of the benchmark.</summary>
    BenchmarkDescriptor Descriptor { get; }

    /// <summary>Called once before the first iteration, with the degree of parallelism of the run.</summary>
    void Setup(int degreeOfParallelism);

    /// <summary>Per-iteration setup, such as opening the input; excluded from timing (spec 35 section 3.4).</summary>
    void IterationSetup(int worker)
    {
    }

    /// <summary>The measured operation.</summary>
    void Run(int worker);

    /// <summary>Per-iteration cleanup, excluded from timing.</summary>
    void IterationTeardown(int worker)
    {
    }

    /// <summary>
    /// Called once between the last iteration and <see cref="Teardown"/>, untimed: the figures that are neither the time nor the allocation of the operation, such as the memory that a
    /// loaded deck keeps (NFR-NFR-100) or the share of lock contention (NFR-NFR-122). The names are in camelCase and end in their unit.
    /// </summary>
    /// <returns>The figures by name, or <see langword="null"/> for none.</returns>
    IReadOnlyDictionary<string, double>? Measure()
    {
        return null;
    }

    /// <summary>Called once after the last iteration.</summary>
    void Teardown()
    {
    }
}

/// <summary>The runner abstraction (FR-NFR-020): benchmarks do not depend on who runs them.</summary>
public interface IBenchmarkRunner
{
    /// <summary>Warms up and measures one benchmark.</summary>
    BenchmarkResult Run(IBenchmark benchmark);
}
