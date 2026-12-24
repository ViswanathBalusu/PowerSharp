// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;

namespace PowerSharp.Bench;

/// <summary>
/// Publishes benchmarks/PowerSharp.Startup as a JIT and as a NativeAOT app and times process start to the marker line for each
/// (FR-NFR-026).
/// </summary>
public static class StartupPublisher
{
    public const string Project = "benchmarks/PowerSharp.Startup/PowerSharp.Startup.csproj";

    public static IReadOnlyList<string> PublishArguments(string rid, bool nativeAot, string outputFolder)
    {
        string mode = nativeAot ? "aot" : "jit";
        return
        [
            "publish", Project, "-c", "Release", "-r", rid, "-o", Path.Combine(outputFolder, mode),
            "-p:PowerSharpStartupAot=" + (nativeAot ? "true" : "false"),
        ];
    }

    public static string Executable(string outputFolder, bool nativeAot)
    {
        return Path.GetFullPath(Path.Combine(outputFolder, nativeAot ? "aot" : "jit", "PowerSharp.Startup" + (OperatingSystem.IsWindows() ? ".exe" : string.Empty)));
    }

    /// <summary>One line per scenario and mode. Returns 1 when a publish failed.</summary>
    public static int Run(string outputFolder, string? input, TextWriter output, TextWriter error)
    {
        string rid = RuntimeInformation.RuntimeIdentifier;
        foreach (bool nativeAot in new[] { false, true })
        {
            using (Process publish = Process.Start(new ProcessStartInfo("dotnet", PublishArguments(rid, nativeAot, outputFolder)))!)
            {
                publish.WaitForExit();
                if (publish.ExitCode != 0)
                {
                    error.WriteLine("powersharp-bench: publishing the start-up app failed");
                    return 1;
                }
            }

            string[][] scenarios = input is null ? [["empty"], ["create"]] : [["empty"], ["create"], ["load", Path.GetFullPath(input)]];
            foreach (string[] scenario in scenarios)
            {
                IReadOnlyList<ColdSample> samples = ColdRunner.Run(() => new ProcessStartInfo(Executable(outputFolder, nativeAot), scenario));
                double[] times = [.. samples.Select(sample => sample.StartToMarkerMs)];
                output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"startup.{scenario[0]}.{(nativeAot ? "aot" : "jit")}: median {Statistics.Median(times):0.0} ms, p95 {Statistics.Percentile(times, 0.95):0.0} ms, {times.Length} processes"));
            }
        }

        return 0;
    }
}
