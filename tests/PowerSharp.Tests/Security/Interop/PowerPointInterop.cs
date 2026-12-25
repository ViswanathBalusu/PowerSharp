// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;

namespace PowerSharp.Tests.Security.Interop;

/// <summary>A presentation to open in PowerPoint and the made-up test password that protects it.</summary>
/// <param name="File">The absolute path of the file.</param>
/// <param name="Password">The test password.</param>
internal sealed record PowerPointOpenJob(string File, string Password);

/// <summary>What PowerPoint did with one job (<c>eng/interop/open-encrypted-in-powerpoint.ps1</c>).</summary>
/// <param name="File">The path of the file.</param>
/// <param name="Opened">Whether PowerPoint opened the presentation with the password.</param>
/// <param name="Method">The call that opened it.</param>
/// <param name="Slides">The number of slides.</param>
/// <param name="Title">The text of the first shape of the first slide.</param>
/// <param name="Error">The error of the calls that failed, or an empty string.</param>
internal sealed record PowerPointOpenResult(string File, bool Opened, string Method, int Slides, string Title, string Error);

/// <summary>
/// The opt-in link between the interop tests and PowerPoint on the reference runner (spec 36 section 4.8, FR-TST-170, FR-TST-345, FR-TST-504). A test that needs
/// PowerPoint calls <see cref="RequireWrapper"/> first: without the environment variable <c>POWERSHARP_POWERPOINT_WRAPPER</c> the test is inconclusive and
/// nothing is started, so a normal test run never starts PowerPoint. With it, <see cref="Open"/> runs the script
/// <c>eng/interop/open-encrypted-in-powerpoint.ps1</c> through the wrapper script the variable names, which runs a script against its own hidden PowerPoint, one
/// caller at a time, and never touches a PowerPoint that someone has open.
/// </summary>
internal static class PowerPointInterop
{
    /// <summary>The environment variable that names the wrapper script (<c>-ScriptPath</c>, <c>-ArgumentList</c> and <c>-TimeoutSeconds</c> parameters); unset in a normal run.</summary>
    internal const string WrapperVariable = "POWERSHARP_POWERPOINT_WRAPPER";

    private const int WrapperTimeoutSeconds = 150;
    private const int WrapperWaitSeconds = 40;
    private static readonly TimeSpan s_processTimeout = TimeSpan.FromSeconds(215);

    /// <summary>Marks the test inconclusive, with the reason, unless the wrapper is configured; otherwise returns its path.</summary>
    /// <returns>The path of the wrapper script.</returns>
    internal static string RequireWrapper()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Inconclusive("Opening a file in PowerPoint needs Windows with PowerPoint installed; this run is not on Windows.");
        }

        string? wrapper = Environment.GetEnvironmentVariable(WrapperVariable);
        if (string.IsNullOrWhiteSpace(wrapper))
        {
            Assert.Inconclusive(
                $"PowerPoint interop is opt-in: set {WrapperVariable} to the path of the PowerPoint wrapper script of the reference runner "
                + "(a script with the parameters -ScriptPath, -ArgumentList and -TimeoutSeconds that runs a script against a hidden PowerPoint). PowerPoint was not started.");
        }

        if (!File.Exists(wrapper))
        {
            Assert.Inconclusive($"{WrapperVariable} names '{wrapper}', which does not exist. PowerPoint was not started.");
        }

        return wrapper!;
    }

    /// <summary>Opens each file in PowerPoint with its password, in one turn of the wrapper, and returns what happened.</summary>
    /// <param name="jobs">The files and passwords.</param>
    /// <param name="folder">A folder for the job and report files; it holds no secret but the made-up test passwords.</param>
    /// <returns>One result per job, in the order of the jobs.</returns>
    internal static IReadOnlyList<PowerPointOpenResult> Open(IReadOnlyList<PowerPointOpenJob> jobs, string folder)
    {
        string jobsPath = Path.Combine(folder, "jobs.json");
        string reportPath = Path.Combine(folder, "report.json");
        File.WriteAllText(jobsPath, JsonSerializer.Serialize(jobs.Select(static j => new { file = j.File, password = j.Password })), new UTF8Encoding(false));

        string text = Run("open-encrypted-in-powerpoint.ps1", reportPath, jobsPath, reportPath);
        using var report = JsonDocument.Parse(File.ReadAllBytes(reportPath));
        var results = new List<PowerPointOpenResult>();
        foreach (JsonElement item in report.RootElement.EnumerateArray())
        {
            results.Add(new PowerPointOpenResult(
                item.GetProperty("file").GetString()!,
                item.GetProperty("opened").GetBoolean(),
                item.GetProperty("method").GetString() ?? string.Empty,
                item.GetProperty("slides").GetInt32(),
                item.GetProperty("title").GetString() ?? string.Empty,
                item.GetProperty("error").GetString() ?? string.Empty));
        }

        Assert.HasCount(jobs.Count, results, "The report has one result per job. Wrapper output: " + text.Trim());
        return results;
    }

    /// <summary>Runs a script of <c>eng/interop</c> through the wrapper. The test is inconclusive when PowerPoint was not available, and fails when the script wrote no file.</summary>
    /// <param name="scriptName">The file name of the script.</param>
    /// <param name="expected">The path of the file that the script writes.</param>
    /// <param name="arguments">The arguments of the script, none with a quotation mark.</param>
    /// <returns>The output of the wrapper.</returns>
    internal static string Run(string scriptName, string expected, params string[] arguments)
    {
        string wrapper = RequireWrapper();
        string script = Path.Combine(RepositoryRoot(), "eng", "interop", scriptName);
        Assert.IsTrue(File.Exists(script), "The script " + script + " is missing.");
        string command = string.Create(
            CultureInfo.InvariantCulture,
            $"& '{wrapper}' -ScriptPath '{script}' -ArgumentList '{string.Join("','", arguments)}' -TimeoutSeconds {WrapperTimeoutSeconds} -WaitSeconds {WrapperWaitSeconds}");
        var start = new ProcessStartInfo
        {
            FileName = FindPowerShell(),
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        start.ArgumentList.Add("-NoProfile");
        start.ArgumentList.Add("-NonInteractive");
        start.ArgumentList.Add("-Command");
        start.ArgumentList.Add(command);

        using Process process = Process.Start(start) ?? throw new AssertFailedException("PowerShell did not start.");
        Task<string> output = process.StandardOutput.ReadToEndAsync();
        Task<string> error = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(s_processTimeout))
        {
            process.Kill(entireProcessTree: true);
            Assert.Fail("The PowerPoint wrapper did not end within " + s_processTimeout + ".");
        }

        string text = output.GetAwaiter().GetResult() + error.GetAwaiter().GetResult();
        if (!File.Exists(expected))
        {
            if (text.Contains("in use", StringComparison.OrdinalIgnoreCase) || text.Contains("did not start", StringComparison.OrdinalIgnoreCase))
            {
                Assert.Inconclusive("PowerPoint was not available to the wrapper: " + text.Trim());
            }

            Assert.Fail("The wrapper wrote no file. Its output was: " + text.Trim());
        }

        return text;
    }

    /// <summary>Gets the repository root: the folder with <c>PowerSharp.slnx</c> above the test assembly.</summary>
    /// <returns>The path.</returns>
    internal static string RepositoryRoot()
    {
        string? directory = AppContext.BaseDirectory;
        while (directory is not null && !File.Exists(Path.Combine(directory, "PowerSharp.slnx")))
        {
            directory = Path.GetDirectoryName(directory);
        }

        return directory ?? throw new AssertFailedException("The repository root (the folder with PowerSharp.slnx) was not found above " + AppContext.BaseDirectory);
    }

    private static string FindPowerShell()
    {
        foreach (string name in new[] { "pwsh.exe", "powershell.exe" })
        {
            foreach (string folder in (Environment.GetEnvironmentVariable("PATH") ?? string.Empty).Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
            {
                string candidate = Path.Combine(folder, name);
                if (File.Exists(candidate))
                {
                    return candidate;
                }
            }
        }

        throw new AssertFailedException("Neither pwsh.exe nor powershell.exe is on PATH.");
    }
}
