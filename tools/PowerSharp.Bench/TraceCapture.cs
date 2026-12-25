// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.ComponentModel;
using System.Diagnostics;

namespace PowerSharp.Bench;

/// <summary>
/// An EventPipe trace of one benchmark (FR-NFR-025). The runtime of the measured process writes the file itself, told so by variables of its environment, so no tool has to be
/// installed (docs/perf/tracing.md).
/// </summary>
public static class TraceCapture
{
    /// <summary>
    /// CPU samples; runtime events with the GC (0x1) and contention (0x4000) keywords at informational level. Each entry is provider, hexadecimal keywords and level. At its end
    /// the runtime adds the names of the methods, which the samples need.
    /// </summary>
    public const string Providers = "Microsoft-DotNETCore-SampleProfiler:0:5,Microsoft-Windows-DotNETRuntime:4001:4";

    /// <summary>The command with the variables that make its runtime write <paramref name="traceFile"/>.</summary>
    public static ProcessStartInfo CreateStartInfo(string traceFile, IReadOnlyList<string> childCommand)
    {
        ArgumentException.ThrowIfNullOrEmpty(traceFile);
        ArgumentNullException.ThrowIfNull(childCommand);
        ArgumentOutOfRangeException.ThrowIfZero(childCommand.Count);
        ProcessStartInfo start = new(childCommand[0], childCommand.Skip(1));
        start.Environment["DOTNET_EnableEventPipe"] = "1";
        start.Environment["DOTNET_EventPipeConfig"] = Providers;
        start.Environment["DOTNET_EventPipeOutputPath"] = Path.GetFullPath(traceFile);

        // Without this the events stay in a buffer until the end, and the oldest are lost when it is full.
        start.Environment["DOTNET_EventPipeOutputStreaming"] = "1";
        return start;
    }

    /// <summary>Runs the command and returns its exit code, or 2 when it did not start or left no trace.</summary>
    public static int Capture(string traceFile, IReadOnlyList<string> childCommand, TextWriter error)
    {
        ArgumentNullException.ThrowIfNull(error);
        File.Delete(traceFile);
        try
        {
            using Process process = Process.Start(CreateStartInfo(traceFile, childCommand))!;
            process.WaitForExit();
            if (process.ExitCode != 0)
            {
                return process.ExitCode;
            }
        }
        catch (Win32Exception exception)
        {
            error.WriteLine($"powersharp-bench: cannot start '{childCommand[0]}': {exception.Message}");
            return 2;
        }

        if (File.Exists(traceFile))
        {
            return 0;
        }

        error.WriteLine($"powersharp-bench: the runtime wrote no trace to '{traceFile}'");
        return 2;
    }
}
