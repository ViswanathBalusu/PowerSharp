// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json.Serialization;

namespace PowerSharp.Bench;

/// <summary>The result of one benchmark: the record of spec 35 section 3.5 and, below it, what comparing and reading a run needs.</summary>
public sealed record BenchmarkResult(
    string Id,
    IReadOnlyList<string> Budgets,
    string Category,
    string SizeClass,
    string InputId,
    string InputSha256,
    EnvironmentInfo Environment,
    double MedianMs,
    double P95Ms,
    double MinMs,
    int Iterations,
    long AllocatedBytesPerOp,
    long PeakManagedBytes,
    long PeakWorkingSetBytes,
    int Gen0,
    int Gen1,
    int Gen2,
    string Backend,
    string CommitSha,
    DateTimeOffset Timestamp)
{
    /// <summary>The time of one operation in each measured iteration; the bootstrap of section 6.1 resamples these.</summary>
    public IReadOnlyList<double> SampleMs { get; init; } = [];

    /// <summary>The warm-up iterations that ran; 0 for a cold run.</summary>
    public int WarmupIterations { get; init; }

    /// <summary>Why warm-up ended (spec 35 section 6.2): <c>stable</c>, <c>max-iterations</c>, in quick mode <c>max-time</c>, or <c>cold</c>.</summary>
    public string WarmupEnd { get; init; } = "cold";

    /// <summary>The workers that ran at the same time. A time is then that of one round of this many operations.</summary>
    public int DegreeOfParallelism { get; init; } = 1;

    /// <summary>What the benchmark measured beside time and allocation (<see cref="IBenchmark.Measure"/>), by the name of the figure, or <see langword="null"/> when it has nothing of the kind.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyDictionary<string, double>? Measurements { get; init; }
}

/// <summary>The environment record of spec 35 section 3.5.</summary>
public sealed record EnvironmentInfo(
    string Machine,
    string Cpu,
    int PhysicalCores,
    int LogicalCores,
    long MemoryBytes,
    string Os,
    string Rid,
    string DotNetVersion,
    string GcMode,
    bool ServerGc,
    bool TieredPgo,
    bool NativeAot,
    bool NativeCoreAvailable);

/// <summary>One result file.</summary>
public sealed record BenchmarkRun(string SchemaVersion, IReadOnlyList<BenchmarkResult> Results)
{
    public const string CurrentSchemaVersion = "1.0";
}
