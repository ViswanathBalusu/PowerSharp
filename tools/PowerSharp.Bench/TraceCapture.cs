// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.ComponentModel;
using System.Diagnostics;

namespace PowerSharp.Bench;

/// <summary>
/// An EventPipe trace of one benchmark through the external <c>dotnet-trace</c> tool (FR-NFR-025), which is not a package of this
/// repository; docs/perf/tracing.md says how to install it.
/// </summary>
public static class TraceCapture
{
    /// <summary>CPU samples; runtime events with the GC (0x1) and contention (0x4000) keywords at informational level.</summary>
    public const string Providers = "Microsoft-DotNETCore-SampleProfiler,Microsoft-Windows-DotNETRuntime:0x4001:4";

    public static ProcessStartInfo CreateStartInfo(string traceFile, IReadOnlyList<string> childCommand)
    {
        ArgumentException.ThrowIfNullOrEmpty(traceFile);
        ArgumentNullException.ThrowIfNull(childCommand);
        return new ProcessStartInfo("dotnet-trace", ["collect", "--providers", Providers, "--output", traceFile, "--", .. childCommand]);
    }

    /// <summary>Runs the collection and returns the exit code of the tool, or 2 when it is not installed.</summary>
    public static int Capture(string traceFile, IReadOnlyList<string> childCommand, TextWriter error)
    {
        ArgumentNullException.ThrowIfNull(error);
        try
        {
            using Process process = Process.Start(CreateStartInfo(traceFile, childCommand))!;
            process.WaitForExit();
            return process.ExitCode;
        }
        catch (Win32Exception)
        {
            error.WriteLine("powersharp-bench: dotnet-trace is not on PATH (docs/perf/tracing.md)");
            return 2;
        }
    }
}
