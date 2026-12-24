// The local build entry point (T02.03.06, FR-PLT-028). CI calls this script too, so a local run and a CI job use the
// same commands and settings.
//
//   dotnet run tools/Build/Build.cs -- <command> [--rid <rid>] [--configuration <c>] [--coverage] [--ci] [--dry-run]
//
// Commands: restore, format, build, test, layering, spec, audit, pack, package, aot (alias smoke), all.
// With --ci (or CI=true) the test step runs through powersharp-flaky, which retries failed tests once and writes
// artifacts/test-results (TRX, dumps, outcomes.json, flaky.md); GITHUB_RUN_ID and GITHUB_SHA are stored in outcomes.json.
// Run it with `-- help` for the list, or with `--dry-run` to print the plan of a command without running it.
//
// The plan (which commands, in which order, with which arguments) is BuildPlan in tools/PowerSharp.Eng/Build, which
// this script references with #:project. The script only runs it: it prints each step with its command, measures the
// time, stops at the first failing step and exits with that step's exit code. The smoke step also requires the
// "SMOKE DONE PASS" line, and on Windows it adds the Visual Studio Installer folder (vswhere) to PATH when it is
// missing, which the NativeAOT linker needs.
//
// File-based apps publish with NativeAOT by default, which would restore the ILCompiler packages. This repository
// allows no packages beyond the .NET shared framework for tools (spec 02 section 2), so it is off.
#:property PublishAot=false
#:project ../PowerSharp.Eng/PowerSharp.Eng.csproj
using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;
using PowerSharp.Eng.Build;

return BuildScript.Run(args, Console.Out, Console.Error, BuildScript.ScriptPath());

/// <summary>Result of one executed step.</summary>
internal sealed record StepResult(string Id, TimeSpan Elapsed, int ExitCode, string? Problem);

/// <summary>Runs a <see cref="BuildPlan"/> as child processes.</summary>
internal static class BuildScript
{
    private const int ExitUsage = 2;

    public static string ScriptPath([CallerFilePath] string path = "")
    {
        return path;
    }

    public static int Run(string[] args, TextWriter output, TextWriter error, string scriptPath)
    {
        var commandLine = BuildCommandLine.Parse(
            args,
            BuildHost.DetectRid(),
            BuildHost.Os,
            string.Equals(Environment.GetEnvironmentVariable("CI"), "true", StringComparison.OrdinalIgnoreCase),
            Environment.GetEnvironmentVariable("GITHUB_RUN_ID"),
            Environment.GetEnvironmentVariable("GITHUB_SHA"));

        if (commandLine.Help)
        {
            output.Write(BuildCommandLine.Usage());
            return 0;
        }

        if (commandLine.Error is not null || commandLine.Command is null || commandLine.Options is null)
        {
            error.WriteLine("Build.cs: " + commandLine.Error);
            error.Write(BuildCommandLine.Usage());
            return ExitUsage;
        }

        var plan = BuildPlan.Create(commandLine.Command, commandLine.Options);
        if (commandLine.DryRun)
        {
            output.Write(plan.Render());
            return 0;
        }

        string? root = FindRoot(Directory.GetCurrentDirectory(), scriptPath);
        if (root is null)
        {
            error.WriteLine($"Build.cs: {BuildPlan.Solution} not found above '{scriptPath}' or the current directory");
            return ExitUsage;
        }

        return Execute(plan, root, output, error);
    }

    private static int Execute(BuildPlan plan, string root, TextWriter output, TextWriter error)
    {
        output.WriteLine($"Build.cs {plan.Command}: {plan.Steps.Count} steps, configuration {plan.Options.Configuration}, rid {plan.Options.Rid}, root {root}");
        if (plan.Steps.Any(static step => step.Id == "aot-run") && !string.Equals(plan.Options.Rid, BuildHost.DetectRid(), StringComparison.Ordinal))
        {
            output.WriteLine($"note: the host is {BuildHost.DetectRid()}; NativeAOT cannot link or run a {plan.Options.Rid} image here unless the toolchain for it is installed");
        }

        var total = Stopwatch.StartNew();
        List<StepResult> results = [];
        for (int i = 0; i < plan.Steps.Count; i++)
        {
            BuildStep step = plan.Steps[i];
            output.WriteLine();
            output.WriteLine($"==> [{i + 1}/{plan.Steps.Count}] {step.Id}: {step.Title}");
            output.WriteLine($"    $ {step.CommandLine}");
            output.Flush();

            StepResult result = RunStep(step, root, output, error);
            results.Add(result);
            string seconds = result.Elapsed.TotalSeconds.ToString("F1", CultureInfo.InvariantCulture);
            if (result.ExitCode == 0)
            {
                output.WriteLine($"<== {step.Id} passed in {seconds}s");
                continue;
            }

            output.WriteLine($"<== {step.Id} FAILED in {seconds}s: {result.Problem}");
            WriteSummary(results, total.Elapsed, output);
            error.WriteLine($"Build.cs {plan.Command}: step '{step.Id}' failed ({result.Problem})");
            return result.ExitCode;
        }

        WriteSummary(results, total.Elapsed, output);
        output.WriteLine($"Build.cs {plan.Command}: all {plan.Steps.Count} steps passed");
        return 0;
    }

    private static StepResult RunStep(BuildStep step, string root, TextWriter output, TextWriter error)
    {
        var watch = Stopwatch.StartNew();
        string executable = ResolveExecutable(step.Executable, root);
        ProcessStartInfo startInfo = new(executable)
        {
            WorkingDirectory = root,
            UseShellExecute = false,
            RedirectStandardOutput = step.RequiredOutputLine is not null,
        };

        foreach (string argument in step.Arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        foreach (KeyValuePair<string, string> variable in step.Environment)
        {
            startInfo.Environment[variable.Key] = variable.Value;
        }

        AddPathDirectories(startInfo, step.PathAdditions, output);

        bool foundRequiredLine = step.RequiredOutputLine is null;
        try
        {
            using var process = Process.Start(startInfo);
            if (process is null)
            {
                return new StepResult(step.Id, watch.Elapsed, 1, $"could not start '{executable}'");
            }

            if (step.RequiredOutputLine is not null)
            {
                string? line;
                while ((line = process.StandardOutput.ReadLine()) is not null)
                {
                    output.WriteLine(line);
                    foundRequiredLine |= string.Equals(line.Trim(), step.RequiredOutputLine, StringComparison.Ordinal);
                }
            }

            process.WaitForExit();
            if (process.ExitCode != 0)
            {
                return new StepResult(step.Id, watch.Elapsed, process.ExitCode, $"exit code {process.ExitCode}");
            }
        }
        catch (System.ComponentModel.Win32Exception exception)
        {
            error.WriteLine($"Build.cs: cannot start '{executable}': {exception.Message}");
            return new StepResult(step.Id, watch.Elapsed, 1, $"could not start '{executable}': {exception.Message}");
        }

        return foundRequiredLine
            ? new StepResult(step.Id, watch.Elapsed, 0, null)
            : new StepResult(step.Id, watch.Elapsed, 1, $"the output has no line '{step.RequiredOutputLine}'");
    }

    private static string ResolveExecutable(string executable, string root)
    {
        if (executable == "dotnet")
        {
            // dotnet run sets DOTNET_HOST_PATH to the dotnet that runs this script, so every step uses the same SDK.
            string? host = Environment.GetEnvironmentVariable("DOTNET_HOST_PATH");
            return string.IsNullOrEmpty(host) ? "dotnet" : host;
        }

        return executable.Contains('/', StringComparison.Ordinal) ? Path.GetFullPath(Path.Combine(root, executable)) : executable;
    }

    private static void AddPathDirectories(ProcessStartInfo startInfo, IReadOnlyList<string> directories, TextWriter output)
    {
        if (directories.Count == 0)
        {
            return;
        }

        string current = startInfo.Environment.TryGetValue("PATH", out string? path) ? path ?? string.Empty : string.Empty;
        List<string> entries = [.. current.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)];
        bool changed = false;
        foreach (string directory in directories)
        {
            bool onPath = entries.Any(entry => string.Equals(entry.TrimEnd('\\', '/'), directory.TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase));
            if (!onPath && Directory.Exists(directory))
            {
                entries.Add(directory);
                changed = true;
                output.WriteLine($"    PATH += {directory}");
            }
        }

        if (changed)
        {
            startInfo.Environment["PATH"] = string.Join(Path.PathSeparator, entries);
        }
    }

    private static void WriteSummary(List<StepResult> results, TimeSpan total, TextWriter output)
    {
        output.WriteLine();
        output.WriteLine("summary:");
        foreach (StepResult result in results)
        {
            string seconds = result.Elapsed.TotalSeconds.ToString("F1", CultureInfo.InvariantCulture);
            output.WriteLine($"  {(result.ExitCode == 0 ? "ok    " : "FAILED")} {result.Id,-18} {seconds,8}s");
        }

        output.WriteLine($"  total  {string.Empty,-18} {total.TotalSeconds.ToString("F1", CultureInfo.InvariantCulture),8}s");
    }

    private static string? FindRoot(string currentDirectory, string scriptPath)
    {
        foreach (string start in new[] { Path.GetDirectoryName(scriptPath) ?? string.Empty, currentDirectory })
        {
            string? directory = start.Length == 0 ? null : start;
            while (directory is not null)
            {
                if (File.Exists(Path.Combine(directory, BuildPlan.Solution)))
                {
                    return directory;
                }

                directory = Path.GetDirectoryName(directory);
            }
        }

        return null;
    }
}
