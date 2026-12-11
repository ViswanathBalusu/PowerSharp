// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.ComponentModel;
using System.Diagnostics;
using System.Text;

namespace PowerSharp.Eng.Samples;

/// <summary>
/// Builds a sample with <c>dotnet build</c> (unless <see cref="SampleRunOptions.NoBuild"/>) and runs it with
/// <c>dotnet run --no-build</c>. The build is a step of its own so that its messages never mix into the standard output
/// that is compared. The sample runs with its project folder as the working directory, without a launch profile and
/// without standard input.
/// </summary>
internal static class DotnetSampleExecutor
{
    /// <summary>How long to wait for the output pipes after a process was killed.</summary>
    private static readonly TimeSpan s_drainTimeout = TimeSpan.FromSeconds(10);

    public static SampleExecution Execute(SampleProject sample, SampleRunOptions options)
    {
        ArgumentNullException.ThrowIfNull(sample);
        ArgumentNullException.ThrowIfNull(options);

        if (!options.NoBuild)
        {
            ProcessResult build = Launch(
                ["build", sample.ProjectPath, "--configuration", options.Configuration, "--nologo", "--verbosity", "minimal"],
                sample.Folder,
                options.Timeout);
            if (build.Status != SampleExecutionStatus.Completed || build.ExitCode != 0)
            {
                SampleExecutionStatus status = build.Status == SampleExecutionStatus.Completed ? SampleExecutionStatus.BuildFailed : build.Status;
                return new SampleExecution(status, build.ExitCode, build.StandardOutput, build.StandardError);
            }
        }

        ProcessResult run = Launch(
            ["run", "--project", sample.ProjectPath, "--configuration", options.Configuration, "--no-build", "--no-launch-profile"],
            sample.Folder,
            options.Timeout);
        return new SampleExecution(run.Status, run.ExitCode, run.StandardOutput, run.StandardError);
    }

    private static ProcessResult Launch(string[] arguments, string workingDirectory, TimeSpan timeout)
    {
        UTF8Encoding utf8 = new(encoderShouldEmitUTF8Identifier: false);
        ProcessStartInfo startInfo = new("dotnet")
        {
            WorkingDirectory = workingDirectory,
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = utf8,
            StandardErrorEncoding = utf8,
            CreateNoWindow = true,
        };
        foreach (string argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        startInfo.Environment["DOTNET_NOLOGO"] = "1";
        startInfo.Environment["DOTNET_CLI_TELEMETRY_OPTOUT"] = "1";
        startInfo.Environment["DOTNET_SKIP_FIRST_TIME_EXPERIENCE"] = "1";

        using Process process = new() { StartInfo = startInfo };
        try
        {
            process.Start();
        }
        catch (Win32Exception exception)
        {
            return new ProcessResult(SampleExecutionStatus.CannotStart, -1, string.Empty, exception.Message);
        }

        process.StandardInput.Close();
        Task<string> standardOutput = process.StandardOutput.ReadToEndAsync();
        Task<string> standardError = process.StandardError.ReadToEndAsync();

        if (process.WaitForExit(timeout))
        {
            Task.WaitAll(standardOutput, standardError);
            return new ProcessResult(SampleExecutionStatus.Completed, process.ExitCode, standardOutput.Result, standardError.Result);
        }

        process.Kill(entireProcessTree: true);
        process.WaitForExit();
        Task.WaitAll([standardOutput, standardError], s_drainTimeout);
        return new ProcessResult(
            SampleExecutionStatus.TimedOut,
            -1,
            standardOutput.IsCompletedSuccessfully ? standardOutput.Result : string.Empty,
            standardError.IsCompletedSuccessfully ? standardError.Result : string.Empty);
    }

    private sealed record ProcessResult(SampleExecutionStatus Status, int ExitCode, string StandardOutput, string StandardError);
}
