// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Bench;

/// <summary>The filters of FR-NFR-024. An empty list does not restrict; a benchmark must pass every list that is not empty.</summary>
public sealed record BenchmarkFilter
{
    public IReadOnlyList<string> Ids { get; init; } = [];

    public IReadOnlyList<string> Categories { get; init; } = [];

    public IReadOnlyList<string> Tags { get; init; } = [];

    public IReadOnlyList<string> SizeClasses { get; init; } = [];

    public IReadOnlyList<string> Budgets { get; init; } = [];

    public bool Matches(BenchmarkDescriptor descriptor)
    {
        ArgumentNullException.ThrowIfNull(descriptor);
        return Passes(Ids, [descriptor.Id])
            && Passes(Categories, [descriptor.Category])
            && Passes(Tags, descriptor.Tags)
            && Passes(SizeClasses, [descriptor.SizeClass])
            && Passes(Budgets, descriptor.Budgets);
    }

    private static bool Passes(IReadOnlyList<string> wanted, IReadOnlyList<string> have)
    {
        return wanted.Count == 0 || have.Any(value => wanted.Contains(value, StringComparer.OrdinalIgnoreCase));
    }
}

/// <summary>What a run of several benchmarks produced: results, and the benchmarks that the deadline left out.</summary>
public sealed record CatalogRun(BenchmarkRun Run, IReadOnlyList<string> Skipped);

/// <summary>The registered benchmarks, and quick mode (FR-NFR-024, FR-NFR-027).</summary>
public sealed class BenchmarkCatalog
{
    /// <summary>The longest a quick run may take on R2.</summary>
    public static readonly TimeSpan QuickDeadline = TimeSpan.FromMinutes(10);

    private static readonly string[] s_quickSizeClasses = ["none", "XS", "S", "M"];

    private readonly SortedDictionary<string, IBenchmark> _benchmarks = new(StringComparer.Ordinal);

    public BenchmarkCatalog(IEnumerable<IBenchmark> benchmarks)
    {
        ArgumentNullException.ThrowIfNull(benchmarks);
        foreach (IBenchmark benchmark in benchmarks)
        {
            if (!_benchmarks.TryAdd(benchmark.Descriptor.Id, benchmark))
            {
                throw new ArgumentException($"two benchmarks have the ID '{benchmark.Descriptor.Id}'", nameof(benchmarks));
            }
        }
    }

    public IEnumerable<BenchmarkDescriptor> Descriptors => _benchmarks.Values.Select(benchmark => benchmark.Descriptor);

    /// <summary>The matching benchmarks in ID order; quick mode leaves out the size classes L and XL.</summary>
    public IReadOnlyList<IBenchmark> Select(BenchmarkFilter filter, bool quick = false)
    {
        ArgumentNullException.ThrowIfNull(filter);
        return [.. _benchmarks.Values.Where(benchmark => filter.Matches(benchmark.Descriptor)
            && (!quick || s_quickSizeClasses.Contains(benchmark.Descriptor.SizeClass, StringComparer.OrdinalIgnoreCase)))];
    }

    /// <summary>
    /// The options of quick mode. The warm-up of a slow operation still takes 5 seconds, because a shorter one measures code that the JIT has not finished, which is several
    /// times slower (docs/perf/methodology.md), but it does not go on until the times are steady: on a shared runner they rarely are, and 50 iterations of a second each
    /// would take most of the time that a quick run has.
    /// </summary>
    public static RunnerOptions Quick(RunnerOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return options with { MaxWarmupTime = options.MinWarmupTime, MinMeasureTime = TimeSpan.FromSeconds(0.5), IterationTime = TimeSpan.FromMilliseconds(20) };
    }

    /// <summary>Runs the benchmarks one after another. After <paramref name="deadline"/> no further benchmark starts.</summary>
    public static CatalogRun Run(IReadOnlyList<IBenchmark> benchmarks, IBenchmarkRunner runner, TimeSpan? deadline = null, TimeProvider? clock = null)
    {
        ArgumentNullException.ThrowIfNull(benchmarks);
        ArgumentNullException.ThrowIfNull(runner);
        clock ??= TimeProvider.System;
        long start = clock.GetTimestamp();
        List<BenchmarkResult> results = [];
        List<string> skipped = [];
        foreach (IBenchmark benchmark in benchmarks)
        {
            if (deadline is { } limit && clock.GetElapsedTime(start) >= limit)
            {
                skipped.Add(benchmark.Descriptor.Id);
                continue;
            }

            results.Add(runner.Run(benchmark));
        }

        return new CatalogRun(new BenchmarkRun(BenchmarkRun.CurrentSchemaVersion, results), skipped);
    }
}
