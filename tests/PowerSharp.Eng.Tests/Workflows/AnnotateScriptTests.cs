// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics;
using PowerSharp.Eng.Tests.Support;

namespace PowerSharp.Eng.Tests.Workflows;

/// <summary>
/// <c>eng/ci/annotate.sh</c>, which the steps of the workflows run their commands with: it must never hide a failure, and it repeats the error lines as an
/// annotation. Not on Windows, where <c>bash</c> may be the one of the Linux subsystem; the workflows use the one of Git there.
/// </summary>
[TestClass]
[OSCondition(ConditionMode.Exclude, OperatingSystems.Windows)]
public sealed class AnnotateScriptTests
{
    [TestMethod]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(101)]
    public void TheExitCodeOfTheCommand_IsTheOneOfTheScript(int code)
    {
        (int exitCode, string output, _) = Run("echo hello; exit " + code);

        Assert.AreEqual(code, exitCode);
        Assert.StartsWith("hello\n", output);
        Assert.AreEqual(code != 0, output.Contains("::error", StringComparison.Ordinal));
    }

    [TestMethod]
    public void AFailure_RepeatsTheErrorLines_WithoutColors_Once_AndInTheSummary()
    {
        const string Script = """
            echo building
            printf '\033[31merror[E0425]\033[0m: cannot find `x`\n  --> src/lib.rs:3:5\n   |\n'
            printf 'a.csproj : error NU1004: 100%% wrong\r\na.csproj : error NU1004: 100%% wrong\r\n'
            exit 1
            """;

        (_, string output, string summary) = Run(Script);

        Assert.EndsWith("::error title=Exit code 1::error[E0425]: cannot find `x`%0A  --> src/lib.rs:3:5%0Aa.csproj : error NU1004: 100%25 wrong\n", output);
        Assert.Contains("error[E0425]: cannot find `x`\n  --> src/lib.rs:3:5\na.csproj : error NU1004: 100% wrong\n", summary);
    }

    [TestMethod]
    public void AFailedTest_IsShownWithItsMessage()
    {
        (_, string output, _) = Run("printf 'passed A (1ms)\\nfailed B (2ms)\\n  Expected 3.\\n  Actual 4.\\n\\n  at B() in B.cs:3\\n  at x\\nTest run summary: Failed!\\n'; exit 2");

        Assert.EndsWith("::error title=Exit code 2::failed B (2ms)%0A  Expected 3.%0A  Actual 4.%0A  at B() in B.cs:3%0A  at x\n", output);
    }

    [TestMethod]
    public void AFailureWithoutErrorLines_ShowsTheEndOfTheOutput()
    {
        (_, string output, _) = Run("seq 1 40; exit 3");

        Assert.EndsWith("::error title=Exit code 3::" + string.Join("%0A", Enumerable.Range(16, 25)) + "\n", output);
    }

    private static (int ExitCode, string Output, string Summary) Run(string script)
    {
        using TempFolder folder = new();
        string summary = folder.Write("summary.md", string.Empty);
        ProcessStartInfo start = new("bash") { RedirectStandardOutput = true, UseShellExecute = false };
        foreach (string argument in new[] { RepoPaths.Combine("eng", "ci", "annotate.sh"), "bash", "-c", script })
        {
            start.ArgumentList.Add(argument);
        }

        start.Environment["GITHUB_STEP_SUMMARY"] = summary;
        using Process process = Process.Start(start)!;
        string output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        return (process.ExitCode, output, File.ReadAllText(summary));
    }
}
