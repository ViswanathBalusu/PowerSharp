// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.ComponentModel;
using System.Diagnostics;

namespace PowerSharp.Eng.Release;

/// <summary>Runs <c>git</c> in a repository and returns its standard output.</summary>
internal delegate string GitRunner(string repository, IReadOnlyList<string> arguments);

internal static class Git
{
    /// <exception cref="InvalidOperationException">Git is missing or failed.</exception>
    public static string Run(string repository, IReadOnlyList<string> arguments)
    {
        ProcessStartInfo start = new("git", ["-C", repository, .. arguments]) { RedirectStandardOutput = true, RedirectStandardError = true };
        try
        {
            using Process process = Process.Start(start)!;
            Task<string> error = process.StandardError.ReadToEndAsync();
            string output = process.StandardOutput.ReadToEnd();
            process.WaitForExit();
            return process.ExitCode == 0 ? output : throw new InvalidOperationException($"git {arguments[0]} failed: {error.Result.Trim()}");
        }
        catch (Win32Exception exception)
        {
            throw new InvalidOperationException("git is not on PATH", exception);
        }
    }
}
