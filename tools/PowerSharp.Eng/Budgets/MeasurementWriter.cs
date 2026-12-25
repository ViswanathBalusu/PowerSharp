// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

namespace PowerSharp.Eng.Budgets;

/// <summary>
/// Writes a time that no benchmark measured as a result file of the harness (<c>schemas/perf/benchmark-result.schema.json</c>), so that the trend store takes it like any other result. The harness itself
/// is not used, because this tool builds without the library.
/// </summary>
internal static class MeasurementWriter
{
    /// <summary>The variable with the profile of the computer (docs/perf/machines.md), as in the harness.</summary>
    public const string MachineVariable = "POWERSHARP_BENCH_MACHINE";

    public static string ToJson(BuildBudget budget, double seconds, string commit, DateTimeOffset timestamp)
    {
        double milliseconds = seconds * 1000;
        ArrayBufferWriter<byte> buffer = new();
        using (Utf8JsonWriter json = new(buffer, new JsonWriterOptions { Indented = true, NewLine = "\n" }))
        {
            json.WriteStartObject();
            json.WriteString("schemaVersion", "1.0");
            json.WriteStartArray("results");
            json.WriteStartObject();
            json.WriteString("id", budget.Id);
            json.WriteStartArray("budgets");
            json.WriteStringValue(budget.Requirement);
            json.WriteEndArray();
            json.WriteString("category", "build");
            json.WriteString("sizeClass", "none");
            json.WriteString("inputId", "none");
            json.WriteString("inputSha256", string.Empty);
            WriteEnvironment(json);
            json.WriteNumber("medianMs", milliseconds);
            json.WriteNumber("p95Ms", milliseconds);
            json.WriteNumber("minMs", milliseconds);
            json.WriteNumber("iterations", 1);
            foreach (string name in new[] { "allocatedBytesPerOp", "peakManagedBytes", "peakWorkingSetBytes", "gen0", "gen1", "gen2" })
            {
                json.WriteNumber(name, 0);
            }

            json.WriteString("backend", "managed");
            json.WriteString("commitSha", commit);
            json.WriteString("timestamp", timestamp);
            json.WriteStartArray("sampleMs");
            json.WriteNumberValue(milliseconds);
            json.WriteEndArray();
            json.WriteNumber("warmupIterations", 0);
            json.WriteString("warmupEnd", "cold");
            json.WriteNumber("degreeOfParallelism", 1);
            json.WriteEndObject();
            json.WriteEndArray();
            json.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.WrittenSpan) + "\n";
    }

    private static void WriteEnvironment(Utf8JsonWriter json)
    {
        json.WriteStartObject("environment");
        json.WriteString("machine", Environment.GetEnvironmentVariable(MachineVariable) is { Length: > 0 } machine ? machine : "unregistered");
        json.WriteString("cpu", CpuName());
        json.WriteNumber("physicalCores", Environment.ProcessorCount);
        json.WriteNumber("logicalCores", Environment.ProcessorCount);
        json.WriteNumber("memoryBytes", GC.GetGCMemoryInfo().TotalAvailableMemoryBytes);
        json.WriteString("os", RuntimeInformation.OSDescription);
        json.WriteString("rid", RuntimeInformation.RuntimeIdentifier);
        json.WriteString("dotNetVersion", Environment.Version.ToString());
        json.WriteString("gcMode", "concurrent");
        json.WriteBoolean("serverGc", false);
        json.WriteBoolean("tieredPgo", true);
        json.WriteBoolean("nativeAot", false);
        json.WriteBoolean("nativeCoreAvailable", false);
        json.WriteEndObject();
    }

    // The same name as the harness gives on Linux, where the nightly job runs, so that both results are of the same computer.
    private static string CpuName()
    {
        string? name = OperatingSystem.IsLinux()
            ? File.ReadLines("/proc/cpuinfo").FirstOrDefault(static line => line.StartsWith("model name", StringComparison.Ordinal))?.Split(':', 2)[^1].Trim()
            : null;
        return string.IsNullOrEmpty(name) ? RuntimeInformation.ProcessArchitecture.ToString() : name;
    }
}
