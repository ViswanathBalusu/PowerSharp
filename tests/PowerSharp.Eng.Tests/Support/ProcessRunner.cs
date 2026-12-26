// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Eng.Tests.Support;

/// <summary>The outcome of a child process.</summary>
internal sealed class ProcessResult
{
    public ProcessResult(int exitCode, string standardOutput, string standardError)
    {
        ExitCode = exitCode;
        StandardOutput = standardOutput;
        StandardError = standardError;
    }

    public int ExitCode { get; }

    public string StandardOutput { get; }

    public string StandardError { get; }

    /// <summary>Standard output followed by standard error; MSBuild writes its diagnostics to standard output.</summary>
    public string AllOutput => StandardOutput + Environment.NewLine + StandardError;
}

/// <summary>Runs child processes for the policy tests (test code may start processes; library code may not).</summary>
internal static class ProcessRunner
{
    private static readonly string[] s_removedVariables =
    [
        "CI", "GITHUB_ACTIONS", "GITHUB_RUN_NUMBER", "TF_BUILD",
        "MSBUILD_EXE_PATH", "MSBuildSDKsPath", "MSBuildExtensionsPath", "MSBUILDENABLEALLPROPERTYFUNCTIONS",
    ];

    /// <summary>
    /// Runs <paramref name="fileName"/>. The environment is the one of the test process without the CI
    /// variables and the MSBuild locations of an outer dotnet host, plus <paramref name="environment"/>
    /// (a null value removes a variable). A coverage run measures only a child process that runs an assembly of this repository,
    /// which is one that gets its path.
    /// </summary>
    public static ProcessResult Run(string fileName, IEnumerable<string> arguments, string workingDirectory, IReadOnlyDictionary<string, string?>? environment = null, int timeoutSeconds = 600)
    {
        ProcessStartInfo startInfo = new(fileName)
        {
            WorkingDirectory = workingDirectory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };

        foreach (string argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        foreach (string variable in s_removedVariables)
        {
            startInfo.Environment.Remove(variable);
        }

        if (startInfo.ArgumentList.FirstOrDefault()?.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) != true)
        {
            CoverageEnvironment.Remove(startInfo.Environment);
        }

        startInfo.Environment["DOTNET_NOLOGO"] = "1";
        startInfo.Environment["DOTNET_CLI_TELEMETRY_OPTOUT"] = "1";
        startInfo.Environment["DOTNET_SKIP_FIRST_TIME_EXPERIENCE"] = "1";
        startInfo.Environment["MSBUILDDISABLENODEREUSE"] = "1";
        startInfo.Environment["DOTNET_CLI_UI_LANGUAGE"] = "en";

        if (environment is not null)
        {
            foreach (KeyValuePair<string, string?> pair in environment)
            {
                if (pair.Value is null)
                {
                    startInfo.Environment.Remove(pair.Key);
                }
                else
                {
                    startInfo.Environment[pair.Key] = pair.Value;
                }
            }
        }

        using Process process = new() { StartInfo = startInfo };
        process.Start();
        process.StandardInput.Close();
        Task<string> output = process.StandardOutput.ReadToEndAsync();
        Task<string> error = process.StandardError.ReadToEndAsync();

        if (!process.WaitForExit(TimeSpan.FromSeconds(timeoutSeconds)))
        {
            process.Kill(entireProcessTree: true);
            throw new TimeoutException($"{fileName} {string.Join(' ', arguments)} did not finish within {timeoutSeconds} s");
        }

        process.WaitForExit();
        return new ProcessResult(process.ExitCode, output.GetAwaiter().GetResult(), error.GetAwaiter().GetResult());
    }

    /// <summary>Runs <c>dotnet</c> with <paramref name="arguments"/>.</summary>
    public static ProcessResult Dotnet(IEnumerable<string> arguments, string workingDirectory, IReadOnlyDictionary<string, string?>? environment = null, int timeoutSeconds = 600)
    {
        return Run("dotnet", arguments, workingDirectory, environment, timeoutSeconds);
    }
}
