// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Runtime;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using PowerSharp.Rendering.Native;

namespace PowerSharp.Bench;

/// <summary>The environment of a run and the commit it measured (FR-NFR-006).</summary>
public sealed record EnvironmentProbeResult(EnvironmentInfo Environment, string CommitSha);

/// <summary>
/// Reads the fields of <see cref="EnvironmentInfo"/>. The machine name is the profile of docs/perf/machines.md (<c>R1</c> to <c>R4</c>)
/// from the variable <c>POWERSHARP_BENCH_MACHINE</c>, and never the host name: results are published and a host name can name a person.
/// </summary>
public static class EnvironmentProbe
{
    public const string MachineVariable = "POWERSHARP_BENCH_MACHINE";

    private static readonly Lazy<EnvironmentProbeResult> s_current = new(Read);

    public static EnvironmentProbeResult Capture()
    {
        return s_current.Value;
    }

    private static EnvironmentProbeResult Read()
    {
        int logical = Environment.ProcessorCount;
        bool concurrent = !GC.GetConfigurationVariables().TryGetValue("ConcurrentGC", out object? value) || value is not false;
        EnvironmentInfo info = new(
            Environment.GetEnvironmentVariable(MachineVariable) is { Length: > 0 } machine ? machine : "unregistered",
            CpuName(),
            PhysicalCores(logical),
            logical,
            GC.GetGCMemoryInfo().TotalAvailableMemoryBytes,
            RuntimeInformation.OSDescription,
            RuntimeInformation.RuntimeIdentifier,
            Environment.Version.ToString(),
            concurrent ? "concurrent" : "non-concurrent",
            GCSettings.IsServerGC,
            IsTieredPgo(),
            !RuntimeFeature.IsDynamicCodeSupported,
            NativeRenderCore.IsAvailable);
        return new EnvironmentProbeResult(info, Commit());
    }

    private static bool IsTieredPgo()
    {
        if (Environment.GetEnvironmentVariable("DOTNET_TieredPGO") is { Length: > 0 } variable)
        {
            return variable != "0";
        }

        // The default of the runtime is on; an app can turn it off in its runtime configuration.
        return AppContext.GetData("System.Runtime.TieredPGO") is not string configured || !string.Equals(configured, "false", StringComparison.OrdinalIgnoreCase);
    }

    private static string Commit()
    {
        if (Environment.GetEnvironmentVariable("GITHUB_SHA") is { Length: > 0 } sha)
        {
            return sha;
        }

        // The SDK appends "+<commit>" to the informational version of a build from a checkout (FR-CMP-006).
        string? version = typeof(EnvironmentProbe).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        int plus = version?.IndexOf('+', StringComparison.Ordinal) ?? -1;
        return plus >= 0 ? version![(plus + 1)..] : "unknown";
    }

    private static string CpuName()
    {
        string? name = null;
        if (OperatingSystem.IsLinux() && File.Exists("/proc/cpuinfo"))
        {
            name = File.ReadLines("/proc/cpuinfo")
                .FirstOrDefault(line => line.StartsWith("model name", StringComparison.Ordinal))?.Split(':', 2)[^1].Trim();
        }
        else if (OperatingSystem.IsMacOS())
        {
            name = Query("sysctl", "-n", "machdep.cpu.brand_string");
        }
        else if (OperatingSystem.IsWindows())
        {
            name = Environment.GetEnvironmentVariable("PROCESSOR_IDENTIFIER");
        }

        // arm64 Linux has no "model name" line.
        return string.IsNullOrEmpty(name) ? RuntimeInformation.ProcessArchitecture.ToString() : name;
    }

    private static int PhysicalCores(int logical)
    {
        int count = 0;
        if (OperatingSystem.IsLinux() && File.Exists("/proc/cpuinfo"))
        {
            HashSet<string> cores = new(StringComparer.Ordinal);
            string package = string.Empty;
            foreach (string line in File.ReadLines("/proc/cpuinfo"))
            {
                if (line.StartsWith("physical id", StringComparison.Ordinal))
                {
                    package = line;
                }
                else if (line.StartsWith("core id", StringComparison.Ordinal))
                {
                    cores.Add(package + line);
                }
            }

            count = cores.Count;
        }
        else if (OperatingSystem.IsMacOS())
        {
            _ = int.TryParse(Query("sysctl", "-n", "hw.physicalcpu"), NumberStyles.None, CultureInfo.InvariantCulture, out count);
        }
        else if (OperatingSystem.IsWindows())
        {
            string? text = Query("powershell", "-NoProfile", "-Command", "(Get-CimInstance Win32_Processor | Measure-Object NumberOfCores -Sum).Sum");
            _ = int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out count);
        }

        // Where the system does not say (some virtual machines), every logical processor counts as a core.
        return count > 0 ? count : logical;
    }

    private static string? Query(string program, params string[] arguments)
    {
        ProcessStartInfo start = new(program, arguments) { RedirectStandardOutput = true, UseShellExecute = false };
        try
        {
            using var process = Process.Start(start);
            if (process is null)
            {
                return null;
            }

            string text = process.StandardOutput.ReadToEnd();
            process.WaitForExit();
            return process.ExitCode == 0 ? text.Trim() : null;
        }
        catch (Win32Exception)
        {
            return null;
        }
    }
}
