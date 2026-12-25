// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics;

namespace PowerSharp.Testing.Visual;

/// <summary>
/// The command line of a viewer or converter that is not ours, which the visual suites of the exporters draw with (T27.24.01, T28.12.01). Nothing is installed or downloaded: a
/// variable names the program or it is on <c>PATH</c>, and a test without it is inconclusive.
/// </summary>
/// <param name="Path">The path of the program.</param>
public sealed record ViewerProgram(string Path)
{
    private static readonly TimeSpan s_patience = TimeSpan.FromMinutes(5);

    /// <summary>Finds a program.</summary>
    /// <param name="variable">The environment variable that names it. A value that names no file is an error of the setup, which <see cref="RunAsync"/> reports.</param>
    /// <param name="name">Its name on <c>PATH</c>, without an extension.</param>
    /// <returns>The program, or <see langword="null"/>.</returns>
    public static ViewerProgram? Find(string variable, string name)
    {
        return Find(Environment.GetEnvironmentVariable(variable), Environment.GetEnvironmentVariable("PATH"), name);
    }

    /// <summary>Finds a program.</summary>
    /// <param name="named">The path that was named; <see langword="null"/> or blank for none.</param>
    /// <param name="searchPath">The folders to search, as <c>PATH</c> lists them.</param>
    /// <param name="name">Its name in the folders, without an extension.</param>
    /// <returns>The program, or <see langword="null"/>.</returns>
    public static ViewerProgram? Find(string? named, string? searchPath, string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (!string.IsNullOrWhiteSpace(named))
        {
            return new ViewerProgram(named);
        }

        string file = OperatingSystem.IsWindows() ? name + ".exe" : name;
        string? path = (searchPath ?? "").Split(System.IO.Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(folder => System.IO.Path.Combine(folder, file)).FirstOrDefault(File.Exists);
        return path is null ? null : new ViewerProgram(path);
    }

    /// <summary>Finds a program, or makes the test inconclusive.</summary>
    /// <param name="variable">The environment variable that names it.</param>
    /// <param name="name">Its name on <c>PATH</c>, without an extension.</param>
    /// <returns>The program.</returns>
    /// <exception cref="AssertInconclusiveException">It is not there.</exception>
    public static ViewerProgram Require(string variable, string name)
    {
        return Find(variable, name) ?? throw new AssertInconclusiveException($"{name} is not on PATH. Set {variable} to the program to run this check.");
    }

    /// <summary>Runs the program and fails the test when it ends with an error.</summary>
    /// <param name="arguments">The arguments.</param>
    /// <param name="ct">Cancels the wait and ends the program.</param>
    /// <returns>What it wrote to its standard output.</returns>
    /// <exception cref="AssertFailedException">The program cannot be started, does not end or ends with an error.</exception>
    public async Task<string> RunAsync(IEnumerable<string> arguments, CancellationToken ct)
    {
        var start = new ProcessStartInfo(Path, arguments)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = System.Text.Encoding.UTF8,
        };
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(s_patience);
        using var process = new Process { StartInfo = start };
        try
        {
            _ = process.Start();
        }
        catch (System.ComponentModel.Win32Exception exception)
        {
            throw new AssertFailedException(Path + " cannot be started: " + exception.Message, exception);
        }

        try
        {
            Task<string> output = process.StandardOutput.ReadToEndAsync(timeout.Token);
            Task<string> error = process.StandardError.ReadToEndAsync(timeout.Token);
            await process.WaitForExitAsync(timeout.Token);
            string text = await output;
            return process.ExitCode == 0 ? text : throw new AssertFailedException($"{Path} ended with {process.ExitCode}: {await error}");
        }
        catch (OperationCanceledException exception)
        {
            process.Kill(entireProcessTree: true);
            ct.ThrowIfCancellationRequested();
            throw new AssertFailedException(Path + " did not end in time.", exception);
        }
    }
}
