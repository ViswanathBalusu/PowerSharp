// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Testing;

/// <summary>
/// The environment variables through which a coverage run instruments the test process. A child process inherits them, so that every
/// <c>dotnet build</c> or <c>dotnet pack</c> that a test starts loads the profiler too and asks the collector about each of its assemblies, and so
/// does every process that it starts. The SDK is not code under test, so nothing is measured there.
/// </summary>
public static class CoverageEnvironment
{
    private static readonly string[] s_prefixes = ["CORECLR_", "COR_", "MicrosoftInstrumentationEngine_", "CODE_COVERAGE_"];

    /// <summary>Removes the variables from the environment of a process that runs no code under test.</summary>
    /// <param name="environment">The environment of the process that is about to start.</param>
    public static void Remove(IDictionary<string, string?> environment)
    {
        foreach (string name in environment.Keys.Where(static name => s_prefixes.Any(prefix => name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))).ToArray())
        {
            _ = environment.Remove(name);
        }
    }
}
