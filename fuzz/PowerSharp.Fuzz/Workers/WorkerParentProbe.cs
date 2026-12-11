// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;

namespace PowerSharp.Fuzz.Workers;

/// <summary>
/// The internal <c>worker-parent-probe</c> command: a fuzz tool that starts one worker of the clean self-test target, writes its process
/// ID on one line and then waits for ever. The tests kill this process without warning and check that the worker goes with it
/// (FR-TST-501: a worker must not outlive a hard-killed tool). It is not part of the tool's public command line.
/// </summary>
internal static class WorkerParentProbe
{
    /// <summary>The command name.</summary>
    public const string Command = "worker-parent-probe";

    /// <summary>Runs the probe; it does not return.</summary>
    /// <param name="output">Standard output, which receives <c>worker &lt;process id&gt;</c>.</param>
    /// <returns>The exit code, when the worker could not be started.</returns>
    public static int Run(TextWriter output)
    {
        ArgumentNullException.ThrowIfNull(output);
        using var host = new WorkerHost(new PlantedFaultTarget(PlantedFault.None), options: new WorkerOptions { Registry = WorkerOptions.SelfTestRegistry });
        _ = host.Run("ok"u8);
        output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"worker {host.WorkerProcessId}"));
        output.Flush();
        Thread.Sleep(Timeout.Infinite);
        return Program.Success;
    }
}
