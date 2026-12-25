// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics;
using System.Text;

namespace PowerSharp.ReferenceRenderTool;

/// <summary>How a script ended.</summary>
/// <param name="ExitCode">The exit code, or <see langword="null"/> when it was stopped after its time.</param>
/// <param name="Output">What it wrote.</param>
/// <param name="Error">What it wrote to the error stream.</param>
internal sealed record ScriptResult(int? ExitCode, string Output, string Error);

/// <summary>Runs an AppleScript. The arguments reach the script as text and are never part of its source.</summary>
/// <param name="script">The source.</param>
/// <param name="arguments">The arguments of its run handler.</param>
/// <param name="timeout">The time it may take.</param>
/// <returns>How it ended.</returns>
internal delegate ScriptResult ScriptRunner(string script, IReadOnlyList<string> arguments, TimeSpan timeout);

/// <summary>A process that answers each line with a line.</summary>
internal interface ILineHost : IDisposable
{
    /// <summary>Sends a line and waits for the answer.</summary>
    /// <param name="line">The line.</param>
    /// <param name="timeout">The time the answer may take.</param>
    /// <returns>The answer, or <see langword="null"/> when none came in time or the process ended.</returns>
    string? Exchange(string line, TimeSpan timeout);
}

/// <summary>The processes that the sessions start.</summary>
internal static class Processes
{
    /// <summary>Runs an AppleScript with <c>osascript</c>.</summary>
    public static ScriptResult RunAppleScript(string script, IReadOnlyList<string> arguments, TimeSpan timeout)
    {
        return Run("/usr/bin/osascript", ["-e", script, .. arguments], timeout);
    }

    /// <summary>Runs a program and stops it, and only it, after its time.</summary>
    public static ScriptResult Run(string program, IReadOnlyList<string> arguments, TimeSpan timeout)
    {
        ProcessStartInfo start = new(program) { RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true, UseShellExecute = false, StandardOutputEncoding = Encoding.UTF8 };
        foreach (string argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        using Process process = Process.Start(start) ?? throw new InvalidOperationException(program + " did not start.");
        process.StandardInput.Close();
        Task<string> output = process.StandardOutput.ReadToEndAsync();
        Task<string> error = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(timeout))
        {
            process.Kill();
            process.WaitForExit();
            return new ScriptResult(null, string.Empty, string.Empty);
        }

        return new ScriptResult(process.ExitCode, output.GetAwaiter().GetResult(), error.GetAwaiter().GetResult());
    }
}

/// <summary>An <see cref="ILineHost"/> on a child process.</summary>
internal sealed class ProcessLineHost : ILineHost
{
    private readonly Process _process;

    /// <summary>Starts the process.</summary>
    /// <param name="program">The program.</param>
    /// <param name="arguments">Its arguments.</param>
    public ProcessLineHost(string program, IReadOnlyList<string> arguments)
    {
        ProcessStartInfo start = new(program)
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            UseShellExecute = false,
            StandardOutputEncoding = Encoding.UTF8,
            StandardInputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
        };
        foreach (string argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        _process = Process.Start(start) ?? throw new InvalidOperationException(program + " did not start.");
    }

    /// <inheritdoc/>
    public string? Exchange(string line, TimeSpan timeout)
    {
        try
        {
            _process.StandardInput.WriteLine(line);
            _process.StandardInput.Flush();
            Task<string?> answer = _process.StandardOutput.ReadLineAsync();
            return answer.Wait(timeout) ? answer.Result : null;
        }
        catch (Exception exception) when (exception is IOException or AggregateException or InvalidOperationException)
        {
            return null;
        }
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        if (!_process.HasExited)
        {
            _process.Kill();
        }

        _process.Dispose();
    }
}
