// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace PowerSharp.Bench;

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, WriteIndented = true, NewLine = "\n", RespectRequiredConstructorParameters = true, RespectNullableAnnotations = true)]
[JsonSerializable(typeof(BenchmarkRun))]
internal sealed partial class BenchmarkJsonContext : JsonSerializerContext
{
}

/// <summary>Writes and reads result files (FR-NFR-022); the schema is schemas/perf/benchmark-result.schema.json.</summary>
public static class ResultWriter
{
    public static string ToJson(BenchmarkRun run)
    {
        ArgumentNullException.ThrowIfNull(run);
        return JsonSerializer.Serialize(run, BenchmarkJsonContext.Default.BenchmarkRun) + "\n";
    }

    /// <summary>Reads a result file.</summary>
    /// <exception cref="JsonException">The text is not a result file of this version.</exception>
    public static BenchmarkRun FromJson(string json)
    {
        BenchmarkRun run = JsonSerializer.Deserialize(json, BenchmarkJsonContext.Default.BenchmarkRun) ?? throw new JsonException("The result file is empty.");
        return run.SchemaVersion == BenchmarkRun.CurrentSchemaVersion
            ? run
            : throw new JsonException($"The result file has schema version '{run.SchemaVersion}', not '{BenchmarkRun.CurrentSchemaVersion}'.");
    }

    public static string ToMarkdown(BenchmarkRun run)
    {
        ArgumentNullException.ThrowIfNull(run);
        StringBuilder text = new("## Benchmark results\n\n");
        if (run.Results.Count > 0)
        {
            EnvironmentInfo environment = run.Results[0].Environment;
            text.Append(CultureInfo.InvariantCulture, $"Machine {environment.Machine}: {environment.Cpu}, {environment.PhysicalCores} cores, {environment.Rid}, .NET {environment.DotNetVersion}, commit {run.Results[0].CommitSha}.\n\n");
        }

        text.Append("| Benchmark | Median ms | P95 ms | Min ms | Iterations | Allocated B/op | Peak heap B | Peak working set B | Warm-up |\n");
        text.Append("|---|---:|---:|---:|---:|---:|---:|---:|---|\n");
        foreach (BenchmarkResult result in run.Results)
        {
            text.Append(CultureInfo.InvariantCulture, $"| {result.Id} | {result.MedianMs:0.####} | {result.P95Ms:0.####} | {result.MinMs:0.####} | {result.Iterations} | {result.AllocatedBytesPerOp} | {result.PeakManagedBytes} | {result.PeakWorkingSetBytes} | {result.WarmupIterations} {result.WarmupEnd} |\n");
        }

        if (run.Results.Any(static result => result.Measurements is not null))
        {
            text.Append("\n| Benchmark | Figure | Value |\n|---|---|---:|\n");
            foreach (BenchmarkResult result in run.Results)
            {
                foreach ((string name, double value) in (result.Measurements ?? ReadOnlyDictionary<string, double>.Empty).OrderBy(static figure => figure.Key, StringComparer.Ordinal))
                {
                    text.Append(CultureInfo.InvariantCulture, $"| {result.Id} | {name} | {value:0.####} |\n");
                }
            }
        }

        return text.ToString();
    }

    /// <summary>Writes <c>results.json</c> and <c>results.md</c> into <paramref name="folder"/>.</summary>
    public static void Write(BenchmarkRun run, string folder)
    {
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "results.json"), ToJson(run));
        File.WriteAllText(Path.Combine(folder, "results.md"), ToMarkdown(run));
    }
}
